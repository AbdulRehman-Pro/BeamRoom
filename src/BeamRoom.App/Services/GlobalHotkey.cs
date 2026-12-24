using System.Runtime.InteropServices;
using Microsoft.UI.Xaml;

namespace BeamRoom.Services;

/// <summary>
/// A system wide keyboard shortcut (RegisterHotKey) delivered to BeamRoom's window, so it works
/// even while another window, such as the AirPlay picture, has keyboard focus.
/// </summary>
public sealed class GlobalHotkey : IDisposable
{
    public const uint Alt = 0x0001;
    public const uint Control = 0x0002;
    public const uint Shift = 0x0004;
    private const uint NoRepeat = 0x4000;
    private const uint WmHotkey = 0x0312;

    private delegate IntPtr SubclassProc(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam, UIntPtr id, UIntPtr refData);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint key);

    [DllImport("user32.dll")]
    private static extern bool UnregisterHotKey(IntPtr hwnd, int id);

    [DllImport("comctl32.dll")]
    private static extern bool SetWindowSubclass(IntPtr hwnd, SubclassProc proc, UIntPtr id, UIntPtr refData);

    [DllImport("comctl32.dll")]
    private static extern bool RemoveWindowSubclass(IntPtr hwnd, SubclassProc proc, UIntPtr id);

    [DllImport("comctl32.dll")]
    private static extern IntPtr DefSubclassProc(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);

    private static int _nextId = 0xB000;

    private readonly IntPtr _hwnd;
    private readonly int _id;
    private readonly Action _pressed;
    private readonly SubclassProc _proc; // kept in a field so the delegate is not garbage collected
    private bool _disposed;

    private GlobalHotkey(IntPtr hwnd, int id, Action pressed)
    {
        _hwnd = hwnd;
        _id = id;
        _pressed = pressed;
        _proc = WindowProc;
    }

    /// <summary>Registers the hotkey. Returns null if another program already owns it.</summary>
    public static GlobalHotkey? Register(Window window, uint modifiers, char key, Action pressed)
    {
        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(window);
        var hotkey = new GlobalHotkey(hwnd, Interlocked.Increment(ref _nextId), pressed);

        if (!SetWindowSubclass(hwnd, hotkey._proc, (UIntPtr)hotkey._id, UIntPtr.Zero))
        {
            Log.Warn("Could not listen for global hotkeys");
            return null;
        }

        if (!RegisterHotKey(hwnd, hotkey._id, modifiers | NoRepeat, char.ToUpperInvariant(key)))
        {
            Log.Warn($"Global hotkey {key} is in use by another program (error {Marshal.GetLastWin32Error()})");
            RemoveWindowSubclass(hwnd, hotkey._proc, (UIntPtr)hotkey._id);
            return null;
        }

        Log.Info($"Global hotkey registered: {key}");
        return hotkey;
    }

    private IntPtr WindowProc(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam, UIntPtr id, UIntPtr refData)
    {
        if (msg == WmHotkey && wParam.ToInt32() == _id)
        {
            _pressed();
            return IntPtr.Zero;
        }

        return DefSubclassProc(hwnd, msg, wParam, lParam);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        UnregisterHotKey(_hwnd, _id);
        RemoveWindowSubclass(_hwnd, _proc, (UIntPtr)_id);
    }
}
