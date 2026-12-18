using HardwareMonitor.Windows;
using Xunit;

namespace HardwareMonitor.Tests;

public class GpuEngineTests
{
    private const string Prefix = "luid_0x00000000_0x0000ACB1_phys_0_eng_";

    [Fact]
    public void BusiestEngineSumsProcessesButNeverCombinesSeparateEngines()
    {
        Dictionary<int, double> totals = new();
        GpuEngineUsage.Add(totals, Prefix, $"pid_1_{Prefix}0_engtype_3D", 3);
        GpuEngineUsage.Add(totals, Prefix, $"pid_1_{Prefix}2_engtype_VideoDecode", 20.5);
        GpuEngineUsage.Add(totals, Prefix, $"pid_2_{Prefix}2_engtype_VideoDecode", 5.5);
        GpuEngineUsage.Add(totals, Prefix, $"pid_3_{Prefix}12_engtype_VideoDecode", 12);
        GpuEngineUsage.Add(totals, Prefix, "pid_1_luid_0x00000000_0x0000DC2F_phys_0_eng_2_engtype_3D", 94);
        Assert.Equal(26d, GpuEngineUsage.Peak(totals));
        GpuEngineUsage.Add(totals, Prefix, $"pid_4_{Prefix}0_engtype_3D", 82);
        Assert.Equal(85d, GpuEngineUsage.Peak(totals));
    }

    [Fact]
    public void IdleDiffersFromMissingAndValuesStayInRange()
    {
        Dictionary<int, double> totals = new();
        var name = $"pid_1_{Prefix}1_engtype_Copy";
        GpuEngineUsage.Add(totals, Prefix, name, double.NaN);
        GpuEngineUsage.Add(totals, Prefix, name, -1);
        GpuEngineUsage.Add(totals, Prefix, "_Total", 20);
        Assert.Null(GpuEngineUsage.Peak(totals));
        GpuEngineUsage.Add(totals, Prefix, name, 0);
        Assert.Equal(0d, GpuEngineUsage.Peak(totals));
        GpuEngineUsage.Add(totals, Prefix, name, 100.4);
        Assert.Equal(100d, GpuEngineUsage.Peak(totals));
    }
}
