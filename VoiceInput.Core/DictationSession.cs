namespace VoiceInput;

public enum DictationMode { Raw, Clean, Polish }
public enum DictationState { Idle, Recording, Transcribing }

public sealed class DictationSession
{
    private readonly Gateway gateway;
    private readonly Func<IRecorder> createRecorder;
    private readonly Func<long> now;
    private readonly Queue<(long Time, string Text)> history = new();
    private IRecorder? recorder;

    public DictationSession(Gateway gateway)
        : this(gateway, CreateRecorder, () => Environment.TickCount64) { }

    private static IRecorder CreateRecorder() => OperatingSystem.IsWindows()
        ? new Recorder()
        : throw new PlatformNotSupportedException("Microphone recording requires Windows.");

    internal DictationSession(Gateway gateway, Func<IRecorder> createRecorder, Func<long> now)
    {
        this.gateway = gateway;
        this.createRecorder = createRecorder;
        this.now = now;
    }

    public DictationState State { get; private set; }
    public event Action? StateChanged;
    public Gateway.Transcript? Last { get; private set; }
    public bool HasContext
    {
        get
        {
            while (history.TryPeek(out var entry) && now() - entry.Time >= 300_000)
                history.Dequeue();
            return history.Count > 0;
        }
    }

    public void ClearContext() => history.Clear();
    public void StopRecording() => recorder?.Stop();

    private void SetState(DictationState state)
    {
        State = state;
        StateChanged?.Invoke();
    }

    public async Task<Gateway.Transcript?> RecordAsync(DictationMode mode, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (State != DictationState.Idle) throw new InvalidOperationException("Dictation already in progress.");
        try
        {
            byte[] audio;
            using (var mic = createRecorder())
            {
                mic.Start();
                recorder = mic;
                SetState(DictationState.Recording);
                using var registration = token.Register(mic.Stop);
                audio = await mic.Completion;
                recorder = null;
                token.ThrowIfCancellationRequested();
            }
            return audio.Length == 0 ? null : await SubmitAsync(audio, mode, token);
        }
        finally
        {
            recorder = null;
            SetState(DictationState.Idle);
        }
    }

    public async Task<Gateway.Transcript> TranscribeAsync(byte[] audio, DictationMode mode, CancellationToken token)
    {
        if (State != DictationState.Idle) throw new InvalidOperationException("Dictation already in progress.");
        try { return await SubmitAsync(audio, mode, token); }
        finally { SetState(DictationState.Idle); }
    }

    private async Task<Gateway.Transcript> SubmitAsync(byte[] audio, DictationMode mode, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        SetState(DictationState.Transcribing);
        var context = mode != DictationMode.Raw && HasContext
            ? string.Join("\n", history.Select(entry => entry.Text)) : "";
        var result = await gateway.Recognize(audio, mode.ToString().ToLowerInvariant(), context, token);
        token.ThrowIfCancellationRequested();
        if (string.IsNullOrEmpty(result.Text)) return result;
        Last = result;
        if (mode != DictationMode.Raw)
        {
            if (history.Count == 3) history.Dequeue();
            int start = Math.Max(0, result.Text.Length - 200);
            if (char.IsLowSurrogate(result.Text[start])) start++;
            history.Enqueue((now(), result.Text[start..]));
        }
        return result;
    }
}
