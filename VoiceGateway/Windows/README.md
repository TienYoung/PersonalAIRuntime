# Native Windows speech backend

The Windows backend runs Qwen3-ASR-1.7B independently after the desktop
client starts it. It uses `server.py` in this directory, listens on TCP 8765,
and keeps one GPU model loaded while the desktop window is closed.

## Install

From the repository root in PowerShell, with [uv](https://docs.astral.sh/uv/)
and an NVIDIA driver compatible with CUDA 12.8 installed:

```powershell
uv sync --project VoiceGateway/Windows --locked
uv run --project VoiceGateway/Windows --locked hf download Qwen/Qwen3-ASR-1.7B --revision 7278e1e70fe206f11671096ffdd38061171dd6e5
```

The locked environment includes CUDA-enabled PyTorch and a bundled FFmpeg.
The pinned model revision is cached separately. Launching the WinUI client
starts the backend with `pythonw.exe` if it is not already running. There is
no logon task. `/health` becomes reachable after model warmup; before opening
the client after a reboot, other devices cannot use the backend.

## Optional GPU text editor

Install the Windows x64 CUDA 13.5 build and matching runtime from
[llama.cpp b13681](https://github.com/ggml-org/llama.cpp/releases/tag/b13681)
into `%LOCALAPPDATA%\PersonalAIRuntime\llama-b13681`. Use a compatible
NVIDIA driver. Download the text weights once:

```powershell
uv run --project VoiceGateway/Windows --locked hf download unsloth/Qwen3.5-4B-GGUF Qwen3.5-4B-Q4_K_M.gguf --revision e87f176479d0855a907a41277aca2f8ee7a09523
```

Restart the backend. `/health` reports `editor: true` when the local worker
is running. The backend starts one llama-server on a dynamic loopback port
after ASR warmup and stops it on graceful shutdown. Both models stay loaded.
Override `VOICE_LLAMA_SERVER`, `VOICE_GGUF` (absolute file paths) or
`VOICE_GPU_LAYERS` (default `all`) before startup to test another configuration.
If the editor cannot start, speech recognition remains available.

Multipart `mode` defaults to `raw` for existing clients. `clean` and `polish`
return `text`, `raw_text` and the applied `mode` in JSON. Plain text returns
only `text`. Unavailable, timed-out, truncated or rejected edits return raw
text. Editing shares the request lock and adds latency for queued clients.
The local model can still make mistakes; safeguards check selected tokens,
not semantic equivalence. Requests and editor output are not logged.

For personal terminology, create `VoiceGateway/Windows/dictionary.local.json`
as a UTF-8 JSON object, for example `{"Open Code":"OpenCode","Git Hub":"GitHub"}`.
Use unambiguous, case-sensitive aliases. The editor reads it on each edited
request, applies the longest matching alias first and normalizes selected
spoken digit sequences. These aliases never enter the ASR prompt. Raw mode
skips all editing. The legacy technical ASR prompt can leak into transcripts
on silent audio; it is now off for all modes. Set `VOICE_ASR_CONTEXT=1` to
test it again. Exact digital silence bypasses recognition entirely.

## Operation

The backend uses one Uvicorn worker and writes startup errors to
`VoiceGateway/Windows/server.log` (ignored by Git). No audio or transcript
bodies are logged. **Stop backend** in the client requests a graceful
shutdown; closing the client does not stop the backend. Restart by reopening
the client. An old log ending with "Uvicorn running" does not prove that the
process is still alive.

Run `uv run --project VoiceGateway/Windows --locked python VoiceGateway/Windows/run.py`
for troubleshooting without the client. Do not run both at once.
If the service fails at startup,
check the log for an occupied port, a missing model snapshot or CUDA failure.
The backend binds `0.0.0.0:8765` for laptop clients, but Windows Firewall
must explicitly restrict inbound access.

## LAN access

From an **elevated** PowerShell, add an inbound rule for the trusted home
subnet. Replace the example subnet with your actual network, and remove an
old rule if the network changes:

```powershell
New-NetFirewallRule -DisplayName 'Voice Input Speech Backend LAN' -Direction Inbound -Action Allow -Protocol TCP -LocalPort 8765 -Profile Private -RemoteAddress 192.168.1.0/24
```

The HTTP API has **no authentication or encryption**. Only enable this
rule on a trusted private network; do not forward the port to the Internet.
If other users or untrusted devices are on that subnet, restrict
`-RemoteAddress` to the laptop's IP instead. From the laptop, check
`http://<desktop-ip>:8765/health` and keep the existing Voxtype remote
endpoint at `http://<desktop-ip>:8765/v1/audio/transcriptions`.

## Verify

With the backend running, from the repository root:

```powershell
curl.exe --fail-with-body http://127.0.0.1:8765/health
$audio = '<path-to-local-speech.wav>'
curl.exe --fail-with-body -F "file=@$audio" -F 'language=zh' http://127.0.0.1:8765/v1/audio/transcriptions
```

Test a WAV and an M4A, then close the desktop client and retry `/health`
and the laptop request. If startup fails, inspect `server.log`.
`GET /activity` reports whether any transcription request is in progress and
whether a remote request arrived in the past 30 seconds. It contains no audio,
transcripts or client IP addresses. Voxtype does not need to change.

On Windows, FFmpeg decodes from a temporary file so it can seek in audio
containers such as M4A; the file is removed after decoding.
