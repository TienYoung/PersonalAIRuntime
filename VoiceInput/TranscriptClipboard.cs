using System.Runtime.InteropServices;
using Windows.ApplicationModel.DataTransfer;

namespace VoiceInput;

internal static class TranscriptClipboard
{
    internal static async Task<string> CopyAsync(string text)
    {
        for (int i = 0; ; i++)
        {
            var package = new DataPackage();
            package.SetText(text);
            var options = new ClipboardContentOptions { IsAllowedInHistory = false, IsRoamable = false };
            try
            {
                if (Clipboard.SetContentWithOptions(package, options)) return "Copied to clipboard.";
            }
            catch (COMException) when (i < 5) { }
            if (i >= 5) throw new COMException("Clipboard is busy.");
            await Task.Delay(60);
        }
    }
}
