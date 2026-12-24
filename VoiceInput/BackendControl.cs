using System.Diagnostics;
using System.Runtime.InteropServices;

namespace VoiceInput;

internal static class BackendControl
{
    private const string StopEvent = @"Local\PersonalAIRuntime.SpeechBackend.Stop";
    private const uint EventModifyState = 0x0002;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint OpenEvent(uint desiredAccess, bool inheritHandle, string name);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetEvent(nint handle);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(nint handle);

    internal static bool IsRunning()
    {
        nint handle = OpenEvent(EventModifyState, false, StopEvent);
        if (handle == 0) return false;
        CloseHandle(handle);
        return true;
    }

    internal static string? FindDevelopmentBackend()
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

    internal static void Start(string backend)
    {
        if (IsRunning()) return;
        using var process = Process.Start(new ProcessStartInfo(Path.Combine(backend, ".venv", "Scripts", "pythonw.exe"))
        {
            ArgumentList = { "-B", Path.Combine(backend, "run.py") },
            WorkingDirectory = backend,
            UseShellExecute = false,
            CreateNoWindow = true
        });
        if (process is null) throw new InvalidOperationException("Could not start the speech backend.");
    }

    internal static bool Stop()
    {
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
