using System.Runtime.InteropServices;

namespace BeamRoom.Services;

/// <summary>Keeps the TV laptop and its display awake while BeamRoom is running.</summary>
public static class PowerManager
{
    [Flags]
    private enum ExecutionState : uint
    {
        SystemRequired = 0x00000001,
        DisplayRequired = 0x00000002,
        Continuous = 0x80000000,
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern ExecutionState SetThreadExecutionState(ExecutionState flags);

    public static void KeepAwake()
    {
        var result = SetThreadExecutionState(
            ExecutionState.Continuous | ExecutionState.SystemRequired | ExecutionState.DisplayRequired);

        if (result == 0)
        {
            Log.Warn("Could not prevent sleep (SetThreadExecutionState failed)");
        }
        else
        {
            Log.Info("Sleep and display timeout disabled while BeamRoom runs");
        }
    }

    public static void Release() => SetThreadExecutionState(ExecutionState.Continuous);
}
