// ClairSon — interfaces COM de Windows Core Audio (WASAPI). Uniquement ce que Windows fournit (§2.4).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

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

        /// <summary>Alloue un WAVEFORMATEX PCM 16 bits (à libérer avec Marshal.FreeHGlobal).</summary>
        public static IntPtr AllocPcm16(int channels, int rate)
        {
            IntPtr p = Marshal.AllocHGlobal(18);
            int block = channels * 2;
            Marshal.WriteInt16(p, 0, 1);
            Marshal.WriteInt16(p, 2, (short)channels);
            Marshal.WriteInt32(p, 4, rate);
            Marshal.WriteInt32(p, 8, rate * block);
            Marshal.WriteInt16(p, 12, (short)block);
            Marshal.WriteInt16(p, 14, 16);
            Marshal.WriteInt16(p, 16, 0);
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

        public static System.Collections.Generic.List<DeviceInfo> ListRender(IMMDeviceEnumerator en) { return List(en, EDataFlow.eRender); }

        /// <summary>Entrées audio (micros, câble virtuel « CABLE Output »…).</summary>
        public static System.Collections.Generic.List<DeviceInfo> ListCapture(IMMDeviceEnumerator en) { return List(en, EDataFlow.eCapture); }

        static System.Collections.Generic.List<DeviceInfo> List(IMMDeviceEnumerator en, EDataFlow flow)
        {
            System.Collections.Generic.List<DeviceInfo> l = new System.Collections.Generic.List<DeviceInfo>();
            IMMDeviceCollection col;
            if (en.EnumAudioEndpoints(flow, Native.DEVICE_STATE_ACTIVE, out col) < 0) return l;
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

    // ================= capture d'une seule application (Windows 10 2004+ / Windows 11, sans droits admin) =================

    [ComImport, Guid("72A22D78-CDE4-431D-B8CC-843A71199B6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IActivateAudioInterfaceAsyncOperation
    {
        [PreserveSig] int GetActivateResult(out int activateResult, [MarshalAs(UnmanagedType.IUnknown)] out object activatedInterface);
    }

    [ComImport, Guid("41D949AB-9862-444A-80F6-C261334DA5EB"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IActivateAudioInterfaceCompletionHandler
    {
        [PreserveSig] int ActivateCompleted(IActivateAudioInterfaceAsyncOperation operation);
    }

    /// <summary>Marque l'objet comme utilisable depuis n'importe quel thread (exigé par ActivateAudioInterfaceAsync).</summary>
    [ComImport, Guid("94ea2b94-e9cc-49e0-c0ff-ee64ca8f5b90"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IAgileObject { }

    sealed class ActivationHandler : IActivateAudioInterfaceCompletionHandler, IAgileObject
    {
        public readonly ManualResetEvent Done = new ManualResetEvent(false);
        public int Hr = -1;
        public object Result;
        public int ActivateCompleted(IActivateAudioInterfaceAsyncOperation op)
        {
            try
            {
                int hr; object o;
                int r = op.GetActivateResult(out hr, out o);
                Hr = r < 0 ? r : hr;
                Result = o;
            }
            catch (Exception ex) { Hr = Marshal.GetHRForException(ex); }
            finally { Done.Set(); }
            return 0;
        }
    }

    public static class AppCapture
    {
        const string VirtualDevice = "VAD\\Process_Loopback";

        [DllImport("Mmdevapi.dll", ExactSpelling = true)]
        static extern int ActivateAudioInterfaceAsync([MarshalAs(UnmanagedType.LPWStr)] string path, ref Guid riid, IntPtr activationParams,
            IActivateAudioInterfaceCompletionHandler handler, out IActivateAudioInterfaceAsyncOperation operation);

        /// <summary>IAudioClient qui capte le son d'un processus ET de ses processus enfants (Teams, navigateur…).</summary>
        public static IAudioClient Activate(int pid)
        {
            // AUDIOCLIENT_ACTIVATION_PARAMS { type = PROCESS_LOOPBACK (1), pid, mode = INCLUDE_TARGET_PROCESS_TREE (0) }
            IntPtr prm = Marshal.AllocHGlobal(12);
            IntPtr pv = Marshal.AllocHGlobal(24);
            try
            {
                Marshal.WriteInt32(prm, 0, 1); Marshal.WriteInt32(prm, 4, pid); Marshal.WriteInt32(prm, 8, 0);
                // PROPVARIANT de type VT_BLOB (65) : { taille ; pointeur }
                for (int i = 0; i < 24; i++) Marshal.WriteByte(pv, i, 0);
                Marshal.WriteInt16(pv, 0, 65);
                Marshal.WriteInt32(pv, 8, 12);
                Marshal.WriteIntPtr(pv, IntPtr.Size == 8 ? 16 : 12, prm);
                Guid iid = Native.IID_IAudioClient;
                ActivationHandler h = new ActivationHandler();
                IActivateAudioInterfaceAsyncOperation op;
                Native.Check(ActivateAudioInterfaceAsync(VirtualDevice, ref iid, pv, h, out op), "capture de l'application");
                if (!h.Done.WaitOne(5000)) throw new AudioException(unchecked((int)0x800705B4), "capture de l'application : pas de réponse de Windows");
                if (op != null) Marshal.ReleaseComObject(op);
                Native.Check(h.Hr, "capture de l'application");
                IAudioClient c = h.Result as IAudioClient;
                if (c == null) throw new AudioException(-1, "capture de l'application : interface absente");
                return c;
            }
            finally { Marshal.FreeHGlobal(pv); Marshal.FreeHGlobal(prm); }
        }
    }

    /// <summary>Une application qui joue (ou a joué) du son, regroupée sous son processus principal.</summary>
    public sealed class AudioApp
    {
        public string Exe, Name;
        public int Pid;
        public override string ToString() { return Name; }
    }

    public static class AudioApps
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct PROCESSENTRY32
        {
            public int dwSize, cntUsage, th32ProcessID; public IntPtr th32DefaultHeapID; public int th32ModuleID, cntThreads, th32ParentProcessID, pcPriClassBase, dwFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szExeFile;
        }
        [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr CreateToolhelp32Snapshot(int flags, int pid);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool Process32FirstW(IntPtr snap, ref PROCESSENTRY32 e);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool Process32NextW(IntPtr snap, ref PROCESSENTRY32 e);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);

        // processus « système » auxquels on ne remonte pas : l'application est l'enfant juste en dessous
        static readonly string[] Shells = { "explorer", "svchost", "services", "wininit", "winlogon", "sihost", "runtimebroker", "applicationframehost",
                                            "system", "smss", "csrss", "userinit", "cmd", "powershell", "conhost", "dllhost", "taskhostw", "startmenuexperiencehost" };

        static bool IsShell(string exe) { foreach (string s in Shells) if (string.Equals(exe, s, StringComparison.OrdinalIgnoreCase)) return true; return false; }

        static Dictionary<int, KeyValuePair<int, string>> Snapshot()
        {
            Dictionary<int, KeyValuePair<int, string>> d = new Dictionary<int, KeyValuePair<int, string>>();
            IntPtr snap = CreateToolhelp32Snapshot(2, 0);
            if (snap == IntPtr.Zero || snap == new IntPtr(-1)) return d;
            try
            {
                PROCESSENTRY32 e = new PROCESSENTRY32(); e.dwSize = Marshal.SizeOf(typeof(PROCESSENTRY32));
                if (Process32FirstW(snap, ref e))
                    do { d[e.th32ProcessID] = new KeyValuePair<int, string>(e.th32ParentProcessID, System.IO.Path.GetFileNameWithoutExtension(e.szExeFile ?? "")); }
                    while (Process32NextW(snap, ref e));
            }
            finally { CloseHandle(snap); }
            return d;
        }

        /// <summary>Remonte à l'ancêtre le plus haut qui n'est pas un processus système (ex. msedgewebview2 → ms-teams).</summary>
        static int Root(Dictionary<int, KeyValuePair<int, string>> procs, int pid)
        {
            int cur = pid;
            for (int guard = 0; guard < 16; guard++)
            {
                KeyValuePair<int, string> me, parent;
                if (!procs.TryGetValue(cur, out me)) break;
                if (!procs.TryGetValue(me.Key, out parent) || IsShell(parent.Value) || me.Key == cur || me.Key == 0) break;
                cur = me.Key;
            }
            return cur;
        }

        static string Describe(int pid, string exe)
        {
            try
            {
                using (Process p = Process.GetProcessById(pid))
                {
                    string d = p.MainModule.FileVersionInfo.FileDescription;
                    if (!string.IsNullOrEmpty(d)) return d.Trim();
                }
            }
            catch { }
            return exe;
        }

        /// <summary>Applications ayant une session audio sur la sortie par défaut.</summary>
        public static List<AudioApp> List(IMMDeviceEnumerator en)
        {
            List<AudioApp> l = new List<AudioApp>();
            Dictionary<int, KeyValuePair<int, string>> procs = Snapshot();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            IMMDevice dev;
            if (en.GetDefaultAudioEndpoint(EDataFlow.eRender, ERole.eConsole, out dev) < 0 || dev == null) return l;
            object o = null; IAudioSessionEnumerator se = null;
            try
            {
                Guid iid = Native.IID_IAudioSessionManager2;
                if (dev.Activate(ref iid, Native.CLSCTX_ALL, IntPtr.Zero, out o) < 0 || o == null) return l;
                if (((IAudioSessionManager2)o).GetSessionEnumerator(out se) < 0 || se == null) return l;
                int n; se.GetCount(out n);
                for (int i = 0; i < n; i++)
                {
                    IAudioSessionControl c;
                    if (se.GetSession(i, out c) < 0 || c == null) continue;
                    try
                    {
                        IAudioSessionControl2 c2 = c as IAudioSessionControl2;
                        int pid;
                        if (c2 == null || c2.IsSystemSoundsSession() == 0 || c2.GetProcessId(out pid) < 0 || pid == 0) continue;
                        if (pid == Process.GetCurrentProcess().Id) continue;
                        int root = Root(procs, pid);
                        KeyValuePair<int, string> rp;
                        if (!procs.TryGetValue(root, out rp) || !seen.Add(rp.Value)) continue;
                        AudioApp a = new AudioApp(); a.Pid = root; a.Exe = rp.Value; a.Name = Describe(root, rp.Value);
                        l.Add(a);
                    }
                    catch { }
                    finally { Marshal.ReleaseComObject(c); }
                }
            }
            finally
            {
                if (se != null) Marshal.ReleaseComObject(se);
                if (o != null) Marshal.ReleaseComObject(o);
                Marshal.ReleaseComObject(dev);
            }
            l.Sort(delegate(AudioApp a, AudioApp b) { return string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase); });
            return l;
        }

        /// <summary>Retrouve le processus principal d'une application par son nom d'exe (le plus ancien) ; 0 si fermée.</summary>
        public static int FindRoot(string exe)
        {
            Dictionary<int, KeyValuePair<int, string>> procs = Snapshot();
            int best = 0;
            foreach (KeyValuePair<int, KeyValuePair<int, string>> kv in procs)
            {
                if (!string.Equals(kv.Value.Value, exe, StringComparison.OrdinalIgnoreCase)) continue;
                KeyValuePair<int, string> parent;
                bool parentSame = procs.TryGetValue(kv.Value.Key, out parent) && string.Equals(parent.Value, exe, StringComparison.OrdinalIgnoreCase);
                if (!parentSame) { best = kv.Key; break; }
                if (best == 0) best = kv.Key;
            }
            return best;
        }
    }
}
