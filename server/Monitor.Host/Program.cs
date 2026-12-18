using HardwareMonitor.Core;
using HardwareMonitor.Windows;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;

namespace HardwareMonitor.Host;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        var pin = RandomNumberGenerator.GetInt32(100_000_000).ToString("D8");
        using var stop = new CancellationTokenSource();
        using var listener = new TcpListener(IPAddress.Loopback, 47821) { ExclusiveAddressUse = true };
        try { listener.Start(2); }
        catch (SocketException)
        {
            if (!args.Contains("--startup") && !Console.IsOutputRedirected)
                MessageBox.Show("Servidor já iniciado ou porta 47821 em uso.", "Hardware Monitor");
            return;
        }

        if (args.Contains("--enable-startup")) StartupRegistration.Set(true);
        if (args.Contains("--print-pin")) Console.WriteLine($"Hardware Monitor | USB | PIN {pin}");
        using var discord = new DiscordVoiceClient();
        using var tray = new TrayContext(pin, discord, stop.Token);
        var controls = new QuickControls(new WindowsSound(), discord);
        var server = Task.Run(() => ServeAsync(listener, pin, controls, stop.Token));
        Application.Run(tray);
        stop.Cancel();
        server.Wait(TimeSpan.FromSeconds(2));
    }

    private static async Task ServeAsync(TcpListener listener, string pin, QuickControls controls, CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            try
            {
                using var client = await listener.AcceptTcpClientAsync(token);
                client.NoDelay = true;
                var stream = client.GetStream();
                if (!await UsbSession.AuthenticateAsync(stream, pin, token))
                {
                    await Task.Delay(1000, token);
                    continue;
                }
                using var sampler = new WindowsSampler();
                var session = new UsbSession(sampler, new WindowsMedia(), controls);
                await session.RunAsync(stream, token);
            }
            catch (Exception ex) when (ex is IOException or SocketException or OperationCanceledException)
            {
                // USB unplugged, handshake timed out or host stopped.
            }
        }
    }
}
