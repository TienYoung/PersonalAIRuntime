# Voice Input

The Windows client records speech and copies the transcript to the clipboard. A separate native Windows Python process keeps Qwen3-ASR-1.7B warm on the CUDA GPU, even when the client exits.

## First run on a new Windows PC

If you have a **signed, trusted x64 MSIX** and its Windows runtime dependencies,
install it, launch Voice Input and choose **Set up**. Review the download prompt.
The app prepares a private uv executable, Python 3.12, the pinned backend,
llama.cpp and both models. No checkout or development SDK is needed for
this route. The NVIDIA driver is still required. Keep the app open during
setup. Retry after a network failure. See [package details](VoiceInput/README.md).
The repository does not include a signed installer.

## Build from a checkout

Use Windows 11 x64, an NVIDIA GPU and a [driver supporting CUDA 13.5](https://www.nvidia.com/en-us/drivers/).
Both models run locally. The tested GPU has 12 GB VRAM; leave room for other
applications. Allow several GB of downloads and extra disk space for caches.
Enable [Developer Mode](https://learn.microsoft.com/windows/apps/get-started/enable-your-device-for-development)
for local package deployment and allow microphone access for desktop apps.

To use the command-line setup, install [uv](https://docs.astral.sh/uv/getting-started/installation/) and the
[.NET 10 x64 SDK](https://dotnet.microsoft.com/download/dotnet/10.0). With WinGet:

```powershell
winget install -e --id astral-sh.uv
winget install -e --id Microsoft.DotNet.SDK.10
```

Reopen PowerShell in the cloned repository. Run setup once, then launch:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\setup.ps1
dotnet run --project VoiceInput/VoiceInput.csproj -c Debug -p:Platform=x64 --no-build --no-launch-profile
```

Setup uses uv to provision Python 3.12 and locked dependencies, downloads the
two pinned model snapshots and the llama.cpp CUDA binaries, creates a starter
dictionary if missing, and builds the client. It leaves drivers, package
registration and firewall settings alone. The launch command uses WinApp to
register and run the development build. Keep the checkout in place.
Alternatively use [Visual Studio](VoiceInput/README.md).

- `-BackendOnly` skips .NET and the client build. `-Offline` reuses existing
  caches and requires an earlier NuGet restore for the client.
- To migrate personal aliases, copy `VoiceGateway/Windows/dictionary.local.json`
  separately. It is ignored by Git. Setup preserves an existing copy.
- [Manual downloads, file locations and troubleshooting](VoiceGateway/Windows/README.md).
  The backend listens on port 8765 on all interfaces without authentication.
  Leave inbound access blocked unless you explicitly configure a trusted LAN.

## Daily use

1. Wait for the model to warm up after starting the client. Closing the client does not stop the backend. Use **Stop backend** in the client to end it explicitly; reopening the client starts it again. The client does not have a tray icon.
2. With Voice Input focused, press **F8** to start recording and again to stop, or use the recording button. Recording uses the default microphone and stops automatically after about 119 seconds.
3. **Clean** removes hesitations and repetition. **Polish** also rewrites for clarity. **Raw** bypasses editing. The transcript replaces the clipboard. Check important details before pasting; use **Show original** and **Copy** to recover the ASR text.
4. Close the window to exit the client. The backend stays online for other clients.

Clean and Polish use recent dictation to disambiguate terms. **Clear context**
for a new topic. Raw bypasses this feature. The client keeps audio, recent
context and the last transcript in memory. Clipboard history, sync, and target
apps may retain text. The app does not read other applications or conversations.

## Components

- [VoiceInput](VoiceInput/README.md) is a packaged WinUI 3 client with native controls. It records a complete 16 kHz mono WAV, preserves the raw transcript and displays backend request activity.
- [VoiceGateway/Windows](VoiceGateway/Windows/README.md) runs the native Windows speech service independently after the client starts it. The desktop app uses localhost; remote clients use the Windows host's LAN address.

The Windows service uses a pinned model revision from the local Hugging Face cache. The retired WPF client and WSL launcher remain available in Git history.

Keep compute on the desktop. Measure real bottlenecks before tuning inference.

## Verification

Run from the repository root in PowerShell with the Windows backend running:

```powershell
dotnet build PersonalAIRuntime.slnx -c Release -p:Platform=x64
uv run --project VoiceGateway/Windows --locked python -B -m unittest discover VoiceGateway/Windows
curl.exe --fail-with-body http://127.0.0.1:8765/health
curl.exe --fail-with-body http://127.0.0.1:8765/activity
```

Check that F8 toggles recording only in Voice Input and the transcript can be pasted into an editor. Verify transcription from the laptop after the scoped firewall rule is enabled. Closing the WinUI client must not stop `/health`; the **Stop backend** button should stop it.

## Next improvements

- Validate the packaged WinUI 3 client with real dictation and remote requests before using it as the daily entry point. The upload-after-recording protocol cannot indicate that a remote user is speaking before the request arrives, and does not maintain a persistent device connection.
