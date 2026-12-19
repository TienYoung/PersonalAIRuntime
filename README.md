# Voice Input

The Windows client records speech and pastes the transcript. WSL2 Ubuntu runs Qwen3-ASR-1.7B on a CUDA GPU. A remote client can share the same model over reverse SSH.

## Daily use

Double-click **VoiceInput.cmd** to build and start the app. Building requires the .NET 10 SDK or later and network access for the first NAudio.WinMM restore. With the .NET 10 Desktop Runtime installed, you can also run `Desktop\bin\Release\net10.0-windows\VoiceInput.exe` alongside its dependencies.

1. Wait for the service to become ready. Closing or minimizing the window hides it in the tray. Double-click the tray icon to reopen it.
2. Focus a text field. Press **Ctrl + Alt + Space** to start and again to stop. Recording uses the default microphone and stops automatically after about 119 seconds. Check Windows microphone permissions and the default input device if recording fails.
3. Dictation replaces the clipboard and sends Ctrl + V if the original window is still active. Keep the cursor in the same field. The app cannot distinguish fields within a window. Terminals and elevated apps may require manual paste. The recording button only copies the transcript. Use **Copy** to recover the last result.
4. Choose **Exit** in the window or tray menu. The app stops only the Gateway it started and its children.

The client keeps audio and the last transcript in memory. Clipboard history, sync, and target apps may retain text.

## Components

- [Desktop](Desktop/) is a C# WPF client using MVVM. It submits a complete 16 kHz mono WAV with a Chinese language hint and preserves the raw transcript.
- [VoiceGateway](VoiceGateway/README.md) manages WSL startup, warmup checks, and the optional SSH tunnel. Local desktop use requires no setup script.
- [Smoke](Smoke/) checks window startup, hotkey registration, WAV encoding, transcription, and service shutdown.

The build copies `gateway.py`. The app uses the default WSL distribution, its default user, and cached model weights. The running server loads from `~/projects/voice-server/` in WSL. Editing the [server sources](VoiceGateway/WSL/) does not update that installation.

Keep compute on the desktop and use SSH from a remote client when needed. Measure real bottlenecks before replacing WSL2.

## Verification

Run from the repository root in PowerShell 7.4 or later. Exit the desktop app first to release the hotkey. The smoke test opens a window and uses the existing warmup sample without accessing the microphone or clipboard. Expect service availability after exit to be False for a service started by the test and True for an existing service.

```powershell
wsl --exec sh -c 'cd VoiceGateway && python3 -B -m unittest test_gateway'
dotnet build Smoke -c Release
wsl --exec sh -c 'ffmpeg -v error -i ~/projects/voice-server/warmup.wav -ac 1 -ar 16000 -f s16le pipe:1' | .\Smoke\bin\Release\net10.0-windows\Smoke.exe
```

Test dictation in an editor and a terminal. Switch windows during transcription to check clipboard-only output. Disconnect and reconnect the remote client, verify local dictation remains available, then check remote transcription and clipboard output.
