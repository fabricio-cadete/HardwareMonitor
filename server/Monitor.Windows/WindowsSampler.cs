using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using HardwareMonitor.Core;

namespace HardwareMonitor.Windows;

public sealed class WindowsSampler : IHardwareSampler, IDisposable
{
    private readonly NvidiaSensor gpu = new();
    private readonly CpuSensor cpu = new();
    private CpuTimes? lastTimes;
    private Dictionary<string, Traffic>? lastTraffic;
    private long timestamp;

    public Hardware Sample()
    {
        var times = GetSystemTimes(out var idle, out var kernel, out var user)
            ? new CpuTimes(idle, kernel, user) : null;
        var usage = Rates.Cpu(lastTimes, times);
        lastTimes = times;

        var traffic = ReadTraffic();
        var now = Stopwatch.GetTimestamp();
        var rate = Rates.Network(lastTraffic, traffic, Stopwatch.GetElapsedTime(timestamp, now));
        (lastTraffic, timestamp) = (traffic, now);

        var status = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() };
        var memory = GlobalMemoryStatusEx(ref status)
            ? new Memory(status.Total - status.Available, status.Total) : null;
        var (temperature, watts) = cpu.Read();
        return new(new(usage, temperature, watts), memory, gpu.Read(), rate);
    }

    private static Dictionary<string, Traffic> ReadTraffic()
    {
        var result = new Dictionary<string, Traffic>();
        try
        {
            foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (adapter.OperationalStatus != OperationalStatus.Up ||
                    adapter.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel)
                    continue;

                try
                {
                    var counters = adapter.GetIPStatistics();
                    result[adapter.Id] = new(counters.BytesReceived, counters.BytesSent);
                }
                catch (NetworkInformationException) { } // Adapter removed during enumeration.
            }
        }
        catch (NetworkInformationException) { }
        return result;
    }

    public void Dispose() => gpu.Dispose();

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatus
    {
        public uint Length, Load;
        public long Total, Available, TotalPageFile, AvailablePageFile, TotalVirtual, AvailableVirtual, Extended;
    }

    [DllImport("kernel32.dll")]
    private static extern bool GetSystemTimes(out ulong idle, out ulong kernel, out ulong user);

    [DllImport("kernel32.dll")]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);
}
