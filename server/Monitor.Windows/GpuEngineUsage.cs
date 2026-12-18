using Microsoft.Win32;
using System.Runtime.InteropServices;

namespace HardwareMonitor.Windows;

// Task Manager reports the busiest engine. Windows exposes one counter per process and engine.
internal sealed class GpuEngineUsage : IDisposable
{
    private const uint MoreData = 0x800007D2;
    private const uint FormatDouble = 0x200;
    private readonly Dictionary<int, double> totals = new();
    private readonly string? prefix;
    private readonly nint counter;
    private nint query;
    private nint buffer;
    private uint capacity;
    private bool primed;

    public GpuEngineUsage()
    {
        var luid = FindNvidiaAdapter();
        if (luid is null) return;
        prefix = $"luid_0x{luid.Value >> 32:X8}_0x{(uint)luid.Value:X8}_phys_0_eng_";
        if (PdhOpenQueryW(null, 0, out query) != 0) return;
        if (PdhAddEnglishCounterW(query, @"\GPU Engine(*)\Utilization Percentage", 0, out counter) != 0)
            Dispose();
    }

    private static ulong? FindNvidiaAdapter()
    {
        try
        {
            using var adapters = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\DirectX");
            if (adapters is null) return null;
            ulong? result = null;
            foreach (var name in adapters.GetSubKeyNames())
            {
                using var key = adapters.OpenSubKey(name);
                if (key?.GetValue("VendorId") is not 0x10de || key.GetValue("AdapterLuid") is not long id)
                    continue;
                // With multiple NVIDIA adapters we cannot safely identify NVML device zero here.
                if (result.HasValue && result != (ulong)id) return null;
                result = (ulong)id;
            }
            return result;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return null;
        }
    }

    public double? Read()
    {
        if (query == 0 || prefix == null) return null;
        if (PdhCollectQueryData(query) != 0)
        {
            primed = false;
            return null;
        }
        if (!primed)
        {
            primed = true;
            return null;
        }

        uint size = capacity;
        var status = PdhGetFormattedCounterArrayW(counter, FormatDouble, ref size, out var count, buffer);
        if (status == MoreData)
        {
            // When processes appear, query the new size with a zero-length buffer first.
            size = 0;
            if (PdhGetFormattedCounterArrayW(counter, FormatDouble, ref size, out _, 0) != MoreData ||
                size == 0 || size > 16 * 1024 * 1024) return null;
            buffer = buffer == 0 ? Marshal.AllocHGlobal((int)size) : Marshal.ReAllocHGlobal(buffer, (nint)size);
            capacity = size;
            status = PdhGetFormattedCounterArrayW(counter, FormatDouble, ref size, out count, buffer);
        }
        if (status != 0) return null;

        totals.Clear();
        var stride = Marshal.SizeOf<CounterItem>();
        for (var i = 0; i < count; i++)
        {
            var item = Marshal.PtrToStructure<CounterItem>(buffer + i * stride);
            if (item.Status > 1 || item.Name == 0) continue; // VALID_DATA or NEW_DATA only
            Add(totals, prefix, Marshal.PtrToStringUni(item.Name), item.Value);
        }
        return Peak(totals);
    }

    internal static void Add(Dictionary<int, double> totals, string prefix, ReadOnlySpan<char> name, double value)
    {
        if (!double.IsFinite(value) || value < 0) return;
        var start = name.IndexOf(prefix, StringComparison.OrdinalIgnoreCase);
        if (start < 0) return;
        var suffix = name[(start + prefix.Length)..];
        var end = suffix.IndexOf('_');
        if (end < 1 || !int.TryParse(suffix[..end], out var engine)) return;
        totals[engine] = totals.GetValueOrDefault(engine) + value;
    }

    internal static double? Peak(Dictionary<int, double> totals) =>
        totals.Count == 0 ? null : Math.Round(Math.Min(100, totals.Values.Max()), 1);

    public void Dispose()
    {
        if (query != 0) PdhCloseQuery(query);
        if (buffer != 0) Marshal.FreeHGlobal(buffer);
        query = buffer = 0;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct CounterItem
    {
        public nint Name;
        public uint Status;
        public double Value;
    }

    [DllImport("pdh.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint PdhOpenQueryW(string? source, nint userData, out nint query);
    [DllImport("pdh.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint PdhAddEnglishCounterW(nint query, string path, nint userData, out nint counter);
    [DllImport("pdh.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint PdhCollectQueryData(nint query);
    [DllImport("pdh.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint PdhGetFormattedCounterArrayW(nint counter, uint format, ref uint size,
        out uint count, nint buffer);
    [DllImport("pdh.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint PdhCloseQuery(nint query);
}
