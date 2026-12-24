# WinUI 3 client

`PersonalAIRuntime.slnx` contains the `VoiceInput` packaged WinUI 3 project.
The client uses native WinUI controls and the Windows backend at
`127.0.0.1:8765`. In this local development layout, it starts the backend
with `.runtime/.venv/Scripts/pythonw.exe` if needed. Keep the
solution and backend in the same repository. Closing the window leaves the
backend running for other devices; use **Stop backend** to shut it down.
There is no tray icon or logon autostart.

For a fresh checkout, follow the [setup and command-line launch steps](../README.md#first-run-on-a-new-windows-pc).
For IDE development, install [Visual Studio 2026](https://visualstudio.microsoft.com/downloads/)
with WinUI application development support and the Windows 11 SDK.
Open the solution in Visual Studio and select the **VoiceInput (Package)**
launch profile, or build it from the repository root:

```powershell
dotnet build PersonalAIRuntime.slnx -c Release -p:Platform=x64
dotnet build VoiceInput/VoiceInput.csproj -c Release -p:Platform=x64 -p:GenerateAppxPackageOnBuild=true -p:AppxPackageSigningEnabled=false -p:AppxBundle=Never
```

The second command generates an **unsigned** MSIX under
`VoiceInput/AppPackages/` to verify packaging; it is not ready to install.
For installation, use Visual Studio's **Package and Publish** workflow to
sign an MSIX with a certificate whose subject matches the manifest Publisher
(`CN=VoiceInput Development`). Trust that certificate on the installation
machine. Keep the private key and any exported `.pfx` outside Git. The Windows
App SDK and .NET runtime dependencies must be available on the target machine.

## First launch setup

Development builds use `VoiceGateway/Windows` for source and the personal
dictionary. The repository's `.runtime` directory holds all managed
dependencies. A standalone package instead uses `VoiceGateway` and `.runtime`
under `%LOCALAPPDATA%\PersonalAIRuntime`. A running backend is reused. Stop it
and reopen the client after updates to pick up changed scripts.

Choose **Set up** to install uv, the Python environment and llama.cpp.
`VoiceInput.Core` verifies the ZIP hashes, checks `llama-server.exe --version`
and initializes the dictionary only if missing. `prepare.py` checks CUDA and
FFmpeg and prepares both models using the Hugging Face cache.
Setup requires internet access and an NVIDIA driver supporting CUDA 13.5.
It does not install drivers or certificates. If interrupted,
reopen the app and retry. For runtime failures inspect `.runtime/server.log`.
Use **Stop backend** followed by **Remove runtime** to delete dependencies,
including partial downloads. The confirmation shows the exact path. Removal
requires the ownership marker and refuses a linked root. The dictionary
remains outside this directory. Back it up separately.

## Dictation

With Voice Input focused, press **F8** or click the recording button to start
and again to stop. The same short Windows tone plays when capture starts and
ends, including at the time limit. Cues play in order without blocking capture.
If the tone cannot play, the client tries the default Windows sound.
The transcript is copied to the clipboard for manual paste.
Select **Raw**, **Clean** (default on launch), or **Polish** before recording.
Clean and Polish use the optional local editor. The status indicates when the
original is returned instead. When the two differ, **Show original** changes
the view; **Copy** copies the displayed version. Check edits before use.
The client sends up to the last 200 UTF-16 code units from each of three
recent Clean or Polish results to localhost, including raw fallbacks. Entries
expire after five minutes or when the window closes. **Clear context** drops
the history, leaving the displayed transcript and clipboard unchanged.
Raw neither reads nor updates history.
Backend startup checks Windows Firewall and requests UAC approval if the
private LAN rule is missing or needs repair. Cancel to use this PC only.
See [LAN access](../VoiceGateway/Windows/README.md#lan-access) for scope and
migration. **Other devices** reports requests after remote clients
upload audio, not microphone activity before upload. Remote clients do not
need to change.

## Client architecture

`MainPage.xaml` binds to [MainViewModel](MainViewModel.cs) using `x:Bind`.
CommunityToolkit.Mvvm generates observable properties and commands. The page
owns the UI timer, confirmation dialogs and window lifetime. Clipboard access
stays in the desktop client. Closing the window cancels client operations
and clears recent context without requesting a backend shutdown.

[VoiceInput.Core](../VoiceInput.Core/) owns the runtime setup, process control,
HTTP requests and recording session shared with the [CLI](../VoiceInput.Cli/README.md).
The recording command accepts a second invocation to stop the microphone.
The session prevents a second recording during transcription.

Run `dotnet test VoiceInput.Tests` from the repository root. For a desktop
check, start and stop with F8, verify the status and copied text in all modes,
switch between original and edited results, then close during a recording
and check `dotnet run --project VoiceInput.Cli -- status`.
