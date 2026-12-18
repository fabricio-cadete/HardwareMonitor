using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using HardwareMonitor.Core;
using HardwareMonitor.Host;
using Xunit;

namespace HardwareMonitor.Tests;

public class SessionTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(34)]
    [InlineData(100)]
    [InlineData(101)]
    [InlineData(255)]
    public async Task VolumePacketIsBoundedAndCarriesSession(int percent)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        var token = timeout.Token;
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        using var tablet = new TcpClient();
        await tablet.ConnectAsync((IPEndPoint)listener.LocalEndpoint, token);
        using var pc = await listener.AcceptTcpClientAsync(token);
        var stream = tablet.GetStream();
        using var reader = new StreamReader(stream);
        var devices = new FakeDevices();
        var running = new UsbSession(devices, devices).RunAsync(pc.GetStream(), token);
        await reader.ReadLineAsync(token);
        await stream.WriteAsync(new byte[] { (byte)'V', 1, 2 }, token);
        await stream.WriteAsync(new byte[] { 3, 4, (byte)percent }, token);
        if (percent <= 100)
        {
            var reply = await reader.ReadLineAsync(token);
            Assert.True(JsonSerializer.Deserialize<Snapshot>(reply!, JsonSerializerOptions.Web)!.CommandOk);
            Assert.Equal(new PlaybackVolume(0x01020304, percent), devices.Volume);
            await stream.WriteAsync("?"u8.ToArray(), token);
        }
        await running.WaitAsync(token);
        if (percent > 100) Assert.Null(devices.Volume);
        Assert.Equal(0, devices.Actions);
    }

    [Theory]
    [InlineData("P", MediaAction.Previous)]
    [InlineData("T", MediaAction.Toggle)]
    [InlineData("N", MediaAction.Next)]
    public async Task ButtonReachesPlayerAndResponseReachesTablet(string button, MediaAction expected)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        var token = timeout.Token;
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        using var tablet = new TcpClient();
        await tablet.ConnectAsync((IPEndPoint)listener.LocalEndpoint, token);
        using var pc = await listener.AcceptTcpClientAsync(token);
        var stream = tablet.GetStream();
        using var reader = new StreamReader(stream);
        var devices = new FakeDevices();
        var session = new UsbSession(devices, devices);
        var running = session.RunAsync(pc.GetStream(), token);

        var first = await reader.ReadLineAsync(token);
        Assert.Null(JsonSerializer.Deserialize<Snapshot>(first!, JsonSerializerOptions.Web)!.CommandOk);
        await stream.WriteAsync(new byte[] { (byte)button[0] }, token);
        var reply = await reader.ReadLineAsync(token);
        Assert.True(JsonSerializer.Deserialize<Snapshot>(reply!, JsonSerializerOptions.Web)!.CommandOk);
        Assert.Equal(expected, devices.LastAction);
        await stream.WriteAsync("?"u8.ToArray(), token);
        await running.WaitAsync(token);
        Assert.Equal(1, devices.Actions);
    }

    private sealed class FakeDevices : IHardwareSampler, IMediaSession
    {
        public MediaAction? LastAction { get; private set; }
        public int Actions { get; private set; }
        public PlaybackVolume? Volume { get; private set; }
        public Task<bool> SetVolumeAsync(PlaybackVolume volume, CancellationToken token)
        {
            Volume = volume;
            return Task.FromResult(true);
        }
        public Hardware Sample() => new(new(42, null, null), null, null, null);
        public Task<Media?> ReadAsync(CancellationToken token) => Task.FromResult<Media?>(null);
        public Task<bool> ExecuteAsync(MediaAction action, CancellationToken token)
        {
            LastAction = action;
            Actions++;
            return Task.FromResult(true);
        }
    }
}
