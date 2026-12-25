using System;
using System.IO;
using System.Text;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

internal sealed class Settings
{
    public string Endpoint = "", EndpointGuid = "", DeviceName = "", ConfigDir = "";
    public string Language = "auto", Curve = "normal";
    public bool MuteOnReconnect = true, LimitEnabled, Fade = true, Hotkey, Dark;
    public int Limit = 30;
    public List<Dac> Saved = new List<Dac>();
    private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);

    public Settings Clone()
    {
        Settings copy = (Settings)MemberwiseClone();
        copy.Saved = Saved.Select(d => new Dac {Id=d.Id, Guid=d.Guid, Name=d.Name}).ToList();
        return copy;
    }

    private static void Require(bool ok)
    {
        if (!ok) throw new InvalidDataException(Program.T("Invalid settings.ini. Check the backup before proceeding.",
            "Ошибка в settings.ini. Проверьте резервную копию перед продолжением."));
    }

    static string Clean(string value)
    {
        Require(!String.IsNullOrWhiteSpace(value) && !value.Any(Char.IsControl));
        return value;
    }

    static void CheckDevice(string id, string guid)
    {
        Guid value;
        Require(Guid.TryParseExact(Clean(guid), "B", out value) && value != Guid.Empty);
        Clean(id);
    }

    public void Validate()
    {
        CheckDevice(Endpoint, EndpointGuid);
        Clean(DeviceName);
        Require(Path.IsPathRooted(Clean(ConfigDir)));
        Require(Language=="ru" || Language=="en" || Language=="auto");
        Require(Curve=="normal" || Curve=="gentle" || Curve=="steep");
        Require(Limit>=1 && Limit<=100);
        HashSet<string> ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (Dac d in Saved)
        {
            CheckDevice(d.Id,d.Guid);
            Clean(d.Name);
            Require(ids.Add(d.Id));
        }
    }

    public static Settings Load(string dir)
    {
        var map = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        foreach (string line in File.ReadAllLines(Path.Combine(dir,"settings.ini"),Utf8))
        {
            if (String.IsNullOrWhiteSpace(line) || line.StartsWith("#")) continue;
            int split=line.IndexOf('=');
            Require(split>0);
            string key=line.Substring(0,split).Trim();
            Require(!map.ContainsKey(key));
            map.Add(key,line.Substring(split+1).Trim());
        }
        var s = new Settings();
        Require(map.ContainsKey("Endpoint") && map.ContainsKey("ConfigDir"));
        s.Endpoint=map["Endpoint"];
        s.ConfigDir=map["ConfigDir"];
        if (!map.ContainsKey("SchemaVersion"))
        {
            // Only the known v2 format can be migrated this way.
            const string prefix="{0.0.0.00000000}.";
            Require(map.Count==2 && s.Endpoint.StartsWith(prefix,StringComparison.Ordinal));
            s.EndpointGuid=s.Endpoint.Substring(prefix.Length);
            s.DeviceName="TempoTec Sonata BHD Pro";
            s.Saved.Add(new Dac { Id=s.Endpoint, Guid=s.EndpointGuid, Name=s.DeviceName });
        }
        else
        {
            Require(map["SchemaVersion"]=="3");
            s.EndpointGuid=map["EndpointGuid"];
            s.DeviceName=map["DeviceName"];
            s.Language=map["Language"];
            s.Curve=map["Curve"];
            s.MuteOnReconnect=Boolean.Parse(map["MuteOnReconnect"]);
            s.LimitEnabled=Boolean.Parse(map["LimitEnabled"]);
            s.Fade=Boolean.Parse(map["Fade"]);
            s.Hotkey=Boolean.Parse(map["Hotkey"]);
            s.Dark=Boolean.Parse(map["Dark"]);
            s.Limit=Int32.Parse(map["Limit"],CultureInfo.InvariantCulture);
            int count=Int32.Parse(map["Saved"],CultureInfo.InvariantCulture);
            Require(count>=0 && count<=256);
            for (int i=0;i<count;i++)
            {
                string key="Dac"+i+".";
                s.Saved.Add(new Dac { Id=map[key+"Id"], Guid=map[key+"Guid"], Name=map[key+"Name"] });
            }
        }
        s.Validate();
        return s;
    }

    public void Save(string dir)
    {
        Validate();
        var t=new StringBuilder();
        t.AppendLine("SchemaVersion=3").AppendLine("Endpoint="+Endpoint).AppendLine("EndpointGuid="+EndpointGuid)
            .AppendLine("ConfigDir="+ConfigDir).AppendLine("DeviceName="+DeviceName)
            .AppendLine("Language="+Language).AppendLine("Curve="+Curve)
            .AppendLine("MuteOnReconnect="+MuteOnReconnect).AppendLine("LimitEnabled="+LimitEnabled)
            .AppendLine("Limit="+Limit.ToString(CultureInfo.InvariantCulture)).AppendLine("Fade="+Fade)
            .AppendLine("Hotkey="+Hotkey).AppendLine("Dark="+Dark).AppendLine("Saved="+Saved.Count);
        for (int i=0;i<Saved.Count;i++)
        {
            string key="Dac"+i+".";
            t.AppendLine(key+"Id="+Saved[i].Id).AppendLine(key+"Guid="+Saved[i].Guid).AppendLine(key+"Name="+Saved[i].Name);
        }
        string path=Path.Combine(dir,"settings.ini");
        string tmp=path+"."+Guid.NewGuid().ToString("N");
        try
        {
            File.WriteAllText(tmp,t.ToString(),Utf8);
            if (File.Exists(path)) File.Replace(tmp,path,null);
            else File.Move(tmp,path);
        }
        finally { if (File.Exists(tmp)) File.Delete(tmp); }
    }
}
