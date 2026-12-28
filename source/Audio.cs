using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

internal sealed class Dac
{
    public string Id, Guid, Name;
}

// Active render endpoints only. No path, including recovery, uses the default endpoint.
internal static class Audio
{
    public static float FakeLevel = .2f;
    public static bool FakeMuted = true;
    public static uint FakeFlags = 3;

    public static List<Dac> Devices()
    {
        if (Program.Root != null) return new List<Dac>(Program.FakeDevices);
        var result = new List<Dac>();
        var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();
        IMMDeviceCollection list = null;
        try
        {
            Check(enumerator.EnumAudioEndpoints(0, 1, out list));
            uint count;
            Check(list.GetCount(out count));
            for (uint index = 0; index < count; ++index)
            {
                IMMDevice device = null;
                try
                {
                    if (list.Item(index, out device) < 0) continue;
                    var dac = Identify(device);
                    if (dac != null) result.Add(dac);
                }
                catch (COMException) { } // Device went away during enumeration.
                finally { Release(device); }
            }
        }
        finally { Release(list); Release(enumerator); }
        return result;
    }

    public static void Mute(string id)
    {
        var dac = Devices().Find(d => d.Id == id);
        if (dac == null) throw Unavailable();
        using (var volume = new EndpointVolume(dac)) volume.SetMute(true);
    }

    internal static Exception Unavailable()
    {
        return new InvalidOperationException(Program.T("Selected Sonata unavailable", "Выбранный Sonata недоступен"));
    }

    internal static void Check(int hr) { Marshal.ThrowExceptionForHR(hr); }
    internal static void Release(object obj) { if (obj != null) Marshal.ReleaseComObject(obj); }

    internal static Dac Identify(IMMDevice device)
    {
        int flow;
        uint state;
        string id;
        if (((IMMEndpoint)device).GetDataFlow(out flow) < 0 || flow != 0 ||
            device.GetState(out state) < 0 || state != 1 || device.GetId(out id) < 0) return null;
        IPropertyStore store;
        Check(device.OpenPropertyStore(0, out store));
        try
        {
            // PKEY_AudioEndpoint_GUID is the APO Device selector. Keep the opaque
            // endpoint ID returned by Windows separately for GetDevice.
            Guid guid;
            if (!Guid.TryParse(Property(store, "1da5d803-d492-4edd-8c23-e0c0ffee7f0e", 4), out guid)
                || guid == Guid.Empty || !id.EndsWith("." + guid.ToString("B"), StringComparison.OrdinalIgnoreCase))
                return null;
            string adapter = Property(store, "026e516e-b814-414b-83cd-856d6fef4822", 2);
            if (!Compatible(UsbIdentity(id), adapter)) return null;
            string name = Property(store, "a45c254e-df1c-4efd-8020-67d146a850e0", 14);
            return new Dac { Id = id, Guid = guid.ToString("B"),
                Name = String.IsNullOrWhiteSpace(name) ? "TempoTec Sonata BHD Pro" : name };
        }
        finally { Release(store); }
    }

    internal static bool Compatible(string usb, string adapter)
    {
        // A user-editable endpoint name never grants compatibility. A different
        // USB product overrides even a matching adapter label.
        if (usb != null)
            return usb.Equals(@"USB\VID_22E1&PID_F00D", StringComparison.OrdinalIgnoreCase) ||
                   usb.StartsWith(@"USB\VID_22E1&PID_F00D&", StringComparison.OrdinalIgnoreCase);
        return adapter != null && Regex.IsMatch(adapter, @"\b(?:TempoTec[\s-]*)?Sonata[\s-]*BHD[\s-]*Pro\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }

    private static string UsbIdentity(string id)
    {
        uint node;
        if (CM_Locate_DevNodeW(out node, @"SWD\MMDEVAPI\" + id, 0) != 0) return null;
        var buffer = new StringBuilder(512);
        for (int n = 0; n < 12; n++)
        {
            uint parent;
            if (CM_Get_Parent(out parent, node, 0) != 0 ||
                CM_Get_Device_IDW(parent, buffer, (uint)buffer.Capacity, 0) != 0) break;
            string hardware = buffer.ToString();
            if (hardware.StartsWith(@"USB\VID_", StringComparison.OrdinalIgnoreCase))
                return hardware.Split('\\')[1].Insert(0, @"USB\");
            node = parent;
        }
        return null;
    }

    private static string Property(IPropertyStore store, string fmtid, uint pid)
    {
        var key = new PropertyKey { Format = new Guid(fmtid), Id = pid };
        PropVariant value;
        Check(store.GetValue(ref key, out value));
        try { return value.Type == 31 ? Marshal.PtrToStringUni(value.Text) : null; }
        finally { PropVariantClear(ref value); }
    }

    [DllImport("ole32.dll")] static extern int PropVariantClear(ref PropVariant value);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern uint CM_Locate_DevNodeW(out uint node, string id, uint flags);
    [DllImport("cfgmgr32.dll")] static extern uint CM_Get_Parent(out uint parent, uint node, uint flags);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern uint CM_Get_Device_IDW(uint node, StringBuilder id, uint length, uint flags);
}

// Keep callbacks non-blocking. Only the UI timer consumes the flags and accesses
// COM or the filesystem. Polling remains available if registration fails.
[ComVisible(true), ClassInterface(ClassInterfaceType.None)]
internal sealed class AudioEvents : IMMNotificationClient, IAudioEndpointVolumeCallback, IDisposable
{
    readonly string id;
    IMMDeviceEnumerator enumerator;
    int dirty, changed;
    public bool VolumeChanged { get { return Interlocked.Exchange(ref dirty, 0) != 0; } }
    public bool DeviceChanged { get { return Interlocked.Exchange(ref changed, 0) != 0; } }
    public AudioEvents(string endpoint)
    {
        id = endpoint;
        if (Program.Root != null) return;
        try
        {
            enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();
            Audio.Check(enumerator.RegisterEndpointNotificationCallback(this));
        }
        catch (COMException) { Audio.Release(enumerator); enumerator = null; }
    }
    public int OnNotify(IntPtr data) { Interlocked.Exchange(ref dirty, 1); return 0; }
    public int OnDeviceAdded(string device) { if (id == device) Interlocked.Exchange(ref changed, 1); return 0; }
    public int OnDeviceRemoved(string device) { return OnDeviceAdded(device); }
    public int OnDeviceStateChanged(string device, uint state) { return OnDeviceAdded(device); }
    public int OnDefaultDeviceChanged(int flow, int role, string device) { return 0; }
    public int OnPropertyValueChanged(string device, PropertyKey key) { return 0; }
    public void Dispose()
    {
        if (enumerator == null) return;
        try { enumerator.UnregisterEndpointNotificationCallback(this); }
        catch (COMException) { }
        finally { Audio.Release(enumerator); enumerator = null; }
    }
}

internal sealed class EndpointVolume : IDisposable
{
    private IMMDevice device;
    private IAudioEndpointVolume volume;
    private readonly Dac dac;
    private AudioEvents events;
    public bool Subscribed { get { return events != null; } }

    public EndpointVolume(Dac selected, AudioEvents listener = null)
    {
        dac = selected;
        if (Program.Root != null) { AssertPresent(); return; }
        var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();
        try
        {
            Audio.Check(enumerator.GetDevice(dac.Id, out device));
            var actual = Audio.Identify(device);
            if (actual == null || actual.Id != dac.Id ||
                !String.Equals(actual.Guid, dac.Guid, StringComparison.OrdinalIgnoreCase)) throw Audio.Unavailable();
            object obj;
            var iid = typeof(IAudioEndpointVolume).GUID;
            Audio.Check(device.Activate(ref iid, 23, IntPtr.Zero, out obj));
            volume = (IAudioEndpointVolume)obj;
            if (listener != null && volume.RegisterControlChangeNotify(listener) >= 0) events = listener;
        }
        catch { Dispose(); throw; }
        finally { Audio.Release(enumerator); }
    }
    private void AssertPresent()
    {
        if (Program.Root != null)
        {
            if (!Program.FakeDevices.Exists(d => d.Id == dac.Id &&
                String.Equals(d.Guid, dac.Guid, StringComparison.OrdinalIgnoreCase))) throw Audio.Unavailable();
            return;
        }
        uint state;
        Audio.Check(device.GetState(out state));
        if (state != 1) throw Audio.Unavailable();
    }
    public void Read(out float scalar, out bool mute, out uint flags)
    {
        AssertPresent();
        if (Program.Root != null)
        {
            scalar = Audio.FakeLevel; mute = Audio.FakeMuted; flags = Audio.FakeFlags;
        }
        else
        {
            Audio.Check(volume.GetMasterVolumeLevelScalar(out scalar));
            Audio.Check(volume.GetMute(out mute));
            Audio.Check(volume.QueryHardwareSupport(out flags));
        }
        if (float.IsNaN(scalar) || scalar < 0 || scalar > 1)
            throw new InvalidOperationException(Program.T("Invalid Windows volume", "Некорректная громкость Windows"));
    }
    static string Db(float db)
    {
        return float.IsNaN(db) || float.IsInfinity(db) ? "n/a" :
            db.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
    }

    // Only Windows getters. The endpoint can disappear at any point in the snapshot.
    internal string Inspect()
    {
        AssertPresent();
        uint flags=Audio.FakeFlags, count=2, step=0, steps=101;
        float min=-96, max=0, delta=0.5f, master=-32;
        bool muted=Audio.FakeMuted;
        bool fake=Program.Demo;
        var lines=new StringBuilder();
        lines.AppendLine(fake ? "Simulated endpoint" : "Windows Core Audio");
        if(fake || volume.QueryHardwareSupport(out flags)>=0)
            lines.AppendLine("Hardware flags: volume="+((flags&1)!=0)+", mute="+((flags&2)!=0));
        else lines.AppendLine("Hardware flags: n/a");
        bool range=fake || volume.GetVolumeRange(out min,out max,out delta)>=0;
        lines.AppendLine("Range (dB): "+(range ? Db(min)+" to "+Db(max)+", increment "+Db(delta) : "n/a"));
        bool position=fake || volume.GetVolumeStepInfo(out step,out steps)>=0;
        lines.AppendLine("Step index (zero-based): "+(position && step<steps ? step+" of "+steps+" steps" : "n/a"));
        lines.AppendLine("Mute: "+(fake || volume.GetMute(out muted)>=0 ? muted.ToString() : "n/a"));
        lines.AppendLine("Master (dB): "+(fake || volume.GetMasterVolumeLevel(out master)>=0 ? Db(master) : "n/a"));
        if(fake || volume.GetChannelCount(out count)>=0)
        {
            lines.AppendLine("Channels: "+count);
            for(uint i=0;i<Math.Min(count,32u);i++)
            {
                float value=-32;
                lines.AppendLine("Channel "+i+" (dB): "+(fake || volume.GetChannelVolumeLevel(i,out value)>=0 ? Db(value) : "n/a"));
            }
            if(count>32) lines.AppendLine("First 32 channels shown.");
        }
        else lines.AppendLine("Channels: n/a");
        AssertPresent();
        return lines.ToString();
    }

    public void SetMute(bool value)
    {
        AssertPresent();
        bool actual;
        if (Program.Root != null)
        {
            if (value) Program.FakeMute(dac.Id);
            actual = Audio.FakeMuted = value;
        }
        else
        {
            Guid context = Guid.Empty;
            Audio.Check(volume.SetMute(value, ref context));
            Audio.Check(volume.GetMute(out actual));
        }
        if (actual != value) throw new InvalidOperationException(
            Program.T("Windows did not confirm mute state", "Windows не подтвердила состояние звука"));
    }
    public void Dispose()
    {
        if (events != null)
        {
            try { volume.UnregisterControlChangeNotify(events); } catch (COMException) { }
            events = null;
        }
        Audio.Release(volume); volume = null;
        Audio.Release(device); device = null;
    }
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct PropertyKey { public Guid Format; public uint Id; }
[StructLayout(LayoutKind.Explicit, Size = 24)]
internal struct PropVariant
{
    [FieldOffset(0)] public ushort Type;
    [FieldOffset(8)] public IntPtr Text;
}
[ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
internal class MMDeviceEnumerator { }
[ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
internal interface IMMDeviceEnumerator
{
    [PreserveSig] int EnumAudioEndpoints(int flow, uint mask, out IMMDeviceCollection devices);
    [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice device);
    [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
    [PreserveSig] int RegisterEndpointNotificationCallback(IMMNotificationClient callback);
    [PreserveSig] int UnregisterEndpointNotificationCallback(IMMNotificationClient callback);
}
[ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E")]
internal interface IMMDeviceCollection
{
    [PreserveSig] int GetCount(out uint count);
    [PreserveSig] int Item(uint index, out IMMDevice device);
}
[ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("D666063F-1587-4E43-81F1-B948E807363F")]
internal interface IMMDevice
{
    [PreserveSig] int Activate(ref Guid iid, uint context, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object obj);
    [PreserveSig] int OpenPropertyStore(uint mode, out IPropertyStore store);
    [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
    [PreserveSig] int GetState(out uint state);
}
[ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("1BE09788-6894-4089-8586-9A2A6C265AC5")]
internal interface IMMEndpoint { [PreserveSig] int GetDataFlow(out int flow); }
[ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99")]
internal interface IPropertyStore
{
    [PreserveSig] int GetCount(out uint count);
    [PreserveSig] int GetAt(uint index, out PropertyKey key);
    [PreserveSig] int GetValue(ref PropertyKey key, out PropVariant value);
}
[ComVisible(true), InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("7991EEC9-7E89-4D85-8390-6C703CEC60C0")]
public interface IMMNotificationClient
{
    [PreserveSig] int OnDeviceStateChanged([MarshalAs(UnmanagedType.LPWStr)] string device, uint state);
    [PreserveSig] int OnDeviceAdded([MarshalAs(UnmanagedType.LPWStr)] string device);
    [PreserveSig] int OnDeviceRemoved([MarshalAs(UnmanagedType.LPWStr)] string device);
    [PreserveSig] int OnDefaultDeviceChanged(int flow, int role, [MarshalAs(UnmanagedType.LPWStr)] string device);
    [PreserveSig] int OnPropertyValueChanged([MarshalAs(UnmanagedType.LPWStr)] string device, PropertyKey key);
}
[ComVisible(true), InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("657804FA-D6AD-4496-8A60-352752AF4F89")]
public interface IAudioEndpointVolumeCallback { [PreserveSig] int OnNotify(IntPtr data); }
[ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("5CDF2C82-841E-4546-9722-0CF74078229A")]
internal interface IAudioEndpointVolume
{
    [PreserveSig] int RegisterControlChangeNotify(IAudioEndpointVolumeCallback callback);
    [PreserveSig] int UnregisterControlChangeNotify(IAudioEndpointVolumeCallback callback);
    [PreserveSig] int GetChannelCount(out uint count);
    [PreserveSig] int SetMasterVolumeLevel(float level, ref Guid context);
    [PreserveSig] int SetMasterVolumeLevelScalar(float level, ref Guid context);
    [PreserveSig] int GetMasterVolumeLevel(out float level);
    [PreserveSig] int GetMasterVolumeLevelScalar(out float level);
    [PreserveSig] int SetChannelVolumeLevel(uint channel, float level, ref Guid context);
    [PreserveSig] int SetChannelVolumeLevelScalar(uint channel, float level, ref Guid context);
    [PreserveSig] int GetChannelVolumeLevel(uint channel, out float level);
    [PreserveSig] int GetChannelVolumeLevelScalar(uint channel, out float level);
    [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid context);
    [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    [PreserveSig] int GetVolumeStepInfo(out uint step, out uint count);
    [PreserveSig] int VolumeStepUp(ref Guid context);
    [PreserveSig] int VolumeStepDown(ref Guid context);
    [PreserveSig] int QueryHardwareSupport(out uint mask);
    [PreserveSig] int GetVolumeRange(out float min, out float max, out float increment);
}
