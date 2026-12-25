using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.RegularExpressions;
using Microsoft.Win32;

// A read-only snapshot for the wizard and diagnostics. Setup repeats all safety
// checks when applying changes. A successful ACL check is not a write test.
internal sealed class Preflight
{
    public bool Installed, Attached, Writable, Valid, Peace, PeaceIncluded, TargetConnected;
    public bool SelectorAvailable, EditorAvailable, BackupAvailable, NeedsRepair;
    public string Version = "", Message = "", Fragment = "", SelectorName = "Device Selector";
    public bool Ready { get { return Installed && Valid && Writable && TargetConnected && Attached; } }

    const string Key = @"HKEY_LOCAL_MACHINE\SOFTWARE\EqualizerAPO";
    const string Uninstall = @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\EqualizerAPO";
    static string T(string en, string ru) { return Program.T(en, ru); }

    static string RegistryString(string key, string name)
    {
        if (Program.Demo) return null;
        try { return Registry.GetValue(key, name, null) as string; } catch { return null; }
    }

    // Only trusted machine registration or the standard installation location.
    // Never launch the contents of ConfigPath, a selected folder or an uninstall string.
    internal static string ToolDirectory(params string[] candidates)
    {
        foreach (string candidate in candidates) {
            if (String.IsNullOrWhiteSpace(candidate)) continue;
            try {
                string path = candidate.Trim().Trim('"');
                if (!Regex.IsMatch(path, @"^[A-Za-z]:[\\/]")) continue;
                path = Path.GetFullPath(path).TrimEnd('\\');
                if (path.Length <= 3 || (Program.Demo && !path.StartsWith(
                    Path.GetFullPath(Program.Root).TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase))) continue;
                if (Find(path, "EqualizerAPO.dll") != null) return path;
            } catch { /* try remaining registrations */ }
        }
        return null;
    }

    static string Tools()
    {
        if (Program.Demo) return Path.Combine(Program.Root, "apo-tools");
        string path = ToolDirectory(RegistryString(Key,"InstallPath"), RegistryString(Uninstall,"InstallLocation"));
        if (path != null) return path;
        try {
            using (var objects = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Classes\AudioEngine\AudioProcessingObjects")) {
                if (objects != null) foreach (string id in objects.GetSubKeyNames()) {
                    Guid value;
                    if (!Guid.TryParseExact(id, "B", out value)) continue;
                    string dll = RegistryString(@"HKEY_LOCAL_MACHINE\SOFTWARE\Classes\CLSID\" +
                        value.ToString("B") + @"\InprocServer32", "");
                    if (String.IsNullOrWhiteSpace(dll)) continue;
                    dll = dll.Trim().Trim('"');
                    if (!dll.EndsWith(@"\EqualizerAPO.dll", StringComparison.OrdinalIgnoreCase)) continue;
                    path = ToolDirectory(Path.GetDirectoryName(dll));
                    if (path != null) return path;
                }
            }
        } catch { /* no registration accessible */ }
        return ToolDirectory(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "EqualizerAPO"));
    }

    static string Find(string path, params string[] names)
    {
        if (path == null || !Directory.Exists(path) ||
            (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) return null;
        foreach (string name in names) {
            string file = Path.Combine(path, name);
            if (File.Exists(file) && (File.GetAttributes(file) & FileAttributes.ReparsePoint) == 0) return file;
        }
        return null;
    }

    static string Selector(string tools) { return Find(tools, "DeviceSelector.exe", "Configurator.exe"); }

    void DetectTools()
    {
        string tools = Tools();
        string dll = Find(tools, "EqualizerAPO.dll");
        string selector = Selector(tools);
        if (Program.Demo && !Directory.Exists(tools)) {
            // Normal demo fixtures model an installation through an isolated config folder.
            Installed = EditorAvailable = SelectorAvailable = Directory.Exists(Apo.ConfigDir);
            if (Installed) Version = "1.4.2";
            return;
        }
        Installed = dll != null;
        SelectorAvailable = selector != null;
        if (String.Equals(Path.GetFileName(selector), "Configurator.exe", StringComparison.OrdinalIgnoreCase))
            SelectorName = "Configurator";
        EditorAvailable = Find(tools, "Editor.exe") != null;
        if (!Installed || Program.Demo) return;
        string version = RegistryString(Uninstall, "DisplayVersion");
        System.Version parsed;
        if (!System.Version.TryParse(version, out parsed)) {
            if (!System.Version.TryParse(FileVersionInfo.GetVersionInfo(dll).FileVersion, out parsed)) return;
        }
        Version = parsed.ToString();
    }

    static void CheckGain(string path)
    {
        if (!File.Exists(path)) return;
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) throw Apo.Mismatch();
        // Another instance may be writing by atomic replacement during inspection.
        using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) {
            if (file.Length > 4096) throw Apo.Mismatch();
            using (var reader = new BinaryReader(file)) Apo.ValidateGain(reader.ReadBytes((int)file.Length));
        }
    }

    public static Preflight Check(Dac d)
    {
        var result = new Preflight();
        try { result.BackupAvailable = Directory.Exists(Setup.BackupDir); } catch { }
        try { result.DetectTools(); } catch { }
        if (!result.Installed) {
            result.Message = T("Install Equalizer APO or check its installation folder.",
                "Установите Equalizer APO или проверьте папку установки.");
            return result;
        }

        Guid selected = Guid.Empty;
        if (d != null) {
            try {
                selected = Apo.Identity(d.Id, d.Guid);
                result.TargetConnected = Audio.Devices().Exists(x => x.Id == d.Id &&
                    String.Equals(x.Guid, d.Guid, StringComparison.OrdinalIgnoreCase));
                result.Attached = result.TargetConnected && Apo.Attached(d);
            } catch { /* a disconnected or ambiguous endpoint is never selected */ }
        }

        string path, gain;
        try {
            path = Apo.MainPath;
            gain = Apo.GainPath;
            result.Peace = Find(Path.GetDirectoryName(path), "Peace.exe", "peace.txt") != null;
            if (!File.Exists(path)) throw Apo.Mismatch();
        }
        catch {
            result.Message = T("Check Equalizer APO ConfigPath and config.txt.",
                "Проверьте ConfigPath Equalizer APO и наличие config.txt.");
            return result;
        }
        try { result.Writable = CanReplace(path, gain); } catch { }
        ApoDocument doc;
        try {
            doc = new ApoDocument(path);
            result.PeaceIncluded = doc.PeaceIncluded;
            result.Peace |= doc.PeaceIncluded;
            result.NeedsRepair = Setup.Existing(doc) != null &&
                (doc.Device == Guid.Empty || !File.Exists(gain));
            CheckGain(gain);
            if (selected != Guid.Empty) result.Fragment = doc.Fragment(selected);
            result.Valid = true;
        }
        catch {
            result.Message = T("Check UTF-8, block ownership, duplicate Includes and tempotec-volume.txt.",
                "Проверьте UTF-8, привязку блока, дубли Include и tempotec-volume.txt.");
            return result;
        }

        if (!result.Writable)
            result.Message = T("Check write access to the APO folder and read-only files.",
                "Проверьте права записи в папку APO и атрибут «Только чтение».");
        else if (d != null && !result.TargetConnected)
            result.Message = T("Reconnect the selected DAC and check its GUID.",
                "Подключите выбранный ЦАП и проверьте его GUID.");
        else if (d != null && !result.Attached)
            result.Message = T("Enable this output in ", "Включите выход в ") + result.SelectorName +
                T(" and allow audio enhancements.", " и разрешите улучшения звука.");
        else if (result.NeedsRepair)
            result.Message = T("Missing Bridge block or volume file. Use Diagnostics → Repair APO.",
                "Нет блока Bridge или файла громкости. Нажмите «Диагностика → Восстановить APO».");
        else if (doc.PeaceMissing)
            result.Message = T("Peace Include found but peace.txt is missing. Check the EQ profile.",
                "Есть Include Peace, но файл peace.txt не найден. Проверьте профиль EQ.");
        else if (result.Peace && !result.PeaceIncluded)
            result.Message = T("Peace files found without a peace.txt Include. Check the EQ profile.",
                "Файлы Peace найдены без Include для peace.txt. Проверьте профиль EQ.");
        else if (!result.SelectorAvailable)
            result.Message = T("Device Selector not found. Check the APO installation.",
                "Device Selector не найден. Проверьте установку APO.");
        else if (d == null)
            result.Message = T("APO configuration is ready. Select an output to check its binding.",
                "Конфигурация APO готова. Выберите выход для проверки привязки.");
        else
            result.Message = T("Output and APO configuration checked. No audio test performed.",
                "Выход и конфигурация APO проверены. Звук не тестировался.");
        return result;
    }

    public static void OpenSelector() { if (!Program.Demo) Launch(Selector(Tools())); }
    public static void OpenEditor() { if (!Program.Demo) Launch(Find(Tools(), "Editor.exe")); }

    static void Launch(string file)
    {
        if (file == null) throw new FileNotFoundException(T("APO tool not found.", "Утилита APO не найдена."));
        // Device Selector requires its own working directory. Opening the tool
        // does not pass silent setup or restart commands.
        using (Process.Start(new ProcessStartInfo(file) {
            WorkingDirectory = Path.GetDirectoryName(file), UseShellExecute = true })) { }
    }

    public static void OpenBackups()
    {
        if (Program.Demo) return;
        string path = Setup.BackupDir;
        if (!Directory.Exists(path)) throw new DirectoryNotFoundException(
            T("No backups yet.", "Резервных копий пока нет."));
        using (Process.Start(new ProcessStartInfo(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), "\"" + path + "\"") {
                UseShellExecute = false })) { }
    }

    // Test the effective caller's rights without creating a temporary file,
    // opening the live config for write or locking the gain file.
    static bool CanReplace(string path, string gain)
    {
        bool existingGain = File.Exists(gain);
        if ((File.GetAttributes(path) & FileAttributes.ReadOnly) != 0 ||
            (existingGain && (File.GetAttributes(gain) & FileAttributes.ReadOnly) != 0)) return false;
        if (Program.Demo && (!Apo.Same(path, Path.Combine(Program.Root,"apo","config.txt")) ||
            !Apo.Same(gain, Path.Combine(Program.Root,"apo","tempotec-volume.txt")))) throw Apo.Mismatch();
        using (var identity = WindowsIdentity.GetCurrent()) {
            IntPtr token;
            if (!DuplicateToken(identity.Token, 2, out token)) return false;
            try {
                const AccessControlSections parts = AccessControlSections.Access | AccessControlSections.Group |
                    AccessControlSections.Owner;
                var parent = Directory.GetAccessControl(Path.GetDirectoryName(path), parts);
                if (!Allows(token, parent, FileSystemRights.CreateFiles)) return false;
                var required = FileSystemRights.Read | FileSystemRights.Synchronize;
                if (!Allows(token, parent, FileSystemRights.DeleteSubdirectoriesAndFiles))
                    required |= FileSystemRights.Delete;
                return Allows(token, File.GetAccessControl(path, parts), required) &&
                    (!existingGain || Allows(token, File.GetAccessControl(gain, parts), required));
            } finally { CloseHandle(token); }
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Mapping { public uint Read, Write, Execute, All; }

    static bool Allows(IntPtr token, FileSystemSecurity acl, FileSystemRights mask)
    {
        var map = new Mapping { Read = 0x120089, Write = 0x120116, Execute = 0x1200a0, All = 0x1f01ff };
        byte[] privileges = new byte[1024];
        int length = privileges.Length;
        uint granted;
        bool allowed;
        return AccessCheck(acl.GetSecurityDescriptorBinaryForm(), token, (uint)mask, ref map,
            privileges, ref length, out granted, out allowed) && allowed;
    }
    [DllImport("advapi32.dll")] static extern bool AccessCheck(byte[] descriptor, IntPtr token, uint mask,
        ref Mapping map, [Out] byte[] privileges, ref int length, out uint granted, out bool allowed);
    [DllImport("advapi32.dll")] static extern bool DuplicateToken(IntPtr original, int level, out IntPtr duplicate);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
}
