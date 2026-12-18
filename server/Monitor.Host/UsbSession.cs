using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using HardwareMonitor.Core;

namespace HardwareMonitor.Host;

public sealed class UsbSession(IHardwareSampler hardware, IMediaSession media, QuickControls? controls = null)
{
    public static async Task<bool> AuthenticateAsync(Stream stream, string pin, CancellationToken token)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(4));
        var request = new byte[9];
        await stream.ReadExactlyAsync(request, deadline.Token);
        if (CryptographicOperations.FixedTimeEquals(request, Encoding.ASCII.GetBytes(pin + "\n")))
            return true;
        await stream.WriteAsync("denied\n"u8.ToArray(), deadline.Token);
        return false;
    }

    public async Task RunAsync(Stream stream, CancellationToken token)
    {
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(token);
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
        var buffer = new byte[1];
        var read = stream.ReadAsync(buffer.AsMemory(), lifetime.Token).AsTask();
        bool? result = null;
        try
        {
            while (!token.IsCancellationRequested)
            {
                var frame = new Snapshot(hardware.Sample(), await media.ReadAsync(token), result, controls?.Read());
                var json = JsonSerializer.Serialize(frame, JsonSerializerOptions.Web);
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
                timeout.CancelAfter(TimeSpan.FromSeconds(3));
                await stream.WriteAsync(Encoding.UTF8.GetBytes(json + "\n"), timeout.Token);
                result = null;

                // Process at most one action per tick, without delaying an incoming button press.
                var tick = timer.WaitForNextTickAsync(token).AsTask();
                if (await Task.WhenAny(read, tick) == read)
                {
                    if (await read == 0) return;
                    if (buffer[0] == 'V')
                    {
                        var payload = new byte[5];
                        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
                        deadline.CancelAfter(TimeSpan.FromSeconds(2));
                        await stream.ReadExactlyAsync(payload, deadline.Token);
                        if (payload[4] > 100) return;
                        var volume = new PlaybackVolume(BinaryPrimitives.ReadInt32BigEndian(payload), payload[4]);
                        result = await media.SetVolumeAsync(volume, token);
                    }
                    else if (Parse(buffer[0]) is { } action)
                        result = await media.ExecuteAsync(action, token);
                    else if (controls is not null && buffer[0] == 'Q')
                    {
                        var payload = new byte[2];
                        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
                        deadline.CancelAfter(TimeSpan.FromSeconds(2));
                        await stream.ReadExactlyAsync(payload, deadline.Token);
                        result = await controls.ExecuteAsync(payload[0], payload[1], deadline.Token);
                    }
                    else return;
                    read = stream.ReadAsync(buffer.AsMemory(), lifetime.Token).AsTask();
                }
                if (!await tick) return;
            }
        }
        finally
        {
            await lifetime.CancelAsync();
        }
    }

    public static MediaAction? Parse(byte command) => command switch
    {
        (byte)'P' => MediaAction.Previous,
        (byte)'T' => MediaAction.Toggle,
        (byte)'N' => MediaAction.Next,
        _ => null
    };
}
