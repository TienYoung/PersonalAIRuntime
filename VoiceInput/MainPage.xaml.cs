using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace VoiceInput;

public sealed partial class MainPage : Page
{
    private readonly Gateway gateway = new();
    private readonly BackendSetup setup = new();
    private readonly CancellationTokenSource lifetime = new();
    private bool installing;
    private bool removing;
    private long? warmupStarted;
    private readonly DispatcherQueueTimer refreshTimer;
    private Recorder? recorder;
    private string lastText = "";
    private string originalText = "";
    private readonly Queue<(long Time, string Text)> history = new();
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
            lifetime.Cancel();
            history.Clear();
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
            if (!await gateway.Ready() && !closed && !BackendControl.IsRunning())
            {
                if (setup.Prepared()) StartBackend();
                else startupError = "Set up local speech and editing models to begin.";
            }
        }
        catch (Exception error)
        {
            if (!closed) startupError = error.Message;
        }
        if (!closed) await RefreshAsync();
    }

    private void Refresh(object? sender, object args)
    {
        ExpireContext();
        _ = RefreshAsync();
    }

    private void StartBackend()
    {
        startupError = null;
        warmupStarted = Environment.TickCount64;
        BackendControl.Start(setup);
    }

    private async Task SetupAsync()
    {
        if (closed || installing || online) return;
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = "Set up local voice input?",
            Content = $"Install uv, Python, GPU libraries, llama.cpp and both Qwen models in:\n\n{setup.Root}\n\nAllow several GB of downloads and disk space. An NVIDIA driver supporting CUDA 13.5 is required. Keep this window open until setup finishes.",
            PrimaryButtonText = "Download and set up", CloseButtonText = "Cancel"
        };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary || closed || online) return;
        installing = true;
        UpdateRecordButton();
        try
        {
            var progress = new Progress<string>(message =>
            {
                if (!closed && installing) ServiceStatus.Text = startupError = message;
            });
            await setup.InstallAsync(progress, lifetime.Token);
            if (!closed) StartBackend();
        }
        catch (Exception error)
        {
            if (!closed) startupError = error.Message;
        }
        finally
        {
            installing = false;
            if (!closed)
            {
                await RefreshAsync();
            }
        }
    }

    private async void Remove_Click(object sender, RoutedEventArgs args)
    {
        if (closed || online || removing || installing || busy || recorder != null || BackendControl.IsRunning()) return;
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = "Remove all local dependencies?",
            Content = $"Permanently delete everything in:\n\n{setup.Root}\n\nThis includes both models, Python, uv, llama.cpp, libraries, caches and logs. Your dictionary and source files stay intact. Setup will need to download the runtime again.",
            PrimaryButtonText = "Remove runtime", CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close
        };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary || closed || online) return;
        removing = true;
        startupError = "Removing local dependencies...";
        ServiceStatus.Text = startupError;
        UpdateRecordButton();
        try
        {
            await Task.Run(setup.Remove);
            history.Clear();
            startupError = "Runtime removed. Set up again to use voice input.";
        }
        catch (Exception error) { startupError = "Removal failed: " + error.Message; }
        finally
        {
            removing = false;
            if (!closed) await RefreshAsync();
        }
    }

    private void ExpireContext()
    {
        while (history.TryPeek(out var entry) && Environment.TickCount64 - entry.Time >= 300_000)
            history.Dequeue();
        ClearContext.IsEnabled = history.Count > 0 && !busy;
    }

    private void ClearContext_Click(object sender, RoutedEventArgs args)
    {
        history.Clear();
        ClearContext.IsEnabled = false;
        CaptureStatus.Text = "Dictation context cleared.";
    }

    private async Task RefreshAsync()
    {
        if (polling || closed) return;
        polling = true;
        try
        {
            online = await gateway.Ready();
            if (closed) return;
            if (!online && stopping) stopping = false;
            if (online) warmupStarted = null;
            if (!online && !installing && warmupStarted is long start &&
                Environment.TickCount64 - start > 5000 && !BackendControl.IsRunning())
            {
                warmupStarted = null;
                startupError = "Startup failed. Check server.log or retry setup.";
            }
            ServiceStatus.Text = online ? (gateway.EditorReady ? "Speech and editing ready"
                : "Speech only. Stop backend to repair editing.")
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
        RecordButton.IsEnabled = recorder != null || online && !busy && !stopping && !removing;
        RemoveButton.IsEnabled = !online && !installing && !removing && !busy && !stopping &&
                                 recorder is null && setup.HasRuntime && !BackendControl.IsRunning();
        Mode.IsEnabled = recorder is null && !busy;
        ExpireContext();
        RecordButton.Content = recorder != null ? "Stop recording" : busy ? "Transcribing..." : "Start recording";
        bool needsSetup = !online && startupError != null;
        StopBackendButton.Content = needsSetup ? (installing ? "Setting up..." : "Set up") : "Stop backend";
        ToolTipService.SetToolTip(StopBackendButton, needsSetup
            ? "Install or repair local models" : "Stop the speech service for all devices");
        StopBackendButton.IsEnabled = (needsSetup || online && BackendControl.IsRunning())
                                      && recorder is null && !busy && !stopping && !installing && !removing;
    }

    private async void StopBackend_Click(object sender, RoutedEventArgs args)
    {
        if (closed || stopping || recorder != null || busy) return;
        if (!online)
        {
            await SetupAsync();
            return;
        }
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
                if (!gateway.EditorReady) startupError = "Set up the missing editor or check server.log.";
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
            var context = mode == "raw" ? "" : string.Join("\n", history.Select(entry => entry.Text));
            var result = await gateway.Recognize(wav, mode, context);
            var text = result.Text;
            if (closed) return;
            if (text.Length == 0) { CaptureStatus.Text = "No speech recognized."; return; }
            if (mode != "raw")
            {
                if (history.Count == 3) history.Dequeue();
                int start = Math.Max(0, text.Length - 200);
                if (char.IsLowSurrogate(text[start])) start++;
                history.Enqueue((Environment.TickCount64, text[start..]));
            }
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
