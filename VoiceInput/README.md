# WinUI 3 client

`PersonalAIRuntime.slnx` contains the `VoiceInput` packaged WinUI 3 project.
The client uses native WinUI controls and the Windows backend at
`127.0.0.1:8765`. In this local development layout, it starts the backend
with `VoiceGateway/Windows/.venv/Scripts/pythonw.exe` if needed. Keep the
solution and backend in the same repository. Closing the window leaves the
backend running for other devices; use **Stop backend** to shut it down.
There is no tray icon or logon autostart.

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
The native Python/CUDA backend is a separate installation. The relative path
lookup is intended for running from this development repository; an installed
client would need a different way to locate the backend.

With Voice Input focused, press **F8** or click the recording button to start
and again to stop. The transcript is copied to the clipboard for manual paste.
Select **Raw**, **Clean** (default on launch), or **Polish** before recording.
Clean and Polish use the optional local editor. The status indicates when the
original is returned instead. When the two differ, **Show original** changes
the view; **Copy** copies the displayed version. Check edits before use.
**Other devices** reports requests after remote clients
upload audio, not microphone activity before upload. Remote clients do not
need to change.
