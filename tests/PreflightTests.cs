#if TESTS
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;

internal static class PreflightTests
{
    static void Check(bool success, string reason)
    {
        if (!success) throw new Exception("Preflight: " + reason);
    }

    public static void Run()
    {
        string previous = Program.Root;
        if (String.IsNullOrEmpty(previous)) throw new InvalidOperationException();
        bool portable = Setup.Portable;
        var devices = Program.FakeDevices;
        var history = Program.Muted;
        bool wasMuted = Audio.FakeMuted;
        try {
            Program.Root = Path.Combine(previous, "preflight");
            Setup.Portable = false;
            Program.Muted = new List<string>();
            string guid = "{11111111-2222-4333-8444-555555555555}";
            var d = new Dac { Guid = guid, Id = "{0.0.0.00000000}." + guid, Name = "TempoTec Sonata BHD Pro" };
            Program.FakeDevices = new List<Dac> { d };
            int muted = Program.Muted.Count;
            Check(!Preflight.Check(null).Installed && !Directory.Exists(Program.Root), "missing APO");
            Directory.CreateDirectory(Apo.ConfigDir);
            Check(!Preflight.Check(null).Valid, "missing config");
            string original = "# Existing setup\r\nDevice: Other\r\nChannel: L R C SL SR\r\n";
            File.WriteAllText(Apo.MainPath, original);
            var unbound = Preflight.Check(null);
            Check(unbound.Installed && unbound.Version == "1.4.2" && unbound.Writable && unbound.Valid &&
                !unbound.Ready && !unbound.TargetConnected && !unbound.Peace && unbound.Fragment == "", "unbound configuration");
            var snapshot = Preflight.Check(d);
            Check(snapshot.Ready && snapshot.Attached && snapshot.TargetConnected && !snapshot.BackupAvailable, "target");
            Check(new ApoDocument(Apo.MainPath).Bind(Guid.Parse(guid)) == original + "\r\n" +
                snapshot.Fragment + "\r\n" && snapshot.Fragment.Contains("Device: " + guid), "preview does not match setup");
            Check(!Preflight.Check(new Dac { Id = d.Id, Guid = Guid.Empty.ToString("B") }).Ready, "invalid GUID");
            Program.FakeDevices.Clear();
            Check(!Preflight.Check(d).Ready && !Preflight.Check(d).Attached, "offline DAC");
            Program.FakeDevices.Add(d);
            Check(File.ReadAllText(Apo.MainPath) == original && Directory.GetFiles(Program.Root, "*", SearchOption.AllDirectories)
                .SequenceEqual(new [] { Apo.MainPath }), "read-only check wrote files");
            File.SetAttributes(Apo.MainPath, FileAttributes.ReadOnly);
            try { Check(!Preflight.Check(d).Writable && !Preflight.Check(d).Ready, "read-only config"); }
            finally { File.SetAttributes(Apo.MainPath, FileAttributes.Normal); }
            File.WriteAllText(Apo.GainPath, "user-owned gain");
            Check(!Preflight.Check(d).Valid, "foreign gain");
            File.WriteAllText(Apo.GainPath, Apo.Silence);
            using (var stream = new FileStream(Apo.GainPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                Check(Preflight.Check(d).Ready, "shared gain file");
            File.WriteAllText(Apo.MainPath, original + snapshot.Fragment + "\r\n");
            Check(!Preflight.Check(d).Ready, "unowned existing block");
            File.WriteAllText(Apo.MainPath, original + "Include: routing.txt\r\n");
            string routing = Path.Combine(Apo.ConfigDir, "routing.txt");
            File.WriteAllText(routing, "Include: tempotec-volume.txt");
            Check(!Preflight.Check(d).Valid, "duplicate gain");
            File.WriteAllText(routing, "Include: Peace.txt\r\n");
            var warning = Preflight.Check(d);
            Check(warning.Peace && warning.PeaceIncluded && warning.Ready &&
                warning.Message.Contains("peace.txt"), "missing Peace file");
            File.WriteAllText(Path.Combine(Apo.ConfigDir, "Peace.txt"), "# Fake EQ");
            Check(Preflight.Check(d).PeaceIncluded && Preflight.Check(d).Message != warning.Message, "nested Peace Include");
            File.WriteAllText(routing, "# Include: Peace.txt\r\n");
            Check(Preflight.Check(d).Peace && !Preflight.Check(d).PeaceIncluded, "commented Peace Include");
            string tools = Directory.CreateDirectory(Path.Combine(Program.Root, "apo-tools")).FullName;
            Check(!Preflight.Check(d).Installed, "missing APO DLL");
            File.WriteAllText(Path.Combine(tools, "EqualizerAPO.dll"), "fixture");
            Check(Preflight.ToolDirectory("", @"\\bad\share", "relative", Path.Combine(Program.Root, "old"),
                "\"" + tools + "\"") == tools, "custom install folder after stale registration");
            Check(!Preflight.Check(d).SelectorAvailable && !Preflight.Check(d).EditorAvailable, "missing tools");
            File.WriteAllText(Path.Combine(tools, "Configurator.exe"), "fixture");
            Check(Preflight.Check(d).SelectorName == "Configurator", "legacy selector");
            File.WriteAllText(Path.Combine(tools, "DeviceSelector.exe"), "fixture");
            File.WriteAllText(Path.Combine(tools, "Editor.exe"), "fixture");
            Directory.CreateDirectory(Setup.BackupDir);
            var current = Preflight.Check(d);
            Check(current.SelectorName == "Device Selector" && current.SelectorAvailable &&
                current.EditorAvailable && current.BackupAvailable, "installed tools");
            Setup.Portable = true;
            Check(!Preflight.Check(d).BackupAvailable, "portable backup isolation");
            Preflight.OpenSelector();
            Preflight.OpenEditor();
            Preflight.OpenBackups();
            Check(Program.Muted.Count == muted && File.ReadAllText(Apo.GainPath) == Apo.Silence, "live action");

            // Existing settings and manifest plus a lost block is a repair, not a foreign install.
            Setup.Install(d, new Settings(), false);
            Setup.Confirm();
            var bound = Preflight.Check(d);
            Check(bound.Ready && bound.Fragment == snapshot.Fragment, "existing binding");
            File.WriteAllText(Apo.MainPath, original);
            int calls = Program.Muted.Count;
            var repair = Preflight.Check(d);
            Check(repair.Ready && repair.NeedsRepair && repair.Fragment == snapshot.Fragment && Program.Muted.Count == calls &&
                File.ReadAllText(Apo.MainPath) == original, "repair preview");
        }
        finally {
            Setup.Rollback();
            Setup.Portable = portable;
            Program.FakeDevices = devices;
            Program.Root = previous;
            Program.Muted = history;
            Audio.FakeMuted = wasMuted;
        }
    }
}
#endif
