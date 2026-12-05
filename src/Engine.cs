// ClairSon — moteur audio temps réel : capture de la sortie par défaut, traitement, envoi aux prothèses.
// Boucle pilotée par les événements audio (§7 : Windows 11 ignore la temporisation fine d'une appli réduite).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using ClairSon.Interop;

namespace ClairSon
{
    public enum NotifyKind { Waiting, Larsen, Error, SoundBack, OutputMuted, SpeakersRestored }

    public sealed class EngineStatus
    {
        public AppState State = AppState.Stopped;
        public string Message = "";
        public string OutputName = "", CaptureName = "";
        public string CaptureFormat = "", RenderFormat = "";
        public double SampleRate = 48000, LatencyMs;
        public long FramesCaptured, SilenceFills, Jumps, Discontinuities;
        public bool VolumeKnown, OutputMuted, HandsFree;
        public float OutputVolume = 1;
        public bool SysSessionFound, SysSoundActive, SysGateClosed;
        public long SysEvents;
        public double SecondsSinceSignal;
        public EngineStatus Clone() { return (EngineStatus)MemberwiseClone(); }
    }

    public sealed class MeterSnapshot
    {
        public double InPeak, OutPeak, CompInPeak, CompGrDb, LimGrDb;
    }

    /// <summary>Suit la session « Sons système » de la sortie captée (§7 : la session, pas le processus).</summary>
    [ComVisible(true)]
    public sealed class SystemSoundsWatcher : IAudioSessionEvents, IAudioSessionNotification
    {
        IAudioSessionManager2 mgr;
        IAudioSessionControl2 sys;
        volatile bool active;
        long events;
        readonly AutoResetEvent wake;
        public SystemSoundsWatcher(AutoResetEvent wake) { this.wake = wake; }
        public bool Found { get { return sys != null; } }
        public bool Active { get { return active; } }
        public long Events { get { return Interlocked.Read(ref events); } }

        public void Attach(IMMDevice device)
        {
            Detach();
            Guid iid = Native.IID_IAudioSessionManager2;
            object o;
            if (device.Activate(ref iid, Native.CLSCTX_ALL, IntPtr.Zero, out o) < 0 || o == null) return;
            mgr = (IAudioSessionManager2)o;
            IAudioSessionEnumerator en;
            if (mgr.GetSessionEnumerator(out en) >= 0 && en != null)
            {
                int n; en.GetCount(out n);
                for (int i = 0; i < n && sys == null; i++)
                {
                    IAudioSessionControl c;
                    if (en.GetSession(i, out c) >= 0 && c != null) Consider(c);
                }
                Marshal.ReleaseComObject(en);
            }
            mgr.RegisterSessionNotification(this);
        }

        void Consider(IAudioSessionControl c)
        {
            IAudioSessionControl2 c2 = c as IAudioSessionControl2;
            if (c2 != null && c2.IsSystemSoundsSession() == 0 && sys == null)
            {
                sys = c2;
                sys.RegisterAudioSessionNotification(this);
                Poll();
            }
            else Marshal.ReleaseComObject(c);
        }

        public void Poll()
        {
            if (sys == null) return;
            int st;
            if (sys.GetState(out st) >= 0) active = st == 1;
        }

        public void Detach()
        {
            try
            {
                if (sys != null) { sys.UnregisterAudioSessionNotification(this); Marshal.ReleaseComObject(sys); }
                if (mgr != null) { mgr.UnregisterSessionNotification(this); Marshal.ReleaseComObject(mgr); }
            }
            catch { }
            sys = null; mgr = null; active = false;
        }

        public int OnSessionCreated(IAudioSessionControl session)
        {
            // appelé sur un thread COM : on ne garde la session que si c'est celle des sons système
            try { if (sys == null) Consider(session); } catch { }
            return 0;
        }

        public int OnStateChanged(int state)
        {
            active = state == 1;
            Interlocked.Increment(ref events);
            wake.Set();
            return 0;
        }

        public int OnSessionDisconnected(int reason) { active = false; wake.Set(); return 0; }
        public int OnDisplayNameChanged(string name, ref Guid ctx) { return 0; }
        public int OnIconPathChanged(string path, ref Guid ctx) { return 0; }
        public int OnSimpleVolumeChanged(float volume, bool mute, ref Guid ctx) { return 0; }
        public int OnChannelVolumeChanged(int count, IntPtr volumes, int changed, ref Guid ctx) { return 0; }
        public int OnGroupingParamChanged(ref Guid grouping, ref Guid ctx) { return 0; }
    }

    [ComVisible(true)]
    public sealed class DeviceNotifier : IMMNotificationClient
    {
        readonly AudioEngine owner;
        public DeviceNotifier(AudioEngine o) { owner = o; }
        public int OnDeviceStateChanged(string id, int state) { owner.OnDevicesChanged(); return 0; }
        public int OnDeviceAdded(string id) { owner.OnDevicesChanged(); return 0; }
        public int OnDeviceRemoved(string id) { owner.OnDevicesChanged(); return 0; }
        public int OnDefaultDeviceChanged(EDataFlow flow, ERole role, string id)
        {
            if (flow == EDataFlow.eRender && role == ERole.eConsole) owner.OnDefaultChanged();
            return 0;
        }
        public int OnPropertyValueChanged(string id, PropertyKey key) { return 0; }
    }

    public sealed class AudioEngine
    {
        // ----- commandes (thread interface -> thread audio) -----
        readonly object cmdLock = new object();
        ParamPacket pendingParams;
        bool? pendingRaw;
        string outputId = "", outputName = "";
        volatile bool outputChanged, defaultChanged, devicesChanged, restartRequested, stopping;
        volatile bool manualPause, veilleEnabled = true, sysToAids = true, autoRestore = true;
        volatile int veilleDelayMs = 3000;
        string speakersId = "";
        string srcKind = "pc", srcApp = "", srcAppName = "", srcDev = "";
        volatile bool sourceChanged;

        sealed class ParamPacket { public ProcessingParams P; public double[] Gains; public double Fs; }

        // ----- sorties -----
        readonly object statusLock = new object();
        EngineStatus status = new EngineStatus();
        readonly MeterSnapshot meters = new MeterSnapshot();
        public readonly SpectrumAnalyzer Spectrum = new SpectrumAnalyzer();
        public event Action<NotifyKind, string> Notify;
        public event Action<string> SpeakersIdChanged;
        readonly CutLog cuts;
        volatile float currentFs = 48000;

        // ----- état du thread audio -----
        Thread thread;
        readonly AutoResetEvent wakeEvent = new AutoResetEvent(false);
        readonly AutoResetEvent captureEvent = new AutoResetEvent(false);
        readonly AutoResetEvent renderEvent = new AutoResetEvent(false);
        IMMDeviceEnumerator enumerator;
        DeviceNotifier notifier;
        SystemSoundsWatcher sysWatch;
        readonly Stopwatch clock = Stopwatch.StartNew();

        IAudioClient capClient; IAudioCaptureClient capture; WaveFormat capFmt; string captureId;
        IAudioClient renClient; IAudioRenderClient render; WaveFormat renFmt; int renBufFrames; double renOpenedAt;
        readonly ClockBridge bridge = new ClockBridge();
        readonly StreamController ctl = new StreamController();
        Processor proc;
        ProcessingParams lastParams = new ProcessingParams();
        bool raw;
        float[] work = new float[2 * 4096];
        float[] outTmp = new float[2 * 8192];
        readonly GainRamp openGate = new GainRamp(0), sysGate = new GainRamp(1);
        bool closingRender;
        double closeStartedAt;
        double lastPacketAt = -10, lastBlockPeak, nextRenderTry, nextCaptureTry, nextSlowTick, lastLoop;
        long framesCaptured, fills, discont;
        bool fillBurst;
        string renderProblem = "", captureProblem = "";
        bool captureWaiting;   // source absente (application fermée, câble débranché) : attente, pas erreur
        int capPid;
        AppState lastState = AppState.Stopped;
        bool mutedNotified, feedback, waitNotified, hadProblem;
        double feedbackSince;

        public AudioEngine(string dataDir)
        {
            cuts = new CutLog(System.IO.Path.Combine(dataDir, "journaux"));
        }

        public string CutLogPath { get { return cuts.FilePath; } }
        public double SampleRate { get { return currentFs; } }

        // ================= API (thread interface) =================
        public void Start()
        {
            stopping = false;
            thread = new Thread(Run);
            thread.Name = "ClairSon audio";
            thread.IsBackground = true;
            thread.SetApartmentState(ApartmentState.MTA);
            thread.Priority = ThreadPriority.Highest;
            thread.Start();
        }

        public void Stop()
        {
            stopping = true;
            wakeEvent.Set();
            if (thread != null && !thread.Join(3000)) { try { thread.Abort(); } catch { } }
            thread = null;
        }

        public void SetParams(ProcessingParams p)
        {
            ProcessingParams c = p.Clone();
            c.ClampAll();
            double fs = currentFs;
            ParamPacket pk = new ParamPacket();
            pk.P = c; pk.Fs = fs; pk.Gains = GraphicEqDesign.For(fs).Solve(c.Eq);
            lock (cmdLock) pendingParams = pk;
            wakeEvent.Set();
        }

        public void SetRaw(bool on) { lock (cmdLock) pendingRaw = on; wakeEvent.Set(); }
        public void SetOutput(string id, string name)
        {
            lock (cmdLock) { outputId = id ?? ""; outputName = name ?? ""; }
            outputChanged = true; wakeEvent.Set();
        }
        public void SetPause(bool on) { manualPause = on; wakeEvent.Set(); }
        public bool Paused { get { return manualPause; } }
        public void SetVeille(bool on, double seconds) { veilleEnabled = on; veilleDelayMs = (int)(Db.Clamp(seconds, 1, 60) * 1000); wakeEvent.Set(); }
        public void SetSystemSoundsToAids(bool on) { sysToAids = on; wakeEvent.Set(); }
        public void SetAutoRestore(bool on) { autoRestore = on; wakeEvent.Set(); }
        public void SetSpeakersId(string id) { lock (cmdLock) speakersId = id ?? ""; }
        public void RequestRestart() { restartRequested = true; wakeEvent.Set(); }

        /// <summary>Source du son : "pc" (sortie par défaut), "app" (une application et ses processus enfants), "entree" (entrée audio, ex. câble virtuel).</summary>
        public void SetSource(string kind, string app, string appName, string deviceId)
        {
            lock (cmdLock) { srcKind = kind ?? "pc"; srcApp = app ?? ""; srcAppName = appName ?? ""; srcDev = deviceId ?? ""; }
            sourceChanged = true; wakeEvent.Set();
        }

        public List<DeviceInfo> ListInputs()
        {
            try
            {
                IMMDeviceEnumerator en = Devices.NewEnumerator();
                try { return Devices.ListCapture(en); } finally { Marshal.ReleaseComObject(en); }
            }
            catch { return new List<DeviceInfo>(); }
        }

        public List<AudioApp> ListApps()
        {
            try
            {
                IMMDeviceEnumerator en = Devices.NewEnumerator();
                try { return AudioApps.List(en); } finally { Marshal.ReleaseComObject(en); }
            }
            catch { return new List<AudioApp>(); }
        }

        public EngineStatus GetStatus() { lock (statusLock) return status.Clone(); }

        public MeterSnapshot TakeMeters()
        {
            MeterSnapshot m = new MeterSnapshot();
            lock (statusLock)
            {
                m.InPeak = meters.InPeak; m.OutPeak = meters.OutPeak; m.CompInPeak = meters.CompInPeak;
                m.CompGrDb = meters.CompGrDb; m.LimGrDb = meters.LimGrDb;
                meters.InPeak = 0; meters.OutPeak = 0; meters.CompInPeak = 0; meters.CompGrDb = 0; meters.LimGrDb = 0;
            }
            return m;
        }

        public List<DeviceInfo> ListOutputs()
        {
            try
            {
                IMMDeviceEnumerator en = Devices.NewEnumerator();
                try { return Devices.ListRender(en); } finally { Marshal.ReleaseComObject(en); }
            }
            catch { return new List<DeviceInfo>(); }
        }

        public string DefaultOutputId()
        {
            try
            {
                IMMDeviceEnumerator en = Devices.NewEnumerator();
                try { return Devices.DefaultRenderId(en, ERole.eConsole); } finally { Marshal.ReleaseComObject(en); }
            }
            catch { return null; }
        }

        internal void OnDefaultChanged() { defaultChanged = true; wakeEvent.Set(); }
        internal void OnDevicesChanged() { devicesChanged = true; wakeEvent.Set(); }

        // ================= thread audio =================
        double Now { get { return clock.Elapsed.TotalSeconds; } }

        void Run()
        {
            IntPtr mmcss = IntPtr.Zero;
            try { int idx = 0; mmcss = Native.AvSetMmThreadCharacteristics("Pro Audio", ref idx); } catch { }
            try
            {
                enumerator = Devices.NewEnumerator();
                notifier = new DeviceNotifier(this);
                enumerator.RegisterEndpointNotificationCallback(notifier);
                sysWatch = new SystemSoundsWatcher(wakeEvent);
                ctl.Reset(Now);
                lastLoop = Now;
                while (!stopping)
                {
                    try { Iteration(); }
                    catch (Exception ex)
                    {
                        AudioException ae = ex as AudioException;
                        bool gone = ae != null && ae.DeviceGone;
                        cuts.Write(gone ? "périphérique perdu" : "erreur", ex.Message);
                        CloseRender(gone ? "périphérique perdu" : "erreur");
                        CloseCapture();
                        captureProblem = gone ? "" : "Erreur du moteur audio : " + ex.Message;
                        nextCaptureTry = Now + (gone ? 0.5 : 2);
                        Thread.Sleep(50);
                    }
                }
            }
            catch (Exception fatal)
            {
                SetStatus(AppState.Error, "Le moteur audio n'a pas pu démarrer : " + fatal.Message);
                cuts.Write("erreur", fatal.ToString());
            }
            finally
            {
                // fondu de sortie avant de fermer (S2)
                try { FadeOutAndClose(); } catch { }
                try { CloseCapture(); } catch { }
                try { if (sysWatch != null) sysWatch.Detach(); } catch { }
                try { if (enumerator != null && notifier != null) enumerator.UnregisterEndpointNotificationCallback(notifier); } catch { }
                if (enumerator != null) { try { Marshal.ReleaseComObject(enumerator); } catch { } }
                if (mmcss != IntPtr.Zero) { try { Native.AvRevertMmThreadCharacteristics(mmcss); } catch { } }
                SetStatus(AppState.Stopped, "Moteur arrêté.");
            }
        }

        void Iteration()
        {
            double now = Now;
            double dt = now - lastLoop; lastLoop = now;
            ApplyCommands();

            if (restartRequested) { restartRequested = false; CloseRender("redémarrage demandé"); CloseCapture(); nextCaptureTry = now; }
            if (sourceChanged) { sourceChanged = false; CloseCapture(); captureProblem = ""; nextCaptureTry = now; }
            if (defaultChanged) { defaultChanged = false; if (SourceKind == "pc") { CloseCapture(); nextCaptureTry = now; } }
            if (outputChanged) { outputChanged = false; CloseRender("changement de sortie"); nextRenderTry = now; }
            if (devicesChanged)
            {
                devicesChanged = false;
                if (render == null) nextRenderTry = Math.Min(nextRenderTry, now + 0.3);
                if (capture == null) nextCaptureTry = Math.Min(nextCaptureTry, now + 0.3);
            }

            if (capture == null && now >= nextCaptureTry) OpenCapture(now);

            CheckFeedback(now);

            ctl.ManualPause = manualPause;
            ctl.VeilleEnabled = veilleEnabled;
            ctl.VeilleDelay = veilleDelayMs / 1000.0;
            ctl.SystemSoundsToAids = sysToAids;
            ctl.Feedback = feedback;
            bool sysActive = sysWatch != null && sysWatch.Active;
            ctl.Update(now, lastBlockPeak, sysActive);
            lastBlockPeak = 0;

            string oid; lock (cmdLock) oid = outputId;
            bool want = ctl.RenderWanted && capture != null && oid.Length > 0;
            if (want && closingRender) { closingRender = false; openGate.SetTarget(1, Ms(Limits.RampMs)); }
            if (want && render == null && now >= nextRenderTry) OpenRender(now, oid);
            if (!want && render != null && !closingRender)
            {
                closingRender = true; closeStartedAt = now;
                openGate.SetTarget(0, Ms(feedback ? Limits.FastMuteMs : Limits.RampMs));
            }
            sysGate.SetTarget(ctl.GateTarget, Ms(ctl.GateRampMs));

            // attente pilotée par les événements audio
            WaitHandle[] hs = render != null ? new WaitHandle[] { wakeEvent, captureEvent, renderEvent } : new WaitHandle[] { wakeEvent, captureEvent };
            WaitHandle.WaitAny(hs, capture == null ? 200 : 10);

            if (capture != null) ReadCapture(Now);
            if (render != null) ServiceRender(Now, dt);

            if (Now >= nextSlowTick) { nextSlowTick = Now + 1.0; SlowTick(); }
            PublishStatus();
        }

        int Ms(double ms) { return Math.Max(1, (int)Math.Ceiling(ms * 0.001 * (renFmt != null ? bridge.OutRate : currentFs))); }

        void ApplyCommands()
        {
            ParamPacket pk = null; bool? r = null;
            lock (cmdLock) { pk = pendingParams; pendingParams = null; r = pendingRaw; pendingRaw = null; }
            if (pk != null)
            {
                lastParams = pk.P;
                if (proc != null)
                {
                    double[] g = pk.Fs == proc.SampleRate ? pk.Gains : GraphicEqDesign.For(proc.SampleRate).Solve(pk.P.Eq);
                    proc.SetParams(pk.P, g);
                }
            }
            if (r.HasValue) { raw = r.Value; if (proc != null) proc.SetRaw(raw); }
        }

        // ---------- capture ----------
        string SourceKind { get { lock (cmdLock) return srcKind; } }

        void OpenCapture(double now)
        {
            string kind, app, appName, devId;
            lock (cmdLock) { kind = srcKind; app = srcApp; appName = srcAppName; devId = srcDev; }
            captureWaiting = false; capPid = 0;
            if (kind == "app") { OpenAppCapture(now, app, appName); return; }
            bool loop = kind != "entree";
            IMMDevice dev = null;
            try
            {
                if (loop)
                {
                    int hr = enumerator.GetDefaultAudioEndpoint(EDataFlow.eRender, ERole.eConsole, out dev);
                    if (hr < 0 || dev == null) { captureProblem = "Aucune sortie son par défaut dans Windows."; nextCaptureTry = now + 2; return; }
                }
                else
                {
                    if (devId.Length == 0) { Wait("Choisissez l'entrée à traiter (Source)."); return; }
                    if (enumerator.GetDevice(devId, out dev) < 0 || dev == null) { Wait("Entrée introuvable : branchez-la ou choisissez une autre source."); return; }
                }
                captureId = Devices.GetId(dev);
                string capName = Devices.FriendlyName(dev);
                Guid iid = Native.IID_IAudioClient;
                object o;
                int ha = dev.Activate(ref iid, Native.CLSCTX_ALL, IntPtr.Zero, out o);
                if (!loop && ha < 0) { Wait("Entrée « " + capName + " » indisponible : nouvel essai dans 2 s."); return; }
                Native.Check(ha, "activation de la capture");
                capClient = (IAudioClient)o;
                IntPtr mix;
                Native.Check(capClient.GetMixFormat(out mix), "format de la source");
                capFmt = WaveFormat.FromPointer(mix);
                try
                {
                    Native.Check(capClient.Initialize(Native.AUDCLNT_SHAREMODE_SHARED,
                        (loop ? Native.AUDCLNT_STREAMFLAGS_LOOPBACK : 0) | Native.AUDCLNT_STREAMFLAGS_EVENTCALLBACK,
                        2000000, 0, mix, IntPtr.Zero), "ouverture de la capture");
                }
                finally { Native.CoTaskMemFree(mix); }
                StartCapture(now, capName);
                if (loop)
                {
                    try { if (sysWatch != null) sysWatch.Attach(dev); } catch { }
                    // mémorise la sortie « haut-parleurs » pour la remise automatique (F8)
                    string oid; lock (cmdLock) oid = outputId;
                    if (!string.Equals(captureId, oid, StringComparison.OrdinalIgnoreCase))
                    {
                        bool changed;
                        lock (cmdLock) { changed = speakersId != captureId; speakersId = captureId; }
                        if (changed && SpeakersIdChanged != null) SpeakersIdChanged(captureId);
                    }
                }
            }
            catch (Exception ex)
            {
                CloseCapture();
                captureProblem = (loop ? "Impossible de capter le son du PC : " : "Impossible de lire l'entrée : ") + ex.Message;
                nextCaptureTry = now + 2;
            }
            finally { if (dev != null) Marshal.ReleaseComObject(dev); }
        }

        void Wait(string msg)
        {
            captureWaiting = true; captureProblem = msg; nextCaptureTry = Now + 2;
        }

        /// <summary>Capture d'une seule application (Teams, navigateur…) avec ses processus enfants. Sans droits admin.</summary>
        void OpenAppCapture(double now, string app, string appName)
        {
            string label = appName.Length > 0 ? appName : app;
            if (app.Length == 0) { Wait("Choisissez l'application à traiter (Source)."); return; }
            int pid = AudioApps.FindRoot(app);
            if (pid == 0) { Wait(label + " n'est pas ouvert : ClairSon le traitera dès son ouverture."); return; }
            try
            {
                // flottant 48 kHz d'abord, sinon PCM 16 bits (Windows convertit lui-même)
                for (int attempt = 0; attempt < 2 && capClient == null; attempt++)
                {
                    IAudioClient c = AppCapture.Activate(pid);
                    IntPtr fmt = attempt == 0 ? WaveFormat.AllocFloat(2, 48000) : WaveFormat.AllocPcm16(2, 48000);
                    try
                    {
                        int hr = c.Initialize(Native.AUDCLNT_SHAREMODE_SHARED,
                            Native.AUDCLNT_STREAMFLAGS_LOOPBACK | Native.AUDCLNT_STREAMFLAGS_EVENTCALLBACK | Native.AUDCLNT_STREAMFLAGS_AUTOCONVERTPCM | Native.AUDCLNT_STREAMFLAGS_SRC_DEFAULT_QUALITY,
                            2000000, 0, fmt, IntPtr.Zero);
                        if (hr < 0)
                        {
                            Marshal.ReleaseComObject(c);
                            if (attempt == 1) Native.Check(hr, "ouverture de la capture de " + label);
                            continue;
                        }
                        capFmt = WaveFormat.FromPointer(fmt);
                        capClient = c;
                    }
                    finally { Marshal.FreeHGlobal(fmt); }
                }
                captureId = "app:" + app;
                capPid = pid;
                StartCapture(now, label + " (application)");
            }
            catch (Exception ex)
            {
                CloseCapture();
                captureProblem = "Capture de " + label + " impossible : " + ex.Message
                    + (ex is EntryPointNotFoundException || ex is DllNotFoundException ? " (Windows 10 version 2004 ou plus récente nécessaire)" : "");
                nextCaptureTry = now + 3;
            }
        }

        void StartCapture(double now, string capName)
        {
            capClient.SetEventHandle(captureEvent.SafeWaitHandle.DangerousGetHandle());
            Guid ic = Native.IID_IAudioCaptureClient;
            object c;
            Native.Check(capClient.GetService(ref ic, out c), "service de capture");
            capture = (IAudioCaptureClient)c;
            Native.Check(capClient.Start(), "démarrage de la capture");
            captureProblem = ""; captureWaiting = false;
            double fs = capFmt.SampleRate;
            if (proc == null || proc.SampleRate != fs)
            {
                if (proc == null)
                {
                    proc = new Processor(fs);
                    proc.SetParams(lastParams, GraphicEqDesign.For(fs).Solve(lastParams.Eq));
                    proc.SetRaw(raw);
                }
                else proc.Prepare(fs);
                currentFs = (float)fs;
                // le format change : la sortie doit être rouverte au bon rythme
                CloseRender("changement de format");
                nextRenderTry = now;
            }
            lock (statusLock) { status.CaptureName = capName; status.CaptureFormat = capFmt.ToString(); }
        }

        void CloseCapture()
        {
            try { if (sysWatch != null) sysWatch.Detach(); } catch { }
            if (capClient != null) { try { capClient.Stop(); } catch { } }
            if (capture != null) { try { Marshal.ReleaseComObject(capture); } catch { } capture = null; }
            if (capClient != null) { try { Marshal.ReleaseComObject(capClient); } catch { } capClient = null; }
        }

        void ReadCapture(double now)
        {
            int packet;
            while (true)
            {
                int hr = capture.GetNextPacketSize(out packet);
                Native.Check(hr, "lecture de la capture");
                if (packet == 0) break;
                IntPtr data; int frames, flags; long dp, qp;
                Native.Check(capture.GetBuffer(out data, out frames, out flags, out dp, out qp), "tampon de capture");
                if (work.Length < frames * 2) work = new float[frames * 2 + 256];
                bool silent = (flags & Native.AUDCLNT_BUFFERFLAGS_SILENT) != 0;
                if ((flags & Native.AUDCLNT_BUFFERFLAGS_DATA_DISCONTINUITY) != 0) discont++;
                if (silent) Array.Clear(work, 0, frames * 2);
                else ConvertToStereo(data, frames);
                capture.ReleaseBuffer(frames);
                ProcessBlock(frames);
                framesCaptured += frames;
                lastPacketAt = now;
            }
        }

        float[] capRaw = new float[4096];
        byte[] capBytes = new byte[8192];

        void ConvertToStereo(IntPtr data, int frames)
        {
            int ch = capFmt.Channels;
            if (capFmt.IsFloat && capFmt.BitsPerSample == 32)
            {
                if (ch == 2) { Marshal.Copy(data, work, 0, frames * 2); return; }
                if (capRaw.Length < frames * ch) capRaw = new float[frames * ch + 256];
                Marshal.Copy(data, capRaw, 0, frames * ch);
                for (int i = 0; i < frames; i++)
                {
                    int o = i * ch;
                    float l, r;
                    if (ch == 1) { l = r = capRaw[o]; }
                    else
                    {
                        l = capRaw[o]; r = capRaw[o + 1];
                        if (ch >= 3) { l += 0.7071f * capRaw[o + 2]; r += 0.7071f * capRaw[o + 2]; }
                        if (ch >= 6) { l += 0.7071f * capRaw[o + 4]; r += 0.7071f * capRaw[o + 5]; }
                        if (ch >= 8) { l += 0.7071f * capRaw[o + 6]; r += 0.7071f * capRaw[o + 7]; }
                    }
                    work[2 * i] = l; work[2 * i + 1] = r;
                }
                return;
            }
            // PCM entier (rare pour un format de mixage)
            int bytes = capFmt.BitsPerSample / 8;
            int total = frames * capFmt.BlockAlign;
            if (capBytes.Length < total) capBytes = new byte[total + 1024];
            Marshal.Copy(data, capBytes, 0, total);
            for (int i = 0; i < frames; i++)
            {
                int fr = i * capFmt.BlockAlign;
                float l = ReadPcm(capBytes, fr, bytes), r = ch > 1 ? ReadPcm(capBytes, fr + bytes, bytes) : l;
                work[2 * i] = l; work[2 * i + 1] = r;
            }
        }

        static float ReadPcm(byte[] b, int o, int bytes)
        {
            if (bytes == 2) return (short)(b[o] | (b[o + 1] << 8)) / 32768f;
            if (bytes == 3) return ((b[o] << 8) | (b[o + 1] << 16) | (b[o + 2] << 24)) / 2147483648f;
            if (bytes == 4) return (b[o] | (b[o + 1] << 8) | (b[o + 2] << 16) | (b[o + 3] << 24)) / 2147483648f;
            return 0;
        }

        void ProcessBlock(int frames)
        {
            double pk = 0;
            for (int i = 0; i < frames * 2; i++) { double a = work[i] < 0 ? -work[i] : work[i]; if (a > pk) pk = a; }
            if (pk > lastBlockPeak) lastBlockPeak = pk;
            proc.Process(work, frames);
            Spectrum.Push(work, frames);
            lock (statusLock)
            {
                if (proc.InPeak > meters.InPeak) meters.InPeak = proc.InPeak;
                if (proc.OutPeak > meters.OutPeak) meters.OutPeak = proc.OutPeak;
                if (proc.CompInPeak > meters.CompInPeak) meters.CompInPeak = proc.CompInPeak;
                if (proc.MaxCompGrDb > meters.CompGrDb) meters.CompGrDb = proc.MaxCompGrDb;
                if (proc.LimiterGrDb > meters.LimGrDb) meters.LimGrDb = proc.LimiterGrDb;
            }
            proc.ResetMeters(); proc.ResetLimiterMeter();
            if (render != null && !closingRender) bridge.Push(work, frames);
        }

        // ---------- sortie vers les prothèses ----------
        void OpenRender(double now, string id)
        {
            IMMDevice dev = null;
            IntPtr fmt = IntPtr.Zero;
            try
            {
                int hr = enumerator.GetDevice(id, out dev);
                int state = 0;
                if (hr >= 0 && dev != null) dev.GetState(out state);
                if (hr < 0 || dev == null || state != Native.DEVICE_STATE_ACTIVE)
                {
                    renderProblem = "Prothèses absentes ou déconnectées.";
                    nextRenderTry = now + 2;
                    return;
                }
                Guid iid = Native.IID_IAudioClient;
                object o;
                Native.Check(dev.Activate(ref iid, Native.CLSCTX_ALL, IntPtr.Zero, out o), "activation de la sortie");
                renClient = (IAudioClient)o;
                int rate = capFmt.SampleRate;
                fmt = WaveFormat.AllocFloat(2, rate);
                int flags = Native.AUDCLNT_STREAMFLAGS_EVENTCALLBACK | Native.AUDCLNT_STREAMFLAGS_AUTOCONVERTPCM | Native.AUDCLNT_STREAMFLAGS_SRC_DEFAULT_QUALITY;
                hr = renClient.Initialize(Native.AUDCLNT_SHAREMODE_SHARED, flags, 1000000, 0, fmt, IntPtr.Zero);
                if (hr >= 0) renFmt = WaveFormat.FromPointer(fmt);
                else
                {
                    // repli : format natif de la sortie, rééchantillonnage par le pont
                    Marshal.ReleaseComObject(renClient);
                    Native.Check(dev.Activate(ref iid, Native.CLSCTX_ALL, IntPtr.Zero, out o), "activation de la sortie");
                    renClient = (IAudioClient)o;
                    IntPtr mix;
                    Native.Check(renClient.GetMixFormat(out mix), "format des prothèses");
                    try
                    {
                        renFmt = WaveFormat.FromPointer(mix);
                        hr = renClient.Initialize(Native.AUDCLNT_SHAREMODE_SHARED, Native.AUDCLNT_STREAMFLAGS_EVENTCALLBACK, 1000000, 0, mix, IntPtr.Zero);
                    }
                    finally { Native.CoTaskMemFree(mix); }
                    if (hr < 0 || !renFmt.IsFloat || renFmt.BitsPerSample != 32)
                        throw new AudioException(hr < 0 ? hr : Native.AUDCLNT_E_UNSUPPORTED_FORMAT, "format refusé par les prothèses");
                }
                renClient.SetEventHandle(renderEvent.SafeWaitHandle.DangerousGetHandle());
                Native.Check(renClient.GetBufferSize(out renBufFrames), "taille du tampon de sortie");
                Guid ir = Native.IID_IAudioRenderClient;
                object rc;
                Native.Check(renClient.GetService(ref ir, out rc), "service de sortie");
                render = (IAudioRenderClient)rc;
                // F6 : ne pas être atténué pendant un appel
                try
                {
                    Guid isc = Native.IID_IAudioSessionControl;
                    object sc;
                    if (renClient.GetService(ref isc, out sc) >= 0 && sc != null)
                    {
                        IAudioSessionControl2 s2 = sc as IAudioSessionControl2;
                        if (s2 != null) { s2.SetDuckingPreference(true); s2.SetDisplayName("ClairSon", IntPtr.Zero); }
                        Marshal.ReleaseComObject(sc);
                    }
                }
                catch { }
                long defPeriod, minPeriod;
                renClient.GetDevicePeriod(out defPeriod, out minPeriod);
                double periodMs = defPeriod / 10000.0;
                double target = Math.Max(25, 2 * periodMs + 5);
                double capMs = Math.Max(50, target + 20);
                double maxBufMs = renBufFrames * 1000.0 / renFmt.SampleRate;
                if (capMs > maxBufMs - 5) { capMs = maxBufMs - 5; target = Math.Min(target, capMs - 15); }
                bridge.Configure(capFmt.SampleRate, renFmt.SampleRate, target, capMs);
                WriteSilence(bridge.TargetFrames);
                openGate.Jump(0);
                openGate.SetTarget(1, Ms(Limits.RampMs));
                sysGate.Jump(ctl.GateTarget);
                closingRender = false;
                Native.Check(renClient.Start(), "démarrage de l'envoi");
                renOpenedAt = now;
                fillBurst = false;
                renderProblem = "";
                lock (statusLock) { status.RenderFormat = renFmt.ToString(); }
            }
            catch (Exception ex)
            {
                AudioException ae = ex as AudioException;
                ReleaseRender();
                renderProblem = (ae != null && ae.FormatRefused) ? "Format refusé par les prothèses (" + ex.Message + ")." : "Prothèses indisponibles : " + ex.Message;
                nextRenderTry = now + 2;
            }
            finally
            {
                if (fmt != IntPtr.Zero) Marshal.FreeHGlobal(fmt);
                if (dev != null) Marshal.ReleaseComObject(dev);
            }
        }

        void WriteSilence(int frames)
        {
            if (frames <= 0) return;
            IntPtr buf;
            if (render.GetBuffer(frames, out buf) < 0) return;
            render.ReleaseBuffer(frames, Native.AUDCLNT_BUFFERFLAGS_SILENT);
        }

        float[] renOut = new float[8 * 8192];

        void ServiceRender(double now, double dt)
        {
            int padding;
            int hr = renClient.GetCurrentPadding(out padding);
            if (hr < 0)
            {
                cuts.Write("prothèses perdues", "code 0x" + hr.ToString("X8"));
                CloseRender("prothèses perdues");
                renderProblem = "Prothèses déconnectées.";
                nextRenderTry = now + 2;
                return;
            }
            int avail = renBufFrames - padding;
            int n;
            if (closingRender)
            {
                // fondu de sortie, puis arrêt complet du flux (F22, F23 : les prothèses repassent en mode normal)
                bool faded = openGate.Current <= 0 && !openGate.Ramping;
                if ((faded && padding == 0) || now - closeStartedAt > 0.25) { CloseRender(null); return; }
                if (faded) return;
                n = Math.Min(avail, (int)(0.010 * bridge.OutRate));
                int g0 = bridge.Pop(outTmp, Math.Min(n, outTmp.Length / 2));
                if (g0 < n) Array.Clear(outTmp, g0 * 2, (n - g0) * 2);
            }
            else
            {
                n = bridge.Pop(outTmp, Math.Min(avail, outTmp.Length / 2));
            }
            if (n > 0)
            {
                int ch = renFmt.Channels;
                if (renOut.Length < n * ch) renOut = new float[n * ch + 1024];
                for (int i = 0; i < n; i++)
                {
                    float g = (float)(openGate.Next() * sysGate.Next());
                    float l = outTmp[2 * i] * g, r = outTmp[2 * i + 1] * g;
                    if (ch == 2) { renOut[2 * i] = l; renOut[2 * i + 1] = r; }
                    else if (ch == 1) renOut[i] = 0.5f * (l + r);
                    else { int o = i * ch; renOut[o] = l; renOut[o + 1] = r; for (int c = 2; c < ch; c++) renOut[o + c] = 0; }
                }
                IntPtr buf;
                Native.Check(render.GetBuffer(n, out buf), "tampon de sortie");
                Marshal.Copy(renOut, 0, buf, n * ch);
                render.ReleaseBuffer(n, 0);
            }
            if (closingRender) return;
            int queued = padding + n;
            bool captureAlive = now - lastPacketAt < 0.1;
            int low = (int)(0.004 * bridge.OutRate);
            if (queued < low)
            {
                int add = bridge.TargetFrames - queued;
                WriteSilence(add);
                queued += add;
                if (captureAlive && now - renOpenedAt > 0.5)
                {
                    fills++;
                    if (!fillBurst) { cuts.Write("silence comblé", "la capture n'a pas fourni assez de son à temps"); fillBurst = true; }
                }
            }
            else fillBurst = false;
            if (bridge.Observe(queued, Math.Max(0.001, dt)))
                cuts.Write("saut de dérive", "file trop longue, ramenée à " + (bridge.TargetFrames * 1000 / bridge.OutRate).ToString("0") + " ms");
        }

        void FadeOutAndClose()
        {
            if (render == null) return;
            closingRender = true; closeStartedAt = Now;
            openGate.SetTarget(0, Ms(Limits.RampMs));
            for (int i = 0; i < 40 && render != null; i++)
            {
                renderEvent.WaitOne(10);
                ServiceRender(Now, 0.01);
            }
            CloseRender(null);
        }

        void CloseRender(string cause)
        {
            if (render == null && renClient == null) return;
            if (cause != null) cuts.Write("envoi arrêté", cause);
            ReleaseRender();
        }

        void ReleaseRender()
        {
            if (renClient != null) { try { renClient.Stop(); } catch { } }
            if (render != null) { try { Marshal.ReleaseComObject(render); } catch { } render = null; }
            if (renClient != null) { try { Marshal.ReleaseComObject(renClient); } catch { } renClient = null; }
            closingRender = false;
            bridge.Clear();
        }

        // ---------- larsen (S4, F8) ----------
        void CheckFeedback(double now)
        {
            string oid; lock (cmdLock) oid = outputId;
            bool fb = oid.Length > 0 && captureId != null && string.Equals(captureId, oid, StringComparison.OrdinalIgnoreCase);
            if (fb && !feedback)
            {
                feedback = true; feedbackSince = now;
                // coupure immédiate (5 ms)
                if (render != null) { closingRender = true; closeStartedAt = now; openGate.SetTarget(0, Ms(Limits.FastMuteMs)); }
                cuts.Write("larsen évité", "les prothèses sont devenues la sortie par défaut");
                string sp; lock (cmdLock) sp = speakersId;
                if (autoRestore && sp.Length > 0 && !string.Equals(sp, oid, StringComparison.OrdinalIgnoreCase) && Devices.SetDefault(sp))
                {
                    cuts.Write("haut-parleurs remis", "sortie par défaut rétablie automatiquement");
                    Raise(NotifyKind.SpeakersRestored, "Les prothèses étaient devenues la sortie par défaut : les haut-parleurs du PC ont été remis, le son reprend.");
                }
                else
                {
                    Raise(NotifyKind.Larsen, "Larsen évité : les prothèses sont la sortie par défaut de Windows. Remettez les haut-parleurs du PC en sortie par défaut (icône du son près de l'horloge).");
                }
            }
            else if (!fb && feedback)
            {
                feedback = false;
                nextRenderTry = now;
            }
        }

        // ---------- état, diagnostic ----------
        void SlowTick()
        {
            if (sysWatch != null) { try { sysWatch.Poll(); } catch { } }
            if (capture != null && capPid != 0)
            {
                bool alive;
                try { using (Process p = Process.GetProcessById(capPid)) alive = !p.HasExited; } catch { alive = false; }
                if (!alive) { CloseCapture(); capPid = 0; nextCaptureTry = Now; cuts.Write("source fermée", "l'application traitée a été fermée"); }
            }
            string oid; lock (cmdLock) oid = outputId;
            bool known = false, muted = false; float vol = 1;
            bool handsFree = false;
            if (oid.Length > 0)
            {
                IMMDevice d = null;
                try
                {
                    if (enumerator.GetDevice(oid, out d) >= 0 && d != null)
                    {
                        known = Devices.ReadVolume(d, out vol, out muted);
                        string nm = Devices.FriendlyName(d);
                        DeviceInfo di = new DeviceInfo(); di.Name = nm;
                        handsFree = di.HandsFree;
                    }
                }
                catch { }
                finally { if (d != null) Marshal.ReleaseComObject(d); }
            }
            if (renFmt != null && render != null && renFmt.Channels == 1 && renFmt.SampleRate <= 16000) handsFree = true;
            bool silentOut = known && (muted || vol < 0.01f);
            if (silentOut && !mutedNotified)
            {
                mutedNotified = true;
                cuts.Write("sortie coupée dans Windows", muted ? "sourdine" : "volume nul");
                Raise(NotifyKind.OutputMuted, "La sortie des prothèses est " + (muted ? "en sourdine" : "à volume nul") + " dans Windows : vous n'entendrez rien. ClairSon ne modifie jamais ce réglage.");
            }
            if (!silentOut) mutedNotified = false;
            lock (statusLock)
            {
                status.VolumeKnown = known; status.OutputMuted = muted; status.OutputVolume = vol; status.HandsFree = handsFree;
            }
        }

        void PublishStatus()
        {
            AppState st; string msg;
            string oid, oname; lock (cmdLock) { oid = outputId; oname = outputName; }
            if (capture == null && captureProblem.Length > 0) { st = captureWaiting ? AppState.Waiting : AppState.Error; msg = captureProblem; }
            else if (capture == null) { st = AppState.Waiting; msg = "Ouverture de la capture…"; }
            else if (ctl.Mode == AppState.Larsen) { st = AppState.Larsen; msg = AppStateText.Meaning(AppState.Larsen); }
            else if (ctl.Mode == AppState.Pause) { st = AppState.Pause; msg = AppStateText.Meaning(AppState.Pause); }
            else if (ctl.Mode == AppState.Veille) { st = AppState.Veille; msg = AppStateText.Meaning(AppState.Veille); }
            else if (oid.Length == 0) { st = AppState.Waiting; msg = "Choisissez la sortie des prothèses."; }
            else if (render == null) { st = AppState.Waiting; msg = renderProblem.Length > 0 ? renderProblem : "Connexion aux prothèses…"; }
            else { st = AppState.Active; msg = AppStateText.Meaning(AppState.Active); }

            bool problem = (st == AppState.Waiting && (renderProblem.Length > 0 || oid.Length == 0)) || st == AppState.Error || st == AppState.Larsen;
            if (st == AppState.Waiting && problem && !waitNotified) { waitNotified = true; Raise(NotifyKind.Waiting, "En attente des prothèses : " + msg); }
            if (st == AppState.Error && lastState != AppState.Error) Raise(NotifyKind.Error, msg);
            if (st == AppState.Active)
            {
                if (hadProblem) Raise(NotifyKind.SoundBack, "Le son revient dans les prothèses.");
                hadProblem = false; waitNotified = false;
            }
            if (problem) hadProblem = true;
            if (st != lastState)
            {
                if (lastState == AppState.Active && (st == AppState.Waiting || st == AppState.Error))
                    cuts.Write("coupure", AppStateText.Label(st) + " : " + msg);
                if (st == AppState.Veille || st == AppState.Pause) cuts.Write(AppStateText.Label(st).ToLowerInvariant(), "envoi arrêté volontairement");
                lastState = st;
            }
            lock (statusLock)
            {
                status.State = st; status.Message = msg; status.OutputName = oname;
                status.SampleRate = currentFs;
                status.FramesCaptured = framesCaptured; status.SilenceFills = fills; status.Jumps = bridge.Jumps; status.Discontinuities = discont;
                double lat = proc != null ? proc.LatencyFrames / proc.SampleRate * 1000 : 0;
                if (render != null && bridge.OutRate > 0) lat += Math.Max(0, bridge.QueueAvgFrames) / bridge.OutRate * 1000;
                status.LatencyMs = lat;
                status.SysSessionFound = sysWatch != null && sysWatch.Found;
                status.SysSoundActive = sysWatch != null && sysWatch.Active;
                status.SysEvents = sysWatch != null ? sysWatch.Events : 0;
                status.SysGateClosed = ctl.SystemSoundGateClosed;
                status.SecondsSinceSignal = ctl.SecondsSinceSignal(Now);
                if (render == null) status.RenderFormat = "";
            }
        }

        void SetStatus(AppState s, string msg)
        {
            lock (statusLock) { status.State = s; status.Message = msg; }
        }

        void Raise(NotifyKind k, string text)
        {
            Action<NotifyKind, string> h = Notify;
            if (h != null) { try { h(k, text); } catch { } }
        }
    }
}
