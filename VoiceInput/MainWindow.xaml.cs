using Microsoft.UI.Xaml;

namespace VoiceInput;

public sealed partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        AppWindow.SetIcon("Assets/AppIcon.ico");
        RootFrame.Navigate(typeof(MainPage));
        ((MainPage)RootFrame.Content).Start(this);
    }
}
