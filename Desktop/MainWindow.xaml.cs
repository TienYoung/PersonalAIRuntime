using System;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Forms = System.Windows.Forms;
using Icons = System.Drawing.SystemIcons;

namespace VoiceInput;

public partial class MainWindow : Window
{
    private readonly MainViewModel vm = new();
    private readonly Forms.NotifyIcon tray = new() { Icon = Icons.Application, Text = "Voice Input" };
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(5) };
    private bool quitting;
    private nint hwnd;

    [STAThread]
    public static void Main()
    {
        using var mutex = new Mutex(true, @"Local\PersonalAIRuntime.VoiceInput", out bool first);
        if (!first) { MessageBox.Show("Voice Input is already running. Check the system tray."); return; }
        new Application().Run(new MainWindow());
    }

    public MainWindow()
    {
        InitializeComponent();
        DataContext = vm;
        tray.ContextMenuStrip = new Forms.ContextMenuStrip();
        tray.ContextMenuStrip.Items.Add("Show Voice Input", null, (_, _) => Reveal());
        tray.ContextMenuStrip.Items.Add("Exit", null, (_, _) => Quit(this, new RoutedEventArgs()));
        tray.DoubleClick += (_, _) => Reveal();
        tray.Visible = true;
        vm.PropertyChanged += (_, _) =>
        {
            tray.Icon = vm.Recording ? Icons.Warning : Icons.Application;
            string tip = vm.Recording ? vm.Status : vm.Service;
            tray.Text = "Voice Input - " + tip[..Math.Min(tip.Length, 50)];
        };
        vm.Notify += message =>
        {
            if (!IsActive) tray.ShowBalloonTip(1500, "Voice Input", message, Forms.ToolTipIcon.None);
        };
        SourceInitialized += (_, _) =>
        {
            hwnd = new WindowInteropHelper(this).Handle;
            HwndSource.FromHwnd(hwnd).AddHook(Hook);
            if (!Native.RegisterHotKey(hwnd, 1, 0x4003, 0x20))
                Shortcut.Text = "Shortcut in use. Use the button below.";
        };
        Closing += (_, e) => { e.Cancel = !quitting; if (!quitting) Hide(); };
        StateChanged += (_, _) => { if (WindowState == WindowState.Minimized) Hide(); };
        timer.Tick += (_, _) => vm.Check();
        Loaded += (_, _) => { if (!timer.IsEnabled) { timer.Start(); vm.Check(true); } };
    }

    private void Reveal()
    {
        Show();
        WindowState = WindowState.Normal;
        Activate();
    }

    private nint Hook(nint handle, int message, nint id, nint data, ref bool handled)
    {
        if (message == 0x312 && id == 1)
        {
            handled = true;
            var target = Native.GetForegroundWindow();
            vm.Toggle(target == hwnd ? 0 : target);
        }
        return 0;
    }

    private async void Quit(object sender, RoutedEventArgs args) => await Shutdown();

    internal async System.Threading.Tasks.Task Shutdown()
    {
        if (!IsEnabled) return;
        IsEnabled = false;
        timer.Stop();
        Native.UnregisterHotKey(hwnd, 1);
        try { await vm.Exit(); }
        catch (Exception e) { MessageBox.Show("Check whether Gateway stopped.\n" + e.Message); }
        tray.Dispose();
        quitting = true;
        Close();
    }
}
