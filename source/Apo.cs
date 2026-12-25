using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

// Keep the original text, BOM, line endings and block position. Parsing is strict:
// never infer ownership of a device from a partial or user-edited block.
internal sealed class ApoDocument
{
    const string Begin = "# BEGIN TEMPOTEC VOLUME BRIDGE";
    const string End = "# END TEMPOTEC VOLUME BRIDGE";
    const string Gain = "tempotec-volume.txt";
    static readonly Regex Markers = new Regex(@"(?im)^[ \t]*#[ \t]*(?:BEGIN|END)[ \t]+TEMPOTEC[ \t]+VOLUME[ \t]+BRIDGE");
    static readonly Regex Block = new Regex(
        @"(?m)^" + Begin + @"(?<nl>\r?\n)Device: (?<guid>\{[a-fA-F0-9-]{36}\})\r?\n" +
        @"Stage: post-mix\r?\nChannel: all\r?\nInclude: tempotec-volume\.txt\r?\n" +
        End + @"(?=\r?$)");
    static readonly Regex Includes = new Regex(@"(?im)^[ \t]*Include[ \t]*:[ \t]*(?<path>[^\r\n]*)");
    internal static readonly Encoding Strict = new UTF8Encoding(false, true);
    internal readonly string Text;
    internal readonly Guid Device;
    internal bool PeaceIncluded { get; private set; }
    internal bool PeaceMissing { get; private set; }
    readonly Match block;

    internal ApoDocument(string path)
    {
        Text = Read(path);
        block = Block.Match(Text);
        if (Markers.Matches(Text).Count != (block.Success ? 2 : 0)) throw Invalid();
        if (block.Success) {
            Device = Guid.ParseExact(block.Groups["guid"].Value, "B");
            if (Device == Guid.Empty) throw Invalid();
        }
        var scanned = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { Path.GetFullPath(path) };
        CheckIncludes(path, block.Success ? Text.Remove(block.Index, block.Length) : Text, scanned, 0);
    }

    static string Read(string path)
    {
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0 ||
            new FileInfo(path).Length > 4 * 1024 * 1024) throw Invalid();
        // GetString retains an existing UTF-8 BOM, unlike ReadAllText.
        string text = Strict.GetString(File.ReadAllBytes(path));
        if (text.IndexOf('\0') >= 0) throw Invalid();
        return text;
    }

    void CheckIncludes(string path, string text, HashSet<string> scanned, int depth)
    {
        if (depth > 16 || scanned.Count > 128) throw Invalid();
        foreach (Match m in Includes.Matches(text.TrimStart('\uFEFF'))) {
            string value = m.Groups["path"].Value.Trim().Trim('"');
            if (value.Length == 0) continue;
            if (value.IndexOf(Gain, StringComparison.OrdinalIgnoreCase) >= 0 ||
                value.IndexOfAny(new [] { '*', '?', '`' }) >= 0 || value.StartsWith(@"\\"))
                throw Invalid();
            string target = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(path), value));
            if (Program.Root != null && !target.StartsWith(Path.GetFullPath(Program.Root).TrimEnd('\\') + "\\",
                StringComparison.OrdinalIgnoreCase)) throw Invalid();
            if (String.Equals(Path.GetFileName(target), "peace.txt", StringComparison.OrdinalIgnoreCase)) {
                PeaceIncluded = true;
                if (!File.Exists(target)) PeaceMissing = true;
            }
            if (scanned.Add(target) && File.Exists(target)) CheckIncludes(target, Read(target), scanned, depth + 1);
        }
    }

    internal string Bind(Guid guid)
    {
        if (guid == Guid.Empty) throw Invalid();
        if (Device == guid) return Text;
        if (block.Success) {
            Group id = block.Groups["guid"];
            return Text.Remove(id.Index, id.Length).Insert(id.Index, guid.ToString("B"));
        }
        string nl = Text.Contains("\n") && !Text.Contains("\r\n") ? "\n" : "\r\n";
        return Text + nl + Begin + nl + "Device: " + guid.ToString("B") + nl +
            "Stage: post-mix" + nl + "Channel: all" + nl + "Include: " + Gain + nl + End + nl;
    }

    internal string Fragment(Guid guid)
    {
        return Block.Match(Bind(guid)).Value;
    }

    internal string Remove()
    {
        if (!block.Success) throw Invalid();
        int start = block.Index;
        int end = start + block.Length;
        string nl = block.Groups["nl"].Value;
        if (start >= nl.Length && Text.Substring(start - nl.Length, nl.Length) == nl) start -= nl.Length;
        if (end + nl.Length <= Text.Length && Text.Substring(end, nl.Length) == nl &&
            (end + nl.Length == Text.Length || start == 0 || Text[start - 1] == '\n')) end += nl.Length;
        return Text.Remove(start, end - start);
    }

    static InvalidDataException Invalid()
    {
        return new InvalidDataException(Program.T("Equalizer APO: check BEGIN/END, Device, Stage, Channel and Include.",
            "Equalizer APO. Проверьте BEGIN/END, Device, Stage, Channel и Include."));
    }
}

internal static class Apo
{
    internal const string Silence = "# Managed by TempoTecVolumeBridge\r\nPreamp: -120 dB\r\nCopy: L=0.0 R=0.0\r\n";
    internal static string ConfigDir
    {
        get {
            if (Program.Root != null) return Path.Combine(Program.Root, "apo");
            string path = Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\EqualizerAPO", "ConfigPath", null) as string;
            if (String.IsNullOrWhiteSpace(path) || !Path.IsPathRooted(path) || path.StartsWith(@"\\"))
                throw new InvalidOperationException(Program.T("Install Equalizer APO first.", "Сначала установите Equalizer APO."));
            return Path.GetFullPath(path).TrimEnd('\\');
        }
    }

    internal static string MainPath { get { return Path.Combine(ConfigDir, "config.txt"); } }
    internal static string GainPath { get { return Path.Combine(ConfigDir, "tempotec-volume.txt"); } }
    internal static bool Same(string a, string b)
    {
        return String.Equals(Path.GetFullPath(a).TrimEnd('\\'), Path.GetFullPath(b).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
    }

    internal static Exception Mismatch()
    {
        return new InvalidOperationException(Program.T("DAC, settings, manifest or APO mismatch. Check the selected output and repair the Bridge block.",
            "Не совпадают ЦАП, настройки, манифест или блок APO. Проверьте выбранный выход и восстановите блок Bridge."));
    }

    internal static Guid Identity(string id, string guid)
    {
        Guid parsed;
        if (!Guid.TryParseExact(guid, "B", out parsed) || parsed == Guid.Empty ||
            String.IsNullOrEmpty(id) || !id.EndsWith("." + guid, StringComparison.OrdinalIgnoreCase))
            throw Mismatch();
        return parsed;
    }

    public static bool Attached(Dac d)
    {
        if (Program.Root != null) return true;
        string id = Identity(d.Id, d.Guid).ToString("B");
        using (var fx = Registry.LocalMachine.OpenSubKey(
            @"SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Render\" + id + @"\FxProperties")) {
            if (fx == null) return false;
            if (Object.Equals(fx.GetValue("{1da5d803-d492-4edd-8c23-e0c0ffee7f0e},5"), 1)) return false;
            foreach (string key in fx.GetValueNames()) {
                var raw = fx.GetValue(key);
                foreach (string value in raw as string[] ?? new [] { raw as string }) {
                    Guid cls;
                    if (!Guid.TryParseExact(value, "B", out cls)) continue;
                    using (var server = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Classes\CLSID\" + cls.ToString("B") + @"\InprocServer32")) {
                        if (server == null) continue;
                        var dll = server.GetValue("") as string;
                        if (!String.IsNullOrEmpty(dll) &&
                            String.Equals(Path.GetFileName(dll.Trim('"')), "EqualizerAPO.dll", StringComparison.OrdinalIgnoreCase))
                            return true;
                    }
                }
            }
        }
        return false;
    }

    internal static void RequireAttached(Dac d)
    {
        if (!Attached(d)) throw new InvalidOperationException(Program.T(
            "Enable the selected DAC in Equalizer APO Device Selector and enable audio enhancements.",
            "Включите выбранный ЦАП в Device Selector Equalizer APO и разрешите улучшения звука."));
    }

    public static bool CanMute(Settings s)
    {
        try {
            Setup.ValidateManifest(s, false);
            Guid id = new ApoDocument(MainPath).Device;
            return id == Guid.Empty || id == Identity(s.Endpoint, s.EndpointGuid);
        }
        catch { return false; }
    }

    public static void Validate(Settings s, bool requireAttached = true)
    {
        if (!Same(s.ConfigDir, ConfigDir) || new ApoDocument(MainPath).Device != Identity(s.Endpoint, s.EndpointGuid))
            throw Mismatch();
        Setup.ValidateManifest(s, false);
        if (requireAttached) RequireAttached(new Dac { Id = s.Endpoint, Guid = s.EndpointGuid });
    }

    // Never adopt a file containing arbitrary user filters, even with our header.
    static readonly Regex Owned = new Regex(@"\A\uFEFF?# (?:Managed by TempoTecVolumeBridge|TempoTec software master volume|Windows already uses software volume)\r?\nPreamp: (?:-\d{1,3}(?:\.\d{1,4})?|0(?:\.0{1,4})?) dB(?:\r?\nCopy: L=0\.0 R=0\.0)?(?:\r?\n)?\z");
    internal static byte[] ReadGain()
    {
        return ReadGain(GainPath);
    }

    internal static byte[] ReadGain(string path)
    {
        var old = Guard.Read(path);
        ValidateGain(old);
        return old;
    }
    internal static void ValidateGain(byte[] old)
    {
        if (old != null && !Owned.IsMatch(ApoDocument.Strict.GetString(old)))
            throw new InvalidDataException(Program.T("Unknown tempotec-volume.txt. Preserving it.",
                "Файл tempotec-volume.txt содержит сторонние настройки. Файл сохранён."));
    }

    public static void WriteGain(Settings s, string content)
    {
        if (!Same(s.ConfigDir, ConfigDir) || !Owned.IsMatch(content)) throw Mismatch();
        string path = Path.Combine(s.ConfigDir, "tempotec-volume.txt");
        Guard.Replace(path, ReadGain(path), ApoDocument.Strict.GetBytes(content));
    }
}

// Every replacement uses an adjacent, unique file and compares with the bytes
// seen at preflight. Existing ACLs survive File.Replace.
internal static class Guard
{
    internal static byte[] Read(string path)
    {
        if (!File.Exists(path)) return null;
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) throw Apo.Mismatch();
        return File.ReadAllBytes(path);
    }
    internal static bool Equal(byte[] a, byte[] b)
    {
        return a == b || (a != null && b != null && a.SequenceEqual(b));
    }
    internal static void Replace(string path, byte[] expected, byte[] next)
    {
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".pending";
        try {
            if (next != null) {
                using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    output.Write(next, 0, next.Length);
            }
            if (!Equal(Read(path), expected))
                throw new IOException(Program.T("A file changed during setup. Close the other editor and try again.",
                    "Во время настройки файл изменился. Закройте другой редактор и повторите."));
            if (next == null) File.Delete(path);
            else if (expected == null) File.Move(temp, path);
            else File.Replace(temp, path, null);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
