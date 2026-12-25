using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;

// All state transitions run on the UI timer. Volume notifications only mark
// readings dirty. We never move the Windows slider and never route audio.
internal sealed partial class Controller : IDisposable
{
    readonly Settings options;
    readonly Dac selected;
    readonly AudioEvents events;
    readonly Stopwatch clock = Stopwatch.StartNew();
    readonly string levelPath;
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    const string LevelHeader = "# TempoTecVolumeBridge level v1\r\n";
    EndpointVolume endpoint;
    long nextProbe, nextCheck, nextRead, nextSave;
    string expected, previousOptions;
    bool locked = true, fault, disposed, busy;
    uint hardware;
    int fadeStep;
    string warning;
    public string State = "waiting", Message = "";
    public int Percent;
    public double Gain = -120;

    public Controller(Settings s)
    {
        options = s;
        selected = new Dac { Id = s.Endpoint, Guid = s.EndpointGuid, Name = s.DeviceName };
        levelPath = Path.Combine(Program.Root == null ? Program.Home : Setup.InstallDir,
            "level-" + Apo.Identity(selected.Id, selected.Guid).ToString("B") + ".ini");
        events = new AudioEvents(selected.Id);
    }

    static double Db(float value, Settings s)
    {
        if (float.IsNaN(value) || value <= 0 || value > 1) return -120;
        double input = Math.Min(value, s.LimitEnabled ? s.Limit / 100.0 : 1);
        int exponent = s.Curve == "gentle" ? 30 : s.Curve == "steep" ? 50 : 40;
        return Math.Max(-120, exponent * Math.Log10(input));
    }
    static string Configuration(double db)
    {
        if (double.IsNaN(db) || db <= -120 || db > 0) return Apo.Silence;
        return "# Managed by TempoTecVolumeBridge\r\nPreamp: " + db.ToString("F2", Inv) + " dB\r\n";
    }

    // Load only records for this exact ID. An absent, corrupt or muted record
    // never authorizes an automatic unmute. Persist fewer writes during drags.
    bool known, wasMuted, dirty;
    uint lastHardware;
    float lastScalar;
    double lastGain;
    void LoadLevel()
    {
        byte[] raw = Guard.Read(levelPath);
        if (raw == null) return;
        string text = ApoDocument.Strict.GetString(raw);
        if (!text.StartsWith(LevelHeader + selected.Id + "\r\n", StringComparison.Ordinal)) throw Apo.Mismatch();
        string[] fields = text.Split(new[] { "\r\n" }, StringSplitOptions.None);
        if (fields.Length != 6 || !float.TryParse(fields[2], NumberStyles.Float, Inv, out lastScalar)
            || !(lastScalar >= 0 && lastScalar <= 1) || !bool.TryParse(fields[3], out wasMuted)
            || !uint.TryParse(fields[4], out lastHardware) ||
            !double.TryParse(fields[5], NumberStyles.Float, Inv, out lastGain) || !(lastGain >= -120 && lastGain <= 0))
            throw new InvalidDataException(Program.T("Invalid saved volume", "Повреждён сохранённый уровень"));
        known = true;
    }
    void Remember(float scalar, bool muted)
    {
        // After a crash an outdated higher ceiling is more dangerous than
        // an outdated lower ceiling. Do not debounce reductions.
        bool immediate = !known || muted != wasMuted || scalar < lastScalar || Gain < lastGain;
        if (!known || lastScalar != scalar || lastHardware != hardware || wasMuted != muted || lastGain != Gain)
        {
            lastScalar = scalar;
            wasMuted = muted;
            lastHardware = hardware;
            lastGain = Gain;
            known = dirty = true;
        }
        if (immediate || clock.ElapsedMilliseconds >= nextSave) SaveLevel();
    }
    void SaveLevel()
    {
        if (!dirty) return;
        string header = LevelHeader + selected.Id + "\r\n";
        string text = header + lastScalar.ToString("R", Inv) + "\r\n" + wasMuted + "\r\n" +
            lastHardware.ToString(Inv) + "\r\n" + lastGain.ToString("R", Inv);
        byte[] old = Guard.Read(levelPath);
        if (old != null && !ApoDocument.Strict.GetString(old).StartsWith(header, StringComparison.Ordinal))
            throw Apo.Mismatch();
        Guard.Replace(levelPath, old, ApoDocument.Strict.GetBytes(text));
        dirty = false;
        nextSave = clock.ElapsedMilliseconds + 500;
    }

    void Validate(bool connected)
    {
        if (options.Endpoint != selected.Id || options.EndpointGuid != selected.Guid) throw Apo.Mismatch();
        Apo.Validate(options, connected);
        nextCheck = clock.ElapsedMilliseconds + 1000;
    }
    void VerifyOutput()
    {
        if (expected != null && !Guard.Equal(ApoDocument.Strict.GetBytes(expected), Apo.ReadGain()))
            throw new InvalidDataException(Program.T("APO gain file changed", "Файл громкости APO изменён"));
    }
    void Write(double db, bool force)
    {
        string content = Configuration(db);
        if (force || content != expected)
        {
            if (!force)
            {
                // A slider change can arrive before the idle watchdog notices
                // that an editor moved our Include to another output.
                Validate(false);
                VerifyOutput();
            }
            Apo.WriteGain(options, content);
            expected = content;
            VerifyOutput();
        }
        Gain = db;
    }
    void Drop()
    {
        if (endpoint != null) { endpoint.Dispose(); endpoint = null; }
        locked = true;
        fadeStep = 0;
    }
    void Wait()
    {
        Drop();
        State = "waiting";
        Message = Program.T("Waiting for the selected Sonata", "Ожидание выбранного Sonata");
        Percent = 0;
        nextProbe = clock.ElapsedMilliseconds + 1000;
        Validate(false);
        Write(-120, !Guard.Equal(ApoDocument.Strict.GetBytes(Apo.Silence), Apo.ReadGain()));
        SaveLevel();
    }
    void Fail(Exception ex)
    {
        // Only a previously verified exact endpoint can be muted. Never derive
        // any target from an edited APO block or a changed settings file.
        bool confirmed = false;
        if (options.Endpoint == selected.Id && options.EndpointGuid == selected.Guid && Apo.CanMute(options))
        {
            try
            {
                if (endpoint != null) endpoint.SetMute(true);
                else Audio.Mute(selected.Id);
                confirmed = true;
            }
            catch { }
        }
        Drop();
        fault = true;
        try
        {
            Validate(false);
            Write(-120, !Guard.Equal(ApoDocument.Strict.GetBytes(Apo.Silence), Apo.ReadGain()));
        }
        catch { }
        if (known && !wasMuted)
        {
            wasMuted = dirty = true;
            lastGain = -120;
            try { SaveLevel(); } catch { }
        }
        State = "error";
        Message = (ex is IOException || ex is UnauthorizedAccessException
            ? Program.T("Check APO files and write access", "Проверьте файлы APO и права записи") :
            ex is InvalidOperationException || ex is InvalidDataException ? ex.Message :
            Program.T("Cannot read the selected DAC", "Не удалось опросить выбранный ЦАП")) +
            (confirmed ? Program.T(" • Muted", " • Звук выключен") :
            Program.T(" • Mute unconfirmed", " • Заглушение не подтверждено"));
        nextProbe = clock.ElapsedMilliseconds + 2000;
    }
    void Connect()
    {
        if (!Audio.Devices().Exists(d => d.Id == selected.Id &&
            String.Equals(d.Guid, selected.Guid, StringComparison.OrdinalIgnoreCase))) { Wait(); return; }
        Validate(true);
        endpoint = new EndpointVolume(selected, events);
        float current; bool muted;
        endpoint.Read(out current, out muted, out hardware);
        endpoint.SetMute(true);
        Write(-120, true);
        if (!known) LoadLevel();
        bool changed = known && hardware != lastHardware;
        // Opt-in reconnect is permitted only at an equal or quieter level.
        // Never undo a pre-existing Windows mute or a mute surviving setup.
        bool resume = !fault && !options.MuteOnReconnect && known && !changed &&
            !muted && !wasMuted && current > 0 && current <= lastScalar && Db(current, options) <= lastGain;
        warning = changed ? Program.T("Driver capabilities changed. Confirm volume.",
            "Возможности драйвера изменились. Проверьте уровень.") : null;
        locked = true;
        fault = false;
        if (resume) StartPlayback(true);
        else Apply(current, true);
    }
    void StartPlayback(bool automatic)
    {
        Validate(true);
        VerifyOutput();
        float value; bool muted; uint flags;
        endpoint.Read(out value, out muted, out flags);
        if (flags != hardware || (automatic && (value > lastScalar || Db(value, options) > lastGain)))
            throw new InvalidOperationException(Program.T("Check DAC volume", "Проверьте громкость ЦАПа"));
        warning = null;
        locked = false;
        fadeStep = 0;
        Apply(value, false);
        // No release before gain and persisted state have been written.
        endpoint.SetMute(false);
    }
    void Apply(float value, bool mute)
    {
        Percent = (int)Math.Round(value * 100);
        bool quiet = locked || mute || value <= 0;
        // Five 100 ms steps in dB. Never smooth volume decreases or mute.
        if (quiet) fadeStep = 0;
        else if (!options.Fade) fadeStep = 5;
        else if (fadeStep < 5) ++fadeStep;
        double db = quiet ? -120 : Math.Max(-120, Db(value, options) - (5 - fadeStep) * 12);
        Write(db, false);
        Remember(value, quiet);
        State = quiet ? "muted" : "active";
        Message = warning ?? (locked ? Program.T("Muted • Check volume before resuming", "Заглушено • Проверьте уровень перед включением") :
            quiet ? Program.T("Windows volume muted", "Звук выключен в Windows") :
            Program.T("Volume control active", "Управление громкостью активно"));
    }

    public void Mute()
    {
        if (endpoint == null || disposed || busy) throw Audio.Unavailable();
        busy = true;
        try
        {
            locked = true;
            Validate(true);
            endpoint.SetMute(true);
            float value; bool muted;
            endpoint.Read(out value, out muted, out hardware);
            Apply(value, true);
        }
        catch (Exception ex) { Fail(ex); throw new InvalidOperationException(Message); }
        finally { busy = false; }
    }
    public void Resume()
    {
        if (endpoint == null || disposed || busy) throw Audio.Unavailable();
        busy = true;
        try { StartPlayback(false); }
        catch (Exception ex) { Fail(ex); throw new InvalidOperationException(Message); }
        finally { busy = false; }
    }

    public void Tick()
    {
        if (disposed || busy) return;
        busy = true;
        try
        {
            long now = clock.ElapsedMilliseconds;
            if (events.DeviceChanged) { Drop(); nextProbe = 0; }
            if (endpoint == null)
            {
                if (now >= nextProbe) Connect();
                return;
            }
            if (now >= nextCheck) { Validate(true); VerifyOutput(); }
            string key = options.Curve + options.Limit + options.LimitEnabled + options.Fade + options.Language;
            if (dirty && now >= nextSave) SaveLevel();
            if (!events.VolumeChanged && endpoint.Subscribed && now < nextRead &&
                key == previousOptions && (fadeStep == 0 || fadeStep == 5)) return;
            previousOptions = key;
            nextRead = now + 500;
            float current; bool mute; uint flags;
            endpoint.Read(out current, out mute, out flags);
            if (flags != hardware)
            {
                locked = true;
                hardware = flags;
                warning = Program.T("Driver capabilities changed. Confirm volume.",
                    "Возможности драйвера изменились. Проверьте уровень.");
            }
            if (locked && !mute) endpoint.SetMute(true);
            Apply(current, mute);
        }
        catch (Exception ex)
        {
            try
            {
                if (endpoint != null && !Audio.Devices().Exists(d => d.Id == selected.Id)) Wait();
                else Fail(ex);
            }
            catch (Exception recovery) { Fail(recovery); }
        }
        finally { busy = false; }
    }
    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        Drop();
        events.Dispose();
        try { SaveLevel(); } catch { Program.Log("level-save-failed"); }
        // Intentionally keep the last applied attenuation on normal exit.
    }

    public static void SelfTest()
    {
        var s = new Settings();
        if (Math.Abs(Db(.5f, s) + 12.0412) > .001 || !Configuration(Db(.5f, s)).Contains("-12.04 dB") ||
            !Configuration(Db(float.NaN, s)).Contains("Copy: L=0.0 R=0.0") ||
            Configuration(Db(0, s)) != Apo.Silence || Configuration(Db(1, s)).Contains("Copy:"))
            throw new Exception("Invalid attenuation or mute");
        foreach (var curve in new[] { "normal", "gentle", "steep" })
        {
            s.Curve = curve;
            s.LimitEnabled = false;
            double previous = -121;
            for (int i = 0; i <= 1000; ++i)
            {
                double gain = Db(i / 1000f, s);
                if (!(gain >= previous && gain <= 0)) throw new Exception("Curve is not monotonic");
                previous = gain;
            }
            s.Limit = 20;
            s.LimitEnabled = true;
            if (Db(1, s) != Db(.2f, s)) throw new Exception("Volume limit failed");
        }
        if (Audio.Compatible(null, "Realtek") || Audio.Compatible(null, "TempoTec") ||
            Audio.Compatible(null, "Sonata BHD Pro2") ||
            Audio.Compatible(@"USB\VID_0001&PID_1234", "Sonata BHD Pro") ||
            !Audio.Compatible(@"USB\VID_22E1&PID_F00D&MI_00", null) ||
            !Audio.Compatible(null, "TempoTec Sonata BHD Pro")) throw new Exception("Device filter");
    }
}
