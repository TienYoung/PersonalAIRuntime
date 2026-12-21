using System.Runtime.InteropServices;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WinRT.Interop;

namespace VoiceInput;

public sealed partial class MainPage : Page
{
    private const int HotkeyId = 1;
    private readonly Gateway gateway = new();
    private readonly DispatcherQueueTimer refreshTimer;
    private readonly WindowProcedure procedure;
    private nint handle;
    private Recorder? recorder;
    private string lastText = "";
    private bool online, busy, polling, closed, hotkeyRegistered, subclassed;

    private delegate nint WindowProcedure(nint hwnd, uint message, nint wParam, nint lParam,
                                            nuint id, nuint data);

    [DllImport("comctl32.dll", SetLastError = true)]
    private static extern bool SetWindowSubclass(nint hwnd, WindowProcedure callback, nuint id, nuint data);

    [DllImport("comctl32.dll")]
    private static extern bool RemoveWindowSubclass(nint hwnd, WindowProcedure callback, nuint id);

    [DllImport("comctl32.dll")]
    private static extern nint DefSubclassProc(nint hwnd, uint message, nint wParam, nint lParam);

    public MainPage()
    {
        InitializeComponent();
        procedure = WindowMessage;
        refreshTimer = DispatcherQueue.CreateTimer();
        refreshTimer.Interval = TimeSpan.FromSeconds(2);
        refreshTimer.Tick += Refresh;
    }

    internal void Start(MainWindow window)
    {
        handle = WindowNative.GetWindowHandle(window);
        subclassed = SetWindowSubclass(handle, procedure, HotkeyId, 0);
        if (subclassed)
            hotkeyRegistered = Native.RegisterHotKey(handle, HotkeyId, 0x4003, 0x20);
        if (!subclassed || !hotkeyRegistered)
            CaptureStatus.Text = "Shortcut unavailable. Use the button to record.";
        window.Closed += (_, _) =>
        {
            closed = true;
            refreshTimer.Stop();
            recorder?.Stop();
            if (hotkeyRegistered) Native.UnregisterHotKey(handle, HotkeyId);
            if (subclassed) RemoveWindowSubclass(handle, procedure, HotkeyId);
            _ = gateway.Close();
        };
        refreshTimer.Start();
        _ = RefreshAsync();
    }

    private nint WindowMessage(nint hwnd, uint message, nint wParam, nint lParam,
                               nuint id, nuint data)
    {
        if (message == 0x312 && wParam == HotkeyId)
        {
            var target = Native.GetForegroundWindow();
            _ = ToggleAsync(target == handle ? 0 : target);
            return 0;
        }
        return DefSubclassProc(hwnd, message, wParam, lParam);
    }

    private void Refresh(object? sender, object args) => _ = RefreshAsync();

    private async Task RefreshAsync()
    {
        if (polling || closed) return;
        polling = true;
        try
        {
            online = await gateway.Ready();
            if (closed) return;
            ServiceStatus.Text = online ? "Qwen3-ASR is ready" : "Backend offline or warming up";
            if (online)
            {
                var activity = await gateway.GetActivity();
                if (closed) return;
                RemoteStatus.Text = activity switch
                {
                    { RemoteActive: true } => "Transcribing remote audio",
                    { RemoteRecent: true } => "Remote request received recently",
                    null => "Activity unavailable",
                    _ => "No recent requests"
                };
            }
            else RemoteStatus.Text = "Waiting for the backend";
            UpdateRecordButton();
        }
        finally { polling = false; }
    }

    private void UpdateRecordButton()
    {
        RecordButton.IsEnabled = recorder != null || online && !busy;
        RecordButton.Content = recorder != null ? "Stop recording" : busy ? "Transcribing..." : "Start recording";
    }

    private void Record_Click(object sender, RoutedEventArgs args) => _ = ToggleAsync(0);

    private async Task ToggleAsync(nint target)
    {
        if (closed) return;
        if (recorder != null) { recorder.Stop(); return; }
        if (!online || busy) return;
        try
        {
            using var session = new Recorder();
            recorder = session;
            session.Start();
            CaptureStatus.Text = "Listening... press again to finish.";
            UpdateRecordButton();
            var wav = await session.Completion;
            recorder = null;
            if (closed) return;
            if (wav.Length == 0) { CaptureStatus.Text = "Recording was too short."; return; }
            busy = true;
            UpdateRecordButton();
            CaptureStatus.Text = "Transcribing your audio...";
            var text = await gateway.Recognize(wav);
            if (closed) return;
            if (text.Length == 0) { CaptureStatus.Text = "No speech recognized."; return; }
            lastText = text;
            TranscriptBox.Text = text;
            CopyButton.IsEnabled = true;
            CaptureStatus.Text = await Native.Output(text, target);
        }
        catch (Exception error) { if (!closed) CaptureStatus.Text = "Dictation failed: " + error.Message; }
        finally
        {
            recorder = null;
            busy = false;
            if (!closed) UpdateRecordButton();
        }
    }

    private async void Copy_Click(object sender, RoutedEventArgs args)
    {
        try { CaptureStatus.Text = await Native.Output(lastText, 0); }
        catch (Exception error) { CaptureStatus.Text = "Copy failed: " + error.Message; }
    }
}
