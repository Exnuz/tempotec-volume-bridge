#if TESTS
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text;

internal static class SetupTests
{
    static void Check(bool ok, string detail)
    {
        if (!ok) throw new Exception("Setup: " + detail);
    }
    static void Refuses(Action action, string detail)
    {
        try { action(); } catch { return; }
        throw new Exception("Setup accepted " + detail);
    }
    static Dac Device(int index)
    {
        string guid = "{11111111-2222-3333-4444-" + index.ToString("D12") + "}";
        return new Dac { Id = "{0.0.0.00000000}." + guid, Guid = guid, Name = "TempoTec Sonata BHD Pro" };
    }
    static void Text(string path, string value)
    {
        File.WriteAllBytes(path, ApoDocument.Strict.GetBytes(value));
    }
    public static void Run()
    {
        string original = Program.Root;
        if (String.IsNullOrEmpty(original)) throw new InvalidOperationException();
        var devices = Program.FakeDevices;
        var muted = Program.Muted;
        bool wasMuted = Audio.FakeMuted;
        try {
            Program.Root = Path.Combine(original, "установка 5.1");
            Directory.CreateDirectory(Apo.ConfigDir);
            Program.Muted = new List<string>();
            Exercise();
        }
        finally {
            Setup.Rollback();
            Program.Root = original;
            Program.FakeDevices = devices;
            Program.Muted = muted;
            Audio.FakeMuted = wasMuted;
        }
    }

    static void Exercise()
    {
        Dac first = Device(1), second = Device(2);
        string config = Apo.MainPath, gain = Apo.GainPath, home = Setup.InstallDir;
        string original = "\uFEFF# Тест 5.1\nDevice: Other device\nChannel: L R C SL SR\nPreamp: -3 dB\nInclude: routing.txt\n";
        string suffix = "Device: Other output\r\nInclude: routing.txt\r\n";
        string notes = Path.Combine(home, "user-notes.txt");
        string manifest = Path.Combine(home, "manifest.json");
        string shortcut = Path.Combine(Program.Root, "startup.lnk");
        string foreign = Path.Combine(Apo.ConfigDir, "routing.txt");
        string level = "# Managed by TempoTecVolumeBridge\r\nPreamp: 0.00 dB\r\n";
        Text(config, original);
        Program.FakeDevices = new List<Dac>();
        var s = new Settings();
        Refuses(delegate { Setup.Install(first, s, true); }, "unavailable DAC");
        Program.FakeDevices.Add(first);
        Program.FakeDevices.Add(second);
        Text(foreign, "Include: .\\TEMPOTEC-volume.txt\n");
        Refuses(delegate { Setup.Install(first, s, true); }, "nested duplicate Include");
        Text(foreign, "# Other user's settings\n");
        Text(gain, "# Managed by TempoTecVolumeBridge\r\nPreamp: 0 dB\r\nFilter: ON\r\n");
        Refuses(delegate { Setup.Install(first, s, true); }, "foreign gain file");
        Text(gain, level);
        Text(config, original + "# BEGIN TEMPOTEC VOLUME BRIDGE\n");
        Refuses(delegate { Setup.Install(first, s, true); }, "incomplete block");
        Check(Program.Muted.Count == 0 && File.ReadAllText(gain) == level, "preflight changed state");
        Text(config, original);
        Setup.Install(first, s, true);
        Setup.Confirm();
        Check(Setup.Startup && Program.Muted.SequenceEqual(new [] { first.Id }), "wrong startup or mute target");
        Check(File.ReadAllText(gain) == Apo.Silence, "old gain after install");
        Check(File.ReadAllBytes(config).Take(ApoDocument.Strict.GetByteCount(original))
            .SequenceEqual(ApoDocument.Strict.GetBytes(original)), "prefix/BOM changed");
        Text(notes, "keep");
        byte[] initial = File.ReadAllBytes(config);
        Setup.Install(first, s, true);
        Setup.Confirm();
        Check(initial.SequenceEqual(File.ReadAllBytes(config)), "reinstall changed config");
        File.AppendAllText(config, suffix);
        byte[] prior = File.ReadAllBytes(config);
        Text(gain, level);
        Setup.Startup = false;
        Check(!Setup.Startup && File.ReadAllText(gain) == level, "disable changed gain");
        Setup.Install(second, s.Clone(), true);
        Check(File.ReadAllText(gain) == Apo.Silence && new ApoDocument(config).Device == Guid.Parse(second.Guid),
            "rebind inherited old gain");
        Setup.Rollback(); // Simulate failed readiness handshake.
        Check(!Setup.Startup && File.ReadAllBytes(config).SequenceEqual(prior) &&
            Settings.Load(home).Endpoint == first.Id && File.ReadAllText(gain) == Apo.Silence, "rollback");
        Apo.Validate(s);
        Text(gain, level);
        Program.Muted.Clear();
        Setup.Install(second, s, true);
        Setup.Confirm();
        Check(Program.Muted.SequenceEqual(new [] { first.Id, second.Id }) && File.ReadAllText(gain) == Apo.Silence,
            "both DACs must be muted before rebind");
        Check(Settings.Load(home).Saved.Count == 2, "saved DAC list");
        string expected = ApoDocument.Strict.GetString(prior).Replace(first.Guid, second.Guid);
        Check(File.ReadAllBytes(config).SequenceEqual(ApoDocument.Strict.GetBytes(expected)), "moved APO block");
        Program.Muted.Clear();
        Text(config, expected.Replace(second.Guid, first.Guid));
        Refuses(delegate { Setup.Remove(); }, "device mismatch");
        Check(!Apo.CanMute(s), "muting despite mismatch");
        Text(config, expected.Replace("Stage: post-mix", "Stage: pre-mix"));
        Refuses(delegate { Apo.Validate(s); }, "wrong Stage");
        Text(config, expected);
        var validManifest = File.ReadAllText(manifest);
        Text(manifest, validManifest.Replace(second.Guid, first.Guid));
        Refuses(delegate { Setup.Remove(); }, "manifest mismatch");
        Text(manifest, validManifest);
        string validLink = File.ReadAllText(shortcut);
        Text(shortcut, Path.Combine(Program.Root, "other", "TempoTecVolumeBridge.exe"));
        Refuses(delegate { Setup.Remove(); }, "foreign startup target");
        Text(shortcut, validLink);
        Program.FakeDevices.Remove(second);
        Refuses(delegate { Setup.Remove(); }, "inactive DAC removal");
        Check(Program.Muted.Count == 0 && Setup.Startup, "unsafe action before validation");
        Program.FakeDevices.Add(second);
        Text(config, original);
        Refuses(delegate { Apo.Validate(s); }, "missing block");
        Setup.Install(second, s, true);
        Setup.Confirm();
        Apo.Validate(s);
        File.AppendAllText(config, suffix);
        Refuses(delegate { Guard.Replace(config, initial, new byte[0]); }, "concurrent edit");
        Setup.Remove();
        Check(File.ReadAllBytes(config).SequenceEqual(ApoDocument.Strict.GetBytes(original + suffix)), "foreign config changed");
        Check(!File.Exists(gain) && !Setup.Startup && !File.Exists(manifest) &&
              !File.Exists(Path.Combine(home, "TempoTecVolumeBridge.exe")), "incomplete removal");
        Check(File.ReadAllText(notes) == "keep" && File.ReadAllText(foreign) == "# Other user's settings\n",
            "lost foreign file");
        Check(Directory.GetDirectories(Path.Combine(Program.Root, "backups")).Length > 3, "missing backups");
        Setup.Remove();
        Check(File.ReadAllBytes(config).SequenceEqual(ApoDocument.Strict.GetBytes(original + suffix)), "repeated removal changed config");

        // Legacy v2 wrote only two INI entries and a JSON manifest, with a CRLF separator.
        string ini = Path.Combine(home, "settings.ini");
        string exe = Path.Combine(home, "TempoTecVolumeBridge.exe");
        string log = Path.Combine(home, "events.log");
        string state = Path.Combine(home, "level-" + first.Guid + ".ini");
        Text(ini, "Endpoint=" + first.Id + "\r\nConfigDir=" + Apo.ConfigDir + "\r\n");
        Text(manifest, new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(
            new { Version = 2, Endpoint = first.Id, ConfigDir = Apo.ConfigDir }));
        Text(exe, "v2");
        Text(log, "# TempoTecVolumeBridge events v1\r\nmuted\r\n");
        Text(state, "# TempoTecVolumeBridge level v1\r\n" + first.Id + "\r\n0.1\r\nTrue\r\n3\r\n-120");
        Text(config, new ApoDocument(config).Bind(Guid.Parse(first.Guid)));
        Text(Program.Root + @"\location.txt", home);
        Text(shortcut, exe);
        var old = Settings.Load(home);
        Setup.Install(first, old, true);
        Setup.Confirm();
        Apo.Validate(old);
        Check(Settings.Load(home).Endpoint == first.Id && Setup.Startup, "lost v2 endpoint or startup");
        // v1.0.0 used v3 manifests without a Portable key.
        var json = new System.Web.Script.Serialization.JavaScriptSerializer();
        var installed = json.Deserialize<Dictionary<string,object>>(File.ReadAllText(manifest));
        Check(installed.Remove("Portable"), "missing mode marker");
        Text(manifest,json.Serialize(installed));
        Setup.DetectMode();
        Check(!Setup.Portable,"wrong mode for installed v1.0.0");
        Setup.Install(first,Settings.Load(home),true);
        Setup.Confirm();
        Check(File.Exists(Path.Combine(Program.Root,"uninstall.test")) && Setup.Startup &&
              File.ReadAllText(shortcut)==exe,"lost installed mode after upgrade");
        Setup.Remove();
        Check(!File.Exists(state) && !File.Exists(log) && File.Exists(notes), "incomplete owned file cleanup");
    }
}
#endif
