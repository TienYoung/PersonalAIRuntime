# WinUI 3 client preview

This is a separate, unpackaged WinUI 3 desktop client. It connects to the
existing native Windows backend on `127.0.0.1:8765`; it does not start or stop
the model. The WPF client remains the default until the preview is validated.

From the repository root:

```powershell
dotnet build WinUI/VoiceInput.WinUI.csproj -c Release
.\WinUI\bin\Release\net10.0-windows10.0.19041.0\win-x64\VoiceInput.WinUI.exe
```

Windows App SDK 2.7 runtime and the .NET 10 Desktop Runtime are needed on the
machine. The preview uses an unpackaged build so it can run directly from the
output directory. Closing the window exits the client and releases its
shortcut; the model stays online. There is no tray icon. If the WPF client
already owns Ctrl+Alt+Space, close it before checking the preview shortcut.
The recording button still works without the shortcut and copies the result
to the clipboard.

The **Other devices** card reflects HTTP transcription requests reaching the
backend and shows recent use for 30 seconds. It cannot see a ThinkPad
microphone before Voxtype uploads audio, and it does not show a persistent
device connection or disclose remote transcripts. The ThinkPad configuration
does not change.
