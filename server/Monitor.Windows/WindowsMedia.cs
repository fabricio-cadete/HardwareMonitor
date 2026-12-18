using HardwareMonitor.Core;
using Windows.Media.Control;

namespace HardwareMonitor.Windows;

public sealed class WindowsMedia : IMediaSession
{
    private GlobalSystemMediaTransportControlsSessionManager? manager;
    private readonly PlayerMixer mixer = new();

    private async Task<T> WithSession<T>(Func<GlobalSystemMediaTransportControlsSession, CancellationToken, Task<T>> run,
        T fallback, CancellationToken token)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromMilliseconds(800));
        try
        {
            manager ??= await GlobalSystemMediaTransportControlsSessionManager.RequestAsync().AsTask(timeout.Token);
            var session = manager.GetCurrentSession();
            return session is null ? fallback : await run(session, timeout.Token);
        }
        catch (Exception) when (!token.IsCancellationRequested)
        {
            // WinRT can fail when a player closes or access is denied.
            manager = null;
            return fallback;
        }
    }

    public Task<Media?> ReadAsync(CancellationToken token) =>
        WithSession<Media?>(async (session, ct) =>
        {
            var info = session.GetPlaybackInfo();
            var controls = info.Controls;
            var properties = await session.TryGetMediaPropertiesAsync().AsTask(ct);
            var playing = info.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
            return new(Trim(properties.Title), Trim(properties.Artist), playing,
                controls.IsPlayPauseToggleEnabled || (playing ? controls.IsPauseEnabled : controls.IsPlayEnabled),
                controls.IsPreviousEnabled, controls.IsNextEnabled, mixer.Read(session.SourceAppUserModelId));
        }, null, token);

    public Task<bool> SetVolumeAsync(PlaybackVolume volume, CancellationToken token) =>
        WithSession((session, _) => Task.FromResult(mixer.Set(session.SourceAppUserModelId, volume)), false, token);

    public Task<bool> ExecuteAsync(MediaAction action, CancellationToken token) =>
        WithSession((session, ct) =>
        {
            var info = session.GetPlaybackInfo();
            var operation = action switch
            {
                MediaAction.Previous => session.TrySkipPreviousAsync(),
                MediaAction.Next => session.TrySkipNextAsync(),
                MediaAction.Toggle when info.Controls.IsPlayPauseToggleEnabled => session.TryTogglePlayPauseAsync(),
                MediaAction.Toggle when info.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing
                    => session.TryPauseAsync(),
                MediaAction.Toggle => session.TryPlayAsync(),
                _ => throw new ArgumentOutOfRangeException(nameof(action))
            };
            return operation.AsTask(ct);
        }, false, token);

    private static string Trim(string? value) => value is null ? "" : value[..Math.Min(200, value.Length)];
}
