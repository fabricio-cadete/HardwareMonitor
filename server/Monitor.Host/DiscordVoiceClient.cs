using HardwareMonitor.Core;
using Microsoft.Win32;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace HardwareMonitor.Host;

internal sealed class DiscordVoiceClient : IDiscordVoice, IDisposable
{
    private const string Key = @"Software\HardwareMonitor";
    private readonly SemaphoreSlim gate = new(1);
    private readonly HttpClient http = new(new HttpClientHandler { AllowAutoRedirect = false });
    private DiscordRpc? rpc;
    private volatile DiscordVoice? current;
    private long nextAttempt;
    private string? accessToken;
    private byte[]? protectedRefresh;
    public string ClientId { get; private set; }
    public DiscordVoice? Current => current;
    public bool HasCredentials => protectedRefresh != null || accessToken != null;

    public DiscordVoiceClient()
    {
        using var key = Registry.CurrentUser.OpenSubKey(Key);
        ClientId = key?.GetValue("ClientId") as string ?? "";
        protectedRefresh = key?.GetValue("DiscordRefresh") as byte[];
    }

    public Task<bool> ConnectAsync(string id, CancellationToken token) =>
        GuardAsync(async ct =>
        {
            ResetPipe();
            ClientId = id;
            accessToken = null;
            protectedRefresh = null;
            rpc = await DiscordRpc.OpenAsync(id, ct);
            var verifier = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            var challenge = Convert.ToBase64String(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)))
                .TrimEnd('=').Replace('+', '-').Replace('/', '_');
            var auth = await rpc.CallAsync("AUTHORIZE", new
            {
                client_id = id, scopes = new[] { "rpc", "rpc.voice.read", "rpc.voice.write" },
                code_challenge = challenge, code_challenge_method = "S256"
            }, ct);
            await ExchangeAsync(new()
            {
                ["grant_type"] = "authorization_code", ["code"] = auth.GetProperty("code").GetString()!,
                ["code_verifier"] = verifier
            }, ct);
            await AuthenticateAsync(ct);
        }, 120, token);

    private async Task ExchangeAsync(Dictionary<string, string> form, CancellationToken ct)
    {
        form["client_id"] = ClientId;
        using var body = new FormUrlEncodedContent(form);
        using var response = await http.PostAsync("https://discord.com/api/oauth2/token", body, ct);
        response.EnsureSuccessStatusCode();
        var data = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
        accessToken = data.GetProperty("access_token").GetString();
        if (data.TryGetProperty("refresh_token", out var refresh) && refresh.GetString() is { } value)
        {
            protectedRefresh = ProtectedData.Protect(Encoding.UTF8.GetBytes(value), null, DataProtectionScope.CurrentUser);
            using var key = Registry.CurrentUser.CreateSubKey(Key);
            key.SetValue("ClientId", ClientId);
            key.SetValue("DiscordRefresh", protectedRefresh);
        }
    }

    private async Task AuthenticateAsync(CancellationToken token)
    {
        await rpc!.CallAsync("AUTHENTICATE", new { access_token = accessToken }, token);
        await ReadVoiceAsync(token);
    }

    internal static DiscordVoice ParseVoice(JsonElement data) =>
        new(data.GetProperty("mute").GetBoolean(), data.GetProperty("deaf").GetBoolean());

    private async Task ReadVoiceAsync(CancellationToken token)
    {
        current = ParseVoice(await rpc!.CallAsync("GET_VOICE_SETTINGS", new { }, token));
    }

    public void Poll(CancellationToken token)
    {
        if (gate.CurrentCount == 0 || (rpc == null && Environment.TickCount64 < nextAttempt) ||
            (rpc == null && protectedRefresh == null && accessToken == null)) return;
        _ = GuardAsync(async ct =>
        {
            if (rpc != null) { await ReadVoiceAsync(ct); return; }
            rpc = await DiscordRpc.OpenAsync(ClientId, ct);
            if (accessToken == null && protectedRefresh != null)
            {
                var refresh = ProtectedData.Unprotect(protectedRefresh, null, DataProtectionScope.CurrentUser);
                await ExchangeAsync(new()
                {
                    ["grant_type"] = "refresh_token", ["refresh_token"] = Encoding.UTF8.GetString(refresh)
                }, ct);
            }
            try { await AuthenticateAsync(ct); }
            catch { accessToken = null; throw; }
        }, 8, token);
    }

    public Task<bool> SetAsync(bool microphone, bool muted, CancellationToken token) =>
        GuardAsync(async ct =>
        {
            if (rpc == null || current == null) throw new IOException();
            object request = microphone ? new { mute = muted } : new { deaf = muted };
            await rpc.CallAsync("SET_VOICE_SETTINGS", request, ct);
            await ReadVoiceAsync(ct);
        }, 2, token);

    private async Task<bool> GuardAsync(Func<CancellationToken, Task> call, int seconds, CancellationToken token)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(seconds));
        try { await gate.WaitAsync(timeout.Token).ConfigureAwait(false); }
        catch (OperationCanceledException) { return false; }
        try
        {
            await call(timeout.Token).ConfigureAwait(false);
            return true;
        }
        catch (Exception ex) when (ex is IOException or OperationCanceledException or HttpRequestException
            or JsonException or KeyNotFoundException or InvalidOperationException or CryptographicException
            or UnauthorizedAccessException or TimeoutException)
        {
            ResetPipe();
            nextAttempt = Environment.TickCount64 + 30000;
            return false;
        }
        finally { gate.Release(); }
    }

    private void ResetPipe()
    {
        current = null;
        rpc?.Dispose();
        rpc = null;
    }

    public async Task DisconnectAsync()
    {
        await gate.WaitAsync();
        try
        {
            ResetPipe();
            accessToken = null;
            protectedRefresh = null;
            using var key = Registry.CurrentUser.CreateSubKey(Key);
            key.DeleteValue("DiscordRefresh", false);
        }
        finally { gate.Release(); }
    }

    public void Dispose()
    {
        ResetPipe();
        http.Dispose();
    }
}
