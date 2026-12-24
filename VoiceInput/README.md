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

Choose **Set up** to download the pinned uv binary, create the virtual
environment and run `prepare.py`. The installer verifies the uv and llama.cpp
ZIP hashes, reuses available model caches and leaves personal aliases alone.
Setup requires internet access and an NVIDIA driver supporting CUDA 13.5.
It does not install drivers, certificates or firewall rules. If interrupted,
reopen the app and retry. For runtime failures inspect `.runtime/server.log`.
Use **Stop backend** followed by **Remove runtime** to delete dependencies,
including partial downloads. The confirmation shows the exact path. Removal
requires the ownership marker and refuses a linked root. The dictionary
remains outside this directory. Back it up separately.

## Dictation

With Voice Input focused, press **F8** or click the recording button to start
and again to stop. The transcript is copied to the clipboard for manual paste.
Select **Raw**, **Clean** (default on launch), or **Polish** before recording.
Clean and Polish use the optional local editor. The status indicates when the
original is returned instead. When the two differ, **Show original** changes
the view; **Copy** copies the displayed version. Check edits before use.
The client sends up to the last 200 UTF-16 code units from each of three
recent Clean or Polish results to localhost, including raw fallbacks. Entries
expire after five minutes or when the window closes. **Clear context** drops
the history, leaving the displayed transcript and clipboard unchanged.
Raw neither reads nor updates history.
**Other devices** reports requests after remote clients
upload audio, not microphone activity before upload. Remote clients do not
need to change.

## Planned client refactor

The desktop client and `VoiceGateway/Setup` currently share `BackendSetup.cs`
and `BackendControl.cs` through direct source includes. The goal is to let
both clients and automated tests use the same behavior without opening a
WinUI window. Implement and verify each stage separately.

1. **Extract `VoiceInput.Core`.** Move setup, backend lifecycle, HTTP calls,
   recording and dictation session state (including recent context) into a
   class library with no WinUI dependency. Replace the source includes with
   project references from both clients. Keep `setup.ps1` working.
2. **Adopt MVVM in `VoiceInput`.** Use `CommunityToolkit.Mvvm` for observable
   state and asynchronous commands in `MainViewModel`. Bind the existing
   XAML controls to it. Keep window events, dialogs and clipboard integration
   in the desktop client. Preserve the layout, F8 behavior and all three modes.
3. **Expand the CLI and tests.** Evolve `VoiceGateway/Setup` into
   `VoiceInput.Cli` with setup, status, start, stop, runtime removal, file
   transcription and recording commands. Retain offline setup and removal
   safeguards. Add `VoiceInput.Tests` for state transitions, cancellation,
   context expiry and error recovery without a GPU or microphone.

Keep the Python backend, HTTP contract, models and `.runtime` layout unchanged.
Verify both clients against the same backend. Check microphone recording,
clipboard output, UI thread updates and closing the window during an operation.
Closing the window must leave the backend available to other devices.
