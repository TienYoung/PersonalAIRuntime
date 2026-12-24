# Voice Input CLI

Run from the Windows x64 checkout. The CLI shares `.runtime` and the local
speech server with the [desktop client](../VoiceInput/README.md). See the
[prerequisites](../README.md#first-run-on-a-new-windows-pc) before setup.

```powershell
dotnet run --project VoiceInput.Cli -- status
dotnet run --project VoiceInput.Cli -- setup
dotnet run --project VoiceInput.Cli -- start
dotnet run --project VoiceInput.Cli -- transcribe "sample.wav" clean
dotnet run --project VoiceInput.Cli -- record 10 raw
dotnet run --project VoiceInput.Cli -- stop
```

`status` reports readiness without starting anything. `start` reuses a running
backend or waits up to four minutes for warmup. Closing the CLI leaves it
running. `stop` requests shutdown for all devices only when the service reports
it is idle. Wait until `status` shows `Running: False` before setup or removal.
`LAN listener` reports whether the running service binds all IPv4 interfaces.
`start` checks the same [LAN rule](../VoiceGateway/Windows/README.md#lan-access)
as the desktop app. If firewall approval is declined, the backend starts on
loopback. Stop and start the backend to retry. Runtime removal may request administrator
approval to remove its firewall rule. Canceling approval aborts removal.

`transcribe` accepts a supported audio file (up to 32 MiB and 120 seconds).
`record` uses the default microphone for 1 to 119 seconds. Both require a
ready backend. Choose `raw`, `clean` (default) or `polish`. Each invocation
has fresh context. The transcript goes to UTF-8 stdout; diagnostics and
fallback notices go to stderr. The CLI leaves the clipboard untouched.
Use Ctrl+C to cancel. Exit codes: 0 success, 1 operation failed, 2 usage or
missing confirmation, 130 cancellation.

For a cached offline repair, use `dotnet run --project VoiceInput.Cli --no-restore -- setup --offline`
after restoring NuGet packages once. Stop the backend before repairing the runtime.

`dotnet run --project VoiceInput.Cli -- remove` prints the runtime path and
refuses to delete it. Only `remove --confirm` permanently removes that managed
directory, including cached models, tools and logs. The shared removal checks
require the backend to be stopped, an ownership marker and a non-linked root.
Source files and the personal dictionary remain outside the runtime.
