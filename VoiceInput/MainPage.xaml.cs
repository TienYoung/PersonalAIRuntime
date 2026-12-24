using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace VoiceInput;

public sealed partial class MainPage : Page
{
    private readonly Gateway gateway = new();
    private readonly DispatcherQueueTimer refreshTimer;
    private Recorder? recorder;
    private string lastText = "";
    private string originalText = "";
    private bool online, busy, polling, closed, stopping, stoppedByUser;
    private string? startupError;

    public MainPage()
    {
        InitializeComponent();
        refreshTimer = DispatcherQueue.CreateTimer();
        refreshTimer.Interval = TimeSpan.FromSeconds(2);
        refreshTimer.Tick += Refresh;
    }

    internal void Start(MainWindow window)
    {
        window.Closed += (_, _) =>
        {
            closed = true;
            refreshTimer.Stop();
            recorder?.Stop();
            _ = gateway.Close();
        };
        refreshTimer.Start();
        _ = EnsureBackendAsync();
    }

    private async Task EnsureBackendAsync()
    {
        try
        {
            if (!await gateway.Ready() && !closed) BackendControl.Start();
        }
        catch (Exception error)
        {
            if (!closed) startupError = error.Message;
        }
        if (!closed) await RefreshAsync();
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
            if (!online && stopping) stopping = false;
            ServiceStatus.Text = online ? "Qwen3-ASR is ready"
                : startupError ?? (stoppedByUser ? "Backend stopped. Reopen the client to start it."
                                                : "Backend starting or warming up...");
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
        Mode.IsEnabled = recorder is null && !busy;
        RecordButton.Content = recorder != null ? "Stop recording" : busy ? "Transcribing..." : "Start recording";
        StopBackendButton.IsEnabled = online && BackendControl.IsRunning()
                                      && recorder is null && !busy && !stopping;
    }

    private async void StopBackend_Click(object sender, RoutedEventArgs args)
    {
        if (closed || stopping || recorder != null || busy) return;
        stopping = true;
        UpdateRecordButton();
        bool signaled = false;
        try
        {
            if (await gateway.GetActivity() is { Active: true })
            {
                ServiceStatus.Text = "A transcription is in progress. Try again afterward.";
                return;
            }
            if (closed) return;
            if (BackendControl.Stop())
            {
                signaled = true;
                stoppedByUser = true;
                ServiceStatus.Text = "Stopping backend...";
            }
            else ServiceStatus.Text = "Backend is no longer running.";
        }
        catch (Exception error) { if (!closed) ServiceStatus.Text = "Could not stop backend: " + error.Message; }
        finally
        {
            if (!signaled) stopping = false;
            if (!closed) UpdateRecordButton();
        }
    }

    private async void Record_Click(object sender, RoutedEventArgs args)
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
            var mode = Mode.SelectedIndex switch { 0 => "raw", 2 => "polish", _ => "clean" };
            var result = await gateway.Recognize(wav, mode);
            var text = result.Text;
            if (closed) return;
            if (text.Length == 0) { CaptureStatus.Text = "No speech recognized."; return; }
            lastText = text;
            originalText = result.RawText ?? text;
            Original.IsChecked = false;
            Original.IsEnabled = originalText != text;
            TranscriptBox.Text = text;
            CopyButton.IsEnabled = true;
            var status = await TranscriptClipboard.CopyAsync(text);
            CaptureStatus.Text = mode != "raw" && result.Mode != mode
                ? "Returning original transcript. " + status : status;
        }
        catch (Exception error) { if (!closed) CaptureStatus.Text = "Dictation failed: " + error.Message; }
        finally
        {
            recorder = null;
            busy = false;
            if (!closed) UpdateRecordButton();
        }
    }

    private void Original_Click(object sender, RoutedEventArgs args)
    {
        TranscriptBox.Text = Original.IsChecked == true ? originalText : lastText;
    }

    private async void Copy_Click(object sender, RoutedEventArgs args)
    {
        try { CaptureStatus.Text = await TranscriptClipboard.CopyAsync(TranscriptBox.Text); }
        catch (Exception error) { CaptureStatus.Text = "Copy failed: " + error.Message; }
    }
}
