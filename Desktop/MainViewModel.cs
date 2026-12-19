using System;
using System.ComponentModel;
using System.Threading.Tasks;
using System.Windows.Input;

namespace VoiceInput;

internal sealed class MainViewModel : INotifyPropertyChanged
{
    private sealed class Command(Action action) : ICommand
    {
        public bool CanExecute(object? parameter) => true;
        public event EventHandler? CanExecuteChanged { add {} remove {} }
        public void Execute(object? parameter) => action();
    }

    private readonly Gateway gateway = new();
    private Recorder? recorder;
    private bool checking, online, busy, closing;
    public string Service { get; private set; } = "Checking service";
    public string Status { get; private set; } = "Press the shortcut in a text field to dictate.";
    public string LastText { get; private set; } = "";
    public string ToggleLabel => recorder != null ? "Stop recording" : busy ? "Transcribing..." : "Record to clipboard";
    public bool CanRecord => online && !busy || recorder != null;
    public bool Recording => recorder != null;
    public bool CanCopy => LastText.Length > 0;
    public bool CanRetry => !online && !gateway.Running && !checking;
    public ICommand ToggleCommand => new Command(() => Toggle(0));
    public ICommand RetryCommand => new Command(() => Check(true));
    public ICommand CopyCommand => new Command(async () =>
    {
        try { Report(await Native.Output(LastText, 0)); }
        catch (Exception e) { Report(e.Message); }
    });

    public event PropertyChangedEventHandler? PropertyChanged;
    public event Action<string>? Notify;
    private void Changed() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
    private void Report(string status)
    {
        Status = status;
        Changed();
        if (!closing) Notify?.Invoke(status);
    }

    public async void Check(bool start = false)
    {
        if (closing || checking) return;
        checking = true;
        try
        {
            online = await gateway.Ready();
            if (closing) return;
            if (!online && start) gateway.Start();
            Service = online ? (gateway.Running ? "Local service ready" : "Connected to existing service")
                : gateway.Running ? "Waiting for service. Startup may take a few minutes."
                : gateway.Error ?? "Service offline. Try again.";
        }
        catch (Exception e) { Service = e.Message; }
        finally { checking = false; Changed(); }
    }

    public async void Toggle(nint target)
    {
        if (closing) return;
        if (recorder != null)
        {
            recorder.Stop();
            return;
        }
        if (busy || !online) { Report(busy ? "Transcribing..." : Service); return; }
        try
        {
            byte[] wav;
            using (var session = new Recorder())
            {
                recorder = session;
                session.Start();
                Report("Recording - Press again to stop");
                wav = await session.Completion;
                recorder = null;
            }
            if (closing) return;
            if (wav.Length == 0) { Report("Recording too short. Try again."); return; }
            busy = true;
            Status = "Transcribing...";
            Changed();
            string text = await gateway.Recognize(wav);
            if (closing) return;
            if (text.Length == 0) { Report("No speech recognized."); return; }
            LastText = text;
            Report(await Native.Output(text, target));
        }
        catch (Exception e) { Report("Dictation failed - " + e.Message); }
        finally { recorder = null; busy = false; Changed(); }
    }

    public async Task Exit()
    {
        closing = true;
        recorder?.Stop();
        Service = "Exiting...";
        Changed();
        await gateway.Close();
    }
}
