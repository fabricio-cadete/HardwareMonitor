using HardwareMonitor.Core;
using NAudio.CoreAudioApi;
using System.Runtime.InteropServices;

namespace HardwareMonitor.Windows;

public sealed class WindowsSound : ISystemSound
{
    public SystemSound? Read() => WithOutput<SystemSound?>(output =>
        new((int)Math.Round(output.MasterVolumeLevelScalar * 100), output.Mute), null);

    public bool SetVolume(int percent) => percent is >= 0 and <= 100 && WithOutput(output =>
    {
        output.MasterVolumeLevelScalar = percent / 100f;
        return true;
    }, false);

    public bool SetMute(bool muted) => WithOutput(output =>
    {
        output.Mute = muted;
        return true;
    }, false);

    private static T WithOutput<T>(Func<AudioEndpointVolume, T> action, T fallback)
    {
        try
        {
            using var enumerator = new MMDeviceEnumerator();
            using var endpoint = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            return action(endpoint.AudioEndpointVolume);
        }
        catch (Exception ex) when (ex is COMException or InvalidOperationException)
        {
            return fallback;
        }
    }
}
