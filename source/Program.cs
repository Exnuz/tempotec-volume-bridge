using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Reflection;

[assembly: AssemblyInformationalVersion(Program.Version)]
[assembly: AssemblyTitle("TempoTec Volume Bridge")]
[assembly: AssemblyProduct("TempoTec Volume Bridge")]
[assembly: AssemblyCompany("Exnuz")]
[assembly: AssemblyVersion(Program.NumericVersion+".0")]
[assembly: AssemblyFileVersion(Program.NumericVersion+".0")]

internal static class Program
{
    public const string NumericVersion = "1.3.0";
    public const string Version = NumericVersion+"-beta.1";
    public const string FileName = "TempoTecVolumeBridge.exe";
    public static readonly string Home=AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
    internal const string Prefix=@"Local\TempoTecVolumeBridge.";
    public static string Root;
    public static bool Demo { get { return Root!=null; } }
    public static List<Dac> FakeDevices=new List<Dac>();
    public static List<string> Muted=new List<string>();
    public static void FakeMute(string id) { Muted.Add(id); }
    public static Icon Icon;
    static bool russian=CultureInfo.CurrentUICulture.TwoLetterISOLanguageName=="ru";
    public static void SetLanguage(string lang)
    {
        russian=lang=="ru" || (lang=="auto" && CultureInfo.CurrentUICulture.TwoLetterISOLanguageName=="ru");
    }
    public static string T(string en,string ru) { return russian ? ru : en; }
    public static void DownloadApo()
    {
        if(!Demo) Process.Start("https://sourceforge.net/projects/equalizerapo/");
    }

    // Installed copies keep the complete offline guide even after ZIP cleanup.
    internal static byte[] GuideBytes()
    {
        using(var resource=Assembly.GetExecutingAssembly().GetManifestResourceStream("Guide.gz"))
        using(var inflated=new System.IO.Compression.GZipStream(resource,System.IO.Compression.CompressionMode.Decompress))
        using(var output=new MemoryStream())
        {
            inflated.CopyTo(output);
            return output.ToArray();
        }
    }

    public static void OpenGuide()
    {
        if(Demo) return;
        var data=GuideBytes();
        string path=Path.Combine(Home,"START-HERE.html");
        if(!File.Exists(path) || !Guard.Equal(Guard.Read(path),data))
        {
            path=Path.Combine(Path.GetTempPath(),"TempoTec-"+Guid.NewGuid().ToString("N")+".html");
            using(var output=new FileStream(path,FileMode.CreateNew,FileAccess.Write))
                output.Write(data,0,data.Length);
        }
        try { Process.Start(new ProcessStartInfo(new Uri(path).AbsoluteUri+T("#en","#ru")){ UseShellExecute=true }); }
        catch(System.ComponentModel.Win32Exception) { Process.Start(new ProcessStartInfo(path){ UseShellExecute=true }); }
    }
    public static bool InstalledPath
    {
        get { return Demo || Setup.Portable || String.Equals(Home,Setup.InstallDir.TrimEnd('\\'),StringComparison.OrdinalIgnoreCase); }
    }
    public static bool IsRunning
    {
        get { Mutex m; if (Demo || !Mutex.TryOpenExisting(Prefix+"Instance",out m)) return false;
              m.Dispose(); return true; }
    }
    public static void Signal(string name)
    {
        EventWaitHandle h;
        if(!Demo && EventWaitHandle.TryOpenExisting(Prefix+name,out h)) using(h) h.Set();
    }
    public static void ShowExisting() { Signal("Open"); }
    public static void StopExisting()
    {
        if (Demo) return;
        Signal("Stop");
        using (var p=Process.GetCurrentProcess())
        {
            foreach (var other in Process.GetProcessesByName("TempoTecVolumeBridge"))
            using(other)
            {
                if (other.Id==p.Id || other.SessionId!=p.SessionId) continue;
                try
                {
                    if (String.Equals(other.MainModule.FileName,Setup.Exe,StringComparison.OrdinalIgnoreCase)
                        && !other.WaitForExit(6000)) throw new IOException(T("Close the running bridge first.","Сначала закройте запущенный Bridge."));
                }
                catch(InvalidOperationException) { if (!other.HasExited) throw; }
            }
        }
        if(IsRunning) throw new IOException(T("Another instance is busy.","Другой экземпляр занят."));
    }

    public static void Log(string state)
    {
        try
        {
            string folder=Setup.InstallDir;
            if(!Directory.Exists(folder)) return;
            string log=Path.Combine(folder,"events.log");
            if(File.Exists(log))
            {
                if((File.GetAttributes(log)&FileAttributes.ReparsePoint)!=0) return;
                using(var reader=new StreamReader(log))
                    if(reader.ReadLine()!="# TempoTecVolumeBridge events v1") return;
            }
            FileMode mode=File.Exists(log) && new FileInfo(log).Length>65536 ? FileMode.Create : FileMode.Append;
            using(var writer=new StreamWriter(new FileStream(log,mode,FileAccess.Write,FileShare.Read)))
            {
                if(writer.BaseStream.Length==0) writer.WriteLine("# TempoTecVolumeBridge events v1");
                writer.WriteLine(DateTime.UtcNow.ToString("u")+" "+state);
            }
        }
        catch(IOException) {} catch(UnauthorizedAccessException) {} catch(InvalidOperationException) {}
    }

    public static void Error(Exception e)
    {
        if (Demo) throw e;
        MessageBox.Show(e.Message,"TempoTec Volume Bridge",MessageBoxButtons.OK,MessageBoxIcon.Error);
    }

    [STAThread]
    static int Main(string[] args)
    {
        string action=args.Length==0 ? "" : args[0];
        bool testing=action=="--self-test" || action=="--preview";
#if TESTS
        if (!testing) return 3;
#endif
        try
        {
            if(testing) Root=Path.Combine(Home,"test-"+Guid.NewGuid().ToString("N"));
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            using(Icon=System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath))
            {
                if(testing) { Simulation.Run(action=="--preview"); return 0; }
                if(action=="--dac-report") { DacReport.Show(); return 0; }
                Setup.DetectMode();
                if(action=="--stop") { StopExisting(); return 0; }
                if(action=="--uninstall")
                {
                    if(InstalledPath && !Setup.Portable) { StartRemover(); return 0; }
                    if(MessageBox.Show(T(
                        "Stop playback. Remove the bridge and its APO block? The selected DAC must be connected and will be muted.",
                        "Остановите воспроизведение. Удалить Bridge и его блок APO? Выбранный ЦАП должен быть подключён и будет заглушён."),
                        "TempoTec Volume Bridge",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes) return 0;
                    using(AppModel.LockSetup()) { StopExisting(); Setup.Remove(); }
                    MessageBox.Show(T("Removed. Keep the hardware volume low before unmuting.","Удалено. Перед снятием заглушения снизьте аппаратную громкость."),"TempoTec Volume Bridge");
                    return 0;
                }
                if(action=="--disable") { using(AppModel.LockSetup()) { StopExisting(); Setup.Startup=false; } return 0; }
                if(action=="--enable" && !InstalledPath) { using(AppModel.LockSetup()) AppModel.StartInstalled(false); return 0; }
                if(action!="" && action!="--startup" && action!="--install" && action!="--enable" && action!="--status")
                    throw new ArgumentException("Unknown option");
                if(!InstalledPath && action=="--startup") throw new InvalidOperationException("Run setup first.");
                if(!InstalledPath && (action=="" || action=="--status"))
                {
                    string target=Path.Combine(Setup.InstallDir,FileName);
                    Version v;
                    if(File.Exists(target) && System.Version.TryParse(FileVersionInfo.GetVersionInfo(target).FileVersion,out v) &&
                        v>=new Version(NumericVersion+".0") && File.Exists(Path.Combine(Setup.InstallDir,"settings.ini")))
                    {
                        Setup.ValidateManifest(Settings.Load(Setup.InstallDir),true);
                        Process.Start(new ProcessStartInfo(target,action) { UseShellExecute=false,WorkingDirectory=Setup.InstallDir }).Dispose();
                        return 0;
                    }
                }
                return Run(action,args);
            }
        }
        catch(Exception ex)
        {
            if(testing) { try { File.WriteAllText(Path.Combine(Home,"self-test-error.txt"),ex.ToString()); } catch {} }
            else if((action!="--startup" && action!="--enable") || args.Length!=2) Error(ex);
            return 1;
        }
    }

    public static void StartRemover()
    {
        if(Demo) throw new InvalidOperationException();
        if(Setup.Portable) {
            Process.Start(new ProcessStartInfo(Application.ExecutablePath,"--uninstall"){ UseShellExecute=false,WorkingDirectory=Home }).Dispose();
            return;
        }
        string dir=Directory.CreateDirectory(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "TempoTecVolumeBridgeLauncher","backups","remover-"+Guid.NewGuid().ToString("N"))).FullName;
        string tool=Path.Combine(dir,"Remove.exe");
        File.Copy(Application.ExecutablePath,tool);
        Process.Start(new ProcessStartInfo(tool,"--uninstall"){ UseShellExecute=false,WorkingDirectory=dir }).Dispose();
    }

    static int Run(string action,string[] args)
    {
        bool installed=InstalledPath;
        bool created;
        using(var mutex=new Mutex(false,Prefix+(installed ? "Instance" : "Wizard"),out created))
        {
            if(!created) { Signal(installed ? (action=="--enable" ? "Enable" : "Open") : "WizardOpen"); return 0; }
            using(var stop=new EventWaitHandle(false,EventResetMode.AutoReset,Prefix+(installed ? "Stop" : "WizardStop")))
            using(var open=new EventWaitHandle(false,EventResetMode.AutoReset,Prefix+(installed ? "Open" : "WizardOpen")))
            using(var enable=new EventWaitHandle(false,EventResetMode.AutoReset,Prefix+(installed ? "Enable" : "WizardEnable")))
            using(var timer=new System.Windows.Forms.Timer {Interval=100})
            using(var model=new AppModel())
            {
                if(installed && !model.Installed) throw new InvalidOperationException(T(
                    "Extract the ZIP outside the install directory and start setup again.",
                    "Распакуйте ZIP вне папки установки и запустите настройку ещё раз."));
                if(installed && action!="--status" && action!="--enable") model.Start();
                if(action=="--enable") model.Enable();
                bool readyRequest=(action=="--startup" || action=="--enable") && args.Length==2;
                if(readyRequest && (!model.Running || (model.State!="muted" && (action!="--enable" || model.State!="active")) || !model.ApoOK))
                    throw new InvalidOperationException(model.Message);
                using(var ui=new BridgeUI(model,action!="--startup" || readyRequest || model.State=="error"))
                {
                    model.Close=ui.Shutdown;
                    if(readyRequest) Signal("Ready."+Guid.ParseExact(args[1],"N").ToString("N"));
                    timer.Tick+=delegate {
                        if(stop.WaitOne(0)) { timer.Stop(); ui.Shutdown(); return; }
                        if(open.WaitOne(0)) ui.Open();
                        if(enable.WaitOne(0)) { try { model.Enable(); } catch(Exception e) { Error(e); } ui.Open(); }
                        if(!model.Busy && model.Poll()) ui.RefreshState();
                    };
                    timer.Start();
                    Application.Run(ui);
                    timer.Stop();
                }
            }
        }
        return 0;
    }
}

internal sealed class MuteKey : NativeWindow, IDisposable
{
    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr hwnd,int id,uint mod,uint key);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hwnd,int id);
    readonly Action mute;
    public MuteKey(Action action)
    {
        mute=action;
        CreateHandle(new CreateParams {Parent=new IntPtr(-3)});
        if (!RegisterHotKey(Handle,1,0x4003,(uint)Keys.M))
        {
            DestroyHandle();
            throw new InvalidOperationException(Program.T("Ctrl+Alt+M is unavailable.","Сочетание Ctrl+Alt+M занято."));
        }
    }
    protected override void WndProc(ref Message m)
    {
        if(m.Msg==0x312) { try { mute(); } catch(Exception ex) { Program.Error(ex); } }
        else base.WndProc(ref m);
    }
    public void Dispose() { UnregisterHotKey(Handle,1); DestroyHandle(); }
}
