namespace HardwareMonitor.Core;

public record SystemSound(int Percent, bool Muted);
public record DiscordVoice(bool Mute, bool Deaf);
public record QuickState(SystemSound? System, DiscordVoice? Discord);

public interface ISystemSound
{
    SystemSound? Read();
    bool SetVolume(int percent);
    bool SetMute(bool muted);
}

public interface IDiscordVoice
{
    DiscordVoice? Current { get; }
    Task<bool> SetAsync(bool microphone, bool muted, CancellationToken token);
}

public sealed class QuickControls(ISystemSound sound, IDiscordVoice discord)
{
    public QuickState Read() => new(sound.Read(), discord.Current);

    // Explicit states keep retransmitted commands idempotent.
    public Task<bool> ExecuteAsync(byte control, byte value, CancellationToken token) => control switch
    {
        (byte)'V' when value <= 100 => Task.FromResult(sound.SetVolume(value)),
        (byte)'S' when value <= 1 => Task.FromResult(sound.SetMute(value == 1)),
        (byte)'M' or (byte)'D' when value <= 1 && discord.Current != null =>
            discord.SetAsync(control == 'M', value == 1, token),
        _ => Task.FromResult(false)
    };
}
