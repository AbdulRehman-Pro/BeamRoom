using System.Diagnostics;
using System.Runtime.InteropServices;

namespace BeamRoom.Services;

/// <summary>
/// Ties child processes to BeamRoom with a Windows job object: when BeamRoom exits or crashes,
/// Windows closes every process in the job, including anything those processes started.
/// No AirPlay engine or helper can be left running and holding files.
/// </summary>
internal sealed class ProcessJob : IDisposable
{
    private const int JobObjectExtendedLimitInformation = 9;
    private const uint JobObjectLimitKillOnJobClose = 0x00002000;
    private const uint SemFailCriticalErrors = 0x0001;
    private const uint SemNoGpFaultErrorBox = 0x0002;

    [StructLayout(LayoutKind.Sequential)]
    private struct JobObjectBasicLimitInformation
    {
        public long PerProcessUserTimeLimit;
        public long PerJobUserTimeLimit;
        public uint LimitFlags;
        public UIntPtr MinimumWorkingSetSize;
        public UIntPtr MaximumWorkingSetSize;
        public uint ActiveProcessLimit;
        public UIntPtr Affinity;
        public uint PriorityClass;
        public uint SchedulingClass;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IoCounters
    {
        public ulong ReadOperationCount;
        public ulong WriteOperationCount;
        public ulong OtherOperationCount;
        public ulong ReadTransferCount;
        public ulong WriteTransferCount;
        public ulong OtherTransferCount;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct JobObjectExtendedLimitInformationData
    {
        public JobObjectBasicLimitInformation BasicLimitInformation;
        public IoCounters IoInfo;
        public UIntPtr ProcessMemoryLimit;
        public UIntPtr JobMemoryLimit;
        public UIntPtr PeakProcessMemoryUsed;
        public UIntPtr PeakJobMemoryUsed;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateJobObject(IntPtr attributes, string? name);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetInformationJobObject(IntPtr job, int infoClass, ref JobObjectExtendedLimitInformationData info, uint length);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr handle);

    [DllImport("kernel32.dll")]
    private static extern uint SetErrorMode(uint mode);

    private IntPtr _handle;

    public ProcessJob()
    {
        // Child processes inherit this: a crashing AirPlay engine exits instead of waiting on
        // a hidden Windows error report that keeps it (and the install folder) busy.
        SetErrorMode(SemFailCriticalErrors | SemNoGpFaultErrorBox);

        _handle = CreateJobObject(IntPtr.Zero, null);
        if (_handle == IntPtr.Zero)
        {
            Log.Warn($"Could not create job object (error {Marshal.GetLastWin32Error()})");
            return;
        }

        var info = new JobObjectExtendedLimitInformationData
        {
            BasicLimitInformation = { LimitFlags = JobObjectLimitKillOnJobClose },
        };

        if (!SetInformationJobObject(_handle, JobObjectExtendedLimitInformation, ref info,
                (uint)Marshal.SizeOf<JobObjectExtendedLimitInformationData>()))
        {
            Log.Warn($"Could not configure job object (error {Marshal.GetLastWin32Error()})");
        }
    }

    /// <summary>Adds a started process to the job. Processes it starts later join automatically.</summary>
    public void Add(Process process)
    {
        if (_handle == IntPtr.Zero)
        {
            return;
        }

        try
        {
            if (!AssignProcessToJobObject(_handle, process.Handle))
            {
                Log.Warn($"Could not add process {process.Id} to job (error {Marshal.GetLastWin32Error()})");
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"Could not add process to job: {ex.Message}");
        }
    }

    /// <summary>Closing the job closes every process in it.</summary>
    public void Dispose()
    {
        if (_handle != IntPtr.Zero)
        {
            CloseHandle(_handle);
            _handle = IntPtr.Zero;
        }
    }
}
