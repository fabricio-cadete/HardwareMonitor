using System.Text;
using System.Text.Json;
using HardwareMonitor.Core;
using HardwareMonitor.Host;
using Xunit;

namespace HardwareMonitor.Tests;

public class Tests
{
    [Fact]
    public void KernelIncludesIdle()
    {
        var initial = new CpuTimes(100, 120, 50);
        Assert.Equal(70d, Rates.Cpu(initial, new(130, 180, 90)));
        Assert.Null(Rates.Cpu(initial, initial));
        Assert.Null(Rates.Cpu(null, initial));
        Assert.Null(Rates.Cpu(initial, new(0, 1, 2)));
    }

    [Fact]
    public void InterfacesAddedRemovedOrResetDoNotSpike()
    {
        Dictionary<string, Traffic> before = new()
        {
            ["wifi"] = new(100, 20), ["lan"] = new(50, 45), ["gone"] = new(6000, 9000)
        };
        Dictionary<string, Traffic> after = new()
        {
            ["wifi"] = new(1100, 520), ["lan"] = new(0, 5), ["new"] = new(80000, 10000)
        };
        Assert.Equal(new NetworkRate(500, 250), Rates.Network(before, after, TimeSpan.FromSeconds(2)));
        Assert.Null(Rates.Network(null, after, TimeSpan.FromSeconds(2)));
        Assert.Null(Rates.Network(before, after, TimeSpan.Zero));
    }

    [Theory]
    [InlineData("01234567\n", true)]
    [InlineData("01234567T", false)]
    [InlineData("11234567\n", false)]
    public async Task RequiresExactCodeBeforeSampling(string input, bool expected)
    {
        using var stream = new MemoryStream();
        stream.Write(Encoding.ASCII.GetBytes(input));
        stream.Position = 0;
        Assert.Equal(expected, await UsbSession.AuthenticateAsync(stream, "01234567", default));
        if (!expected) Assert.EndsWith("denied\n", Encoding.ASCII.GetString(stream.ToArray()));
    }

    [Fact]
    public async Task PartialCodeIsRejected()
    {
        using var stream = new MemoryStream("123"u8.ToArray());
        await Assert.ThrowsAsync<EndOfStreamException>(() =>
            UsbSession.AuthenticateAsync(stream, "12345678", default));
    }

    [Fact]
    public void OnlyKnownButtonsAreAccepted()
    {
        var allowed = Enumerable.Range(0, 256).Select(x => UsbSession.Parse((byte)x))
            .Where(x => x.HasValue).ToArray();
        Assert.Equal([MediaAction.Next, MediaAction.Previous, MediaAction.Toggle], allowed);
    }

    [Fact]
    public void FrameIsOneLineEvenWithMultilineTitle()
    {
        var frame = new Snapshot(new(new(12.5, null, null), null, null, new(100, 5)),
            new("á\nb", "", true, true, true, false), null);
        var json = JsonSerializer.Serialize(frame, JsonSerializerOptions.Web);
        Assert.DoesNotContain('\n', json);
        using var parsed = JsonDocument.Parse(json);
        Assert.Equal(100, parsed.RootElement.GetProperty("hardware").GetProperty("network")
            .GetProperty("downloadBps").GetInt32());
        Assert.Equal(frame, JsonSerializer.Deserialize<Snapshot>(json, JsonSerializerOptions.Web));
    }
}
