namespace HardwareMonitor.Core;

public record CpuTimes(ulong Idle, ulong Kernel, ulong User);
public record Traffic(long Received, long Sent);
public record NetworkRate(long DownloadBps, long UploadBps);
public record Memory(long UsedBytes, long TotalBytes);
public record Gpu(double? Usage, double? TemperatureC, double? Watts);
public record Processor(double? Usage, double? TemperatureC, double? Watts);
public record Hardware(Processor Cpu, Memory? Ram, Gpu? Gpu, NetworkRate? Network);
public record PlaybackVolume(int Session, int Percent);
public record Media(string Title, string Artist, bool Playing, bool CanToggle, bool CanPrevious, bool CanNext,
    PlaybackVolume? Volume = null);
public record Snapshot(Hardware Hardware, Media? Media, bool? CommandOk, QuickState? Controls = null);
public enum MediaAction { Previous, Toggle, Next }

public interface IHardwareSampler
{
    Hardware Sample();
}

public interface IMediaSession
{
    Task<Media?> ReadAsync(CancellationToken token);
    Task<bool> ExecuteAsync(MediaAction action, CancellationToken token);
    Task<bool> SetVolumeAsync(PlaybackVolume volume, CancellationToken token);
}

public static class Rates
{
    public static double? Cpu(CpuTimes? previous, CpuTimes? current)
    {
        if (previous is null || current is null || current.Idle < previous.Idle ||
            current.Kernel < previous.Kernel || current.User < previous.User) return null;

        // Windows includes idle time in kernel time.
        var total = (current.Kernel - previous.Kernel) + (current.User - previous.User);
        var idle = current.Idle - previous.Idle;
        return total == 0 || idle > total ? null : Math.Round(100.0 * (total - idle) / total, 1);
    }

    public static NetworkRate? Network(
        IReadOnlyDictionary<string, Traffic>? previous,
        IReadOnlyDictionary<string, Traffic> current, TimeSpan elapsed)
    {
        if (previous is null || elapsed <= TimeSpan.Zero) return null;
        long received = 0, sent = 0;
        var comparable = false;
        foreach (var (id, now) in current)
        {
            if (!previous.TryGetValue(id, out var before) ||
                now.Received < before.Received || now.Sent < before.Sent) continue;
            comparable = true;
            received += now.Received - before.Received;
            sent += now.Sent - before.Sent;
        }
        return comparable
            ? new((long)(received / elapsed.TotalSeconds), (long)(sent / elapsed.TotalSeconds))
            : null;
    }
}
