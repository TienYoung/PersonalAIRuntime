using Microsoft.UI.Xaml;
using Microsoft.UI.Windowing;
using System.Runtime.InteropServices;
using Windows.Graphics;
using WinRT.Interop;

namespace VoiceInput;

public sealed partial class MainWindow : Window
{
    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(nint hwnd);

    public MainWindow()
    {
        InitializeComponent();
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        var scale = GetDpiForWindow(WindowNative.GetWindowHandle(this)) / 96.0;
        var area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Nearest).WorkArea;
        int width = Math.Min(area.Width, (int)Math.Round(440 * scale));
        int height = Math.Min(area.Height, (int)Math.Round(460 * scale));
        AppWindow.MoveAndResize(new RectInt32(
            area.X + (area.Width - width) / 2, area.Y + (area.Height - height) / 2, width, height));
        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            void SetMinimumSize(double dpiScale)
            {
                presenter.PreferredMinimumWidth = (int)Math.Round(360 * dpiScale);
                presenter.PreferredMinimumHeight = (int)Math.Round(420 * dpiScale);
            }

            SetMinimumSize(scale);
            RootFrame.Loaded += (_, _) => RootFrame.XamlRoot.Changed += (root, _) =>
            {
                if (scale == root.RasterizationScale) return;
                scale = root.RasterizationScale;
                SetMinimumSize(scale);
            };
        }
        AppWindow.SetIcon("Assets/AppIcon.ico");
        RootFrame.Navigate(typeof(MainPage));
        ((MainPage)RootFrame.Content).Start(this);
    }
}
