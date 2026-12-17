using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

// Uses only the existing Windows endpoint volume API. No USB commands or drivers.
internal static class Program
{
    internal static readonly string Home = AppDomain.CurrentDomain.BaseDirectory;
    internal static readonly string Endpoint = Setting("Endpoint");
    internal static readonly string ConfigDir = Setting("ConfigDir");
    internal static readonly string Output = Path.Combine(ConfigDir, "tempotec-volume.txt");
    internal static readonly string MainConfig = Path.Combine(ConfigDir, "config.txt");
    internal static readonly string StatusPath = Path.Combine(Home, "status.txt");
    internal static readonly Guid VolumeIid = new Guid("5CDF2C82-841E-4546-9722-0CF74078229A");
    internal const string StopEvent = @"Local\TempoTecVolumeBridge.Stop";
    internal static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);

    private static string Setting(string name)
    {
        foreach (string line in File.ReadAllLines(Path.Combine(Home, "settings.ini")))
            if (line.StartsWith(name + "=", StringComparison.Ordinal))
                return line.Substring(name.Length + 1).Trim();
        throw new InvalidOperationException("Missing setting: " + name);
    }

    [STAThread]
    private static int Main(string[] args)
    {
        try
        {
            if (args.Length > 0 && args[0] == "--self-test") { SelfTest(); return 0; }
            if (args.Length > 0 && args[0] == "--stop")
            {
                try { using (var e = EventWaitHandle.OpenExisting(StopEvent)) e.Set(); }
                catch (WaitHandleCannotBeOpenedException) { }
                return 0;
            }
            if (args.Length > 0 && (args[0] == "--probe" || args[0] == "--set-percent" || args[0] == "--mute"))
            {
                using (var endpoint = new EndpointVolume())
                {
                    if (args[0] == "--mute") endpoint.Mute();
                    if (args[0] == "--set-percent")
                    {
                        float percent = float.Parse(args[1], CultureInfo.InvariantCulture);
                        if (percent < 0 || percent > 100) throw new ArgumentOutOfRangeException("percent");
                        endpoint.SetScalar(percent / 100);
                    }
                    float scalar; bool mute; uint hardware;
                    endpoint.Read(out scalar, out mute, out hardware);
                    File.WriteAllText(Path.Combine(Home, "probe.txt"),
                        string.Format(CultureInfo.InvariantCulture,
                            "Endpoint={0}\r\nPercent={1:F3}\r\nMute={2}\r\nHardwareFlags={3}\r\nGainDb={4:F3}\r\n",
                            Endpoint, scalar * 100, mute, hardware, GainDb(scalar, mute)), Utf8);
                }
                return 0;
            }
            bool created;
            using (var mutex = new Mutex(true, @"Local\TempoTecVolumeBridge.Instance", out created))
            {
                if (!created) return 0;
                try
                {
                    Application.EnableVisualStyles();
                    Application.SetCompatibleTextRenderingDefault(false);
                    using (var context = new BridgeContext()) Application.Run(context);
                }
                finally { mutex.ReleaseMutex(); }
            }
            return 0;
        }
        catch (Exception ex)
        {
            File.WriteAllText(Path.Combine(Home, "error.txt"), ex.ToString(), Utf8);
            return 1;
        }
    }

    internal static double GainDb(float scalar, bool mute)
    {
        if (mute || float.IsNaN(scalar) || scalar <= 0) return -120;
        // A smooth taper independent of the DAC's broken advertised dB range.
        return Math.Max(-120, Math.Min(0, 40 * Math.Log10(Math.Min(1, scalar))));
    }

    internal static string Configuration(float scalar, bool mute)
    {
        if (mute || float.IsNaN(scalar) || scalar <= 0)
            return "# Managed by TempoTecVolumeBridge\r\nPreamp: -120 dB\r\nCopy: L=0.0 R=0.0\r\n";
        return "# Managed by TempoTecVolumeBridge\r\nPreamp: " +
            GainDb(scalar, false).ToString("F2", CultureInfo.InvariantCulture) + " dB\r\n";
    }

    internal static void AtomicWrite(string path, string content)
    {
        string temp = path + ".pending";
        File.WriteAllText(temp, content, Utf8);
        if (File.Exists(path)) File.Replace(temp, path, null);
        else File.Move(temp, path);
    }

    private static void SelfTest()
    {
        double previous = -121;
        for (int n = 0; n <= 1000; n++)
        {
            double gain = GainDb(n / 1000f, false);
            if (gain < previous || gain > 0 || double.IsNaN(gain))
                throw new Exception("Gain must be finite, monotonic and never amplify.");
            previous = gain;
        }
        if (Math.Abs(GainDb(0.5f, false) + 12.0412) > 0.001) throw new Exception("Invalid taper");
        if (!Configuration(0.8f, true).Contains("L=0.0 R=0.0")) throw new Exception("Mute is not exact");
        if (!Configuration(0, false).Contains("L=0.0 R=0.0")) throw new Exception("Zero is not exact");
        if (Configuration(1, false).Contains("Copy:")) throw new Exception("Mute persists after unmute");
        CultureInfo old = Thread.CurrentThread.CurrentCulture;
        try
        {
            Thread.CurrentThread.CurrentCulture = new CultureInfo("ru-RU");
            if (!Configuration(0.5f, false).Contains("-12.04 dB")) throw new Exception("Locale error");
        }
        finally { Thread.CurrentThread.CurrentCulture = old; }
        string test = Path.Combine(Home, "atomic-test.tmp");
        try
        {
            AtomicWrite(test, "old"); AtomicWrite(test, "new");
            if (File.ReadAllText(test) != "new") throw new Exception("Atomic update failed");
        }
        finally { if (File.Exists(test)) File.Delete(test); }
        File.WriteAllText(Path.Combine(Home, "self-test.txt"),
            "PASS: monotonic gain; no boost; exact mute/zero; unmute; Russian locale; atomic replacement.\r\n", Utf8);
    }
}

internal sealed class BridgeContext : ApplicationContext
{
    private readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
    private readonly EventWaitHandle stop = new EventWaitHandle(false, EventResetMode.AutoReset, Program.StopEvent);
    private readonly NotifyIcon icon = new NotifyIcon();
    private readonly ToolStripMenuItem status = new ToolStripMenuItem("Подключение к Sonata BHD Pro...");
    private EndpointVolume endpoint;
    private string previousContent;
    private string previousState;
    private float? lastScalar;
    private DateTime retryAfter = DateTime.MinValue;
    private DateTime configCheckAfter = DateTime.MinValue;

    internal BridgeContext()
    {
        status.Enabled = false;
        var menu = new ContextMenuStrip();
        menu.Items.Add(status);
        menu.Items.Add("Открыть папку", null, delegate { Process.Start("explorer.exe", Program.Home); });
        menu.Items.Add("Выход (сохранить текущую громкость)", null, delegate { ExitThread(); });
        icon.Icon = System.Drawing.SystemIcons.Information;
        icon.Text = "TempoTec: программная громкость";
        icon.ContextMenuStrip = menu;
        icon.Visible = true;
        timer.Interval = 100;
        timer.Tick += Tick;
        Tick(null, EventArgs.Empty);
        timer.Start();
    }

    private void Tick(object sender, EventArgs e)
    {
        if (stop.WaitOne(0)) { ExitThread(); return; }
        try
        {
            if (DateTime.UtcNow >= configCheckAfter)
            {
                configCheckAfter = DateTime.UtcNow.AddSeconds(5);
                if (!File.ReadAllText(Program.MainConfig).Contains("# BEGIN TEMPOTEC VOLUME BRIDGE"))
                {
                    SetState("Остановлено: настройка APO удалена");
                    ExitThread(); return;
                }
            }
            if (endpoint == null)
            {
                if (DateTime.UtcNow < retryAfter) return;
                endpoint = new EndpointVolume();
                float value; bool muted; uint flags;
                endpoint.Read(out value, out muted, out flags);
                // A reconnect must never silently raise the last observed level.
                if (lastScalar.HasValue && value > lastScalar.Value)
                    endpoint.SetScalar(lastScalar.Value);
            }
            float scalar; bool mute; uint hardware;
            endpoint.Read(out scalar, out mute, out hardware);
            lastScalar = scalar;
            // If a future driver provides software volume, avoid double attenuation.
            string content = (hardware & 1) == 0
                ? "# Windows already uses software volume\r\nPreamp: 0 dB\r\n"
                : Program.Configuration(scalar, mute);
            if (content != previousContent)
            {
                Program.AtomicWrite(Program.Output, content);
                previousContent = content;
                SetState((hardware & 1) == 0 ? "Громкостью управляет Windows" :
                    string.Format(CultureInfo.InvariantCulture, "Sonata: {0:F0}% · {1:F1} дБ{2}",
                        scalar * 100, Program.GainDb(scalar, mute), mute ? " · без звука" : ""));
            }
        }
        catch (Exception ex)
        {
            if (endpoint != null) { endpoint.Dispose(); endpoint = null; }
            retryAfter = DateTime.UtcNow.AddSeconds(1);
            // On device loss or an API failure, keep the APO output muted.
            try
            {
                string content = Program.Configuration(0, true);
                if (content != previousContent)
                {
                    Program.AtomicWrite(Program.Output, content);
                    previousContent = content;
                }
            }
            catch (Exception writeError) { SetState("Ошибка записи APO: " + writeError.Message); return; }
            SetState("Ожидание Sonata: " + ex.Message);
        }
    }

    private void SetState(string text)
    {
        status.Text = text;
        icon.Text = text.Length > 63 ? text.Substring(0, 63) : text;
        if (text == previousState) return;
        previousState = text;
        File.WriteAllText(Program.StatusPath,
            DateTime.Now.ToString("s") + "\r\n" + text + "\r\nPID=" +
            Process.GetCurrentProcess().Id + "\r\n", Program.Utf8);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            timer.Stop(); timer.Dispose();
            icon.Visible = false; icon.Dispose(); stop.Dispose();
            if (endpoint != null) endpoint.Dispose();
            // Leave the last gain in place: exiting must not suddenly make audio louder.
        }
        base.Dispose(disposing);
    }
}

internal sealed class EndpointVolume : IDisposable
{
    private IMMDeviceEnumerator enumerator;
    private IMMDevice device;
    private IAudioEndpointVolume volume;

    internal EndpointVolume()
    {
        try
        {
            enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();
            Check(enumerator.GetDevice(Program.Endpoint, out device));
            uint state; Check(device.GetState(out state));
            if (state != 1) throw new InvalidOperationException("ЦАП отключён");
            object obj;
            Guid iid = Program.VolumeIid;
            Check(device.Activate(ref iid, 23, IntPtr.Zero, out obj));
            volume = (IAudioEndpointVolume)obj;
        }
        catch { Dispose(); throw; }
    }

    internal void Read(out float scalar, out bool mute, out uint flags)
    {
        uint state; Check(device.GetState(out state));
        if (state != 1) throw new InvalidOperationException("ЦАП отключён");
        Check(volume.GetMasterVolumeLevelScalar(out scalar));
        Check(volume.GetMute(out mute));
        Check(volume.QueryHardwareSupport(out flags));
    }
    internal void SetScalar(float scalar)
    {
        Guid context = Guid.Empty;
        Check(volume.SetMasterVolumeLevelScalar(scalar, ref context));
    }
    internal void Mute()
    {
        Guid context = Guid.Empty;
        Check(volume.SetMute(true, ref context));
    }
    private static void Check(int hr) { Marshal.ThrowExceptionForHR(hr); }
    public void Dispose()
    {
        if (volume != null) { Marshal.ReleaseComObject(volume); volume = null; }
        if (device != null) { Marshal.ReleaseComObject(device); device = null; }
        if (enumerator != null) { Marshal.ReleaseComObject(enumerator); enumerator = null; }
    }
}

[ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
internal class MMDeviceEnumerator { }
[ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
internal interface IMMDeviceEnumerator
{
    [PreserveSig] int EnumAudioEndpoints(int flow, uint mask, out IntPtr devices);
    [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice device);
    [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
    [PreserveSig] int RegisterEndpointNotificationCallback(IntPtr callback);
    [PreserveSig] int UnregisterEndpointNotificationCallback(IntPtr callback);
}
[ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("D666063F-1587-4E43-81F1-B948E807363F")]
internal interface IMMDevice
{
    [PreserveSig] int Activate(ref Guid iid, uint context, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object obj);
    [PreserveSig] int OpenPropertyStore(uint mode, out IntPtr store);
    [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
    [PreserveSig] int GetState(out uint state);
}
[ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("5CDF2C82-841E-4546-9722-0CF74078229A")]
internal interface IAudioEndpointVolume
{
    [PreserveSig] int RegisterControlChangeNotify(IntPtr callback);
    [PreserveSig] int UnregisterControlChangeNotify(IntPtr callback);
    [PreserveSig] int GetChannelCount(out uint count);
    [PreserveSig] int SetMasterVolumeLevel(float level, ref Guid context);
    [PreserveSig] int SetMasterVolumeLevelScalar(float level, ref Guid context);
    [PreserveSig] int GetMasterVolumeLevel(out float level);
    [PreserveSig] int GetMasterVolumeLevelScalar(out float level);
    [PreserveSig] int SetChannelVolumeLevel(uint channel, float level, ref Guid context);
    [PreserveSig] int SetChannelVolumeLevelScalar(uint channel, float level, ref Guid context);
    [PreserveSig] int GetChannelVolumeLevel(uint channel, out float level);
    [PreserveSig] int GetChannelVolumeLevelScalar(uint channel, out float level);
    [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid context);
    [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    [PreserveSig] int GetVolumeStepInfo(out uint step, out uint count);
    [PreserveSig] int VolumeStepUp(ref Guid context);
    [PreserveSig] int VolumeStepDown(ref Guid context);
    [PreserveSig] int QueryHardwareSupport(out uint mask);
    [PreserveSig] int GetVolumeRange(out float min, out float max, out float increment);
}
