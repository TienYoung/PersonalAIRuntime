using System.Text;
using VoiceInput;

Console.OutputEncoding = new UTF8Encoding(false);
using var lifetime = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; lifetime.Cancel(); };
var token = lifetime.Token;

try
{
    if (args is [] or ["--help"] or ["-h"]) return Help();
    if (BackendControl.FindDevelopmentBackend() == null)
        throw new InvalidOperationException("Run this tool from the development checkout.");
    var setup = new BackendSetup();
    using var gateway = new Gateway();
    switch (args)
    {
        case ["setup"] or ["setup", "--offline"]:
            await setup.InstallAsync(new ConsoleProgress(), token, args.Length == 2);
            Console.WriteLine($"Runtime ready: {setup.Root}");
            break;
        case ["status"]:
            var ready = await gateway.Ready(token);
            Console.WriteLine($"Runtime: {setup.Root}");
            Console.WriteLine($"Prepared: {setup.Prepared()}");
            Console.WriteLine($"Running: {BackendControl.IsRunning()}");
            Console.WriteLine($"Ready: {ready}");
            Console.WriteLine($"Editor: {gateway.EditorReady}");
            if (ready) Console.WriteLine($"LAN listener: {BackendControl.ListeningOnLan()}");
            if (ready) Console.WriteLine($"Activity: {await gateway.GetActivity(token)}");
            break;
        case ["start"]:
            if (!await gateway.Ready(token) && !BackendControl.IsRunning())
            {
                if (!setup.Prepared()) throw new InvalidOperationException("Run setup first.");
                await BackendControl.StartAsync(setup, token);
            }
            using (var startup = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                startup.CancelAfter(TimeSpan.FromMinutes(4));
                while (!await gateway.Ready(startup.Token)) await Task.Delay(1000, startup.Token);
            }
            Console.WriteLine("Speech ready.");
            if (!BackendControl.ListeningOnLan()) Console.Error.WriteLine("Local only. Check Windows Firewall and restart the backend to retry.");
            break;
        case ["stop"]:
            if (!BackendControl.IsRunning()) throw new InvalidOperationException("No local backend is running.");
            if (!await BackendControl.StopAsync(gateway, token))
                throw new InvalidOperationException("Local stop event unavailable.");
            Console.WriteLine("Shutdown requested.");
            break;
        case ["remove"]:
            Console.Error.WriteLine($"To permanently delete {setup.Root}, run remove --confirm.");
            return 2;
        case ["remove", "--confirm"]:
            if (await gateway.Ready(token)) throw new InvalidOperationException("Stop the backend before removal.");
            setup.Remove();
            Console.WriteLine("Runtime removed.");
            break;
        case ["transcribe" or "record", _, ..] when args.Length <= 3:
            var mode = args.Length == 2 ? DictationMode.Clean : args[2] switch
            {
                "raw" => DictationMode.Raw,
                "clean" => DictationMode.Clean,
                "polish" => DictationMode.Polish,
                _ => throw new ArgumentException("Expected raw, clean or polish.")
            };
            if (!await gateway.Ready(token)) throw new InvalidOperationException("Backend unavailable. Run start first.");
            var session = new DictationSession(gateway);
            Gateway.Transcript? result;
            if (args[0] == "transcribe")
            {
                if (new FileInfo(args[1]).Length is 0 or > 32 * 1024 * 1024)
                    throw new ArgumentException("Expected nonempty audio up to 32 MiB.");
                result = await session.TranscribeAsync(await File.ReadAllBytesAsync(args[1], token), mode, token);
            }
            else
            {
                if (!int.TryParse(args[1], out int seconds) || seconds is < 1 or > 119)
                    throw new ArgumentException("Recording duration must be 1 to 119 seconds.");
                Console.Error.WriteLine($"Recording for {seconds} seconds. Press Ctrl+C to cancel.");
                var recording = session.RecordAsync(mode, token);
                await Task.WhenAny(recording, Task.Delay(TimeSpan.FromSeconds(seconds), token));
                if (!token.IsCancellationRequested) session.StopRecording();
                result = await recording;
            }
            if (string.IsNullOrEmpty(result?.Text)) throw new InvalidOperationException("No speech recognized.");
            if (mode != DictationMode.Raw && !string.Equals(mode.ToString(), result.Mode, StringComparison.OrdinalIgnoreCase))
                Console.Error.WriteLine("Returning original transcript.");
            Console.WriteLine(result.Text);
            break;
        default:
            Help();
            return 2;
    }
    return 0;
}
catch (OperationCanceledException)
{
    Console.Error.WriteLine(token.IsCancellationRequested ? "Canceled." : "Timed out. Check .runtime/server.log.");
    return token.IsCancellationRequested ? 130 : 1;
}
catch (Exception error)
{
    Console.Error.WriteLine(error.Message);
    return 1;
}

static int Help()
{
    Console.WriteLine("""
        VoiceInput.Cli setup [--offline] | status | start | stop | remove --confirm
        VoiceInput.Cli transcribe <file> [raw|clean|polish]
        VoiceInput.Cli record <seconds> [raw|clean|polish]
        """);
    return 0;
}

sealed class ConsoleProgress : IProgress<string>
{
    public void Report(string value) => Console.WriteLine(value);
}
