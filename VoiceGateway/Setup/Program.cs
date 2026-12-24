using VoiceInput;

if (BackendControl.FindDevelopmentBackend() == null)
    throw new InvalidOperationException("Run this tool from the development checkout.");
var setup = new BackendSetup();
if (args is ["--start"])
{
    if (!setup.Prepared()) throw new InvalidOperationException("Run setup first.");
    BackendControl.Start(setup);
    return;
}
if (args is not ([] or ["--offline"]))
    throw new ArgumentException("Expected --offline, --start or no options.");
await setup.InstallAsync(new Progress<string>(Console.WriteLine), CancellationToken.None, args.Length > 0);
Console.WriteLine($"Runtime ready: {setup.Root}");
