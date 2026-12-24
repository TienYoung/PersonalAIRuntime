using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace VoiceInput;

internal sealed partial class MainViewModel : ObservableObject, IDisposable
{
    private readonly Gateway gateway = new();
    private readonly BackendSetup setup = new();
    private readonly DictationSession session;
    private readonly CancellationTokenSource lifetime = new();
    private readonly Func<bool, string, Task<bool>> confirm;
    private readonly Func<string, Task<string>> copy;
    private bool initialized, online, polling, installing, removing, stopping, stoppedByUser, confirming, copying;
    private long? warmupStarted;
    private string? startupError;
    private bool Closed => lifetime.IsCancellationRequested;

    public MainViewModel(Func<bool, string, Task<bool>> confirm, Func<string, Task<string>> copy)
    {
        this.confirm = confirm;
        this.copy = copy;
        session = new DictationSession(gateway);
        session.StateChanged += OnStateChanged;
    }

    [ObservableProperty] public partial string ServiceStatus { get; private set; } = "Checking local model...";
    [ObservableProperty] public partial string RemoteStatus { get; private set; } = "No recent requests";
    [ObservableProperty] public partial string CaptureStatus { get; private set; } = "Ready to capture";
    [ObservableProperty] public partial int ModeIndex { get; set; } = (int)DictationMode.Clean;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Transcript))]
    public partial bool? ShowOriginal { get; set; } = false;
    public string Transcript => (ShowOriginal == true ? session.Last?.RawText : null) ?? session.Last?.Text ?? "";
    public bool HasOriginal => session.Last is { RawText: string raw } result && raw != result.Text;
    public string RecordLabel => session.State switch
    {
        DictationState.Recording => "Stop recording",
        DictationState.Transcribing => "Transcribing...",
        _ => "Start recording"
    };
    public bool CanSelectMode => session.State == DictationState.Idle && !copying;
    private bool NeedsSetup => !online && startupError != null;
    public string BackendLabel => installing ? "Setting up..." : NeedsSetup ? "Set up" : "Stop backend";
    public string BackendTip => NeedsSetup ? "Install or repair local models" : "Stop the speech service for all devices";
    private bool Available => initialized && !Closed && !confirming && !installing && !removing && !stopping && CanSelectMode;
    private bool CanRecord => !Closed && (session.State == DictationState.Recording || online && Available);
    private bool CanManage => Available && (online ? BackendControl.IsRunning() : NeedsSetup && !BackendControl.IsRunning());
    private bool CanRemove => Available && !online && setup.HasRuntime && !BackendControl.IsRunning();
    private bool CanCopy => !Closed && session.Last != null && CanSelectMode;
    private bool CanClear => !Closed && session.State != DictationState.Transcribing && session.HasContext;

    private void UpdateCommands()
    {
        if (Closed) return;
        OnPropertyChanged(nameof(RecordLabel));
        OnPropertyChanged(nameof(CanSelectMode));
        OnPropertyChanged(nameof(BackendLabel));
        OnPropertyChanged(nameof(BackendTip));
        RecordCommand.NotifyCanExecuteChanged();
        ManageBackendCommand.NotifyCanExecuteChanged();
        RemoveCommand.NotifyCanExecuteChanged();
        CopyCommand.NotifyCanExecuteChanged();
        ClearContextCommand.NotifyCanExecuteChanged();
    }

    internal async Task InitializeAsync()
    {
        try
        {
            if (!await gateway.Ready(lifetime.Token) && !Closed && !BackendControl.IsRunning())
            {
                if (setup.Prepared()) await StartBackendAsync();
                else startupError = "Set up local speech and editing models to begin.";
            }
        }
        catch (Exception error) { if (!Closed) startupError = error.Message; }
        initialized = true;
        await RefreshAsync();
    }

    private async Task StartBackendAsync()
    {
        ServiceStatus = "Checking Windows Firewall...";
        await BackendControl.StartAsync(setup, lifetime.Token);
        warmupStarted = Environment.TickCount64;
        stoppedByUser = false;
        startupError = null;
    }

    internal async Task RefreshAsync()
    {
        if (!initialized || Closed || polling || installing || removing) return;
        polling = true;
        try
        {
            var ready = await gateway.Ready(lifetime.Token);
            if (Closed || installing || removing) return;
            online = ready;
            if (!online) stopping = false;
            if (online)
            {
                warmupStarted = null;
                if (!stopping) startupError = null;
            }
            if (warmupStarted is long start && Environment.TickCount64 - start > 5000 && !BackendControl.IsRunning())
            {
                warmupStarted = null;
                startupError = "Startup failed. Check server.log or retry setup.";
            }
            ServiceStatus = stopping ? "Stopping backend..."
                : online ? (gateway.EditorReady ? "Speech and editing ready" : "Speech only. Stop backend to repair editing.")
                : startupError ?? (stoppedByUser ? "Backend stopped. Reopen the client to start it."
                                                : "Backend starting or warming up...");
            var activity = online ? await gateway.GetActivity(lifetime.Token) : null;
            if (Closed) return;
            RemoteStatus = !online ? "Waiting for the backend"
                : !BackendControl.ListeningOnLan() ? "Local only. Check firewall and restart."
                : activity switch
            {
                { RemoteActive: true } => "Transcribing remote audio",
                { RemoteRecent: true } => "Remote request received recently",
                null => "Activity unavailable",
                _ => "No recent requests"
            };
        }
        catch (OperationCanceledException) when (Closed) { }
        catch (System.Net.NetworkInformation.NetworkInformationException) { RemoteStatus = "Network status unavailable"; }
        finally { polling = false; UpdateCommands(); }
    }

    [RelayCommand(CanExecute = nameof(CanManage))]
    private async Task ManageBackendAsync()
    {
        if (!CanManage) return;
        if (!online) { await ChangeRuntimeAsync(false); return; }
        stopping = true;
        UpdateCommands();
        bool signaled = false;
        try
        {
            signaled = await BackendControl.StopAsync(gateway, lifetime.Token);
            if (Closed) return;
            stoppedByUser = signaled;
            if (signaled && !gateway.EditorReady) startupError = "Set up the missing editor or check server.log.";
            ServiceStatus = signaled ? "Stopping backend..." : "Backend is no longer running.";
        }
        catch (Exception error) { if (!Closed) ServiceStatus = "Could not stop backend: " + error.Message; }
        finally { stopping = signaled; UpdateCommands(); }
    }

    [RelayCommand(CanExecute = nameof(CanRemove))]
    private Task RemoveAsync() => ChangeRuntimeAsync(true);

    private async Task ChangeRuntimeAsync(bool remove)
    {
        if (online || (remove ? !CanRemove : !CanManage)) return;
        confirming = true;
        UpdateCommands();
        try
        {
            if (!await confirm(remove, setup.Root) || Closed || online || BackendControl.IsRunning()) return;
            if (remove)
            {
                removing = true;
                ServiceStatus = "Removing local dependencies...";
                await Task.Run(setup.Remove);
                session.ClearContext();
                startupError = "Runtime removed. Set up again to use voice input.";
            }
            else
            {
                installing = true;
                UpdateCommands();
                var progress = new Progress<string>(message =>
                {
                    if (!Closed && installing) ServiceStatus = message;
                });
                await setup.InstallAsync(progress, lifetime.Token);
                if (!Closed) await StartBackendAsync();
            }
        }
        catch (Exception error) { if (!Closed) startupError = (remove ? "Removal failed: " : "") + error.Message; }
        finally
        {
            confirming = installing = removing = false;
            await RefreshAsync();
            UpdateCommands();
        }
    }

    internal event Action? RecordingChanged;
    private bool wasRecording;

    private void OnStateChanged()
    {
        if (Closed) return;
        bool recording = session.State == DictationState.Recording;
        if (recording != wasRecording)
        {
            wasRecording = recording;
            RecordingChanged?.Invoke();
        }
        if (session.State == DictationState.Recording) CaptureStatus = "Listening... press again to finish.";
        if (session.State == DictationState.Transcribing) CaptureStatus = "Transcribing your audio...";
        UpdateCommands();
    }

    // The second invocation (including F8) stops the pending recording.
    [RelayCommand(CanExecute = nameof(CanRecord), AllowConcurrentExecutions = true)]
    private async Task RecordAsync()
    {
        if (!CanRecord) return;
        try
        {
            if (session.State == DictationState.Recording) { session.StopRecording(); return; }
            var mode = (DictationMode)ModeIndex;
            var result = await session.RecordAsync(mode, lifetime.Token);
            if (Closed) return;
            if (result == null) { CaptureStatus = "Recording was too short."; return; }
            if (string.IsNullOrEmpty(result.Text)) { CaptureStatus = "No speech recognized."; return; }
            ShowOriginal = false;
            OnPropertyChanged(nameof(HasOriginal));
            OnPropertyChanged(nameof(Transcript));
            var fallback = mode != DictationMode.Raw && !string.Equals(result.Mode, mode.ToString(), StringComparison.OrdinalIgnoreCase);
            await CopyTextAsync(result.Text, fallback ? "Returning original transcript. " : "");
        }
        catch (Exception error) { if (!Closed) CaptureStatus = "Dictation failed: " + error.Message; }
    }

    [RelayCommand(CanExecute = nameof(CanClear))]
    private void ClearContext()
    {
        session.ClearContext();
        CaptureStatus = "Dictation context cleared.";
        ClearContextCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand(CanExecute = nameof(CanCopy))]
    private Task CopyAsync() => CopyTextAsync(Transcript, "");

    private async Task CopyTextAsync(string text, string prefix)
    {
        copying = true;
        UpdateCommands();
        try
        {
            var status = await copy(text);
            if (!Closed) CaptureStatus = prefix + status;
        }
        catch (Exception error) { if (!Closed) CaptureStatus = "Copy failed: " + error.Message; }
        finally { copying = false; UpdateCommands(); }
    }

    public void Dispose()
    {
        if (Closed) return;
        session.StateChanged -= OnStateChanged;
        lifetime.Cancel();
        session.ClearContext();
        gateway.Dispose();
        lifetime.Dispose();
    }
}
