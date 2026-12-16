using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace MusicClaude
{
    /// <summary>
    /// Listens to whatever Windows plays (Spotify, YouTube, games, ...) through WASAPI loopback on the
    /// default output device and feeds it to the analyzer. Nothing is recorded or stored.
    /// Follows the default device when it changes (headphones plugged in, etc.).
    /// </summary>
    public sealed class AudioCapture : IDisposable
    {
        readonly BeatAnalyzer analyzer;
        readonly Stopwatch clock;
        Thread thread;
        volatile bool running;
        volatile bool demo;
        public volatile string Error;

        public AudioCapture(BeatAnalyzer analyzer, Stopwatch clock)
        {
            this.analyzer = analyzer;
            this.clock = clock;
        }

        /// <summary>Demo mode feeds the built-in track instead of the speakers (silently).</summary>
        public bool Demo { get { return demo; } set { demo = value; } }

        public void Start()
        {
            running = true;
            thread = new Thread(Run) { IsBackground = true, Name = "MusicClaude audio" };
            thread.SetApartmentState(ApartmentState.MTA);
            thread.Start();
        }

        public void Dispose()
        {
            running = false;
            if (thread != null) thread.Join(1000);
        }

        void Run()
        {
            while (running)
            {
                if (demo) { RunDemo(); continue; }
                try
                {
                    Error = null;
                    CaptureLoop();
                }
                catch (Exception ex)
                {
                    Error = ex.Message;
                    Sleep(1500);
                }
            }
        }

        void Sleep(int ms)
        {
            for (int i = 0; i < ms / 50 && running; i++)
            {
                Thread.Sleep(50);
                analyzer.Idle(clock.Elapsed.TotalSeconds);
            }
        }

        void RunDemo()
        {
            const int sr = 44100, block = 441;
            var synth = new SynthTrack(sr);
            var buf = new float[block];
            double start = clock.Elapsed.TotalSeconds;
            long sent = 0;
            while (running && demo)
            {
                double now = clock.Elapsed.TotalSeconds;
                long due = (long)((now - start) * sr);
                while (sent + block <= due)
                {
                    synth.Fill(buf, block);
                    sent += block;
                    analyzer.Process(buf, block, sr, start + sent / (double)sr);
                }
                Thread.Sleep(5);
            }
        }

        // ================= WASAPI =================

        const int eRender = 0, eConsole = 0;
        const int AUDCLNT_SHAREMODE_SHARED = 0;
        const int AUDCLNT_STREAMFLAGS_LOOPBACK = 0x00020000;
        const int AUDCLNT_BUFFERFLAGS_SILENT = 0x2;
        const int CLSCTX_ALL = 23;
        static readonly Guid IID_IAudioClient = new Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2");
        static readonly Guid IID_IAudioCaptureClient = new Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317");
        static readonly Guid SubTypeFloat = new Guid("00000003-0000-0010-8000-00aa00389b71");
        static readonly Guid SubTypePcm = new Guid("00000001-0000-0010-8000-00aa00389b71");

        void CaptureLoop()
        {
            IMMDeviceEnumerator enumerator = null;
            IMMDevice device = null;
            IAudioClient client = null;
            IAudioCaptureClient capture = null;
            IntPtr fmtPtr = IntPtr.Zero;
            try
            {
                enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
                Check(enumerator.GetDefaultAudioEndpoint(eRender, eConsole, out device), "Kein Ausgabegerät gefunden");
                string deviceId = DeviceId(device);

                object o;
                Guid iid = IID_IAudioClient;
                Check(device.Activate(ref iid, CLSCTX_ALL, IntPtr.Zero, out o), "Audiogerät lässt sich nicht öffnen");
                client = (IAudioClient)o;
                Check(client.GetMixFormat(out fmtPtr), "Audioformat unbekannt");

                int tag = Marshal.ReadInt16(fmtPtr, 0) & 0xFFFF;
                int channels = Marshal.ReadInt16(fmtPtr, 2);
                int rate = Marshal.ReadInt32(fmtPtr, 4);
                int blockAlign = Marshal.ReadInt16(fmtPtr, 12);
                int bits = Marshal.ReadInt16(fmtPtr, 14);
                bool isFloat = tag == 3;
                if (tag == 0xFFFE)
                {
                    var sub = new byte[16];
                    Marshal.Copy(new IntPtr(fmtPtr.ToInt64() + 24), sub, 0, 16);
                    var g = new Guid(sub);
                    isFloat = g == SubTypeFloat;
                    if (!isFloat && g != SubTypePcm) throw new Exception("Audioformat wird nicht unterstützt");
                }
                if (isFloat && bits != 32) throw new Exception("Audioformat wird nicht unterstützt");
                if (!isFloat && bits != 16 && bits != 24 && bits != 32) throw new Exception("Audioformat wird nicht unterstützt");

                Check(client.Initialize(AUDCLNT_SHAREMODE_SHARED, AUDCLNT_STREAMFLAGS_LOOPBACK, 2000000, 0, fmtPtr, IntPtr.Zero), "Audio-Loopback nicht verfügbar");
                Guid ciid = IID_IAudioCaptureClient;
                object c;
                Check(client.GetService(ref ciid, out c), "Audio-Loopback nicht verfügbar");
                capture = (IAudioCaptureClient)c;
                Check(client.Start(), "Audio-Loopback startet nicht");

                var mono = new float[rate];
                var raw = new byte[rate * blockAlign];
                long lastDeviceCheck = clock.ElapsedMilliseconds;

                while (running && !demo)
                {
                    Thread.Sleep(10);
                    uint packet;
                    Check(capture.GetNextPacketSize(out packet), "Audiogerät weg");
                    while (packet > 0)
                    {
                        IntPtr data; uint frames, flags; ulong devPos, qpc;
                        Check(capture.GetBuffer(out data, out frames, out flags, out devPos, out qpc), "Audiogerät weg");
                        int n = (int)Math.Min(frames, (uint)mono.Length);
                        if ((flags & AUDCLNT_BUFFERFLAGS_SILENT) != 0 || data == IntPtr.Zero)
                            Array.Clear(mono, 0, n);
                        else
                        {
                            Marshal.Copy(data, raw, 0, n * blockAlign);
                            ToMono(raw, n, channels, blockAlign, bits, isFloat, mono);
                        }
                        capture.ReleaseBuffer(frames);
                        analyzer.Process(mono, n, rate, clock.Elapsed.TotalSeconds);
                        Check(capture.GetNextPacketSize(out packet), "Audiogerät weg");
                    }
                    analyzer.Idle(clock.Elapsed.TotalSeconds);

                    // follow the default device (e.g. headphones plugged in)
                    if (clock.ElapsedMilliseconds - lastDeviceCheck > 2000)
                    {
                        lastDeviceCheck = clock.ElapsedMilliseconds;
                        IMMDevice now = null;
                        try
                        {
                            if (enumerator.GetDefaultAudioEndpoint(eRender, eConsole, out now) == 0 && DeviceId(now) != deviceId) break;
                        }
                        finally { Release(now); }
                    }
                }
                client.Stop();
            }
            finally
            {
                if (fmtPtr != IntPtr.Zero) Marshal.FreeCoTaskMem(fmtPtr);
                Release(capture); Release(client); Release(device); Release(enumerator);
            }
        }

        static void ToMono(byte[] raw, int frames, int channels, int blockAlign, int bits, bool isFloat, float[] mono)
        {
            int bps = bits / 8;
            float inv = 1f / channels;
            for (int f = 0; f < frames; f++)
            {
                int o = f * blockAlign;
                float sum = 0;
                for (int c = 0; c < channels; c++, o += bps)
                {
                    if (isFloat) sum += BitConverter.ToSingle(raw, o);
                    else if (bits == 16) sum += BitConverter.ToInt16(raw, o) / 32768f;
                    else if (bits == 24) sum += ((raw[o] << 8 | raw[o + 1] << 16 | raw[o + 2] << 24) >> 8) / 8388608f;
                    else sum += BitConverter.ToInt32(raw, o) / 2147483648f;
                }
                mono[f] = sum * inv;
            }
        }

        static string DeviceId(IMMDevice d)
        {
            IntPtr p;
            if (d == null || d.GetId(out p) != 0 || p == IntPtr.Zero) return "";
            string s = Marshal.PtrToStringUni(p);
            Marshal.FreeCoTaskMem(p);
            return s;
        }

        static void Check(int hr, string what)
        {
            if (hr < 0) throw new Exception(string.Format("{0} (0x{1:X8})", what, hr));
        }

        static void Release(object o)
        {
            if (o != null && Marshal.IsComObject(o)) Marshal.ReleaseComObject(o);
        }

        // ================= COM interfaces (only the methods we call, in vtable order) =================

        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
        class MMDeviceEnumeratorCom { }

        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDeviceEnumerator
        {
            [PreserveSig] int EnumAudioEndpoints(int dataFlow, int stateMask, out IntPtr devices);
            [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice device);
        }

        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDevice
        {
            [PreserveSig] int Activate(ref Guid iid, int clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object iface);
            [PreserveSig] int OpenPropertyStore(int access, out IntPtr properties);
            [PreserveSig] int GetId(out IntPtr id);
            [PreserveSig] int GetState(out int state);
        }

        [ComImport, Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioClient
        {
            [PreserveSig] int Initialize(int shareMode, int streamFlags, long bufferDuration, long periodicity, IntPtr format, IntPtr sessionGuid);
            [PreserveSig] int GetBufferSize(out uint frames);
            [PreserveSig] int GetStreamLatency(out long latency);
            [PreserveSig] int GetCurrentPadding(out uint padding);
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
        interface IAudioCaptureClient
        {
            [PreserveSig] int GetBuffer(out IntPtr data, out uint frames, out uint flags, out ulong devicePosition, out ulong qpcPosition);
            [PreserveSig] int ReleaseBuffer(uint frames);
            [PreserveSig] int GetNextPacketSize(out uint frames);
        }
    }
}
