"""Provision local Windows dependencies without starting either model."""
import argparse
import hashlib
import os
import shutil
import subprocess
import tempfile
import zipfile
from pathlib import Path

from huggingface_hub import snapshot_download

from cleanup import LLAMA_DIR, TERMS, editor_weights, llama_binary
from server import MODEL, WINDOWS_MODEL_REVISION

RELEASE = LLAMA_DIR.removeprefix("llama-")
ARCHIVES = {
    f"llama-{RELEASE}-bin-win-cuda-13.5-x64.zip":
        "c4383b2ed45c46bee11f18c73e1c115a832b2da280e70c3e2d894dc15c45f3a1",
    "cudart-llama-bin-win-cuda-13.5-x64.zip":
        "c2bf4cc202bfbaaa7a0b75f5082457c3811326947bb216059b72839d844e9cba",
}


def install_llama(binary, offline):
    target = binary.parent
    required = [binary, target / "ggml-cuda.dll", target / "cudart64_13.dll",
                target / "cublas64_13.dll", target / "cublasLt64_13.dll"]
    if not os.getenv("VOICE_LLAMA_SERVER") and not all(p.is_file() for p in required):
        if offline:
            raise FileNotFoundError(f"Missing llama.cpp or CUDA runtime in {target}")
        if target.exists() and any(target.iterdir()):
            raise RuntimeError(f"Incomplete installation. Move {target} aside and retry.")
        target.parent.mkdir(parents=True, exist_ok=True)
        with tempfile.TemporaryDirectory(dir=target.parent) as temp:
            stage = Path(temp) / "unpacked"
            for name, expected in ARCHIVES.items():
                url = f"https://github.com/ggml-org/llama.cpp/releases/download/{RELEASE}/{name}"
                archive = Path(temp) / name
                print(f"Downloading {url}", flush=True)
                subprocess.run(["curl.exe", "-fL", "--retry", "3", "-o", archive, url], check=True)
                with archive.open("rb") as stream:
                    if hashlib.file_digest(stream, "sha256").hexdigest() != expected:
                        raise ValueError(f"SHA-256 mismatch: {name}")
                with zipfile.ZipFile(archive) as release:
                    release.extractall(stage)
            if not all((stage / p.name).is_file() for p in required):
                raise RuntimeError("Unexpected llama.cpp archive layout")
            if target.exists():
                target.rmdir()
            stage.rename(target)
    subprocess.run([binary, "--version"], check=True)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--offline", action="store_true")
    offline = parser.parse_args().offline
    import torch
    from imageio_ffmpeg import get_ffmpeg_exe
    if not torch.cuda.is_available():
        raise RuntimeError("PyTorch cannot access CUDA. Check the NVIDIA driver.")
    print("GPU:", torch.cuda.get_device_name(0))
    print("FFmpeg:", get_ffmpeg_exe())
    install_llama(llama_binary(), offline)
    print("Preparing ASR weights...", flush=True)
    snapshot = Path(snapshot_download(MODEL, revision=WINDOWS_MODEL_REVISION,
                                      local_files_only=offline, allow_patterns=["*.json", "*.txt", "*.safetensors"]))
    for name in ("config.json", "preprocessor_config.json", "tokenizer_config.json",
                 "model.safetensors.index.json", "model-00001-of-00002.safetensors",
                 "model-00002-of-00002.safetensors", "vocab.json", "merges.txt", "chat_template.json"):
        if not (snapshot / name).is_file():
            raise FileNotFoundError(snapshot / name)
    print("Preparing editor weights...", flush=True)
    weights = Path(editor_weights(offline=offline))
    with weights.open("rb") as stream:
        if stream.read(4) != b"GGUF":
            raise ValueError(f"Invalid GGUF header: {weights}")
    if not TERMS.exists():
        shutil.copyfile(TERMS.with_name("dictionary.example.json"), TERMS)
    print("ASR:", snapshot)
    print("Editor:", weights)
    print("Personal dictionary:", TERMS)


if __name__ == "__main__":
    main()
