"""Speech API for native Windows. Run with one GPU worker."""
import os
import subprocess
import tempfile
import threading
import time
from contextlib import asynccontextmanager
from pathlib import Path
from typing import Literal, Optional
import numpy as np
import uvicorn
from cleanup import Editor
from fastapi import FastAPI, File, Form, HTTPException, Request, UploadFile
from fastapi.responses import PlainTextResponse

MODEL = "Qwen/Qwen3-ASR-1.7B"
WINDOWS_MODEL_REVISION = "7278e1e70fe206f11671096ffdd38061171dd6e5"
CONTEXT = ("\u8f6f\u4ef6\u5de5\u7a0b\u3001\u8ba1\u7b97\u673a\u56fe\u5f62\u5b66\u3001Linux \u7cfb\u7edf\u5f00\u53d1\u3002"
           "\u4e13\u4e1a\u8bcd\u6c47\uff1aCMake\u3001Clang\u3001GCC\u3001LLVM\u3001Vulkan SDK\u3001"
           "C++\u3001Python\u3001Rust\u3001Unity\u3001Unreal Engine\u3001CUDA\u3002")
LOCK = threading.Lock()
ACTIVITY_LOCK = threading.Lock()
ACTIVE = 0
REMOTE_ACTIVE = 0
LAST_REMOTE = 0.0
LIMIT = 32 * 1024**2

def decode_pcm(ffmpeg, source, **options):
    return subprocess.run(
        [ffmpeg, "-nostdin", "-v", "error", "-protocol_whitelist", "file,pipe",
         "-format_whitelist", "wav,mov,mp3,flac,ogg,matroska,aac",
         "-i", source, "-map", "0:a:0", "-t", "121",
         "-f", "s16le", "-ac", "1", "-ar", "16000", "pipe:1"],
        stdout=subprocess.PIPE, stderr=subprocess.DEVNULL,
        check=True, timeout=20, **options).stdout

def decode(data):
    if not data:
        raise HTTPException(400, "Empty audio")
    if len(data) > LIMIT:
        raise HTTPException(413, "Maximum 32 MiB")
    try:
        # FFmpeg needs seekable input for M4A files with a trailing moov atom.
        from imageio_ffmpeg import get_ffmpeg_exe
        with tempfile.TemporaryDirectory(prefix="voice-audio-") as directory:
            source = Path(directory) / "audio"
            source.write_bytes(data)
            pcm = decode_pcm(get_ffmpeg_exe(), str(source),
                             creationflags=subprocess.CREATE_NO_WINDOW)
    except (subprocess.CalledProcessError, subprocess.TimeoutExpired):
        raise HTTPException(400, "Cannot decode audio. Try mono WAV.")
    if not pcm:
        raise HTTPException(400, "No audio samples")
    if len(pcm) > 120 * 32000:
        raise HTTPException(413, "Maximum 120 seconds")
    return np.frombuffer(pcm, dtype="<i2").astype(np.float32) / 32768.0

def transcribe(model, audio, language):
    import torch
    context = CONTEXT if os.getenv("VOICE_ASR_CONTEXT") == "1" else ""
    with torch.inference_mode():
        result = model.transcribe(audio=(audio, 16000), language=language, context=context)
    text = result[0].text.strip() if result else ""
    return "" if text == context else text

@asynccontextmanager
async def lifespan(app):
    import torch
    from qwen_asr import Qwen3ASRModel
    if not torch.cuda.is_available():
        raise RuntimeError("CUDA unavailable in this Python environment")
    from huggingface_hub import snapshot_download
    from imageio_ffmpeg import get_ffmpeg_exe
    get_ffmpeg_exe()
    # Pass a local path so both Qwen's model and its processor use the same revision.
    model_source = snapshot_download(MODEL, revision=WINDOWS_MODEL_REVISION,
                                     local_files_only=True)
    model = Qwen3ASRModel.from_pretrained(
        model_source, dtype=torch.bfloat16, device_map="cuda:0",
        max_inference_batch_size=1, max_new_tokens=1024)
    # Optional warmup file should be WAV or M4A.
    sample = os.getenv("VOICE_WARMUP")
    audio = decode(Path(sample).read_bytes()) if sample else np.zeros(16000, dtype=np.float32)
    transcribe(model, audio, "Chinese")
    torch.cuda.synchronize()
    app.state.model = model
    try:
        try:
            editor.start()
        except Exception as exc:
            editor.stop()
            print(f"Optional text editor unavailable: {type(exc).__name__}", flush=True)
        yield
    finally:
        editor.stop()

editor = Editor()
app = FastAPI(lifespan=lifespan)

@app.get("/health")
def health():
    return {"ready": hasattr(app.state, "model"), "model": MODEL, "editor": editor.running}

@app.get("/activity")
def activity():
    with ACTIVITY_LOCK:
        return {"active": ACTIVE > 0, "remote_active": REMOTE_ACTIVE > 0,
                "remote_recent": LAST_REMOTE > 0 and time.monotonic() - LAST_REMOTE < 30}

@app.post("/inference")
@app.post("/v1/audio/transcriptions")
@app.post("/audio/transcriptions")
def recognize(request: Request, file: UploadFile = File(...), language: Optional[str] = Form(None),
              response_format: str = Form("json"),
              mode: Literal["raw", "clean", "polish"] = Form("raw"),
              context: str = Form("", max_length=602)):
    # Ignore client model names. Only the preloaded model is served.
    global ACTIVE, REMOTE_ACTIVE, LAST_REMOTE
    remote = request.client is not None and request.client.host not in ("127.0.0.1", "::1")
    lang = {"zh": "Chinese", "zh-cn": "Chinese", "chinese": "Chinese",
            "en": "English", "english": "English"}.get((language or "").lower())
    with ACTIVITY_LOCK:
        ACTIVE += 1
        if remote:
            REMOTE_ACTIVE += 1
            LAST_REMOTE = time.monotonic()
    try:
        with LOCK:
            start = time.perf_counter()
            audio = decode(file.file.read(LIMIT + 1))
            text = transcribe(app.state.model, audio, lang) if np.any(audio) else ""
            elapsed = (time.perf_counter() - start) * 1000
            raw = text
            applied = "raw"
            edit_start = time.perf_counter()
            if mode != "raw" and raw:
                edited = editor.edit(raw, mode, context)
                if edited:
                    text, applied = edited, mode
            edit_ms = (time.perf_counter() - edit_start) * 1000
    finally:
        with ACTIVITY_LOCK:
            ACTIVE -= 1
            if remote:
                REMOTE_ACTIVE -= 1
                LAST_REMOTE = time.monotonic()
    headers = {"Server-Timing": f"decode_asr;dur={elapsed:.1f}, edit;dur={edit_ms:.1f}"}
    if response_format == "text":
        return PlainTextResponse(text, headers=headers)
    from fastapi.responses import JSONResponse
    payload = {"text": text}
    if mode != "raw":
        payload.update(raw_text=raw, mode=applied)
    return JSONResponse(payload, headers=headers)

if __name__ == "__main__":
    uvicorn.run(app, host="127.0.0.1", port=8765, workers=1)
