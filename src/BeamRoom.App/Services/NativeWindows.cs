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

    /// <summary>True when the process has a visible top level window of a real size (not a hidden helper).</summary>
    public static bool HasVisibleWindow(int processId)
    {
        var found = false;
        EnumWindows((hwnd, _) =>
        {
            GetWindowThreadProcessId(hwnd, out var pid);
            if (pid == processId && IsWindowVisible(hwnd) && GetWindowRect(hwnd, out var r)
                && r.Right - r.Left >= 200 && r.Bottom - r.Top >= 150)
            {
                found = true;
                return false; // stop enumerating
            }

            return true;
        }, IntPtr.Zero);

        return found;
    }
}
