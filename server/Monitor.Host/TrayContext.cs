using Microsoft.Win32;
using Microsoft.VisualBasic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Drawing.Drawing2D;

namespace HardwareMonitor.Host;

internal sealed class TrayContext : ApplicationContext
{
    private const string Name = "Hardware Monitor";
    private readonly ContextMenuStrip menu = new();
    private readonly Icon icon = CreateIcon();
    private readonly NotifyIcon tray;
    private readonly ToolStripMenuItem discordItem = new("Conectar Discord…");
    private readonly ToolStripMenuItem startup = new("Iniciar com o Windows");
    private readonly ToolStripMenuItem usb = new("Aguardando USB") { Enabled = false };
    private readonly DiscordVoiceClient discord;
    private readonly CancellationToken token;
    private readonly string pin;
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 2000 };
    private readonly UsbBridge bridge = new();
    private readonly EventWaitHandle exit = new(false, EventResetMode.AutoReset,
        $@"Local\HardwareMonitor.Exit.{Environment.ProcessId}");

    public TrayContext(string pin, DiscordVoiceClient discord, CancellationToken token)
    {
        this.pin = pin;
        this.discord = discord;
        this.token = token;
        tray = new NotifyIcon { Icon = icon, Text = Name, ContextMenuStrip = menu, Visible = true };
        tray.DoubleClick += (_, _) => ShowPin();
        menu.Items.Add(usb);
        menu.Items.Add("Mostrar PIN", null, (_, _) => ShowPin());
        menu.Items.Add(discordItem);
        discordItem.Click += async (_, _) => await ConfigureDiscord();
        var forget = menu.Items.Add("Desvincular Discord", null, async (_, _) => await discord.DisconnectAsync());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(startup);
        startup.Click += (_, _) =>
        {
            try { StartupRegistration.Set(!StartupRegistration.Enabled); }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or System.Security.SecurityException)
            {
                MessageBox.Show("Não foi possível alterar a inicialização do Windows.", Name);
            }
        };
        menu.Opening += (_, _) =>
        {
            startup.Checked = StartupRegistration.Enabled;
            usb.Text = bridge.Status;
            discordItem.Text = discord.Current != null ? "Desconectar Discord" : "Conectar Discord…";
            forget.Visible = discord.Current == null && discord.HasCredentials;
        };
        menu.Items.Add("Sair", null, (_, _) => ExitThread());
        timer.Tick += (_, _) =>
        {
            if (exit.WaitOne(0)) ExitThread();
            else discord.Poll(token);
        };
        timer.Start();
        _ = Task.Run(() => bridge.WatchAsync(token));
    }

    private void ShowPin() => MessageBox.Show($"PIN de conexão USB\n\n{pin}", Name,
        MessageBoxButtons.OK, MessageBoxIcon.Information);

    private async Task ConfigureDiscord()
    {
        if (discord.Current != null)
        {
            await discord.DisconnectAsync();
            return;
        }
        var id = Interaction.InputBox("Application ID público do Discord com acesso a RPC de voz.\n" +
            "Abra o Discord no Windows e autorize o acesso quando solicitado.", Name, discord.ClientId);
        if (id == "") return;
        if (id.Length is < 16 or > 20 || !id.All(char.IsAsciiDigit))
        {
            MessageBox.Show("Informe apenas o Application ID numérico.", Name);
            return;
        }
        discordItem.Enabled = false;
        var success = await discord.ConnectAsync(id, token);
        if (token.IsCancellationRequested) return;
        discordItem.Enabled = true;
        tray.ShowBalloonTip(5000, Name, success ? "Discord conectado." :
            "Não foi possível conectar. Confira o Discord, o ID, o cliente OAuth público e as permissões RPC de voz.",
            success ? ToolTipIcon.Info : ToolTipIcon.Warning);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            timer.Dispose();
            exit.Dispose();
            tray.Visible = false;
            tray.Dispose();
            menu.Dispose();
            icon.Dispose();
        }
        base.Dispose(disposing);
    }

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(nint icon);

    private static Icon CreateIcon()
    {
        using var bitmap = new Bitmap(64, 64);
        using var g = Graphics.FromImage(bitmap);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var blue = new SolidBrush(Color.FromArgb(7, 70, 217));
        g.FillEllipse(blue, 0, 0, 64, 64);
        using var pen = new Pen(Color.White, 5) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawLines(pen, new Point[] { new(8,33), new(20,33), new(27,15), new(37,49), new(44,33), new(56,33) });
        var handle = bitmap.GetHicon();
        try { return (Icon)Icon.FromHandle(handle).Clone(); }
        finally { DestroyIcon(handle); }
    }
}

internal static class StartupRegistration
{
    private const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Value = "HardwareMonitor";
    private static string Command => $"\"{Environment.ProcessPath}\" --startup";

    public static bool Enabled
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(Key);
            return string.Equals(key?.GetValue(Value) as string, Command, StringComparison.OrdinalIgnoreCase);
        }
    }

    public static void Set(bool enabled)
    {
        using var key = Registry.CurrentUser.CreateSubKey(Key);
        if (enabled) key.SetValue(Value, Command);
        else if (Enabled) key.DeleteValue(Value, false);
    }
}

internal sealed class UsbBridge
{
    public volatile string Status = "Aguardando USB";

    public async Task WatchAsync(CancellationToken token)
    {
        var sdk = Environment.GetEnvironmentVariable("ANDROID_HOME") ??
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Android", "Sdk");
        var adb = Path.Combine(sdk, "platform-tools", "adb.exe");
        if (!Path.IsPathFullyQualified(adb) || !File.Exists(adb))
        {
            Status = "ADB não encontrado · Confira ANDROID_HOME";
            return;
        }

        async Task<bool> Run(string command)
        {
            using var child = Process.Start(new ProcessStartInfo(adb, "-d " + command)
            {
                CreateNoWindow = true, UseShellExecute = false, RedirectStandardError = true,
                RedirectStandardOutput = true
            })!;
            using var cleanup = token.Register(() =>
            {
                try { if (!child.HasExited) child.Kill(); }
                catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { }
            });
            await child.WaitForExitAsync();
            return child.ExitCode == 0;
        }

        while (!token.IsCancellationRequested)
        {
            try
            {
                Status = "Aguardando USB";
                if (await Run("wait-for-device") && !token.IsCancellationRequested &&
                    await Run("reverse localabstract:hardwaremonitor.v1 tcp:47821"))
                {
                    Status = "Túnel USB ativo";
                    if (await Run("wait-for-disconnect")) continue;
                }
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { }
            Status = "Confira a conexão USB";
            await Task.Delay(10000, token);
        }
    }
}
