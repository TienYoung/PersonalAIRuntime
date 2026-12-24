using System.Diagnostics;
using System.IO.Compression;
using System.Net.Http;

namespace VoiceInput;

public sealed class BackendSetup
{
    private const string UvVersion = "0.13.13";
    private const string UvHash = "B656D0FEE47BFAC6D2656743C74131B248AAADCFA7359FA0B0C05B07D8ED576A";
    private static readonly string Bundle = Path.Combine(AppContext.BaseDirectory, "Backend");
    private static readonly string Installed = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PersonalAIRuntime");
    private readonly string? development = BackendControl.FindDevelopmentBackend();
    internal string Folder => development ?? Path.Combine(Installed, "VoiceGateway");
    public string Root => Path.Combine(development == null ? Installed : Path.GetFullPath(Path.Combine(Folder, "../..")), ".runtime");
    private const string Owner = "VoiceInput runtime v1";
    private string Ownership => Path.Combine(Root, ".voiceinput");
    private string Marker => Path.Combine(Root, ".prepared");
    private string Python => Path.Combine(Root, ".venv", "Scripts", "python.exe");
    internal string PythonWindow => Path.Combine(Root, ".venv", "Scripts", "pythonw.exe");
    private readonly string? customServer = Environment.GetEnvironmentVariable("VOICE_LLAMA_SERVER");
    internal string LlamaServer => string.IsNullOrEmpty(customServer) ? LlamaInstaller.Binary(Root) : customServer;
    public bool HasRuntime => Directory.Exists(Root);

    internal FileStream AcquireLock()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Root)!);
        return new FileStream(Root + ".lock", FileMode.CreateNew, FileAccess.Write, FileShare.None,
                              1, FileOptions.DeleteOnClose);
    }

    private void CheckOwner()
    {
        if ((File.GetAttributes(Root) & FileAttributes.ReparsePoint) != 0 ||
            !File.Exists(Ownership) || File.ReadAllText(Ownership) != Owner)
            throw new InvalidOperationException($"Unrecognized runtime directory. Check {Root} manually.");
    }

    public void Remove()
    {
        using var guard = AcquireLock();
        if (BackendControl.IsRunning()) throw new InvalidOperationException("Stop the backend before removal.");
        if (!HasRuntime) return;
        CheckOwner();
        new LanFirewall(Root).Set(false);
        File.Delete(Marker);
        // Keep the ownership marker until the end so interrupted removal can be retried.
        foreach (var entry in new DirectoryInfo(Root).EnumerateFileSystemInfos())
        {
            if (entry.FullName.Equals(Ownership, StringComparison.OrdinalIgnoreCase)) continue;
            if (entry is DirectoryInfo dir) dir.Delete(recursive: !dir.Attributes.HasFlag(FileAttributes.ReparsePoint));
            else entry.Delete();
        }
        File.Delete(Ownership);
        Directory.Delete(Root);
    }

    internal void Configure(ProcessStartInfo info)
    {
        var env = info.Environment;
        env["VOICE_RUNTIME"] = Root;
        env["UV_PROJECT_ENVIRONMENT"] = Path.Combine(Root, ".venv");
        env["UV_CACHE_DIR"] = Path.Combine(Root, "cache", "uv");
        env["UV_PYTHON_INSTALL_DIR"] = Path.Combine(Root, "python");
        env["UV_PYTHON_BIN_DIR"] = Path.Combine(Root, "bin");
        env["HF_HOME"] = Path.Combine(Root, "models");
        env["HF_HUB_CACHE"] = Path.Combine(Root, "models", "hub");
        env["TORCH_HOME"] = Path.Combine(Root, "cache", "torch");
        env["CUDA_CACHE_PATH"] = Path.Combine(Root, "cache", "cuda");
        env["PYTHONUTF8"] = "1";
        env["TMP"] = env["TEMP"] = Path.Combine(Root, "temp");
        env.Remove("PYTHONHOME");
        env.Remove("PYTHONPATH");
        env.Remove("VIRTUAL_ENV");
    }

    public bool Prepared()
    {
        if (!HasRuntime) return false;
        CheckOwner();
        if (!File.Exists(Python) || !File.Exists(PythonWindow) || !File.Exists(Marker) ||
            File.ReadAllText(Marker) != UvVersion || !File.Exists(Path.Combine(Root, "uv.lock")) ||
            !File.ReadAllBytes(Path.Combine(Root, "uv.lock")).SequenceEqual(File.ReadAllBytes(
                Path.Combine(development ?? Bundle, "uv.lock"))))
            return false;
        if (development != null) return true;
        return Directory.GetFiles(Bundle).All(file =>
        {
            var local = Path.Combine(Folder, Path.GetFileName(file));
            return File.Exists(local) && File.ReadAllBytes(local).SequenceEqual(File.ReadAllBytes(file));
        });
    }

    public async Task InstallAsync(IProgress<string> progress, CancellationToken token, bool offline = false)
    {
        if (!OperatingSystem.IsWindows() || System.Runtime.InteropServices.RuntimeInformation.OSArchitecture
                != System.Runtime.InteropServices.Architecture.X64)
            throw new PlatformNotSupportedException("Local models require Windows x64 and an NVIDIA GPU.");
        using var setupLock = AcquireLock();
        if (BackendControl.IsRunning()) throw new InvalidOperationException("Stop the backend before setup.");
        if (HasRuntime) CheckOwner();
        else
        {
            Directory.CreateDirectory(Root);
            File.WriteAllText(Ownership, Owner);
        }
        Directory.CreateDirectory(Path.Combine(Root, "temp"));
        Directory.CreateDirectory(Folder);
        File.Delete(Marker);
        if (development == null)
        {
            foreach (var file in Directory.GetFiles(Bundle))
                File.WriteAllBytes(Path.Combine(Folder, Path.GetFileName(file)), File.ReadAllBytes(file));
        }
        using var http = new HttpClient();
        var downloads = new ArchiveDownloader(http, progress, offline);
        progress.Report("Preparing uv...");
        string uv = await InstallUvAsync(downloads, token);
        progress.Report("Preparing Python 3.12 and GPU dependencies...");
        string version = File.ReadAllText(Path.Combine(Folder, ".python-version")).Trim();
        string[] install = ["python", "install", "--no-bin", "--no-registry", version];
        await RunAsync(uv, offline ? [..install, "--offline"] : install, progress, token);
        string[] sync = ["sync", "--locked", "--managed-python", "--no-python-downloads", "--python", version];
        await RunAsync(uv, offline ? [..sync, "--offline"] : sync, progress, token);
        progress.Report("Preparing llama.cpp...");
        if (string.IsNullOrEmpty(customServer))
            await LlamaInstaller.InstallAsync(Root, downloads.FetchAsync, token);
        else if (!Path.IsPathFullyQualified(customServer))
            throw new InvalidOperationException("VOICE_LLAMA_SERVER must be an absolute path.");
        await RunAsync(LlamaServer, ["--version"], progress, token);
        progress.Report("Checking CUDA and preparing models...");
        string[] prepare = ["-B", "-u", "prepare.py"];
        await RunAsync(Python, offline ? [..prepare, "--offline"] : prepare, progress, token);
        InitializeDictionary(Folder);
        File.Copy(Path.Combine(Folder, "uv.lock"), Path.Combine(Root, "uv.lock"), true);
        File.WriteAllText(Marker, UvVersion);
    }

    internal static void InitializeDictionary(string folder)
    {
        string destination = Path.Combine(folder, "dictionary.local.json");
        if (!File.Exists(destination))
            File.Copy(Path.Combine(folder, "dictionary.example.json"), destination);
    }

    private async Task<string> InstallUvAsync(ArchiveDownloader downloads, CancellationToken token)
    {
        string directory = Directory.CreateDirectory(Path.Combine(Root, $"uv-{UvVersion}")).FullName;
        string archive = Path.Combine(directory, "uv.zip");
        string exe = Path.Combine(directory, "uv.exe");
        await downloads.FetchAsync(
            $"https://github.com/astral-sh/uv/releases/download/{UvVersion}/uv-x86_64-pc-windows-msvc.zip",
            archive, UvHash, token);
        using var zip = ZipFile.OpenRead(archive);
        var entry = zip.GetEntry("uv.exe") ?? throw new InvalidDataException("Missing uv.exe in archive.");
        await using var source = entry.Open();
        await using var dest = File.Create(exe);
        await source.CopyToAsync(dest, token);
        return exe;
    }

    private async Task RunAsync(string exe, string[] args, IProgress<string> progress, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var info = new ProcessStartInfo(exe)
        {
            WorkingDirectory = Folder, UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true
        };
        Configure(info);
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
