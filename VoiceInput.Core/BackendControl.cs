using System.Diagnostics;
using System.Runtime.InteropServices;

namespace VoiceInput;

public static class BackendControl
{
    private const string StopEvent = @"Local\PersonalAIRuntime.SpeechBackend.Stop";
    private const uint EventModifyState = 0x0002;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint OpenEvent(uint desiredAccess, bool inheritHandle, string name);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint OpenMutex(uint desiredAccess, bool inheritHandle, string name);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetEvent(nint handle);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(nint handle);

    public static bool IsRunning()
    {
        // The mutex covers startup and teardown as well as the HTTP serving phase.
        nint handle = OpenMutex(0x00100000, false, @"Local\PersonalAIRuntime.SpeechBackend.SingleInstance");
        if (handle == 0) return false;
        CloseHandle(handle);
        return true;
    }

    public static string? FindDevelopmentBackend()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null)
        {
            var backend = Path.Combine(directory.FullName, "VoiceGateway", "Windows");
            if (File.Exists(Path.Combine(directory.FullName, "PersonalAIRuntime.slnx")) &&
                File.Exists(Path.Combine(backend, "run.py"))) return backend;
            directory = directory.Parent;
        }
        return null;
    }

    public static void Start(BackendSetup setup)
    {
        if (IsRunning()) return;
        var info = new ProcessStartInfo(setup.PythonWindow)
        {
            ArgumentList = { "-B", Path.Combine(setup.Folder, "run.py") },
            WorkingDirectory = setup.Folder,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        setup.Configure(info);
        info.Environment["VOICE_LLAMA_SERVER"] = setup.LlamaServer;
        using var process = Process.Start(info);
        if (process is null) throw new InvalidOperationException("Could not start the speech backend.");
    }

    public static async Task<bool> StopAsync(Gateway gateway, CancellationToken token)
    {
        var activity = await gateway.GetActivity(token);
        token.ThrowIfCancellationRequested();
        if (activity is not { Active: false })
            throw new InvalidOperationException("Cannot confirm the backend is idle. Try again shortly.");
        nint handle = OpenEvent(EventModifyState, false, StopEvent);
        if (handle == 0) return false;
        try
        {
            if (!SetEvent(handle)) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
            return true;
        }
        finally { CloseHandle(handle); }
    }
}
