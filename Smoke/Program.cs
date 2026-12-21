using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using VoiceInput;

class Program
{
    [STAThread]
    static int Main()
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var window = new MainWindow { ShowActivated = false };
        var probe = new Gateway();
        window.Loaded += async (_, _) =>
        {
            int code = 1;
            try
            {
                Console.WriteLine(window.Shortcut.Text);
                var vm = (MainViewModel)window.DataContext;
                for (int i = 0; i < 190 && !vm.CanRecord; i++) await Task.Delay(1000);
                Console.WriteLine(vm.Service);
                if (!vm.CanRecord) throw new Exception("Service unavailable");
                using var audio = new MemoryStream();
                await Console.OpenStandardInput().CopyToAsync(audio);
                string text = await probe.Recognize(Recorder.ToWave(audio));
                Console.WriteLine($"Recognized {text.Length} characters");
                if (text.Length > 0 && window.Shortcut.Text.StartsWith("Ctrl")) code = 0;
            }
            catch (Exception e) { Console.Error.WriteLine(e); }
            finally
            {
                await window.Shutdown();
                bool afterExit = await probe.Ready();
                Console.WriteLine($"Service after exit: {afterExit}");
                if (!afterExit) code = 1;
                await probe.Close();
                app.Shutdown(code);
            }
        };
        return app.Run(window);
    }
}
