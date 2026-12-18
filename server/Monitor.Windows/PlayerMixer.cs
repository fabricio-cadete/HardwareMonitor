using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using HardwareMonitor.Core;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;

namespace HardwareMonitor.Windows;

// Only a verified, unambiguous WASAPI session may be changed. Never use endpoint volume.
internal sealed class PlayerMixer
{
    private string? lastInstance;
    private int revision;

    public PlaybackVolume? Read(string source) => Access(source, null);

    public bool Set(string source, PlaybackVolume request) =>
        request.Percent is >= 0 and <= 100 && Access(source, request) != null;

    private PlaybackVolume? Access(string source, PlaybackVolume? change)
    {
        if (string.IsNullOrWhiteSpace(source)) return null;
        var matches = new List<AudioSessionControl>();
        try
        {
            using var enumerator = new MMDeviceEnumerator();
            foreach (var endpoint in enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
            {
                using (endpoint)
                {
                    var manager = endpoint.AudioSessionManager;
                    try
                    {
                        var sessions = manager.Sessions;
                        for (var i = 0; i < sessions.Count; i++)
                        {
                            var session = sessions[i];
                            try
                            {
                                if (session.State != AudioSessionState.AudioSessionStateExpired &&
                                    session.GetProcessID != 0 && Matches(source, (int)session.GetProcessID))
                                    matches.Add(session);
                            }
                            finally
                            {
                                if (!matches.Contains(session)) session.Dispose();
                            }
                        }
                    }
                    finally { manager.Dispose(); }
                }
            }

            var active = matches.Where(m => m.State == AudioSessionState.AudioSessionStateActive).ToList();
            var candidates = active.Count > 0 ? active : matches;
            if (candidates.Count != 1) return null;
            var target = candidates[0];
            var instance = source + "|" + target.GetSessionInstanceIdentifier;
            if (lastInstance != instance)
            {
                lastInstance = instance;
                revision++;
            }

            var volume = target.SimpleAudioVolume;
            if (change != null)
            {
                if (change.Session != revision) return null;
                volume.Volume = change.Percent / 100f;
            }
            return new(revision, (int)Math.Round(volume.Volume * 100));
        }
        catch (Exception ex) when (ex is COMException or InvalidOperationException or Win32Exception)
        {
            return null; // A device or player disconnected during enumeration.
        }
        finally
        {
            foreach (var match in matches) match.Dispose();
        }
    }

    private static bool Matches(string source, int pid)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            if (MatchesName(source, process.ProcessName)) return true;
            if (!source.Contains('!')) return false;
            var id = new StringBuilder(256);
            var size = id.Capacity;
            return GetApplicationUserModelId(process.Handle, ref size, id) == 0 &&
                string.Equals(source, id.ToString(), StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or Win32Exception)
        {
            return false;
        }
    }

    internal static bool MatchesName(string source, string process)
    {
        // Desktop browsers can register an AppUserModelID unrelated to their executable.
        var app = source.ToLowerInvariant() switch
        {
            "308046b0af4a39cb" or "ef14bbfb2eab934b" or "mozilla.firefox" => "firefox",
            "google.chrome" => "chrome",
            "microsoft.edge" => "msedge",
            "bravebrowser" => "brave",
            "spotifyab.spotifymusic_zpdnekdrzrea0!spotify" => "spotify",
            "videolan.vlc" => "vlc",
            _ when source.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) => Path.GetFileNameWithoutExtension(source),
            _ => source
        };
        return string.Equals(process, app, StringComparison.OrdinalIgnoreCase);
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int GetApplicationUserModelId(nint process, ref int length, StringBuilder id);
}
