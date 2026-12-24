# Voice Input

The Windows client records speech and copies the transcript to the clipboard. A separate native Windows Python process keeps Qwen3-ASR-1.7B warm on the CUDA GPU, even when the client exits.

## Daily use

First [prepare the Windows speech backend](VoiceGateway/Windows/README.md). Then build and run the [WinUI 3 client](VoiceInput/README.md) in `PersonalAIRuntime.slnx`. The client starts the backend when needed; closing the client leaves it running.

1. Wait for the model to warm up after starting the client. Closing the client does not stop the backend. Use **Stop backend** in the client to end it explicitly; reopening the client starts it again. The client does not have a tray icon.
2. With Voice Input focused, press **F8** to start recording and again to stop, or use the recording button. Recording uses the default microphone and stops automatically after about 119 seconds.
3. The transcript replaces the clipboard. Switch to the target app and paste it. Use **Copy** to recover the last result.
4. Close the window to exit the client. The backend stays online for other clients.

The client keeps audio and the last transcript in memory. Clipboard history, sync, and target apps may retain text.

## Components

- [VoiceInput](VoiceInput/README.md) is a packaged WinUI 3 client with native controls. It records a complete 16 kHz mono WAV, preserves the raw transcript and displays backend request activity.
- [VoiceGateway/Windows](VoiceGateway/Windows/README.md) runs the native Windows speech service independently after the client starts it. The desktop app uses localhost; remote clients use the Windows host's LAN address.

The Windows service uses a pinned model revision from the local Hugging Face cache. The retired WPF client and WSL launcher remain available in Git history.

Keep compute on the desktop. Measure real bottlenecks before tuning inference.

## Verification

Run from the repository root in PowerShell with the Windows backend running:

```powershell
dotnet build PersonalAIRuntime.slnx -c Release -p:Platform=x64
uv run --project VoiceGateway/Windows --locked python -B -m unittest discover VoiceGateway/Windows -p test_activity.py
curl.exe --fail-with-body http://127.0.0.1:8765/health
curl.exe --fail-with-body http://127.0.0.1:8765/activity
```

Check that F8 toggles recording only in Voice Input and the transcript can be pasted into an editor. Verify transcription from the laptop after the scoped firewall rule is enabled. Closing the WinUI client must not stop `/health`; the **Stop backend** button should stop it.

## Next improvements

- Validate the packaged WinUI 3 client with real dictation and remote requests before using it as the daily entry point. The upload-after-recording protocol cannot indicate that a remote user is speaking before the request arrives, and does not maintain a persistent device connection.
- After more real-world use, consider an optional conservative transcript cleanup mode. Preserve the raw transcript, remove clear filler and stutters, improve punctuation and sentence boundaries, but do not invent facts or silently change names, numbers, terminology, or intended emphasis. Fall back to the raw transcript if cleanup fails.
