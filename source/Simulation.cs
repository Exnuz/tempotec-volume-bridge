using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

// This entry point always creates a fresh local fixture before touching the model.
// No command line parameter can select a target directory or a real device.
internal static class Simulation
{
    static void Check(bool condition,string label)
    {
        if(!condition) throw new Exception(label);
    }
    static Dac Fixture(int n)
    {
        string guid=new Guid(n,0,0,new byte[8]).ToString("B");
        return new Dac {Id="{0.0.0.00000000}."+guid,Guid=guid,Name="TempoTec Sonata BHD Pro · USB "+n};
    }
    public static void Run(bool preview)
    {
        if(!Program.Demo || Directory.Exists(Program.Root)) throw new InvalidOperationException();
        Directory.CreateDirectory(Program.Root);
        string root=Program.Root;
        Controller.SelfTest();
        var guide=Program.GuideBytes();
        Check(Encoding.UTF8.GetString(guide).Contains("Device Selector"),"embedded guide");
        var html=Path.Combine(Program.Home,"START-HERE.html");
        if(File.Exists(html)) Check(Guard.Equal(guide,File.ReadAllBytes(html)),"packaged guide mismatch");
#if TESTS
        PreflightTests.Run();
        Check(root==Program.Root,"preflight test isolation");
        SetupTests.Run();
        Check(root==Program.Root,"setup test isolation");
#endif
        Directory.CreateDirectory(Apo.ConfigDir);
        const string original="# fixture\r\nDevice: Realtek 5.1\r\nChannel: L R C SL SR\r\nPreamp: -3 dB\r\nInclude: peace.txt\r\n";
        File.WriteAllText(Apo.MainPath,original);
        File.WriteAllText(Path.Combine(Apo.ConfigDir,"peace.txt"),"# Synthetic Peace profile\r\n");
        var a=Fixture(1);
        var b=Fixture(2);
        Program.FakeDevices.Clear();
        Check(!DacReport.Standalone().Contains("Master ("),"no report without DAC");
        Program.FakeDevices.Add(a);
        int muteCount=Program.Muted.Count;
        DacReport.Show();
        string snapshot=DacReport.Standalone();
        Check(snapshot.Contains("Channel 1 (dB)") && snapshot.Contains("Hardware flags:") &&
            !snapshot.Contains(a.Guid) && !snapshot.Contains(a.Name) && !snapshot.Contains(root) &&
            Program.Muted.Count==muteCount,"read-only DAC report");
        Check(DacReport.Snapshot(b).Contains("unavailable"),"no fallback");
        Program.FakeDevices.Add(b);
        Check(!DacReport.Standalone().Contains("Master ("),"reject ambiguous selection");
        Directory.CreateDirectory(Setup.PortableHome);
        var binary=Path.Combine(Setup.PortableHome, Program.FileName);
        File.WriteAllText(binary,"fixture binary");
        string local=Setup.InstallDir;
        using(var fresh=new AppModel())
        {
            if(preview) {
                fresh.Options.Language="ru";
                Program.SetLanguage("ru");
                using(var ui=new BridgeUI(fresh,false)) ui.Preview(root);
            }
            fresh.Install(a,new Settings(),false,true);
            Check(fresh.Running && fresh.State=="muted" && !Setup.Startup && Setup.Portable,"portable first run");
            Check(File.Exists(Path.Combine(Setup.PortableData,"settings.ini")) &&
                Directory.Exists(Path.Combine(Setup.PortableData,"backups")) &&
                !Directory.Exists(local) && !File.Exists(Path.Combine(root,"location.txt")) &&
                !File.Exists(Path.Combine(root,"uninstall.test")),"portable isolation");
            var change=fresh.Options.Clone();
            change.LimitEnabled=true;
            fresh.Save(change,true);
            Check(File.ReadAllText(Path.Combine(root,"startup.lnk"))==binary,"portable startup target");
        }
        Setup.Portable=false;
        File.WriteAllText(binary,"updated binary");
        Setup.DetectMode();
        using(var saved=new AppModel()) {
            Check(saved.ActiveInstall && saved.Startup && saved.Options.LimitEnabled,"portable relaunch");
            saved.Start();
            Check(saved.State=="muted","portable reconnect");
            try { saved.Install(a,saved.Options.Clone(),false,false); throw new Exception("unexpected mode switch"); }
            catch(InvalidOperationException) {}
            Check(saved.Running && Setup.Portable && saved.Startup,"mixed modes");
            saved.Disable();
            saved.Enable();
            Check(!Setup.Startup,"portable opt-in only");
            saved.Save(saved.Options.Clone(),true);
            saved.Uninstall();
            Check(!Setup.Startup && File.ReadAllText(binary)=="updated binary" &&
                File.ReadAllText(Apo.MainPath)==original && !Directory.Exists(local) &&
                Directory.Exists(Path.Combine(Setup.PortableData,"backups")),"detach portable");
        }
        Setup.DetectMode();
        Check(!Setup.Portable,"stale marker");
        using(var model=new AppModel())
        {
            Check(!model.Installed,"initial state");
            model.Install(a,new Settings {Language="ru",Fade=false},true);
            Check(model.Installed && model.Startup && model.State=="muted" && Audio.FakeMuted,"muted install");
            string report=model.Diagnostics();
            Check(report.Contains("Range (dB)") && report.Contains("Peace detected: True") && report.Contains("Include: True") &&
                !report.Contains(root) && !report.Contains(a.Guid),"anonymous diagnostics");
            model.Resume();
            Thread.Sleep(150);
            model.Poll();
            Check(model.State=="active" && Math.Abs(model.Gain+27.96)<0.02,"resume at 20%");
            var prefs=model.Options.Clone();
            prefs.LimitEnabled=true;
            prefs.Limit=10;
            model.Save(prefs,false);
            Check(!model.Startup && Audio.FakeMuted,"pause before ceiling change");
            model.Resume();
            Thread.Sleep(150);
            model.Poll();
            Check(model.Gain<=-39.99,"ceiling");
            model.Mute();
            model.Disable();
            Check(!model.Running && !Setup.Startup,"disable");
            Program.FakeDevices.Remove(a);
            try { model.Enable(); } catch(InvalidOperationException) {}
            Check(!model.Running && !Setup.Startup && Settings.Load(Setup.InstallDir).Endpoint==a.Id,"no fallback");
            Program.FakeDevices.Add(a);
            model.Enable();
            Check(model.Running && model.Startup,"enable");
            model.Disable();
            File.WriteAllText(Apo.GainPath,"# Managed by TempoTecVolumeBridge\r\nPreamp: 0.00 dB\r\n");
            model.Install(b,model.Options.Clone(),true);
            Check(Program.Muted.Contains(b.Id) && model.Options.Saved.Count==2 && model.State=="muted"
                && File.ReadAllText(Apo.GainPath).Contains("Copy: L=0.0 R=0.0"),"rebind did not mute");
            if(preview)
            {
                prefs=model.Options.Clone();
                prefs.Limit=30;
                model.Save(prefs,true);
                model.Resume();
                Thread.Sleep(150);
                model.Poll();
                using(var ui=new BridgeUI(model,false)) ui.Preview(root);
            }
            model.Disable();
#if TESTS
            Controller.ScenarioTest(model.Options);
#endif
            model.Uninstall();
            Check(File.ReadAllText(Apo.MainPath)==original && !File.Exists(Apo.GainPath) && !Setup.Startup,"remove");
        }
        File.WriteAllText(Path.Combine(root,"result.txt"),"PASS "+Program.Version+
            " | offline guide, diagnostics, portable, opt-in startup, relaunch, detach, curves, setup, mute, resume, ceiling, disable, no fallback, enable, rebind, uninstall, APO preservation");
    }
}
