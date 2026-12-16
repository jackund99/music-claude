using System;

namespace MusicClaude
{
    /// <summary>
    /// A small procedural dance track (128 BPM, 48 bars, then it loops): intro, groove, breakdown,
    /// build-up, drop, outro. Drives the demo mode and the offline preview without any audio files.
    /// </summary>
    public sealed class SynthTrack
    {
        public readonly double Bpm;
        public const int Bars = 48;

        readonly int sr;
        readonly Random rnd = new Random(7);
        long n;
        int lastBeat = -1;
        double kickPh, bassPh, leadPh, padPh1, padPh2, padPh3;
        double bassLp, hatPrev, riserPrev, snarePrev;

        // A minor-ish: Am F C G (bass roots in Hz)
        static readonly double[] Roots = { 55.0, 43.65, 65.41, 49.0 };
        static readonly double[][] Chords =
        {
            new[] { 220.0, 261.63, 329.63 }, new[] { 174.61, 220.0, 261.63 },
            new[] { 261.63, 329.63, 392.0 }, new[] { 196.0, 246.94, 293.66 },
        };

        readonly bool hard;

        /// <param name="hard">Hard style: distorted, punchy kick in every part except the breakdown (hardtek / hardstyle feel).</param>
        public SynthTrack(int sampleRate, double bpm = 128, bool hard = false) { sr = sampleRate; Bpm = bpm; this.hard = hard; }

        public double Seconds { get { return Bars * 4 * 60 / Bpm; } }

        public void Fill(float[] buf, int count)
        {
            for (int i = 0; i < count; i++) buf[i] = Next();
        }

        float Next()
        {
            double t = n++ / (double)sr;
            double beat = t * Bpm / 60;
            int beatI = (int)Math.Floor(beat);
            double bf = beat - beatI;               // 0..1 inside the beat
            double tb = bf * 60 / Bpm;              // seconds since the beat
            int bar = (beatI / 4) % Bars, inBar = beatI % 4;
            int chord = (beatI / 4) % 4;

            bool intro = bar < 8, groove = bar >= 8 && bar < 16, breakdown = bar >= 16 && bar < 20;
            bool buildUp = bar >= 20 && bar < 24, drop = bar >= 24 && bar < 40, outro = bar >= 40;
            bool kick = groove || drop || outro || (hard && intro);
            double s = 0;

            // kick: pitch-swept sine
            if (beatI != lastBeat) { kickPh = 0; lastBeat = beatI; }
            if (kick)
            {
                if (hard)
                {
                    double f = 55 + 220 * Math.Exp(-tb * 45);
                    kickPh += 2 * Math.PI * f / sr;
                    s += .9 * Math.Tanh(6 * Math.Sin(kickPh)) * Math.Exp(-tb * 5.5);
                }
                else
                {
                    double f = 48 + 120 * Math.Exp(-tb * 32);
                    kickPh += 2 * Math.PI * f / sr;
                    s += (drop ? 1.0 : .85) * Math.Sin(kickPh) * Math.Exp(-tb * 8);
                }
            }

            // sidechain pump for everything else
            double duck = kick ? 1 - .7 * Math.Exp(-tb * 10) : 1;

            // off-beat hats (and 16ths in the drop)
            double noise = rnd.NextDouble() * 2 - 1;
            double hp = noise - hatPrev; hatPrev = noise;
            if (!breakdown)
            {
                double ph = bf >= .5 ? (bf - .5) * 60 / Bpm : -1;
                if (ph >= 0) s += (intro ? .12 : .2) * hp * Math.Exp(-ph * 45);
                if (drop || buildUp)
                {
                    double q = (bf * 4) % 1 * 15 / Bpm;
                    s += .06 * hp * Math.Exp(-q * 70);
                }
            }

            // clap on 2 and 4
            if ((drop || outro) && (inBar == 1 || inBar == 3))
            {
                double sn = noise - .6 * snarePrev; snarePrev = noise;
                s += .35 * sn * Math.Exp(-tb * 22);
            }

            // bass: filtered saw on the off-beats of the groove, driving 8ths in the drop
            if (groove || drop)
            {
                double f = Roots[chord];
                bassPh += f / sr; if (bassPh >= 1) bassPh -= 1;
                double saw = bassPh * 2 - 1;
                double cut = drop ? .06 : .03;
                bassLp += (saw - bassLp) * cut;
                double gate = drop ? 1 : (bf >= .5 ? 1 : .15);
                s += (drop ? .55 : .4) * bassLp * gate * duck;
            }

            // pad chords (intro, breakdown, build)
            if (intro || breakdown || buildUp || outro)
            {
                var c = Chords[chord];
                padPh1 += c[0] / sr; padPh2 += c[1] * 1.003 / sr; padPh3 += c[2] * .997 / sr;
                double pad = Math.Sin(2 * Math.PI * padPh1) + Math.Sin(2 * Math.PI * padPh2) + Math.Sin(2 * Math.PI * padPh3);
                s += (outro ? .03 : .06) * pad * duck;
            }

            // build-up: noise riser and a snare roll that speeds up
            if (buildUp)
            {
                double prog = ((bar - 20) * 4 + inBar + bf) / 16.0; // 0..1
                double rh = noise - riserPrev; riserPrev = noise;
                s += .25 * prog * prog * (rh * prog + noise * (1 - prog)) * .6;
                int div = prog < .25 ? 1 : prog < .5 ? 2 : prog < .75 ? 4 : 8;
                double sub = (bf * div) % 1 * 60 / Bpm / div;
                s += (.12 + .25 * prog) * noise * Math.Exp(-sub * 40);
            }

            // drop lead: square arpeggio in 16ths
            if (drop)
            {
                var c = Chords[chord];
                int step = (int)(bf * 4);
                double f = c[step % 3] * 2 * (step == 3 ? 2 : 1);
                leadPh += f / sr; if (leadPh >= 1) leadPh -= 1;
                double q = (bf * 4) % 1;
                s += .07 * (leadPh < .5 ? 1 : -1) * Math.Exp(-q * 3) * duck;
            }

            return (float)Math.Tanh(s * .9);
        }
    }
}
