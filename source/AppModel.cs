using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;

internal sealed class AppModel : IDisposable
{
    Controller controller;
    MuteKey key;
    public Action Close=delegate {};
    public Settings Options {get; private set;}
    public bool Installed {get; private set;}
    public bool ActiveInstall {get {return Installed && Program.InstalledPath;} }
    public bool UpdateAvailable {get; private set;}
    public bool Startup {get; private set;}
    public bool Running {get {return controller!=null;} }
    public bool Busy {get; private set;}
    public bool ApoOK {get; private set;}
    public string State {get {return Running ? controller.State : "stopped";} }
    public string Message {get {return Running ? controller.Message : T("Control stopped","Управление остановлено");} }
    public int Percent {get {return Running ? controller.Percent : 0;} }
    public double Gain {get {return Running ? controller.Gain : -120;} }
    string previous="", previousState="";
    DateTime check;
    static string T(string en,string ru) { return Program.T(en,ru); }
    static string Exe {get {return Setup.Exe;} }
    public AppModel()
    {
        Installed=File.Exists(Path.Combine(Setup.InstallDir,"settings.ini"));
        Options=Installed ? Settings.Load(Setup.InstallDir) : new Settings();
        Program.SetLanguage(Options.Language);
        if(Installed)
        {
            Startup=Setup.Startup;
            if(!ActiveInstall && File.Exists(Exe))
            {
                Version v;
                UpdateAvailable=!Version.TryParse(FileVersionInfo.GetVersionInfo(Exe).FileVersion,out v) ||
                    v<new Version(Program.NumericVersion+".0");
            }
            CheckApo();
        }
    }
    void CheckApo()
    {
        try { Apo.Validate(Options); ApoOK=true; }
        catch { ApoOK=false; }
        check=DateTime.UtcNow.AddSeconds(5);
    }
    public List<Dac> Devices() { return Audio.Devices(); }
    public bool Attached(Dac d) { return Apo.Attached(d); }
    static void CheckDevice(Dac d)
    {
        if(d==null || !Audio.Devices().Any(x=>x.Id==d.Id && String.Equals(x.Guid,d.Guid,StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException(T("Connect the selected DAC. No other output will be used.",
                "Подключите выбранный ЦАП. Другие выходы использоваться не будут."));
        Apo.RequireAttached(d);
    }
    static Dac Selected(Settings s) { return new Dac {Id=s.Endpoint,Guid=s.EndpointGuid,Name=s.DeviceName}; }

    public static IDisposable LockSetup()
    {
        if(Program.Demo) return null;
        bool created;
        var gate=new Mutex(false,Program.Prefix+"Operation",out created);
        if(created) return gate;
        gate.Dispose();
        throw new IOException(T("Another setup is running.","Уже выполняется другая настройка."));
    }

    public void Start()
    {
        if(!ActiveInstall || Running) return;
        controller=new Controller(Options);
        Poll();
        try { ApplyKey(Options.Hotkey); }
        catch(Exception ex) { Program.Log("hotkey-busy"); if(!Program.Demo) Program.Error(ex); }
    }

    public bool Poll()
    {
        if(Running) controller.Tick();
        if(Installed && DateTime.UtcNow>=check) CheckApo();
        string stamp=State+"|"+Message+"|"+Percent+"|"+Gain+"|"+ApoOK+"|"+Startup;
        if(stamp==previous) return false;
        previous=stamp;
        if(Running && State!=previousState) { previousState=State; Program.Log(State); }
        return true;
    }

    public void Mute()
    {
        if(!Running || Busy) throw new InvalidOperationException(Message);
        controller.Mute();
        Poll();
    }

    public void Resume()
    {
        if(!Running || Busy) throw new InvalidOperationException(Message);
        controller.Resume();
        Poll();
    }

    void ApplyKey(bool enabled)
    {
        if(Program.Demo) return;
        if(enabled && key==null) key=new MuteKey(Mute);
        if(!enabled && key!=null) { key.Dispose(); key=null; }
    }

    public void Save(Settings options,bool startup)
    {
        if(!ActiveInstall) throw Apo.Mismatch();
        using(LockSetup())
        {
            options.Validate();
            Settings current=Settings.Load(Setup.InstallDir);
            if(options.Endpoint!=Options.Endpoint || current.Endpoint!=Options.Endpoint ||
                options.EndpointGuid!=Options.EndpointGuid || options.ConfigDir!=Options.ConfigDir)
                throw Apo.Mismatch();
            // Pause before a curve or ceiling change can expose a higher level.
            if(Running && State=="active" && (options.Curve!=Options.Curve || options.Limit!=Options.Limit ||
                options.LimitEnabled!=Options.LimitEnabled)) Mute();
            bool was=Setup.Startup;
            try
            {
                ApplyKey(Running && options.Hotkey);
                if(startup!=was) Setup.Startup=startup;
                options.Save(Setup.InstallDir);
            }
            catch
            {
                ApplyKey(Running && Options.Hotkey);
                if(startup!=was) Setup.Startup=was;
                throw;
            }
            Startup=startup;
            // Keep the controller's reference stable across a settings change.
            Options.Curve=options.Curve; Options.MuteOnReconnect=options.MuteOnReconnect;
            Options.Limit=options.Limit; Options.LimitEnabled=options.LimitEnabled;
            Options.Language=options.Language; Options.Fade=options.Fade;
            Options.Hotkey=options.Hotkey; Options.Dark=options.Dark;
            Program.SetLanguage(options.Language);
            Poll();
        }
    }

    public static void StartInstalled(bool verify)
    {
        if(Program.Demo) throw new InvalidOperationException();
        if(!verify)
        {
            Settings s=Settings.Load(Setup.InstallDir);
            Setup.ValidateManifest(s,true);
            Version v;
            if(!Version.TryParse(FileVersionInfo.GetVersionInfo(Exe).FileVersion,out v) || v<new Version(1,0,0,0))
                throw new InvalidOperationException(T("Run the setup wizard to upgrade first.","Сначала обновите Bridge через мастер установки."));
            CheckDevice(Selected(s));
            Apo.Validate(s);
            if(Program.IsRunning) { Program.Signal("Enable"); return; }
        }
        string nonce=Guid.NewGuid().ToString("N");
        using(var ready=new EventWaitHandle(false,EventResetMode.ManualReset,Program.Prefix+"Ready."+nonce))
        using(var p=Process.Start(new ProcessStartInfo(Exe,(verify ? "--startup " : "--enable ")+nonce) {
            UseShellExecute=false, WorkingDirectory=Path.GetDirectoryName(Exe) }))
        {
            for(int i=0;i<150;i++)
            {
                if(ready.WaitOne(100)) return;
                if(p.HasExited) break;
            }
            if(!p.HasExited) Program.StopExisting();
            throw new InvalidOperationException(T("The installed bridge did not confirm readiness. Check the DAC and APO.",
                "Bridge не подтвердил готовность. Проверьте ЦАП и APO."));
        }
    }

    public void Install(Dac d,Settings options,bool startup)
    {
        Install(d, options, startup, Setup.Portable);
    }

    public void Install(Dac d,Settings options,bool startup,bool portable)
    {
        CheckDevice(d);
        if(Installed && portable!=Setup.Portable) throw Apo.Mismatch();
        bool inPlace=Program.InstalledPath;
        bool priorMode=Setup.Portable;
        using(LockSetup())
        {
            Busy=true;
            try
            {
                if(inPlace) Dispose();
                else if(!Installed && Program.IsRunning)
                    throw new InvalidOperationException(T("Disconnect the existing bridge before changing modes.",
                        "Сначала отключите прежнюю привязку через удаление Bridge."));
                else if(Installed) Program.StopExisting();
                Setup.Portable=portable;
                Setup.Install(d,options.Clone(),startup);
                try
                {
                    if(inPlace)
                    {
                        Options=Settings.Load(Setup.InstallDir);
                        Installed=true; Startup=Setup.Startup;
                        Program.SetLanguage(Options.Language);
                        CheckApo();
                        Start();
                        if(!ApoOK || State!="muted") throw new InvalidOperationException(Message);
                    }
                    else StartInstalled(true);
                    Setup.Confirm();
                }
                catch
                {
                    try { if(inPlace) Dispose(); else Program.StopExisting(); }
                    finally { Setup.Rollback(); }
                    Installed=File.Exists(Path.Combine(Setup.InstallDir,"settings.ini"));
                    Options=Installed ? Settings.Load(Setup.InstallDir) : new Settings();
                    Startup=Installed && Setup.Startup;
                    throw;
                }
                if(!inPlace) Quit();
            }
            catch { Setup.Portable=priorMode; throw; }
            finally { Busy=false; }
        }
    }

    public void Disable()
    {
        using(LockSetup())
        {
            Dispose();
            if(!ActiveInstall) Program.StopExisting();
            Setup.Startup=false;
            Startup=false;
            Program.Log("disabled");
        }
    }
    public void Enable()
    {
        if(!ActiveInstall) { StartInstalled(false); return; }
        CheckDevice(Selected(Options));
        Apo.Validate(Options);
        Start();
        if(State=="error" || State=="waiting") throw new InvalidOperationException(Message);
        if(!Setup.Portable) Setup.Startup=true;
        Startup=Setup.Startup;
    }
    public void Uninstall()
    {
        if(Program.Demo)
        {
            Dispose();
            Setup.Remove();
            Installed=false;
        }
        else Program.StartRemover();
    }
    public string Diagnostics()
    {
        var review=Preflight.Check(Installed ? Selected(Options) : null);
        return String.Format(CultureInfo.InvariantCulture,
            "TempoTec Volume Bridge {0} · x64"+(Setup.Portable ? " · Portable" : "")+"\r\nWindows {1}\r\nInstalled: {2}   Startup: {3}\r\n"+
            "State: {4}   APO checks: {5}\r\nWindows: {6}%   Gain: {7:F2} dB\r\n"+
            "Curve: {8}   Limit: {9}   Fade: {10}\r\nMute on reconnect: {11}   Hotkey: {12}\r\n"+
            "Saved DACs: {13}\r\nEqualizer APO: {14}   Attached: {15}\r\n"+
            "Config valid: {16}   Write access: {17}\r\n{18}: {19}   Editor: {20}\r\n"+
            "Peace detected: {21}   Include: {22}\r\nRepair needed: {23}\r\nShared mode only. No signal test.",
            Program.Version,Environment.OSVersion.Version,Installed,Startup,State,ApoOK,Percent,Gain,
            Options.Curve,Options.LimitEnabled ? Options.Limit+"%" : "off",Options.Fade,Options.MuteOnReconnect,
            key!=null,Options.Saved.Count,review.Installed ? (String.IsNullOrEmpty(review.Version) ? "detected" : review.Version) : "not found",
            review.Attached,review.Valid,review.Writable,review.SelectorName,review.SelectorAvailable,
            review.EditorAvailable,review.Peace,review.PeaceIncluded,review.NeedsRepair) +
            (Installed ? "\r\n"+DacReport.Snapshot(Selected(Options)) : "");
    }
    public void OpenFolder() { if(!Program.Demo) Process.Start("explorer.exe","\""+(Installed ? Setup.InstallDir : Program.Home)+"\""); }
    public void Updates() { if(!Program.Demo) Process.Start("https://github.com/Exnuz/tempotec-volume-bridge/releases/latest"); }
    public void Quit() { Dispose(); Close(); }
    public void Dispose()
    {
        ApplyKey(false);
        if(controller!=null) { controller.Dispose(); controller=null; }
    }
}
