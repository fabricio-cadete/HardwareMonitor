using System.Buffers.Binary;
using System.IO.Pipes;
using System.Text.Json;
using HardwareMonitor.Core;
using HardwareMonitor.Host;
using Xunit;

namespace HardwareMonitor.Tests;

public class ControlsTests
{
    private sealed class Fake : IDiscordVoice, ISystemSound
    {
        public DiscordVoice? Current { get; set; } = new(false, false);
        private SystemSound sound = new(35, false);
        public SystemSound Read() => sound;
        public bool SetMute(bool muted) { sound = sound with { Muted = muted }; return true; }
        public bool SetVolume(int percent) { sound = sound with { Percent = percent }; return true; }
        public Task<bool> SetAsync(bool microphone, bool muted, CancellationToken token)
        {
            Current = microphone ? Current! with { Mute = muted } : Current! with { Deaf = muted };
            return Task.FromResult(true);
        }
    }

    [Fact]
    public async Task ControlsAreIndependentAndExplicit()
    {
        var fake = new Fake();
        var controls = new QuickControls(fake, fake);
        foreach (var c in "MMSV") Assert.True(await controls.ExecuteAsync((byte)c, 1, default));
        Assert.Equal(new QuickState(new(1, true), new(true, false)), controls.Read());
        Assert.True(await controls.ExecuteAsync((byte)'D', 1, default));
        Assert.True(await controls.ExecuteAsync((byte)'V', 100, default));
        Assert.Equal(new QuickState(new(100, true), new(true, true)), controls.Read());
    }

    [Fact]
    public async Task UnavailableDiscordAndInvalidCommandsDoNotChangeSystem()
    {
        var fake = new Fake { Current = null };
        var controls = new QuickControls(fake, fake);
        foreach (var c in "DM?") Assert.False(await controls.ExecuteAsync((byte)c, 1, default));
        Assert.False(await controls.ExecuteAsync((byte)'S', 2, default));
        Assert.False(await controls.ExecuteAsync((byte)'V', 101, default));
        Assert.Equal(new QuickState(new(35, false), null), controls.Read());
    }

    [Fact]
    public async Task RpcHandlesDiscordPingAndMatchesNonceBeforeReadingVoice()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var token = timeout.Token;
        var name = Guid.NewGuid().ToString();
        using var server = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
        using var pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
        var wait = server.WaitForConnectionAsync(token);
        await pipe.ConnectAsync(token);
        await wait;
        using var client = new DiscordRpc(pipe);

        async Task<byte[]> Receive(int op)
        {
            var header = new byte[8];
            await server.ReadExactlyAsync(header, token);
            Assert.Equal(op, BinaryPrimitives.ReadInt32LittleEndian(header));
            var data = new byte[BinaryPrimitives.ReadInt32LittleEndian(header.AsSpan(4))];
            await server.ReadExactlyAsync(data, token);
            return data;
        }
        async Task Reply(int op, object data)
        {
            var bytes = JsonSerializer.SerializeToUtf8Bytes(data);
            var header = new byte[8];
            BinaryPrimitives.WriteInt32LittleEndian(header, op);
            BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(4), bytes.Length);
            await server.WriteAsync(header, token);
            await server.WriteAsync(bytes, token);
        }

        var call = client.CallAsync("SET_VOICE_SETTINGS", new { mute = true }, token);
        var request = JsonSerializer.Deserialize<JsonElement>(await Receive(1));
        Assert.True(request.GetProperty("args").GetProperty("mute").GetBoolean());
        Assert.False(request.GetProperty("args").TryGetProperty("deaf", out _));
        await Reply(3, new { ping = 1 });
        Assert.Equal(JsonSerializer.SerializeToUtf8Bytes(new { ping = 1 }), await Receive(4));
        await Reply(1, new { nonce = "other" });
        await Reply(1, new
        {
            nonce = request.GetProperty("nonce").GetString(),
            cmd = "SET_VOICE_SETTINGS", data = new { mute = true, deaf = false }
        });
        Assert.Equal(new DiscordVoice(true, false), DiscordVoiceClient.ParseVoice(await call));
    }
}
