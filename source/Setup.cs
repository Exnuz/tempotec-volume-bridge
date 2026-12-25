using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Security.Cryptography;
using System.Web.Script.Serialization;
using Microsoft.Win32;

internal static class Setup
{
    const string Name = "TempoTecVolumeBridge";
    const string Product = "TempoTec Volume Bridge";
    const string Uninstall = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\" + Name;
    static readonly JavaScriptSerializer Json = new JavaScriptSerializer();
    static readonly Stack<Action> Undo = new Stack<Action>();
    static Mutex owner;
    static string backup;
    static string dir;

    internal static bool Portable;
    internal static string PortableHome { get { return Program.Demo ? Path.Combine(Program.Root,"portable") : Program.Home; } }
    internal static string PortableData { get { return Path.Combine(PortableHome,"BridgeData"); } }
    internal static void DetectMode()
    {
        Portable = File.Exists(Path.Combine(PortableData,"manifest.json")) ||
                   File.Exists(Path.Combine(PortableData,"settings.ini"));
    }

    static string Launcher { get { return Portable ? PortableData : Program.Root ?? Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), Name + "Launcher"); } }
    internal static string BackupDir { get { return Path.Combine(Launcher, "backups"); } }
    static string Locator { get { return Path.Combine(Launcher, "location.txt"); } }
    static string Shortcut { get { return Program.Root == null ?
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), Product + ".lnk") :
        Path.Combine(Program.Root, "startup.lnk"); } }
    internal static string Exe { get { return Path.Combine(Portable ? PortableHome : InstallDir, Program.FileName); } }
    static string Manifest { get { return Path.Combine(InstallDir, "manifest.json"); } }
    static string Options { get { return Path.Combine(InstallDir, "settings.ini"); } }

    public static string InstallDir
    {
        get {
            if (dir != null) return dir;
            if (Portable) {
                if (PortableHome.StartsWith(@"\\") || (Directory.Exists(PortableData) &&
                    (File.GetAttributes(PortableData) & FileAttributes.ReparsePoint) != 0)) throw Apo.Mismatch();
                return PortableData;
            }
            string local = Path.GetFullPath(Program.Root ??
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)).TrimEnd('\\');
            string target = Path.Combine(local, Name);
            var bytes = Guard.Read(Locator);
            if (bytes != null) {
                string saved = ApoDocument.Strict.GetString(bytes).TrimStart('\uFEFF').Trim();
                if (!Path.IsPathRooted(saved)) throw Apo.Mismatch();
                target = Path.GetFullPath(saved).TrimEnd('\\');
            }
            else if (Program.Root == null && !File.Exists(Path.Combine(target, "settings.ini")) &&
                Guard.Read(Shortcut) != null) {
                // Legacy v2 could live under LocalCache. Never use a shortcut to
                // redirect an existing local install, and never follow a foreign EXE.
                dynamic link = Link(Shortcut);
                string path = link.TargetPath, args = link.Arguments;
                if (!String.IsNullOrEmpty(path) && Path.IsPathRooted(path) &&
                    (String.IsNullOrEmpty(args) || args == "--startup") &&
                    String.Equals(Path.GetFileName(path), Name + ".exe", StringComparison.OrdinalIgnoreCase))
                    target = Path.GetDirectoryName(Path.GetFullPath(path));
            }
            if (!target.StartsWith(local + "\\", StringComparison.OrdinalIgnoreCase) ||
                !String.Equals(Path.GetFileName(target), Name, StringComparison.OrdinalIgnoreCase) ||
                (Program.Root != null && !Apo.Same(target, Path.Combine(local, Name))))
                throw Apo.Mismatch();
            for (var item = new DirectoryInfo(target); item != null && item.FullName.Length > local.Length; item = item.Parent)
                if (item.Exists && (item.Attributes & FileAttributes.ReparsePoint) != 0) throw Apo.Mismatch();
            return target;
        }
    }

    static string Hash(byte[] bytes)
    {
        using (var h = SHA256.Create()) return BitConverter.ToString(h.ComputeHash(bytes)).Replace("-", "");
    }

    internal static void ValidateManifest(Settings s, bool checkExe)
    {
        Guid guid = Apo.Identity(s.Endpoint, s.EndpointGuid);
        if (!checkExe) {
            Settings disk = Settings.Load(InstallDir);
            if (disk.Endpoint != s.Endpoint || Apo.Identity(disk.Endpoint, disk.EndpointGuid) != guid ||
                !Apo.Same(disk.ConfigDir, s.ConfigDir)) throw Apo.Mismatch();
        }
        var bytes = Guard.Read(Manifest);
        if (bytes == null || !Apo.Same(s.ConfigDir, Apo.ConfigDir)) throw Apo.Mismatch();
        var values = Json.Deserialize<Dictionary<string, object>>(ApoDocument.Strict.GetString(bytes).TrimStart('\uFEFF'));
        if ((string)values["Endpoint"] != s.Endpoint || !Apo.Same((string)values["ConfigDir"], s.ConfigDir))
            throw Apo.Mismatch();
        int version = (int)values["Version"];
        if (Portable != (values.ContainsKey("Portable") && Object.Equals(values["Portable"],true)))
            throw Apo.Mismatch();
        if (version == 2) {
            // Previous PowerShell installer recorded the full endpoint but no separate GUID/hash.
            if (checkExe && (Guard.Read(Exe) == null ||
                (Program.Root == null && AssemblyName.GetAssemblyName(Exe).Name != Name))) throw Apo.Mismatch();
        }
        else if (version != 3 || (string)values["Product"] != Name ||
            Guid.ParseExact((string)values["EndpointGuid"], "B") != guid ||
            (checkExe && !Portable && (string)values["ExeSha256"] != Hash(Guard.Read(Exe) ?? new byte[0])))
            throw Apo.Mismatch();
    }

    static void Begin()
    {
        if (owner != null) throw Apo.Mismatch();
        bool created;
        var mutex = new Mutex(true, Program.Root == null ? @"Local\TempoTecVolumeBridge.Launcher" : null, out created);
        if (!created) {
            mutex.Dispose();
            throw new InvalidOperationException(Program.T("Setup is already running.", "Настройка уже выполняется."));
        }
        owner = mutex;
        try {
            dir = InstallDir;
            backup = Path.Combine(BackupDir, DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" +
                Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(backup);
        }
        catch { Confirm(); throw; }
    }

    public static void Confirm()
    {
        Undo.Clear();
        dir = null;
        backup = null;
        if (owner != null) {
            owner.ReleaseMutex();
            owner.Dispose();
            owner = null;
        }
    }

    public static void Rollback()
    {
        var errors = new List<Exception>();
        while (Undo.Count != 0) {
            try { Undo.Pop()(); }
            catch (Exception ex) { errors.Add(ex); }
        }
        Confirm();
        if (errors.Count != 0)
            throw new AggregateException(Program.T("Incomplete rollback. Check the backup before resuming.",
                "Откат выполнен частично. Проверьте резервную копию перед продолжением."), errors);
    }

    static void Snapshot(string path, byte[] bytes)
    {
        if (backup != null && bytes != null)
            File.WriteAllBytes(Path.Combine(backup, Path.GetFileName(path)), bytes);
    }

    static void Change(string path, byte[] before, byte[] after)
    {
        Snapshot(path, before);
        Guard.Replace(path, before, after);
        if (owner != null) Undo.Push(delegate { Guard.Replace(path, after, before); });
    }

    static byte[] Utf8(string text) { return ApoDocument.Strict.GetBytes(text); }

    static dynamic Link(string path)
    {
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", true));
        return shell.CreateShortcut(path);
    }

    public static bool Startup
    {
        get {
            var bytes = Guard.Read(Shortcut);
            if (bytes == null) return false;
            string target, args;
            if (Program.Root != null) {
                target = ApoDocument.Strict.GetString(bytes);
                args = "--startup";
            } else {
                dynamic link = Link(Shortcut);
                target = link.TargetPath;
                args = link.Arguments;
            }
            if (String.IsNullOrEmpty(target) || !Apo.Same(target, Exe) ||
                !(String.IsNullOrEmpty(args) || args == "--startup"))
                throw new IOException(Program.T("Startup shortcut belongs to another installation.",
                    "Ярлык автозапуска принадлежит другой установке."));
            return true;
        }
        set {
            string path = Shortcut;
            byte[] old = Guard.Read(path);
            if (!Startup && !value) return;
            if (value && !File.Exists(Exe)) throw Apo.Mismatch();
            byte[] next = null;
            if (value && Program.Root != null) next = Utf8(Exe);
            else if (value) {
                string tmp = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".lnk");
                try {
                    dynamic link = Link(tmp);
                    link.TargetPath = Exe;
                    link.Arguments = "--startup";
                    link.WorkingDirectory = Path.GetDirectoryName(Exe);
                    link.Description = Product;
                    link.Save();
                    next = File.ReadAllBytes(tmp);
                }
                finally { if (File.Exists(tmp)) File.Delete(tmp); }
            }
            Change(path, old, next);
        }
    }

    static void WriteRegistration(Dictionary<string,object> values)
    {
        if (values == null) {
            Registry.CurrentUser.DeleteSubKey(Uninstall, false);
            return;
        }
        using (var key = Registry.CurrentUser.CreateSubKey(Uninstall))
            foreach (var item in values) key.SetValue(item.Key, item.Value);
    }

    static void Register(bool enable)
    {
        string command = "\"" + Exe + "\" --uninstall";
        if (Program.Root != null) {
            string path = Path.Combine(Program.Root, "uninstall.test");
            var before = Guard.Read(path);
            if (before != null && !Guard.Equal(before, Utf8(command))) throw Apo.Mismatch();
            Change(path, before, enable ? Utf8(command) : null);
            return;
        }
        Dictionary<string,object> old = null;
        using (var key = Registry.CurrentUser.OpenSubKey(Uninstall)) {
            if (key != null) {
                if (!String.Equals(key.GetValue("UninstallString") as string, command, StringComparison.OrdinalIgnoreCase) ||
                    key.SubKeyCount != 0) throw Apo.Mismatch();
                old = key.GetValueNames().ToDictionary(n => n, n => key.GetValue(n));
            }
        }
        Undo.Push(delegate { WriteRegistration(old); });
        WriteRegistration(enable ? new Dictionary<string,object> {
            { "DisplayName", Product }, { "DisplayIcon", Exe }, { "InstallLocation", InstallDir },
            { "UninstallString", command }, { "Publisher", "Exnuz" }, { "DisplayVersion", Program.Version },
            { "NoModify", 1 }, { "NoRepair", 1 }
        } : null);
    }

    internal static Settings Existing(ApoDocument document)
    {
        if (Guard.Read(Options) == null) {
            if (document.Device != Guid.Empty || Guard.Read(Manifest) != null || (!Portable && Guard.Read(Exe) != null))
                throw Apo.Mismatch();
            return null;
        }
        Settings old = Settings.Load(InstallDir);
        ValidateManifest(old, true);
        if (document.Device != Guid.Empty && document.Device != Apo.Identity(old.Endpoint, old.EndpointGuid))
            throw Apo.Mismatch();
        return old;
    }

    static Dac Match(List<Dac> active, string endpoint, string guid, bool required)
    {
        Guid id = Apo.Identity(endpoint, guid);
        Dac match = active.SingleOrDefault(x => x.Id == endpoint);
        if (match != null && Apo.Identity(match.Id, match.Guid) != id) throw Apo.Mismatch();
        if (match == null && required) throw new InvalidOperationException(Program.T(
            "Connect the selected TempoTec and retry. The APO block was not removed.",
            "Подключите выбранный TempoTec и повторите. Блок APO оставлен на месте."));
        return match;
    }

    static void Remember(Settings s, Dac dac)
    {
        s.Saved.RemoveAll(x => String.Equals(x.Id, dac.Id, StringComparison.OrdinalIgnoreCase));
        s.Saved.Insert(0, new Dac { Id = dac.Id, Guid = dac.Guid, Name = dac.Name });
    }

    public static void Install(Dac d, Settings s, bool startup)
    {
        Begin();
        try {
            string configPath = Apo.MainPath;
            string configDir = Path.GetDirectoryName(configPath);
            string gainPath = Path.Combine(configDir, "tempotec-volume.txt");
            var document = new ApoDocument(configPath);
            Settings old = Existing(document);
            var gain = Apo.ReadGain(gainPath);
            var active = Audio.Devices();
            Dac selected = Match(active, d.Id, d.Guid, true);
            Apo.RequireAttached(selected);
            if (old != null) {
                if (!String.IsNullOrEmpty(s.Endpoint) &&
                    (old.Endpoint != s.Endpoint || Apo.Identity(s.Endpoint, s.EndpointGuid) != Guid.Parse(old.EndpointGuid)))
                    throw Apo.Mismatch();
                Remember(s, new Dac { Id = old.Endpoint, Guid = old.EndpointGuid, Name = old.DeviceName });
            }
            s.Endpoint = selected.Id;
            s.EndpointGuid = selected.Guid;
            s.ConfigDir = configDir;
            s.DeviceName = selected.Name;
            Remember(s, selected);
            string stage = Path.Combine(backup, "staged");
            Directory.CreateDirectory(stage);
            s.Save(stage);
            string src = Assembly.GetExecutingAssembly().Location;
            if (Portable && !Program.Demo && !Apo.Same(src,Exe))
                throw new IOException(Program.T("Keep the original EXE name for portable mode.", "Для Portable сохраните исходное имя EXE."));
            byte[] binary = File.ReadAllBytes(src);
            byte[] manifest = Utf8(Json.Serialize(new {
                Product = Name, Version = 3, Portable, s.Endpoint, s.EndpointGuid, s.ConfigDir,
                ExeSha256 = Hash(binary), Backup = backup
            }));
            byte[] config = Utf8(document.Text);
            byte[] updated = Utf8(document.Bind(Guid.Parse(s.EndpointGuid)));
            Snapshot(configPath, config);
            Snapshot(gainPath, gain);
            bool hadStartup = Startup; // reject foreign links before muting
            if (!Apo.Same(configPath, Apo.MainPath) || !Guard.Equal(Guard.Read(configPath), config)) throw Apo.Mismatch();
            if (old != null && old.Endpoint != selected.Id && Match(active, old.Endpoint, old.EndpointGuid, false) != null)
                Audio.Mute(old.Endpoint);
            Audio.Mute(selected.Id);
            // Never make an old, possibly 0 dB gain visible to a newly bound DAC.
            // Rollback also leaves existing installations muted.
            Guard.Replace(gainPath, gain, Utf8(Apo.Silence));
            if (gain == null && document.Device == Guid.Empty)
                Undo.Push(delegate {
                    if (Guard.Equal(Guard.Read(configPath), config))
                        Guard.Replace(gainPath, Utf8(Apo.Silence), null);
                });
            Directory.CreateDirectory(InstallDir);
            if (!Portable && !Apo.Same(src, Exe)) Change(Exe, Guard.Read(Exe), binary);
            Change(Options, Guard.Read(Options), File.ReadAllBytes(Path.Combine(stage, "settings.ini")));
            Change(Manifest, Guard.Read(Manifest), manifest);
            if (!Portable) Change(Locator, Guard.Read(Locator), Utf8(InstallDir));
            if (!Guard.Equal(Guard.Read(gainPath), Utf8(Apo.Silence))) throw Apo.Mismatch();
            Change(configPath, config, updated);
            Apo.Validate(s);
            if (!Portable) Register(true);
            if (startup || hadStartup) Startup = startup;
            // Caller verifies readiness before Confirm. Do not unmute here.
        }
        catch { Rollback(); throw; }
    }

    public static void Remove()
    {
        Begin();
        try {
            string configPath = Apo.MainPath;
            string gainPath = Path.Combine(Path.GetDirectoryName(configPath), "tempotec-volume.txt");
            var document = new ApoDocument(configPath);
            Settings old = Existing(document);
            if (old == null) { Confirm(); return; }
            if (document.Device == Guid.Empty) throw Apo.Mismatch();
            var gain = Apo.ReadGain(gainPath);
            Match(Audio.Devices(), old.Endpoint, old.EndpointGuid, true);
            bool hadStartup = Startup;
            if (!Apo.Same(configPath, Apo.MainPath) || !Guard.Equal(Guard.Read(configPath), Utf8(document.Text))) throw Apo.Mismatch();
            Audio.Mute(old.Endpoint);
            if (hadStartup) Startup = false;
            if (!Portable) Register(false);
            Change(configPath, Utf8(document.Text), Utf8(document.Remove()));
            if (gain != null) Change(gainPath, gain, null);
            string events = Path.Combine(InstallDir, "events.log");
            var log = Guard.Read(events);
            byte[] header = Utf8("# TempoTecVolumeBridge events v1\r\n");
            if (log != null && log.Take(header.Length).SequenceEqual(header))
                Change(events, log, null);
            foreach (var device in old.Saved.Concat(new [] {
                new Dac { Id = old.Endpoint, Guid = old.EndpointGuid } }).GroupBy(x => x.Guid).Select(g => g.First())) {
                string path = Path.Combine(InstallDir, "level-" + Apo.Identity(device.Id, device.Guid).ToString("B") + ".ini");
                byte[] level = Guard.Read(path);
                if (level != null && ApoDocument.Strict.GetString(level).StartsWith("# TempoTecVolumeBridge level v1\r\n" + device.Id + "\r\n", StringComparison.Ordinal))
                    Change(path, level, null);
            }
            foreach (string path in Portable ? new [] { Options, Manifest } : new [] { Options, Manifest, Locator, Exe })
                Change(path, Guard.Read(path), null);
            string removedDir = InstallDir;
            Confirm();
            // Leave all unknown files (including user notes) and backups in place.
            try { if (!Directory.EnumerateFileSystemEntries(removedDir).Any()) Directory.Delete(removedDir); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        catch { Rollback(); throw; }
    }
}
