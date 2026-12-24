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

    internal static void Start()
    {
        if (IsRunning()) return; // The model may still be warming up.
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null)
        {
            var backend = Path.Combine(directory.FullName, "VoiceGateway", "Windows");
            var script = Path.Combine(backend, "run.py");
            var python = Path.Combine(backend, ".venv", "Scripts", "pythonw.exe");
            if (File.Exists(script) && File.Exists(python))
            {
                using var process = Process.Start(new ProcessStartInfo(python)
                {
                    ArgumentList = { "-B", script },
                    WorkingDirectory = backend,
                    UseShellExecute = false,
                    CreateNoWindow = true
                });
                if (process is null) throw new InvalidOperationException("Could not start the speech backend.");
                return;
            }
            directory = directory.Parent;
        }
        throw new FileNotFoundException(
            "Backend not found beside the development project. Run uv sync --project VoiceGateway/Windows --locked.");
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
