// Renders Clawd dancing to the built-in demo track into PNG frames plus a WAV file,
// without any window or audio device. Used to check the choreography and to make the README GIF.
//   Preview.exe <outDir> [fps] [unit] [fromSec] [toSec]
// ffmpeg -framerate 30 -i out/f%05d.png -i out/track.wav -shortest preview.mp4
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using MusicClaude;

static class Preview
{
    static void Main(string[] args)
    {
        string outDir = args.Length > 0 ? args[0] : "preview";
        int fps = args.Length > 1 ? int.Parse(args[1]) : 30;
        float u = args.Length > 2 ? float.Parse(args[2], CultureInfo.InvariantCulture) : 6;
        double from = args.Length > 3 ? double.Parse(args[3], CultureInfo.InvariantCulture) : 0;
        double to = args.Length > 4 ? double.Parse(args[4], CultureInfo.InvariantCulture) : 1e9;
        double bpm = args.Length > 5 ? double.Parse(args[5], CultureInfo.InvariantCulture) : 128;
        bool hard = args.Length > 6 && args[6] == "hard";
        Directory.CreateDirectory(outDir);

        const int sr = 44100;
        double lead = args.Length > 7 ? double.Parse(args[7], CultureInfo.InvariantCulture) : 3;
        const double tail = 6;
        var synth = new SynthTrack(sr, bpm, hard);
        double total = lead + synth.Seconds + tail;
        int totalSamples = (int)(total * sr);
        var audio = new float[totalSamples];
        int start = (int)(lead * sr), len = (int)(synth.Seconds * sr);
        var tmp = new float[len];
        synth.Fill(tmp, len);
        Array.Copy(tmp, 0, audio, start, len);

        int s0 = (int)(Math.Max(0, from) * sr), s1 = Math.Min(totalSamples, (int)(Math.Min(to, total) * sr));
        WriteWav(Path.Combine(outDir, "track.wav"), audio, s0, s1 - s0, sr);

        var an = new BeatAnalyzer();
        var dancer = new Dancer();
        const float margin = 30;   // extra stage on both sides, so hopping around is visible
        dancer.TravelMin = -margin + 2; dancer.TravelMax = margin - 2;
        int w = (int)((Dancer.CanvasW + 2 * margin) * u), h = (int)(Dancer.CanvasH * u);
        int pos = 0, frame = 0, seen = 0;
        var block = new float[sr];
        using (var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb))
        using (var g = Graphics.FromImage(bmp))
        using (var bg = new LinearGradientBrush(new Rectangle(0, 0, w, h), Color.FromArgb(40, 44, 62), Color.FromArgb(18, 18, 24), 90f))
        {
            for (int f = 0; ; f++)
            {
                double t = f / (double)fps;
                if (t > total) break;
                int target = Math.Min(totalSamples, (int)(t * sr));
                while (pos < target)
                {
                    int n = Math.Min(target - pos, 1024);
                    Array.Copy(audio, pos, block, 0, n);
                    pos += n;
                    an.Process(block, n, sr, pos / (double)sr);
                }
                var st = an.Snapshot();
                dancer.Update(t, st);
                if (st.Drops != seen) { seen = st.Drops; Console.WriteLine("drop at {0:F2}s", t); }
                if (f % (fps * 5) == 0)
                    Console.WriteLine("{0,6:F1}s play={1} bpm={2:F1} conf={3:F2} hype={4:F2} hard={5:F2} {6} travel={7:F1}",
                        t, st.Playing ? 1 : 0, st.Bpm, st.Confidence, st.Hype, st.Hardness, dancer.Status, dancer.Travel);
                if (t < from || t >= to) continue;
                g.CompositingMode = CompositingMode.SourceCopy;
                g.FillRectangle(bg, 0, 0, w, h);
                g.CompositingMode = CompositingMode.SourceOver;
                dancer.Draw(g, (margin + dancer.Travel) * u, 0, u, t);
                bmp.Save(Path.Combine(outDir, string.Format("f{0:D5}.png", frame++)), ImageFormat.Png);
            }
        }
        Console.WriteLine("{0} frames, {1}x{2}", frame, w, h);
    }

    static void WriteWav(string path, float[] s, int offset, int count, int sr)
    {
        using (var bw = new BinaryWriter(File.Create(path)))
        {
            bw.Write(new[] { 'R', 'I', 'F', 'F' }); bw.Write(36 + count * 2);
            bw.Write(new[] { 'W', 'A', 'V', 'E', 'f', 'm', 't', ' ' }); bw.Write(16);
            bw.Write((short)1); bw.Write((short)1); bw.Write(sr); bw.Write(sr * 2); bw.Write((short)2); bw.Write((short)16);
            bw.Write(new[] { 'd', 'a', 't', 'a' }); bw.Write(count * 2);
            for (int i = 0; i < count; i++) bw.Write((short)Math.Max(-32767, Math.Min(32767, s[offset + i] * 32767)));
        }
    }
}
