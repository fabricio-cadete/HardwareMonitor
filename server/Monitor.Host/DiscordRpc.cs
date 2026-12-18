using System.Buffers.Binary;
using System.IO.Pipes;
using System.Text.Json;

namespace HardwareMonitor.Host;

// Local Discord IPC v1. Each JSON frame has a little-endian opcode and length.
internal sealed class DiscordRpc(Stream pipe) : IDisposable
{
    public static async Task<DiscordRpc> OpenAsync(string clientId, CancellationToken token)
    {
        for (int i = 0; i < 10; i++)
        {
            var pipe = new NamedPipeClientStream(".", $"discord-ipc-{i}", PipeDirection.InOut,
                PipeOptions.Asynchronous, System.Security.Principal.TokenImpersonationLevel.Identification);
            try
            {
                await pipe.ConnectAsync(120, token);
            }
            catch (TimeoutException) { pipe.Dispose(); continue; }
            catch { pipe.Dispose(); throw; }
            var rpc = new DiscordRpc(pipe);
            try
            {
                await rpc.SendAsync(0, JsonSerializer.SerializeToUtf8Bytes(new { v = 1, client_id = clientId }), token);
                var ready = await rpc.ReadAsync(token);
                if (ready.GetProperty("evt").GetString() != "READY") throw new IOException("Discord IPC");
                return rpc;
            }
            catch { rpc.Dispose(); throw; }
        }
        throw new IOException("Discord indisponível.");
    }

    public async Task<JsonElement> CallAsync(string cmd, object args, CancellationToken token)
    {
        var nonce = Guid.NewGuid().ToString();
        await SendAsync(1, JsonSerializer.SerializeToUtf8Bytes(new { cmd, args, nonce }), token);
        while (true)
        {
            var frame = await ReadAsync(token);
            if (!frame.TryGetProperty("nonce", out var id) || id.GetString() != nonce) continue;
            if (frame.GetProperty("cmd").GetString() != cmd ||
                (frame.TryGetProperty("evt", out var ev) && ev.GetString() == "ERROR"))
                throw new IOException("Discord recusou o comando.");
            return frame.GetProperty("data");
        }
    }

    private async Task SendAsync(int op, byte[] data, CancellationToken token)
    {
        var frame = new byte[8 + data.Length];
        BinaryPrimitives.WriteInt32LittleEndian(frame, op);
        BinaryPrimitives.WriteInt32LittleEndian(frame.AsSpan(4), data.Length);
        data.CopyTo(frame, 8);
        await pipe.WriteAsync(frame, token);
    }

    private async Task<JsonElement> ReadAsync(CancellationToken token)
    {
        var header = new byte[8];
        while (true)
        {
            await pipe.ReadExactlyAsync(header, token);
            var op = BinaryPrimitives.ReadInt32LittleEndian(header);
            var size = BinaryPrimitives.ReadInt32LittleEndian(header.AsSpan(4));
            if (size is < 0 or > 1048576 || op is not (1 or 3 or 4)) throw new IOException("Discord IPC");
            var data = new byte[size];
            await pipe.ReadExactlyAsync(data, token);
            if (op == 3) await SendAsync(4, data, token);
            if (op == 1) return JsonSerializer.Deserialize<JsonElement>(data);
        }
    }

    public void Dispose() => pipe.Dispose();
}
