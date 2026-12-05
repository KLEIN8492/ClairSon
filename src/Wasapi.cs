// ClairSon — interfaces COM de Windows Core Audio (WASAPI). Uniquement ce que Windows fournit (§2.4).
using System;
using System.Runtime.InteropServices;

namespace ClairSon.Interop
{
    public enum EDataFlow { eRender = 0, eCapture = 1, eAll = 2 }
    public enum ERole { eConsole = 0, eMultimedia = 1, eCommunications = 2 }

    [StructLayout(LayoutKind.Sequential)]
    public struct PropertyKey
    {
        public Guid fmtid;
        public int pid;
        public PropertyKey(Guid g, int p) { fmtid = g; pid = p; }
    }

    [StructLayout(LayoutKind.Explicit, Size = 24)]
    public struct PropVariant
    {
        [FieldOffset(0)] public ushort vt;
        [FieldOffset(8)] public IntPtr pointer;
        [FieldOffset(8)] public uint uintVal;
    }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    public class MMDeviceEnumeratorCom { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(EDataFlow dataFlow, int stateMask, out IMMDeviceCollection devices);
        [PreserveSig] int GetDefaultAudioEndpoint(EDataFlow dataFlow, ERole role, out IMMDevice device);
        [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
        [PreserveSig] int RegisterEndpointNotificationCallback(IMMNotificationClient client);
        [PreserveSig] int UnregisterEndpointNotificationCallback(IMMNotificationClient client);
    }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IMMDeviceCollection
    {
        [PreserveSig] int GetCount(out int count);
        [PreserveSig] int Item(int index, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object iface);
        [PreserveSig] int OpenPropertyStore(int access, out IPropertyStore store);
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        [PreserveSig] int GetState(out int state);
    }

    [ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IPropertyStore
    {
        [PreserveSig] int GetCount(out int count);
        [PreserveSig] int GetAt(int index, out PropertyKey key);
        [PreserveSig] int GetValue(ref PropertyKey key, out PropVariant value);
        [PreserveSig] int SetValue(ref PropertyKey key, ref PropVariant value);
        [PreserveSig] int Commit();
    }

    [ComImport, Guid("7991EEC9-7E89-4D85-8390-6C703CEC60C0"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IMMNotificationClient
    {
        [PreserveSig] int OnDeviceStateChanged([MarshalAs(UnmanagedType.LPWStr)] string deviceId, int newState);
        [PreserveSig] int OnDeviceAdded([MarshalAs(UnmanagedType.LPWStr)] string deviceId);
        [PreserveSig] int OnDeviceRemoved([MarshalAs(UnmanagedType.LPWStr)] string deviceId);
        [PreserveSig] int OnDefaultDeviceChanged(EDataFlow flow, ERole role, [MarshalAs(UnmanagedType.LPWStr)] string defaultDeviceId);
        [PreserveSig] int OnPropertyValueChanged([MarshalAs(UnmanagedType.LPWStr)] string deviceId, PropertyKey key);
    }

    [ComImport, Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IAudioClient
    {
        [PreserveSig] int Initialize(int shareMode, int streamFlags, long bufferDuration, long periodicity, IntPtr format, IntPtr sessionGuid);
        [PreserveSig] int GetBufferSize(out int frames);
        [PreserveSig] int GetStreamLatency(out long latency);
        [PreserveSig] int GetCurrentPadding(out int padding);
        [PreserveSig] int IsFormatSupported(int shareMode, IntPtr format, out IntPtr closest);
        [PreserveSig] int GetMixFormat(out IntPtr format);
        [PreserveSig] int GetDevicePeriod(out long defaultPeriod, out long minimumPeriod);
        [PreserveSig] int Start();
        [PreserveSig] int Stop();
        [PreserveSig] int Reset();
        [PreserveSig] int SetEventHandle(IntPtr handle);
        [PreserveSig] int GetService(ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object service);
    }

    [ComImport, Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IAudioCaptureClient
    {
        [PreserveSig] int GetBuffer(out IntPtr data, out int frames, out int flags, out long devicePosition, out long qpcPosition);
        [PreserveSig] int ReleaseBuffer(int frames);
        [PreserveSig] int GetNextPacketSize(out int frames);
    }

    [ComImport, Guid("F294ACFC-3146-4483-A7BF-ADDCA7C260E2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IAudioRenderClient
    {
        [PreserveSig] int GetBuffer(int frames, out IntPtr data);
        [PreserveSig] int ReleaseBuffer(int frames, int flags);
    }

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IAudioEndpointVolume
    {
        [PreserveSig] int RegisterControlChangeNotify(IntPtr notify);
        [PreserveSig] int UnregisterControlChangeNotify(IntPtr notify);
        [PreserveSig] int GetChannelCount(out int count);
        [PreserveSig] int SetMasterVolumeLevel(float level, IntPtr ctx);
        [PreserveSig] int SetMasterVolumeLevelScalar(float level, IntPtr ctx);
        [PreserveSig] int GetMasterVolumeLevel(out float level);
        [PreserveSig] int GetMasterVolumeLevelScalar(out float level);
        [PreserveSig] int SetChannelVolumeLevel(int channel, float level, IntPtr ctx);
        [PreserveSig] int SetChannelVolumeLevelScalar(int channel, float level, IntPtr ctx);
        [PreserveSig] int GetChannelVolumeLevel(int channel, out float level);
        [PreserveSig] int GetChannelVolumeLevelScalar(int channel, out float level);
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, IntPtr ctx);
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    }

    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IAudioSessionManager2
    {
        [PreserveSig] int GetAudioSessionControl(IntPtr sessionGuid, int flags, out IAudioSessionControl control);
        [PreserveSig] int GetSimpleAudioVolume(IntPtr sessionGuid, int flags, out IntPtr volume);
        [PreserveSig] int GetSessionEnumerator(out IAudioSessionEnumerator enumerator);
        [PreserveSig] int RegisterSessionNotification(IAudioSessionNotification notification);
        [PreserveSig] int UnregisterSessionNotification(IAudioSessionNotification notification);
        [PreserveSig] int RegisterDuckNotification([MarshalAs(UnmanagedType.LPWStr)] string sessionId, IntPtr duck);
        [PreserveSig] int UnregisterDuckNotification(IntPtr duck);
    }

    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IAudioSessionEnumerator
    {
        [PreserveSig] int GetCount(out int count);
        [PreserveSig] int GetSession(int index, out IAudioSessionControl session);
    }

    [ComImport, Guid("F4B1A599-7266-4319-A8C1-E70ACB11E8CD"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IAudioSessionControl
    {
        [PreserveSig] int GetState(out int state);
        [PreserveSig] int GetDisplayName(out IntPtr name);
        [PreserveSig] int SetDisplayName([MarshalAs(UnmanagedType.LPWStr)] string name, IntPtr ctx);
        [PreserveSig] int GetIconPath(out IntPtr path);
        [PreserveSig] int SetIconPath([MarshalAs(UnmanagedType.LPWStr)] string path, IntPtr ctx);
        [PreserveSig] int GetGroupingParam(out Guid grouping);
        [PreserveSig] int SetGroupingParam(ref Guid grouping, IntPtr ctx);
        [PreserveSig] int RegisterAudioSessionNotification(IAudioSessionEvents events);
        [PreserveSig] int UnregisterAudioSessionNotification(IAudioSessionEvents events);
    }

    [ComImport, Guid("bfb7ff88-7239-4fc9-8fa2-07c950be9c6d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IAudioSessionControl2
    {
        [PreserveSig] int GetState(out int state);
        [PreserveSig] int GetDisplayName(out IntPtr name);
        [PreserveSig] int SetDisplayName([MarshalAs(UnmanagedType.LPWStr)] string name, IntPtr ctx);
        [PreserveSig] int GetIconPath(out IntPtr path);
        [PreserveSig] int SetIconPath([MarshalAs(UnmanagedType.LPWStr)] string path, IntPtr ctx);
        [PreserveSig] int GetGroupingParam(out Guid grouping);
        [PreserveSig] int SetGroupingParam(ref Guid grouping, IntPtr ctx);
        [PreserveSig] int RegisterAudioSessionNotification(IAudioSessionEvents events);
        [PreserveSig] int UnregisterAudioSessionNotification(IAudioSessionEvents events);
        [PreserveSig] int GetSessionIdentifier(out IntPtr id);
        [PreserveSig] int GetSessionInstanceIdentifier(out IntPtr id);
        [PreserveSig] int GetProcessId(out int pid);
        [PreserveSig] int IsSystemSoundsSession();
        [PreserveSig] int SetDuckingPreference([MarshalAs(UnmanagedType.Bool)] bool optOut);
    }

    [ComImport, Guid("24918ACC-64B3-37C1-8CA9-74A66E9957A8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IAudioSessionEvents
    {
        [PreserveSig] int OnDisplayNameChanged([MarshalAs(UnmanagedType.LPWStr)] string name, ref Guid ctx);
        [PreserveSig] int OnIconPathChanged([MarshalAs(UnmanagedType.LPWStr)] string path, ref Guid ctx);
        [PreserveSig] int OnSimpleVolumeChanged(float volume, [MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid ctx);
        [PreserveSig] int OnChannelVolumeChanged(int count, IntPtr volumes, int changed, ref Guid ctx);
        [PreserveSig] int OnGroupingParamChanged(ref Guid grouping, ref Guid ctx);
        [PreserveSig] int OnStateChanged(int state);
        [PreserveSig] int OnSessionDisconnected(int reason);
    }

    [ComImport, Guid("641DD20B-4D41-49CC-ABA3-174B9477BB08"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IAudioSessionNotification
    {
        [PreserveSig] int OnSessionCreated(IAudioSessionControl session);
    }

    /// <summary>Interface non documentée mais stable (Windows 7 à 11) pour choisir la sortie par défaut sans droits administrateur.</summary>
    [ComImport, Guid("870af99c-171d-4f9e-af0d-e63df40c2bc9")]
    public class PolicyConfigClientCom { }

    [ComImport, Guid("f8679f50-850a-41cf-9c72-430f290290c8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IPolicyConfig
    {
        [PreserveSig] int GetMixFormat(IntPtr a, IntPtr b);
        [PreserveSig] int GetDeviceFormat(IntPtr a, int b, IntPtr c);
        [PreserveSig] int ResetDeviceFormat(IntPtr a);
        [PreserveSig] int SetDeviceFormat(IntPtr a, IntPtr b, IntPtr c);
        [PreserveSig] int GetProcessingPeriod(IntPtr a, int b, IntPtr c, IntPtr d);
        [PreserveSig] int SetProcessingPeriod(IntPtr a, IntPtr b);
        [PreserveSig] int GetShareMode(IntPtr a, IntPtr b);
        [PreserveSig] int SetShareMode(IntPtr a, IntPtr b);
        [PreserveSig] int GetPropertyValue(IntPtr a, IntPtr b, IntPtr c);
        [PreserveSig] int SetPropertyValue(IntPtr a, IntPtr b, IntPtr c);
        [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string deviceId, ERole role);
        [PreserveSig] int SetEndpointVisibility([MarshalAs(UnmanagedType.LPWStr)] string deviceId, int visible);
    }

    public static class Native
    {
        public const int CLSCTX_ALL = 23;
        public const int DEVICE_STATE_ACTIVE = 1;
        public const int AUDCLNT_SHAREMODE_SHARED = 0;
        public const int AUDCLNT_STREAMFLAGS_LOOPBACK = 0x00020000;
        public const int AUDCLNT_STREAMFLAGS_EVENTCALLBACK = 0x00040000;
        public const int AUDCLNT_STREAMFLAGS_AUTOCONVERTPCM = unchecked((int)0x80000000);
        public const int AUDCLNT_STREAMFLAGS_SRC_DEFAULT_QUALITY = 0x08000000;
        public const int AUDCLNT_BUFFERFLAGS_DATA_DISCONTINUITY = 1;
        public const int AUDCLNT_BUFFERFLAGS_SILENT = 2;
        public const int AUDCLNT_E_DEVICE_INVALIDATED = unchecked((int)0x88890004);
        public const int AUDCLNT_E_UNSUPPORTED_FORMAT = unchecked((int)0x88890008);
        public const int AUDCLNT_E_DEVICE_IN_USE = unchecked((int)0x8889000A);
        public const int AUDCLNT_E_SERVICE_NOT_RUNNING = unchecked((int)0x88890010);
        public const ushort VT_LPWSTR = 31, VT_UI4 = 19;

        public static readonly Guid IID_IAudioClient = new Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2");
        public static readonly Guid IID_IAudioCaptureClient = new Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317");
        public static readonly Guid IID_IAudioRenderClient = new Guid("F294ACFC-3146-4483-A7BF-ADDCA7C260E2");
        public static readonly Guid IID_IAudioEndpointVolume = new Guid("5CDF2C82-841E-4546-9722-0CF74078229A");
        public static readonly Guid IID_IAudioSessionManager2 = new Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F");
        public static readonly Guid IID_IAudioSessionControl = new Guid("F4B1A599-7266-4319-A8C1-E70ACB11E8CD");

        public static readonly PropertyKey PKEY_Device_FriendlyName = new PropertyKey(new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), 14);
        public static readonly PropertyKey PKEY_AudioEndpoint_FormFactor = new PropertyKey(new Guid("1da5d803-d492-4edd-8c23-e0c0ffee7f0e"), 0);

        [DllImport("ole32.dll")] public static extern int PropVariantClear(ref PropVariant pvar);
        [DllImport("ole32.dll")] public static extern void CoTaskMemFree(IntPtr ptr);
        [DllImport("avrt.dll", CharSet = CharSet.Unicode, SetLastError = true)] public static extern IntPtr AvSetMmThreadCharacteristics(string task, ref int index);
        [DllImport("avrt.dll", SetLastError = true)] public static extern bool AvRevertMmThreadCharacteristics(IntPtr handle);

        public static void Check(int hr, string what)
        {
            if (hr < 0) throw new AudioException(hr, what);
        }
    }

    public sealed class AudioException : Exception
    {
        public readonly int HResult32;
        public AudioException(int hr, string what) : base(what + " (code 0x" + hr.ToString("X8") + ")") { HResult32 = hr; }
        public bool DeviceGone
        {
            get { return HResult32 == Native.AUDCLNT_E_DEVICE_INVALIDATED || HResult32 == Native.AUDCLNT_E_SERVICE_NOT_RUNNING || HResult32 == unchecked((int)0x80070490); }
        }
        public bool FormatRefused { get { return HResult32 == Native.AUDCLNT_E_UNSUPPORTED_FORMAT; } }
    }

    /// <summary>WAVEFORMATEX / WAVEFORMATEXTENSIBLE lus et écrits à la main (aucune dépendance).</summary>
    public sealed class WaveFormat
    {
        public int Channels, SampleRate, BitsPerSample, BlockAlign, ValidBits;
        public bool IsFloat;
        static readonly Guid SubFloat = new Guid("00000003-0000-0010-8000-00aa00389b71");

        public static WaveFormat FromPointer(IntPtr p)
        {
            WaveFormat w = new WaveFormat();
            int tag = (ushort)Marshal.ReadInt16(p, 0);
            w.Channels = (ushort)Marshal.ReadInt16(p, 2);
            w.SampleRate = Marshal.ReadInt32(p, 4);
            w.BlockAlign = (ushort)Marshal.ReadInt16(p, 12);
            w.BitsPerSample = (ushort)Marshal.ReadInt16(p, 14);
            w.ValidBits = w.BitsPerSample;
            if (tag == 3) w.IsFloat = true;
            else if (tag == 0xFFFE)
            {
                w.ValidBits = (ushort)Marshal.ReadInt16(p, 18);
                byte[] g = new byte[16];
                Marshal.Copy(new IntPtr(p.ToInt64() + 24), g, 0, 16);
                w.IsFloat = new Guid(g) == SubFloat;
            }
            return w;
        }

        /// <summary>Alloue un WAVEFORMATEXTENSIBLE flottant 32 bits (à libérer avec Marshal.FreeHGlobal).</summary>
        public static IntPtr AllocFloat(int channels, int rate)
        {
            IntPtr p = Marshal.AllocHGlobal(40);
            int block = channels * 4;
            Marshal.WriteInt16(p, 0, unchecked((short)0xFFFE));
            Marshal.WriteInt16(p, 2, (short)channels);
            Marshal.WriteInt32(p, 4, rate);
            Marshal.WriteInt32(p, 8, rate * block);
            Marshal.WriteInt16(p, 12, (short)block);
            Marshal.WriteInt16(p, 14, 32);
            Marshal.WriteInt16(p, 16, 22);
            Marshal.WriteInt16(p, 18, 32);
            Marshal.WriteInt32(p, 20, channels == 1 ? 4 : (channels == 2 ? 3 : 0));
            byte[] g = SubFloat.ToByteArray();
            Marshal.Copy(g, 0, new IntPtr(p.ToInt64() + 24), 16);
            return p;
        }

        public override string ToString()
        {
            return SampleRate + " Hz, " + Channels + " canaux, " + BitsPerSample + " bits" + (IsFloat ? " flottants" : "");
        }
    }

    public sealed class DeviceInfo
    {
        public string Id, Name;
        public int FormFactor = -1;
        public bool HandsFree
        {
            get
            {
                string n = (Name ?? "").ToLowerInvariant();
                return n.Contains("hands-free") || n.Contains("mains libres") || n.Contains("mains-libres") || n.Contains("handsfree");
            }
        }
        public override string ToString() { return HandsFree ? Name + "  (mains libres)" : Name; }
    }

    public static class Devices
    {
        public static IMMDeviceEnumerator NewEnumerator()
        {
            return (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
        }

        public static string GetId(IMMDevice d)
        {
            string id;
            Native.Check(d.GetId(out id), "identifiant de périphérique");
            return id;
        }

        public static string FriendlyName(IMMDevice d)
        {
            IPropertyStore ps;
            if (d.OpenPropertyStore(0, out ps) < 0 || ps == null) return "?";
            try
            {
                PropertyKey k = Native.PKEY_Device_FriendlyName;
                PropVariant v;
                if (ps.GetValue(ref k, out v) < 0) return "?";
                string s = v.vt == Native.VT_LPWSTR ? Marshal.PtrToStringUni(v.pointer) : "?";
                Native.PropVariantClear(ref v);
                return s;
            }
            finally { Marshal.ReleaseComObject(ps); }
        }

        public static int FormFactor(IMMDevice d)
        {
            IPropertyStore ps;
            if (d.OpenPropertyStore(0, out ps) < 0 || ps == null) return -1;
            try
            {
                PropertyKey k = Native.PKEY_AudioEndpoint_FormFactor;
                PropVariant v;
                if (ps.GetValue(ref k, out v) < 0) return -1;
                int r = v.vt == Native.VT_UI4 ? (int)v.uintVal : -1;
                Native.PropVariantClear(ref v);
                return r;
            }
            finally { Marshal.ReleaseComObject(ps); }
        }

        public static System.Collections.Generic.List<DeviceInfo> ListRender(IMMDeviceEnumerator en)
        {
            System.Collections.Generic.List<DeviceInfo> l = new System.Collections.Generic.List<DeviceInfo>();
            IMMDeviceCollection col;
            if (en.EnumAudioEndpoints(EDataFlow.eRender, Native.DEVICE_STATE_ACTIVE, out col) < 0) return l;
            try
            {
                int n; col.GetCount(out n);
                for (int i = 0; i < n; i++)
                {
                    IMMDevice d;
                    if (col.Item(i, out d) < 0) continue;
                    try
                    {
                        DeviceInfo di = new DeviceInfo();
                        di.Id = GetId(d); di.Name = FriendlyName(d); di.FormFactor = FormFactor(d);
                        l.Add(di);
                    }
                    catch { }
                    finally { Marshal.ReleaseComObject(d); }
                }
            }
            finally { Marshal.ReleaseComObject(col); }
            return l;
        }

        public static string DefaultRenderId(IMMDeviceEnumerator en, ERole role)
        {
            IMMDevice d;
            if (en.GetDefaultAudioEndpoint(EDataFlow.eRender, role, out d) < 0 || d == null) return null;
            try { return GetId(d); } finally { Marshal.ReleaseComObject(d); }
        }

        /// <summary>Remet une sortie par défaut (F8). Ne touche ni au volume ni à la sourdine (S6).</summary>
        public static bool SetDefault(string id)
        {
            object o = null;
            try
            {
                o = new PolicyConfigClientCom();
                IPolicyConfig pc = (IPolicyConfig)o;
                int a = pc.SetDefaultEndpoint(id, ERole.eConsole);
                int b = pc.SetDefaultEndpoint(id, ERole.eMultimedia);
                return a >= 0 && b >= 0;
            }
            catch { return false; }
            finally { if (o != null) Marshal.ReleaseComObject(o); }
        }

        /// <summary>Lecture seule du volume et de la sourdine Windows d'une sortie (F38, S6).</summary>
        public static bool ReadVolume(IMMDevice d, out float scalar, out bool muted)
        {
            scalar = 1; muted = false;
            Guid iid = Native.IID_IAudioEndpointVolume;
            object o;
            if (d.Activate(ref iid, Native.CLSCTX_ALL, IntPtr.Zero, out o) < 0 || o == null) return false;
            try
            {
                IAudioEndpointVolume v = (IAudioEndpointVolume)o;
                if (v.GetMasterVolumeLevelScalar(out scalar) < 0) return false;
                if (v.GetMute(out muted) < 0) return false;
                return true;
            }
            finally { Marshal.ReleaseComObject(o); }
        }
    }
}
