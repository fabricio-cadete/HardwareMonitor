using System.Management;
using System.Runtime.InteropServices;

namespace HardwareMonitor.Windows;

// Read an existing LibreHardwareMonitor provider. Do not install or load a kernel driver.
internal sealed class CpuSensor
{
    private long nextRead;
    private (double? Temperature, double? Watts) last;

    public (double? Temperature, double? Watts) Read()
    {
        if (Environment.TickCount64 < nextRead) return last;
        nextRead = Environment.TickCount64 + 3000;
        double? temperature = null, power = null;
        try
        {
            using var query = new ManagementObjectSearcher(@"root\LibreHardwareMonitor",
                "SELECT Parent, Name, SensorType, Value FROM Sensor WHERE SensorType='Temperature' OR SensorType='Power'");
            query.Options.Timeout = TimeSpan.FromSeconds(1);
            using var sensors = query.Get();
            foreach (ManagementBaseObject sensor in sensors)
            {
                using (sensor)
                {
                    if (sensor["Parent"] is not string parent || !parent.Contains("cpu/", StringComparison.OrdinalIgnoreCase)
                        || sensor["Value"] is not float value || !float.IsFinite(value)) continue;
                    var name = sensor["Name"] as string;
                    if (sensor["SensorType"] as string == "Temperature" &&
                        name is "CPU Package" or "Core (Tctl/Tdie)" or "CPU Core" or "Core Max")
                    {
                        if (temperature is null || name == "CPU Package") temperature = value;
                    }
                    if (sensor["SensorType"] as string == "Power" && name == "CPU Package") power = value;
                }
            }
        }
        catch (Exception ex) when (ex is ManagementException or COMException or UnauthorizedAccessException)
        {
            nextRead = Environment.TickCount64 + 60000;
        }
        return last = (temperature, power);
    }
}
