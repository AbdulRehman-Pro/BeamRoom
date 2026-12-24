using System.Runtime.InteropServices;

namespace BeamRoom.Services;

/// <summary>Finds the video window a process (UxPlay) has open.</summary>
internal static class NativeWindows
{
    private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left, Top, Right, Bottom;
    }

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint processId);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hwnd, out Rect rect);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr insertAfter, int x, int y, int cx, int cy, uint flags);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hwnd);

    private static readonly IntPtr HwndTopmost = new(-1);
    private const uint SwpNoSize = 0x0001;
    private const uint SwpNoMove = 0x0002;
    private const uint SwpShowWindow = 0x0040;

    /// <summary>The process's visible top level window of a real size (not a hidden helper), or zero.</summary>
    public static IntPtr FindVisibleWindow(int processId)
    {
        var found = IntPtr.Zero;
        EnumWindows((hwnd, _) =>
        {
            GetWindowThreadProcessId(hwnd, out var pid);
            if (pid == processId && IsWindowVisible(hwnd) && GetWindowRect(hwnd, out var r)
                && r.Right - r.Left >= 200 && r.Bottom - r.Top >= 150)
            {
                found = hwnd;
                return false; // stop enumerating
            }

            return true;
        }, IntPtr.Zero);

        return found;
    }

    /// <summary>
    /// Puts a window above all normal windows (including BeamRoom's fullscreen window) and focuses it.
    /// Unlike making it an owned window, this does not link the two programs' input handling.
    /// </summary>
    /// <summary>Puts a window above all normal windows without giving it the focus.</summary>
    public static void MakeTopmost(IntPtr hwnd)
    {
        const uint swpNoActivate = 0x0010;
        SetWindowPos(hwnd, HwndTopmost, 0, 0, 0, 0, SwpNoMove | SwpNoSize | swpNoActivate);
    }

    public static void BringToFrontTopmost(IntPtr hwnd)
    {
        SetWindowPos(hwnd, HwndTopmost, 0, 0, 0, 0, SwpNoMove | SwpNoSize | SwpShowWindow);
        SetForegroundWindow(hwnd);
    }
}
