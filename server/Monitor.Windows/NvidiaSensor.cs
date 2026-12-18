using System.Runtime.InteropServices;
using HardwareMonitor.Core;

namespace HardwareMonitor.Windows;

// Use only the driver already installed in System32. Each metric may be unsupported.
internal sealed class NvidiaSensor : IDisposable
{
    private const string Library = "nvml.dll";
    private bool initialized;
    private nint device;
    private readonly GpuEngineUsage engines = new();

    public NvidiaSensor()
    {
        try
        {
            initialized = nvmlInit_v2() == 0;
            if (initialized && nvmlDeviceGetHandleByIndex_v2(0, out var handle) == 0)
                device = handle;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException) { }
    }

    public Gpu? Read()
    {
        if (device == 0) return null;
        try
        {
            return new(
                engines.Read() ?? LegacyUsage(),
                nvmlDeviceGetTemperature(device, 0, out var temperature) == 0 ? temperature : null,
                nvmlDeviceGetPowerUsage(device, out var power) == 0 ? power / 1000d : null);
        }
        catch (EntryPointNotFoundException) { return null; }
    }

    private double? LegacyUsage() =>
        nvmlDeviceGetUtilizationRates(device, out var load) == 0 ? load.Gpu : null;

    public void Dispose()
    {
        engines.Dispose();
        if (initialized) nvmlShutdown();
        initialized = false;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Utilization { public uint Gpu, Memory; }

    [DllImport(Library), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int nvmlInit_v2();
    [DllImport(Library), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int nvmlShutdown();
    [DllImport(Library), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int nvmlDeviceGetHandleByIndex_v2(uint index, out nint device);
    [DllImport(Library), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int nvmlDeviceGetUtilizationRates(nint device, out Utilization utilization);
    [DllImport(Library), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int nvmlDeviceGetTemperature(nint device, uint sensor, out uint temperature);
    [DllImport(Library), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int nvmlDeviceGetPowerUsage(nint device, out uint milliwatts);
}
