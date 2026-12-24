# Native Windows speech backend

The Windows backend runs Qwen3-ASR-1.7B independently after the desktop
client starts it. It uses `server.py` in this directory, listens on TCP 8765,
and keeps the loaded models running while the desktop window is closed.

## Install or repair

Follow the [new PC checklist](../../README.md#first-run-on-a-new-windows-pc).
For automated backend setup, run `dotnet run --project VoiceInput.Cli -- setup`
from the repository root. Stop the backend before repairing an existing installation.
Both routes use [BackendSetup.cs](../../VoiceInput.Core/BackendSetup.cs) and place private dependencies under
`.runtime` in the checkout. Do not create the directory manually: it needs
an ownership marker for safe removal. Keep the dictionary in `VoiceGateway/Windows`.
The paths below are for repairing individual downloads after setup has started.

### Speech recognition

Setup checks the [uv archive](https://github.com/astral-sh/uv/releases/download/0.13.13/uv-x86_64-pc-windows-msvc.zip)
against a pinned hash and installs the Python version in `.python-version`
without adding commands to PATH or registering Python. The virtual environment
is `.runtime/.venv`. To retry a model download after Python setup:

```powershell
$env:HF_HOME = "$PWD\.runtime\models"
$env:HF_HUB_CACHE = "$env:HF_HOME\hub"
.\.runtime\.venv\Scripts\hf.exe download Qwen/Qwen3-ASR-1.7B --revision 7278e1e70fe206f11671096ffdd38061171dd6e5
```

The locked environment includes CUDA-enabled PyTorch and a bundled FFmpeg.
The [Qwen3-ASR-1.7B files](https://huggingface.co/Qwen/Qwen3-ASR-1.7B/tree/7278e1e70fe206f11671096ffdd38061171dd6e5)
must be cached at the specified revision.
The pinned model revision is cached separately. Launching the WinUI client
starts the backend with `pythonw.exe` if it is not already running. There is
no logon task. `/health` becomes reachable after model warmup; before opening
the client after a reboot, other devices cannot use the backend.

## Optional GPU text editor

Desktop and CLI setup use [LlamaInstaller](../../VoiceInput.Core/LlamaInstaller.cs)
to download, verify and unpack both Windows x64 CUDA 13.5 archives. For manual
repair, download both files from llama.cpp b13681:

- [llama-server and libraries](https://github.com/ggml-org/llama.cpp/releases/download/b13681/llama-b13681-bin-win-cuda-13.5-x64.zip)
- [CUDA runtime and cuBLAS](https://github.com/ggml-org/llama.cpp/releases/download/b13681/cudart-llama-bin-win-cuda-13.5-x64.zip)

Compare `Get-FileHash` SHA-256 values with the hashes in `LlamaInstaller.cs`.
Extract both archives directly into `.runtime\llama-b13681`.
`llama-server.exe` and `cudart64_13.dll` must be side by side. If setup
reports an incomplete installation, move that directory aside and rerun setup.
Download the [Qwen3.5-4B Q4_K_M weights](https://huggingface.co/unsloth/Qwen3.5-4B-GGUF/tree/e87f176479d0855a907a41277aca2f8ee7a09523) once:

```powershell
$env:HF_HOME = "$PWD\.runtime\models"
$env:HF_HUB_CACHE = "$env:HF_HOME\hub"
.\.runtime\.venv\Scripts\hf.exe download unsloth/Qwen3.5-4B-GGUF Qwen3.5-4B-Q4_K_M.gguf --revision e87f176479d0855a907a41277aca2f8ee7a09523
```

Repair from the local cache with `dotnet run --project VoiceInput.Cli --no-restore -- setup --offline`.
Restart the backend. `/health` reports `editor: true` when the local worker
is running. The backend starts one llama-server on a dynamic loopback port
after ASR warmup and stops it on graceful shutdown. Both models stay loaded.
The desktop and CLI launchers pass the managed executable path through
`VOICE_LLAMA_SERVER`. Set it explicitly when launching Python directly.
An absolute override during setup skips both archives and checks the supplied
executable with `--version`. Override `VOICE_LLAMA_SERVER`, `VOICE_GGUF` (absolute file paths) or
`VOICE_GPU_LAYERS` (default `all`) before startup to test another configuration.
If the editor cannot start, speech recognition remains available.

Multipart `mode` defaults to `raw` for existing clients. `clean` and `polish`
return `text`, `raw_text` and the applied `mode` in JSON. Plain text returns
only `text`. Unavailable, timed-out or truncated edits return raw text.
Rejected rewrites can retain conservative stutter cleanup. Editing shares
the request lock and adds latency for queued clients.
The local model can still make mistakes; safeguards check selected tokens,
not semantic equivalence. Requests and editor output are not logged.

### Personal dictionary

Setup copies [the starter dictionary](dictionary.example.json) to `VoiceGateway/Windows/dictionary.local.json`
on first use. For manual setup create that file
as a UTF-8 JSON object, for example `{"Open Code":"OpenCode","Git Hub":"GitHub"}`.
Use unambiguous, case-sensitive aliases. The editor reads it on each edited
request, applies the longest matching alias first and normalizes selected
spoken digit sequences. There is no phonetic or fuzzy matching. ASCII letters,
digits and underscores block matches at either edge; adjacent Chinese characters
do not. To protect a longer word containing an alias, map the whole word to
itself. Add separate entries for alternate spellings. Test changes in Clean
or Polish; use Show original to inspect the ASR text.
These aliases never enter the ASR prompt. Raw mode
skips all editing. The legacy technical ASR prompt can leak into transcripts
on silent audio; it is now off for all modes. Set `VOICE_ASR_CONTEXT=1` to
test it again. Exact digital silence bypasses recognition entirely.

### Recent context

Edited requests may include a `context` form field (up to 602 characters).
The server keeps no cross-request transcript history. Existing callers
can omit it. Do not send sensitive context over the unencrypted LAN API.
The editor looks for a similar spelling of a previously mentioned technical
term. If there is a single candidate, the model checks whether the current
utterance refers to it. Only that substitution can pass to the normal editor;
the prior text is excluded from the rewrite prompt.

For aliases with very different pronunciations, add an optional nested mapping
such as `"$context": {"cue tool": "QTool"}` to the local dictionary. It only
applies when the target appears in recent context and the model agrees.
Ordinary aliases run first, so protect ambiguous words from shorter matches
with an identity mapping. Decisions are approximate; use **Show original**
to check corrections.

## Operation

The backend uses one Uvicorn worker and writes startup errors to
`.runtime/server.log` (ignored by Git). No audio or transcript
bodies are logged. **Stop backend** in the client requests a graceful
shutdown; closing the client does not stop the backend. Restart by reopening
the client. An old log ending with "Uvicorn running" does not prove that the
process is still alive.

Run `dotnet run --project VoiceInput.Cli -- start` for troubleshooting.
The [CLI](../../VoiceInput.Cli/README.md) and WinUI client reuse the same backend.
If the service fails at startup,
check the log for an occupied port, a missing model snapshot or CUDA failure.

## LAN access

When starting a new backend, both launchers check Windows Firewall. If the
managed rule is missing or needs repair, Windows requests UAC approval for
Windows PowerShell. Only the firewall change runs elevated. The inbound
`Voice Input Speech Backend (VoiceInput.LAN.<id>)` rule allows TCP 8765 on
the Private profile from `LocalSubnet`, with edge traversal blocked. This
covers local subnets, not just one device. Runtime removal deletes this rule.

The backend binds `0.0.0.0:8765` after verification. If approval is declined,
the rule cannot be verified, or any firewall profile is disabled or allows
inbound traffic by default, it binds `127.0.0.1:8765` instead. Stop and start
the backend to retry. Closing the client alone leaves the current worker running.

**Upgrading:** restart the backend and review old manual firewall rules,
including `Voice Input Speech Backend LAN`. Other allow rules, proxies and
port forwarding can widen access. The app only manages its own rule and
checks policy at startup. Keep Windows Firewall enabled.

The HTTP API has **no authentication or encryption**. Only enable sharing on
trusted networks; never forward the port to the Internet. From the laptop, check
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
