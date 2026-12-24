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
