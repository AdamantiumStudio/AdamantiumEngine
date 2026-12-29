using System.Runtime.InteropServices;

namespace Adamantium.Engine.MetalTests.Pad;

/// <summary>The process of the application, as the system knows it: .NET does not tell on iOS when it began.</summary>
internal static class RunningProcess
{
    private const int KernelInformation = 1;
    private const int Processes = 14;
    private const int ProcessById = 1;
    private const int SizeOfInformation = 648;
    private const int ThreadWorkClock = 16;

    /// <summary>How long ago the system began the process, before anything of .NET ran.</summary>
    public static TimeSpan MeasureAge()
    {
        int[] name = [KernelInformation, Processes, ProcessById, Environment.ProcessId];
        var information = new byte[SizeOfInformation];
        nint size = SizeOfInformation;
        if (ReadSystem(name, (uint)name.Length, information, ref size, 0, 0) != 0)
        {
            throw new InvalidOperationException($"sysctl failed: {Marshal.GetLastPInvokeError()}");
        }

        // The information opens with the time of the start: seconds, then microseconds.
        var seconds = BitConverter.ToInt64(information, 0);
        var microseconds = BitConverter.ToInt32(information, sizeof(long));
        return DateTimeOffset.UtcNow - DateTimeOffset.FromUnixTimeSeconds(seconds).AddMicroseconds(microseconds);
    }

    /// <summary>How long this thread has worked so far, its waiting left out.</summary>
    public static TimeSpan MeasureWorkOfThread() => TimeSpan.FromMicroseconds(ReadClock(ThreadWorkClock) / 1000.0);

    [DllImport("libc", EntryPoint = "clock_gettime_nsec_np")]
    private static extern ulong ReadClock(int clock);

    [DllImport("libc", EntryPoint = "sysctl", SetLastError = true)]
    private static extern int ReadSystem(int[] name, uint length, byte[] information, ref nint size, nint value,
        nint sizeOfValue);
}
