# Voice Input

The Windows client records speech and copies the transcript to the clipboard. A separate native Windows Python process keeps Qwen3-ASR-1.7B warm on the CUDA GPU, even when the client exits.

## First run on a new Windows PC

Use Windows 11 x64, an NVIDIA GPU and a [driver supporting CUDA 13.5](https://www.nvidia.com/en-us/drivers/).
Both models run locally. The tested GPU has 12 GB VRAM; leave room for other
applications. Allow several GB of downloads and extra disk space for caches.
Enable [Developer Mode](https://learn.microsoft.com/windows/apps/get-started/enable-your-device-for-development)
for local package deployment and allow microphone access for desktop apps.

Install the [.NET 10 x64 SDK](https://dotnet.microsoft.com/download/dotnet/10.0). With WinGet:

```powershell
winget install -e --id Microsoft.DotNet.SDK.10
```

Reopen PowerShell in the cloned repository and launch the development build:

```powershell
dotnet run --project VoiceInput/VoiceInput.csproj -c Debug -p:Platform=x64 --no-launch-profile
```

Alternatively use [Visual Studio](VoiceInput/README.md). Choose **Set up**
on first launch. Keep the window open while setup downloads a private uv,
Python 3.12, locked dependencies, two model snapshots and llama.cpp. No
separate installer is needed. The development client and command-line setup
use the same Git-ignored `.runtime` directory at the repository root.

## Remove or reinstall dependencies

Choose **Stop backend**, wait for shutdown, then **Remove runtime** and
confirm the displayed path. This permanently deletes the entire managed
directory, including models, caches, logs and partial installations. Never
store your own files there. The dictionary, source tree, client build output,
system drivers, SDKs and shared caches are separate. Choose **Set up** to
download again. Remove the runtime before moving the checkout: Python
environments contain absolute paths.

- Optional [command-line setup](VoiceInput.Cli/README.md): `dotnet run --project VoiceInput.Cli -- setup`.
  Stop the backend before repair. For offline repair, use
  `dotnet run --project VoiceInput.Cli --no-restore -- setup --offline`
  with prior NuGet restores and a populated local runtime.
- To migrate personal aliases, copy `VoiceGateway/Windows/dictionary.local.json`
  separately. It is ignored by Git. Setup preserves an existing copy.
- [Manual downloads, file locations and troubleshooting](VoiceGateway/Windows/README.md).
  On first backend start, Windows may ask to allow TCP 8765 from local subnets
  on private networks. Approve only on trusted networks. LAN traffic is
  unauthenticated and unencrypted. Cancel for local-only use until the next
  backend start. [Network settings](VoiceGateway/Windows/README.md#lan-access).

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
- [VoiceInput.Core](VoiceInput.Core/) contains the shared runtime, recording, HTTP and dictation logic without WinUI dependencies.
- [VoiceInput.Cli](VoiceInput.Cli/README.md) uses the same runtime for setup, status, backend control, file transcription and microphone recording.
- [VoiceInput.Tests](VoiceInput.Tests/) exercises the shared client logic without a GPU, microphone or running backend.
- [VoiceGateway/Windows](VoiceGateway/Windows/README.md) runs the native Windows speech service independently after the client starts it. The desktop app uses localhost; remote clients use the Windows host's LAN address.

The Windows service uses a pinned model revision from the local Hugging Face cache. The retired WPF client and WSL launcher remain available in Git history.

Keep compute on the desktop. Measure real bottlenecks before tuning inference.

## Verification

Run from the repository root in PowerShell with the Windows backend running:

```powershell
dotnet build PersonalAIRuntime.slnx -c Release -p:Platform=x64
dotnet test VoiceInput.Tests
dotnet run --project VoiceInput.Cli -- status
.\.runtime\.venv\Scripts\python.exe -B -m unittest discover VoiceGateway/Windows
curl.exe --fail-with-body http://127.0.0.1:8765/health
curl.exe --fail-with-body http://127.0.0.1:8765/activity
```

Check that F8 toggles recording only in Voice Input and the transcript can be pasted into an editor. Verify transcription from the laptop after the scoped firewall rule is enabled. Closing the WinUI client must not stop `/health`; the **Stop backend** button should stop it.

## Next improvements

- Evaluate authentication and transport encryption before supporting untrusted networks.
- Validate the packaged WinUI 3 client with real dictation and remote requests before using it as the daily entry point. The upload-after-recording protocol cannot indicate that a remote user is speaking before the request arrives, and does not maintain a persistent device connection.
