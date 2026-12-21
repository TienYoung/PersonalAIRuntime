# Voice Input

The Windows client records speech and pastes the transcript. A separate native Windows Python process keeps Qwen3-ASR-1.7B warm on the CUDA GPU, even when the client exits.

## Daily use

First [install and start the Windows speech backend](VoiceGateway/Windows/README.md). Then double-click **VoiceInput.cmd** to build and start the client. Building requires the .NET 10 SDK or later and network access for the first NAudio.WinMM restore. With the .NET 10 Desktop Runtime installed, you can also run `Desktop\bin\Release\net10.0-windows\VoiceInput.exe` alongside its dependencies.

1. Wait for the service to become ready. Closing or minimizing the window hides it in the tray. Double-click the tray icon to reopen it. The backend is independent of the window.
2. Focus a text field. Press **Ctrl + Alt + Space** to start and again to stop. Recording uses the default microphone and stops automatically after about 119 seconds. Check Windows microphone permissions and the default input device if recording fails.
3. Dictation replaces the clipboard and sends Ctrl + V if the original window is still active. Keep the cursor in the same field. The app cannot distinguish fields within a window. Terminals and elevated apps may require manual paste. The recording button only copies the transcript. Use **Copy** to recover the last result.
4. Choose **Exit** in the window or tray menu. The backend stays online for other clients.

The client keeps audio and the last transcript in memory. Clipboard history, sync, and target apps may retain text.

## Components

- [Desktop](Desktop/) is a C# WPF client using MVVM. It submits a complete 16 kHz mono WAV with a Chinese language hint and preserves the raw transcript.
- [WinUI](WinUI/README.md) is a separate WinUI 3 client preview with a redesigned interface and backend activity indicator.
- [VoiceGateway/Windows](VoiceGateway/Windows/README.md) starts the native Windows speech service independently of the client. The desktop app uses localhost; remote clients use the Windows host's LAN address.
- [Smoke](Smoke/) checks window startup, hotkey registration, WAV encoding, transcription, and service availability after client exit.

The desktop no longer launches WSL. The Windows service uses the pinned model revision from the local Hugging Face cache. Its [server source](VoiceGateway/WSL/server.py) is shared with the legacy WSL installation, which is no longer part of the daily startup path.

Keep compute on the desktop. Measure real bottlenecks before tuning inference.

## Verification

Run from the repository root in PowerShell 7.4 or later, with the Windows backend running. Exit the desktop app first to release the hotkey. The smoke test opens a window and uses a local WAV sample without accessing the microphone or clipboard. The backend should remain available after the client exits.

```powershell
dotnet build Smoke -c Release
uv run --project VoiceGateway/Windows --locked python -c "import sys; sys.path.insert(0, 'VoiceGateway/WSL'); from server import decode; sys.stdout.buffer.write((decode(open(sys.argv[1], 'rb').read()) * 32768).astype('<i2').tobytes())" <path-to-local-wav> | .\Smoke\bin\Release\net10.0-windows\Smoke.exe
```

Test dictation in an editor and a terminal. Switch windows during transcription to check clipboard-only output. Verify transcription from the laptop after the scoped firewall rule is enabled.

## Next improvements

- Validate the WinUI 3 client with real dictation and remote requests before changing the default desktop entry point. The upload-after-recording protocol cannot indicate that a remote user is speaking before the request arrives, and does not maintain a persistent device connection.
- After more real-world use, consider an optional conservative transcript cleanup mode. Preserve the raw transcript, remove clear filler and stutters, improve punctuation and sentence boundaries, but do not invent facts or silently change names, numbers, terminology, or intended emphasis. Fall back to the raw transcript if cleanup fails.
