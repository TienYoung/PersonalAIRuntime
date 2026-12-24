using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System.Runtime.InteropServices;

namespace VoiceInput;

public sealed partial class MainPage : Page
{
    [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
    private static extern bool PlaySound(string sound, nint module, uint flags);

    private Task cuePlayback = Task.CompletedTask;

    private void QueueRecordingCue()
    {
        // Synchronous playback on a worker keeps consecutive cues from cutting each other off.
        cuePlayback = cuePlayback.ContinueWith(_ => PlayRecordingCue(), TaskScheduler.Default);
    }

    private static void PlayRecordingCue()
    {
        const uint noDefault = 0x2, fileName = 0x20000, alias = 0x10000;
        var sound = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            "Media", "Speech Misrecognition.wav");
        if (!PlaySound(sound, 0, noDefault | fileName))
            PlaySound("SystemDefault", 0, alias);
    }

    private readonly DispatcherQueueTimer refreshTimer;
    internal MainViewModel ViewModel { get; }

    public MainPage()
    {
        ViewModel = new MainViewModel(ConfirmAsync, TranscriptClipboard.CopyAsync);
        ViewModel.RecordingChanged += QueueRecordingCue;
        InitializeComponent();
        refreshTimer = DispatcherQueue.CreateTimer();
        refreshTimer.Interval = TimeSpan.FromSeconds(2);
        refreshTimer.Tick += async (_, _) => await ViewModel.RefreshAsync();
    }

    internal void Start(MainWindow window)
    {
        window.Closed += (_, _) =>
        {
            refreshTimer.Stop();
            ViewModel.Dispose();
        };
        refreshTimer.Start();
        _ = ViewModel.InitializeAsync();
    }

    private async Task<bool> ConfirmAsync(bool remove, string root)
    {
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = remove ? "Remove all local dependencies?" : "Set up local voice input?",
            Content = remove
                ? $"Permanently delete everything in:\n\n{root}\n\nThis includes both models, Python, uv, llama.cpp, libraries, caches and logs. Windows may request approval to remove the firewall rule. Your dictionary and source files stay intact."
                : $"Install uv, Python, GPU libraries, llama.cpp and both Qwen models in:\n\n{root}\n\nAllow several GB of downloads and disk space. An NVIDIA driver supporting CUDA 13.5 is required. Keep this window open until setup finishes.\n\nWindows will request firewall access for local subnets on private networks. Only approve on trusted networks. The service has no authentication or encryption.",
            PrimaryButtonText = remove ? "Remove runtime" : "Download and set up",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close
        };
        return await dialog.ShowAsync() == ContentDialogResult.Primary;
    }
}
