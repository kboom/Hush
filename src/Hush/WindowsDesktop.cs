using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;

namespace Hush;

internal static class WindowsDesktop
{
    private const int ExtendedStyle = -20;
    private const int NoActivate = 0x08000000;
    private const int ToolWindow = 0x80;
    private const int Topmost = 8;
    private const int Layered = 0x80000;
    private const uint NoResizeOrActivate = 0x0011;

    public const int HotkeyMessage = 0x0312;

    public static nint PrepareWindow(Window window)
    {
        var hwnd = new WindowInteropHelper(window).EnsureHandle();
        var style = GetWindowLongPtr(hwnd, ExtendedStyle) | NoActivate | ToolWindow;
        if (SetWindowLongPtr(hwnd, ExtendedStyle, style) == 0 && Marshal.GetLastPInvokeError() != 0)
        {
            throw new Win32Exception();
        }
        HwndSource.FromHwnd(hwnd).AddHook(PreventActivation);
        return hwnd;
    }

    public static Rect MonitorWorkArea(nint window)
    {
        var monitor = MonitorFromWindow(window, 2);
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfo(monitor, ref info))
        {
            throw new Win32Exception();
        }
        return info.Work;
    }

    public static int Place(nint window, Rect work, int bottom, int margin)
    {
        if (!GetWindowRect(window, out var bounds))
        {
            throw new Win32Exception();
        }
        var width = bounds.Right - bounds.Left;
        var height = bounds.Bottom - bounds.Top;
        var x = work.Left + (work.Right - work.Left - width) / 2;
        var y = Math.Max(work.Top, bottom - margin - height);
        if (!SetWindowPos(window, -1, x, y, 0, 0, NoResizeOrActivate))
        {
            throw new Win32Exception();
        }
        return y;
    }

    public static int Scale(nint window, int dip) => (int)Math.Round(GetDpiForWindow(window) * dip / 96.0);

    public static bool IsNonActivatingOverlay(nint window, int size)
    {
        const int flags = Topmost | NoActivate | Layered;
        if ((GetWindowLongPtr(window, ExtendedStyle) & flags) != flags || !GetWindowRect(window, out var bounds))
        {
            return false;
        }

        var width = bounds.Right - bounds.Left;
        return width == bounds.Bottom - bounds.Top && Math.Abs(width - GetDpiForWindow(window) * size / 96.0) < 1;
    }

    private static nint PreventActivation(nint hwnd, int message, nint wParam, nint lParam, ref bool handled)
    {
        if (message == 0x0021)
        {
            handled = true;
            return 3; // MA_NOACTIVATE: deliver the click without taking focus.
        }
        return 0;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct Rect { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo { public int Size; public Rect Full, Work; public uint Flags; }

    [DllImport("user32.dll")] internal static extern nint GetForegroundWindow();
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern nint GetWindowLongPtr(nint window, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
    private static extern nint SetWindowLongPtr(nint window, int index, nint value);
    [DllImport("user32.dll")] private static extern nint MonitorFromWindow(nint window, uint flags);
    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW", SetLastError = true)]
    private static extern bool GetMonitorInfo(nint monitor, ref MonitorInfo info);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool GetWindowRect(nint window, out Rect bounds);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(nint window);
    [DllImport("user32.dll")] internal static extern bool RegisterHotKey(nint window, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] internal static extern bool UnregisterHotKey(nint window, int id);
}

internal static class PrivateClipboard
{
    private const uint UnicodeText = 13;

    public static void Copy(nint owner, string text)
    {
        var history = RegisterClipboardFormat("CanIncludeInClipboardHistory");
        var sync = RegisterClipboardFormat("CanUploadToCloudClipboard");
        if (history == 0 || sync == 0)
        {
            throw new Win32Exception();
        }

        var data = new (uint Format, byte[] Bytes)[]
        {
            (history, new byte[4]),
            (sync, new byte[4]),
            (UnicodeText, Encoding.Unicode.GetBytes(text.ReplaceLineEndings("\r\n").Replace("\0", "") + '\0'))
        };
        var buffers = new nint[data.Length];
        try
        {
            for (var i = 0; i < data.Length; i++)
            {
                var bytes = data[i].Bytes;
                var handle = buffers[i] = GlobalAlloc(2, (nuint)bytes.Length);
                var address = handle == 0 ? 0 : GlobalLock(handle);
                if (address == 0)
                {
                    throw new Win32Exception();
                }
                try
                {
                    Marshal.Copy(bytes, 0, address, bytes.Length);
                }
                finally
                {
                    GlobalUnlock(handle);
                }
            }

            Open(owner);
            try
            {
                if (!EmptyClipboard())
                {
                    throw new Win32Exception();
                }
                for (var i = 0; i < data.Length; i++)
                {
                    if (SetClipboardData(data[i].Format, buffers[i]) == 0)
                    {
                        throw new Win32Exception();
                    }
                    buffers[i] = 0;
                }
            }
            finally
            {
                CloseClipboard();
            }
        }
        finally
        {
            foreach (var handle in buffers)
            {
                if (handle != 0)
                {
                    GlobalFree(handle);
                }
            }
        }
    }

    public static string Read()
    {
        Open(0);
        try
        {
            var handle = GetClipboardData(UnicodeText);
            if (handle == 0)
            {
                return "";
            }
            var address = GlobalLock(handle);
            if (address == 0)
            {
                throw new Win32Exception();
            }
            try
            {
                var length = (int)Math.Min((nuint)SelectedText.MaxLength, GlobalSize(handle) / 2);
                var text = Marshal.PtrToStringUni(address, length) ?? "";
                var end = text.IndexOf('\0');
                return end < 0 ? text : text[..end];
            }
            finally
            {
                GlobalUnlock(handle);
            }
        }
        finally
        {
            CloseClipboard();
        }
    }

    private static void Open(nint owner)
    {
        for (var attempt = 0; attempt < 6; attempt++)
        {
            if (OpenClipboard(owner))
            {
                return;
            }
            Thread.Sleep(20);
        }
        throw new Win32Exception(Marshal.GetLastPInvokeError(), "The Windows clipboard is busy.");
    }

    [DllImport("user32.dll", SetLastError = true)] private static extern bool OpenClipboard(nint owner);
    [DllImport("user32.dll")] private static extern bool CloseClipboard();
    [DllImport("user32.dll", SetLastError = true)] private static extern bool EmptyClipboard();
    [DllImport("user32.dll", SetLastError = true)] private static extern nint SetClipboardData(uint format, nint data);
    [DllImport("user32.dll")] private static extern nint GetClipboardData(uint format);
    [DllImport("user32.dll", EntryPoint = "RegisterClipboardFormatW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint RegisterClipboardFormat(string format);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern nint GlobalAlloc(uint flags, nuint bytes);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern nint GlobalLock(nint handle);
    [DllImport("kernel32.dll")] private static extern bool GlobalUnlock(nint handle);
    [DllImport("kernel32.dll")] private static extern nint GlobalFree(nint handle);
    [DllImport("kernel32.dll")] private static extern nuint GlobalSize(nint handle);
}
