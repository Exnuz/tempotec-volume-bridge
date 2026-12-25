#if TESTS
using System;
using System.IO;
using System.Runtime.InteropServices;

internal sealed partial class Controller
{
    static void Check(bool ok, string step)
    {
        if (!ok) throw new Exception("Controller: " + step);
    }

    // Test only the managed callback interfaces. This creates no audio objects.
    static void Callbacks(AudioEvents listener)
    {
        foreach (Type t in new[] { typeof(IMMNotificationClient), typeof(IAudioEndpointVolumeCallback) })
        {
            IntPtr p = Marshal.GetComInterfaceForObject(listener, t);
            Check(p != IntPtr.Zero, "CCW " + t.Name);
            Marshal.Release(p);
        }
    }
    public static void ScenarioTest(Settings original)
    {
        if (Program.Root == null) throw new InvalidOperationException("Simulation only");
        Settings s = original.Clone();
        var saved = Audio.Devices();
        var oldLevel = Audio.FakeLevel;
        var oldFlags = Audio.FakeFlags;
        string config = File.ReadAllText(Apo.MainPath);
        byte[] rawConfig = File.ReadAllBytes(Apo.MainPath);
        s.Curve = "normal";
        s.LimitEnabled = false;
        s.MuteOnReconnect = true;
        s.Fade = false;
        try
        {
            Audio.FakeLevel = .2f;
            Audio.FakeMuted = false;
            using (var c = new Controller(s))
            {
                Callbacks(c.events);
                c.Tick();
                Check(c.State == "muted" && Audio.FakeMuted && File.ReadAllText(Apo.GainPath) == Apo.Silence, "startup");
                c.Resume();
                string normal = File.ReadAllText(Apo.GainPath);
                Check(normal.Contains("-27.96 dB") && !Audio.FakeMuted, "apply before unmute");
                c.Mute();
                Audio.FakeMuted = false;
                c.Tick();
                Check(c.State == "muted" && Audio.FakeMuted, "mute latch");
                c.Resume();
                Check(c.State == "active" && File.ReadAllText(Apo.GainPath) == normal, "same gain");
                Audio.FakeLevel = 0;
                c.Tick();
                Check(File.ReadAllText(Apo.GainPath) == Apo.Silence, "zero");
                Audio.FakeLevel = .2f;
                c.Tick();
                Check(File.ReadAllText(Apo.GainPath) == normal, "zero recovery");
                Audio.FakeMuted = true;
                c.Tick();
                Check(c.State == "muted" && File.ReadAllText(Apo.GainPath) == Apo.Silence, "Windows mute");
                Audio.FakeMuted = false;
                c.Tick();
                Check(c.State == "active" && File.ReadAllText(Apo.GainPath) == normal, "Windows unmute");

                int count = Program.Muted.Count;
                Program.FakeDevices.Clear();
                string other = Guid.NewGuid().ToString("B");
                Program.FakeDevices.Add(new Dac { Id = "{0.0.0.00000000}." + other, Guid = other, Name = "Another Sonata" });
                c.events.OnDeviceRemoved(s.Endpoint);
                c.Tick();
                Check(c.State == "waiting" && Program.Muted.Count == count &&
                    File.ReadAllText(Apo.GainPath) == Apo.Silence, "never use another DAC");
                Audio.FakeLevel = 1;
                Program.FakeDevices.Clear();
                Program.FakeDevices.AddRange(saved);
                c.events.OnDeviceAdded(s.Endpoint);
                c.Tick();
                Check(c.State == "muted" && Audio.FakeMuted && c.Percent == 100, "reconnect");
                s.LimitEnabled = true;
                s.Limit = 20;
                s.Fade = true;
                c.Resume();
                Check(c.Gain < -70, "ramp start");
                for (int i = 0; i < 4; ++i) c.Tick();
                Check(File.ReadAllText(Apo.GainPath) == normal, "ramp ceiling");
                Audio.FakeFlags ^= 1;
                c.Tick();
                Check(Audio.FakeMuted && File.ReadAllText(Apo.GainPath) == Apo.Silence, "driver flags");
                s.Fade = false;
                Audio.FakeLevel = .2f;
                c.Resume();
                s.MuteOnReconnect = false;
                c.events.OnDeviceStateChanged(s.Endpoint, 1);
                c.Tick();
                Check(c.State == "active" && !Audio.FakeMuted, "opt-in equal level");
            }
            using (var c = new Controller(s))
            {
                c.Tick();
                Check(c.State == "active" && !Audio.FakeMuted, "opt-in restart at same level");
                c.Mute();
            }
            Audio.FakeMuted = false;
            using (var c = new Controller(s))
            {
                c.Tick();
                Check(c.State == "muted" && Audio.FakeMuted, "saved mute blocks automatic resume");
                c.Resume();
            }
            Audio.FakeLevel = 1;
            using (var c = new Controller(s))
            {
                c.Tick();
                Check(c.State == "muted" && Audio.FakeMuted, "restart at higher Windows volume");
                c.Resume();
                File.WriteAllText(Apo.GainPath, Configuration(0));
                c.nextCheck = 0;
                c.Tick();
                Check(c.State == "error" && Audio.FakeMuted && File.ReadAllText(Apo.GainPath) == Apo.Silence,
                      "external gain change");
                c.nextProbe = 0;
                c.Tick();
                Check(c.State == "muted", "recovery requires explicit confirmation");
                c.Resume();
                using (File.Open(Apo.GainPath, FileMode.Open, FileAccess.Read, FileShare.None))
                {
                    Audio.FakeLevel = .1f;
                    c.Tick();
                    Check(c.State == "error" && Audio.FakeMuted, "locked gain file");
                }
                c.nextProbe = 0;
                c.Tick();
                c.Resume();
                File.Delete(Apo.GainPath);
                c.nextCheck = 0;
                c.Tick();
                Check(c.State == "error" && Audio.FakeMuted && File.ReadAllText(Apo.GainPath) == Apo.Silence,
                      "missing gain file");
                c.nextProbe = 0;
                c.Tick();
                c.Resume();
                File.WriteAllText(Apo.MainPath, "Include: peace.txt\r\n");
                c.nextCheck = 0;
                c.Tick();
                Check(c.State == "error" && Audio.FakeMuted, "Peace removed block");
                File.WriteAllBytes(Apo.MainPath, rawConfig);
                c.nextProbe = 0;
                c.Tick();
                c.Resume();
                int count = Program.Muted.Count;
                string foreign = config.Replace(Guid.Parse(s.EndpointGuid).ToString("B"), Guid.NewGuid().ToString("B"));
                Check(foreign != config, "foreign test fixture");
                File.WriteAllText(Apo.MainPath, foreign);
                c.nextCheck = 0;
                c.Tick();
                Check(c.State == "error" && Program.Muted.Count == count, "never mute foreign GUID");
            }
        }
        finally
        {
            Program.FakeDevices.Clear();
            Program.FakeDevices.AddRange(saved);
            Audio.FakeLevel = oldLevel;
            Audio.FakeMuted = true;
            Audio.FakeFlags = oldFlags;
            File.WriteAllBytes(Apo.MainPath, rawConfig);
            Apo.WriteGain(s, Apo.Silence);
        }
    }
}
#endif
