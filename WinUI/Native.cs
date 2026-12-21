using System.Runtime.InteropServices;
using Windows.ApplicationModel.DataTransfer;

namespace VoiceInput;

internal static class Native
{
    [DllImport("user32")] internal static extern bool RegisterHotKey(nint hwnd, int id, uint modifiers, uint key);
    [DllImport("user32")] internal static extern bool UnregisterHotKey(nint hwnd, int id);
    [DllImport("user32")] internal static extern nint GetForegroundWindow();
    [DllImport("user32")] private static extern short GetAsyncKeyState(int key);
    [DllImport("user32")] private static extern uint SendInput(uint count, Input[] inputs, int size);
    [DllImport("user32")] private static extern uint GetClipboardSequenceNumber();

    [StructLayout(LayoutKind.Sequential)]
    private struct Input
    {
        public uint Type;
        public Keyboard Data;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Keyboard
    {
        public ushort Key, Scan;
        public uint Flags;
        public uint Time;
        public nint Extra;
        public int Padding1, Padding2;
    }

    internal static async Task<string> Output(string text, nint target)
    {
        for (int i = 0; ; i++)
        {
            var package = new DataPackage();
            package.SetText(text);
            var options = new ClipboardContentOptions { IsAllowedInHistory = false, IsRoamable = false };
            try
            {
                if (Clipboard.SetContentWithOptions(package, options)) break;
            }
            catch (COMException) when (i < 5) { }
            if (i >= 5) throw new COMException("Clipboard is busy.");
            await Task.Delay(60);
        }
        uint sequence = GetClipboardSequenceNumber();
        if (target == 0) return "Copied to clipboard.";
        for (int i = 0; i < 50; i++)
        {
            await Task.Delay(20);
            if (GetClipboardSequenceNumber() != sequence) return "Clipboard changed. Copy the text again.";
            if (GetForegroundWindow() != target) break;
            if (GetAsyncKeyState(16) < 0 || GetAsyncKeyState(17) < 0 || GetAsyncKeyState(18) < 0
                || GetAsyncKeyState(91) < 0 || GetAsyncKeyState(92) < 0) continue;
            static Input Key(int key, uint flags) => new() { Type = 1, Data = new() { Key = (ushort)key, Flags = flags } };
            Input[] keys = [Key(17, 0), Key(86, 0), Key(86, 2), Key(17, 2)];
            if (SendInput(4, keys, Marshal.SizeOf<Input>()) == 4) return "Pasted into the active window.";
            break;
        }
        return "Copied. Paste manually.";
    }
}
