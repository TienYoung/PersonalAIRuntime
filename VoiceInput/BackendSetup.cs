using System.Diagnostics;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;

namespace VoiceInput;

internal sealed class BackendSetup
{
    private const string UvVersion = "0.13.13";
    private const string UvHash = "B656D0FEE47BFAC6D2656743C74131B248AAADCFA7359FA0B0C05B07D8ED576A";
    private static readonly string Bundle = Path.Combine(AppContext.BaseDirectory, "Backend");
    private static readonly string Root = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PersonalAIRuntime");
    private readonly string? development = BackendControl.FindDevelopmentBackend();
    internal string Folder => development ?? Path.Combine(Root, "VoiceGateway");
    private string Marker => Path.Combine(Folder, ".prepared.local.txt");
    private string Python => Path.Combine(Folder, ".venv", "Scripts", "python.exe");

    internal bool Prepared()
    {
        if (!File.Exists(Python) || !File.Exists(Path.Combine(Folder, ".venv", "Scripts", "pythonw.exe")))
            return false;
        if (development != null) return true;
        return File.Exists(Marker) && File.ReadAllText(Marker) == UvVersion && Directory.GetFiles(Bundle).All(file =>
        {
            var local = Path.Combine(Folder, Path.GetFileName(file));
            return File.Exists(local) && File.ReadAllBytes(local).SequenceEqual(File.ReadAllBytes(file));
        });
    }

    internal async Task InstallAsync(IProgress<string> progress, CancellationToken token)
    {
        if (!OperatingSystem.IsWindows() || System.Runtime.InteropServices.RuntimeInformation.OSArchitecture
                != System.Runtime.InteropServices.Architecture.X64)
            throw new PlatformNotSupportedException("Local models require Windows x64 and an NVIDIA GPU.");
        Directory.CreateDirectory(Root);
        using var setupLock = File.Open(Path.Combine(Root, "setup.lock"), FileMode.OpenOrCreate,
                                        FileAccess.Write, FileShare.None);
        if (BackendControl.IsRunning()) throw new InvalidOperationException("Stop the backend before setup.");
        Directory.CreateDirectory(Folder);
        File.Delete(Marker);
        if (development == null)
        {
            foreach (var file in Directory.GetFiles(Bundle))
                File.WriteAllBytes(Path.Combine(Folder, Path.GetFileName(file)), File.ReadAllBytes(file));
        }
        progress.Report("Downloading and verifying uv...");
        string uv = await InstallUvAsync(token);
        progress.Report("Preparing Python 3.12 and GPU dependencies...");
        await RunAsync(uv, ["sync", "--locked", "--python", "3.12"], progress, token);
        progress.Report("Checking CUDA and preparing llama.cpp...");
        await RunAsync(Python, ["-B", "-u", "prepare.py"], progress, token);
        File.WriteAllText(Marker, UvVersion);
    }

    private static async Task<string> InstallUvAsync(CancellationToken token)
    {
        string directory = Directory.CreateDirectory(Path.Combine(Root, $"uv-{UvVersion}")).FullName;
        string archive = Path.Combine(directory, "uv.zip");
        string exe = Path.Combine(directory, "uv.exe");
        using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        try
        {
            if (!File.Exists(archive))
            {
                using var response = await http.GetAsync(
                    $"https://github.com/astral-sh/uv/releases/download/{UvVersion}/uv-x86_64-pc-windows-msvc.zip", token);
                response.EnsureSuccessStatusCode();
                await using var file = File.Create(archive);
                await response.Content.CopyToAsync(file, token);
            }
            await using var input = File.OpenRead(archive);
            if (Convert.ToHexString(await SHA256.HashDataAsync(input, token)) != UvHash)
                throw new InvalidDataException("uv archive verification failed. Retry setup.");
            input.Position = 0;
            using var zip = new ZipArchive(input);
            var entry = zip.GetEntry("uv.exe") ?? throw new InvalidDataException("Missing uv.exe in archive.");
            await using var source = entry.Open();
            await using var dest = File.Create(exe);
            await source.CopyToAsync(dest, token);
            return exe;
        }
        catch
        {
            File.Delete(archive);
            throw;
        }
    }

    private async Task RunAsync(string exe, string[] args, IProgress<string> progress, CancellationToken token)
    {
        var info = new ProcessStartInfo(exe)
        {
            WorkingDirectory = Folder, UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true
        };
        info.Environment["UV_PROJECT_ENVIRONMENT"] = Path.Combine(Folder, ".venv");
        info.Environment["PYTHONUTF8"] = "1";
        foreach (string arg in args) info.ArgumentList.Add(arg);
        using var process = Process.Start(info) ?? throw new InvalidOperationException("Could not start setup.");
        using var registration = token.Register(() =>
        {
            try { process.Kill(entireProcessTree: true); }
            catch (InvalidOperationException) { }
            catch (System.ComponentModel.Win32Exception) { }
        });
        var errors = process.StandardError.ReadToEndAsync();
        while (await process.StandardOutput.ReadLineAsync() is string line)
        {
            if (line.StartsWith("Preparing ") || line.StartsWith("Downloading ")) progress.Report(line);
        }
        await process.WaitForExitAsync();
        token.ThrowIfCancellationRequested();
        var detail = (await errors).Trim().Split('\n').Last();
        if (process.ExitCode != 0)
            throw new InvalidOperationException($"Setup failed ({process.ExitCode}). {detail[..Math.Min(200, detail.Length)]}");
    }
}
