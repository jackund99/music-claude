using System;

namespace MusicClaude
{
    /// <summary>What the music is doing right now. A copy is handed to the UI every frame.</summary>
    public sealed class MusicState
    {
        public bool Playing;           // music (not silence) is coming out of the speakers
        public double PlayingSince;
        public double LastHop;         // time of the last analysed block
        public double Bpm, Period;     // tempo (Period = seconds per beat, 0 = unknown)
        public double BeatAnchor;      // time of a beat; beats repeat every Period
        public double Confidence;      // 0..1, how sure the tempo is
        public double Energy, Bass, High; // 0..1, relative to the recent loudest part
        public double Hype;            // 0..1, how wild the music is
        public double Hardness;        // 0..1, hard styles: fast, loud, kick on every beat (hardtek, hardstyle, hard techno)
        public double Build;           // 0..1, build-up charge (rising highs, no bass)
        public int Onsets; public double LastOnset, OnsetStrength;
        public int BassHits; public double LastBassHit;
        public int Drops; public double LastDrop;

        public MusicState Clone() { return (MusicState)MemberwiseClone(); }

        /// <summary>Continuous beat count: the integer part counts beats, the fraction is the phase.</summary>
        public double BeatPos(double now) { return Period > 0 ? (now - BeatAnchor) / Period : 0; }
    }

    /// <summary>
    /// Real-time beat tracker. Feed it mono samples; it finds onsets (spectral flux), the tempo
    /// (autocorrelation of the onset curve), keeps a phase-locked beat clock and spots drops and build-ups.
    /// Platform-neutral: the Windows capture and the offline preview both use it.
    /// </summary>
    public sealed class BeatAnalyzer
    {
        const int N = 2048, Hop = 512, Hist = 768;

        readonly object sync = new object();
        readonly MusicState st = new MusicState();
        double sensitivity = 1.0;

        int sr;
        double hopRate, hopDt;
        readonly float[] ring = new float[N];
        int ringPos, pending;
        readonly double[] win = new double[N], re = new double[N], im = new double[N];
        readonly double[] cosT = new double[N / 2], sinT = new double[N / 2];
        readonly int[] rev = new int[N];
        readonly double[] prevLog = new double[N / 2];
        readonly double[] odf = new double[Hist], beatStr = new double[Hist], bassHist = new double[Hist], highHist = new double[Hist];
        readonly double[] acBuf = new double[Hist], acTmp = new double[Hist];
        readonly double[] onsetTimes = new double[64];
        readonly double[] kickTimes = new double[64];
        int kickIdx;
        int onsetIdx;
        long hops;
        int bassLo, bassHi, midHi, highHi;

        double peakRms, peakBass, peakHigh;
        double eFast, eShort, eLong, bFast, bShort, hShort, rmsLong;
        double soundRun, silenceRun;
        double lastOnsetT = -10, lastBassHitT = -10, bassFluxMean;
        double candBpm; int candCount, misses, phaseVotes;
        double prevFluxBass, prevBN, lastPhaseErr, prevBassPow;
        double hype, build, hardness;

        public double Sensitivity
        {
            get { return sensitivity; }
            set { sensitivity = Math.Max(.3, Math.Min(3, value)); }
        }

        public MusicState Snapshot()
        {
            lock (sync) return st.Clone();
        }

        void Init(int sampleRate)
        {
            sr = sampleRate;
            hopRate = sr / (double)Hop;
            hopDt = Hop / (double)sr;
            int bits = 0;
            while ((1 << bits) < N) bits++;
            for (int i = 0; i < N; i++)
            {
                win[i] = .5 - .5 * Math.Cos(2 * Math.PI * i / (N - 1));
                int r = 0;
                for (int b = 0; b < bits; b++) if ((i & (1 << b)) != 0) r |= 1 << (bits - 1 - b);
                rev[i] = r;
            }
            for (int i = 0; i < N / 2; i++)
            {
                cosT[i] = Math.Cos(-2 * Math.PI * i / N);
                sinT[i] = Math.Sin(-2 * Math.PI * i / N);
            }
            double binHz = sr / (double)N;
            bassLo = Math.Max(1, (int)(40 / binHz));
            bassHi = Math.Max(bassLo + 1, (int)(160 / binHz));
            midHi = (int)(2500 / binHz);
            highHi = Math.Min(N / 2 - 1, (int)(14000 / binHz));
            Array.Clear(ring, 0, N); Array.Clear(prevLog, 0, prevLog.Length);
            Array.Clear(odf, 0, Hist); Array.Clear(bassHist, 0, Hist); Array.Clear(highHist, 0, Hist);
            ringPos = 0; pending = 0; hops = 0;
            peakRms = .05; peakBass = .08; peakHigh = .01;
        }

        /// <summary>Analyse a block of mono samples whose last sample was heard at endTime (seconds).</summary>
        public void Process(float[] mono, int count, int sampleRate, double endTime)
        {
            if (sampleRate != sr) Init(sampleRate);
            for (int i = 0; i < count; i++)
            {
                ring[ringPos] = mono[i];
                ringPos = (ringPos + 1) & (N - 1);
                if (++pending >= Hop)
                {
                    pending = 0;
                    DoHop(endTime - (count - 1 - i) / (double)sr);
                }
            }
        }

        /// <summary>Lets the beat clock and the silence detection run on while no samples arrive.</summary>
        public void Idle(double now)
        {
            lock (sync)
            {
                if (st.Playing && now - st.LastHop > 2.0)
                {
                    st.Playing = false;
                    st.Confidence = 0;
                    st.Hype = 0; st.Energy = 0; st.Bass = 0; st.High = 0; st.Build = 0;
                }
            }
        }

        double Avg(double[] h, long from, long to) // hop indices, inclusive from, exclusive to
        {
            if (from < 0) from = 0;
            if (to <= from) return 0;
            double s = 0;
            for (long i = from; i < to; i++) s += h[i % Hist];
            return s / (to - from);
        }

        void DoHop(double t)
        {
            // ---------- spectrum ----------
            double sumSq = 0;
            for (int k = 0; k < N; k++)
            {
                double s = ring[(ringPos + k) & (N - 1)];
                if (k >= N - Hop) sumSq += s * s;
                re[rev[k]] = s * win[k];
                im[rev[k]] = 0;
            }
            Fft();
            double rms = Math.Sqrt(sumSq / Hop);

            double bassPow = 0, highPow = 0, fluxAll = 0, fluxBass = 0;
            const double norm = 4.0 / N;
            for (int b = 1; b <= highHi; b++)
            {
                double mag = Math.Sqrt(re[b] * re[b] + im[b] * im[b]) * norm;
                double lm = Math.Log(1 + 400 * mag);
                double d = lm - prevLog[b];
                prevLog[b] = lm;
                if (d > 0)
                {
                    fluxAll += d;
                    if (b >= bassLo && b <= bassHi) fluxBass += d;
                }
                double pw = mag * mag;
                if (b >= bassLo && b <= bassHi) bassPow += pw;
                else if (b > midHi) highPow += pw;
            }
            fluxAll /= highHi;
            fluxBass /= (bassHi - bassLo + 1);
            bool audible = rms > 2e-4;
            double odfVal = audible ? fluxAll + .25 * fluxBass : 0;

            long h = hops;
            odf[h % Hist] = odfVal;

            // ---------- loudness, normalised against the recent loudest part ----------
            double decay = Math.Exp(-hopDt / 20.0);
            double bassAmp = Math.Sqrt(bassPow), highAmp = Math.Sqrt(highPow);
            peakRms = Math.Max(Math.Max(rms, peakRms * decay), .05);
            peakBass = Math.Max(Math.Max(bassAmp, peakBass * decay), .08);
            peakHigh = Math.Max(Math.Max(highAmp, peakHigh * decay), .01);
            double eN = rms / peakRms, bN = bassAmp / peakBass, hN = highAmp / peakHigh;
            eFast = Ema(eFast, eN, .08); eShort = Ema(eShort, eN, .6); eLong = Ema(eLong, eN, 8);
            bFast = Ema(bFast, bN, .1); bShort = Ema(bShort, bN, .5);
            hShort = Ema(hShort, hN, .6);
            if (audible) rmsLong = Ema(rmsLong, rms, 4);
            bassHist[h % Hist] = bFast;
            highHist[h % Hist] = hShort;
            bassFluxMean = Ema(bassFluxMean, fluxBass, 1.0);
            // where the beat sits: onsets plus the jump in (linear) bass power; kicks are usually the loudest thing down there
            double bassRise = Math.Max(0, bassPow - prevBassPow) / (peakBass * peakBass);
            prevBassPow = bassPow;
            beatStr[h % Hist] = audible ? odfVal + .5 * fluxBass + 2 * Math.Min(1.5, bassRise) : 0;

            hops++;

            lock (sync)
            {
                st.LastHop = t;

                // ---------- music on / off ----------
                if (audible) { soundRun += hopDt; silenceRun = 0; }
                else { silenceRun += hopDt; if (silenceRun > .3) soundRun = 0; }
                if (!st.Playing && soundRun > .5)
                {
                    st.Playing = true;
                    st.PlayingSince = t;
                    st.Confidence *= .5;
                }
                else if (st.Playing && silenceRun > 2.0)
                {
                    st.Playing = false;
                    st.Confidence = 0;
                    hype = 0; build = 0; hardness = 0;
                }

                // ---------- onsets (peak picking one hop late) ----------
                if (h >= 3)
                {
                    double a = odf[(h - 2) % Hist], c = odf[(h - 1) % Hist], n = odfVal;
                    int w = (int)(hopRate * .8);
                    double mean = 0, var = 0;
                    int cnt = (int)Math.Min(w, h);
                    for (int i = 0; i < cnt; i++) mean += odf[(h - i) % Hist];
                    mean /= cnt;
                    for (int i = 0; i < cnt; i++) { double d = odf[(h - i) % Hist] - mean; var += d * d; }
                    double sd = Math.Sqrt(var / cnt);
                    double tc = t - hopDt;
                    double thr = mean + (1.3 / sensitivity) * sd;
                    if (c > a && c >= n && c > thr && c > .012 && tc - lastOnsetT > .11 && st.Playing)
                    {
                        double z = (c - mean) / (sd + 1e-9);
                        lastOnsetT = tc;
                        onsetTimes[onsetIdx++ & 63] = tc;
                        st.Onsets++; st.LastOnset = tc; st.OnsetStrength = z;
                        bool bassy = Math.Max(bN, prevBN) > .45 && Math.Max(fluxBass, prevFluxBass) > 1.5 * bassFluxMean;
                        Lock(tc, z, bassy);
                    }
                }

                // ---------- bass hits ----------
                if (st.Playing && fluxBass > 2.2 * bassFluxMean && fluxBass > .05 && bN > .6 && t - lastBassHitT > .2)
                {
                    lastBassHitT = t;
                    st.BassHits++; st.LastBassHit = t;
                    kickTimes[kickIdx++ & 63] = t;
                }

                // ---------- tempo ----------
                if (h % 16 == 0 && h > hopRate * 2.5 && st.Playing) { EstimateTempo(); EstimatePhase(); }

                // ---------- hype ----------
                int recent = 0;
                for (int i = 0; i < 64; i++) if (t - onsetTimes[i] < 3) recent++;
                double density = Math.Min(1, recent / 3.0 / 4.0);
                double tempoF = Clamp01((st.Bpm - 80) / 70) * Clamp01(st.Confidence * 2.5);
                double volF = rmsLong > 0 ? Clamp01((20 * Math.Log10(rmsLong) + 42) / 28) : 0;
                double dyn = Clamp01(eShort / (eLong + 1e-6) - .6);
                double raw = .4 * bShort + .15 * eShort + .15 * density + .1 * tempoF + .1 * volF + .1 * dyn;
                raw = Clamp01((raw - .2) * 2.0 * Math.Sqrt(sensitivity));
                if (!st.Playing) raw = 0;
                hype = Ema(hype, raw, raw > hype ? 1.0 : 2.5);

                // ---------- build-up: highs rising while the bass is gone ----------
                long back = (long)(hopRate * 3);
                double highThen = h > back ? highHist[(h - back) % Hist] : hShort;
                bool rising = hShort - highThen > .1 && bShort < .45 && density > .3;
                build = rising ? Math.Min(1, build + hopDt / 4) : Math.Max(0, build - hopDt / 2);

                // ---------- drop: bass comes back hard after a quiet stretch ----------
                long l1 = (long)(hopRate * 4.5), l2 = (long)(hopRate * .8), l3 = (long)(hopRate * .15);
                double before = Avg(bassHist, h - l1, h - l2 + 1);
                double now = Avg(bassHist, h - l3, h + 1);
                bool charged = build > .3;
                if (st.Playing && t - st.PlayingSince > 5 && t - st.LastDrop > 14 && h > l1 &&
                    now > .42 && now - before > (charged ? .2 : .3) && now > 2.2 * before && eShort > .3)
                {
                    st.Drops++; st.LastDrop = t;
                    build = 0;
                    hype = Math.Max(hype, .85);
                }

                prevFluxBass = fluxBass; prevBN = bN;
                st.Energy = eFast; st.Bass = bFast; st.High = hShort;
                // ---------- hardness: fast tempo (or a fast kick), loud and dense, bass all the time ----------
                int kicks = 0;
                for (int i = 0; i < 64; i++) if (t - kickTimes[i] < 4) kicks++;
                double kickBpm = kicks / 4.0 * 60;
                double tempo = st.Confidence > .3 ? st.Bpm : 0;
                if (tempo > 0 && tempo < 110 && Math.Abs(kickBpm / (2 * tempo) - 1) < .15) tempo *= 2; // tempo counted in half time
                double tempoHard = Clamp01((tempo - 135) / 35);
                if (kickBpm < .75 * tempo) tempoHard *= .3;   // fast, but no kick on every beat (drum and bass, breakbeats)
                double rawHard = .45 * tempoHard + .25 * volF + .3 * Clamp01(bShort * 1.4);
                if (!st.Playing || hype < .35) rawHard = 0;
                hardness = Ema(hardness, rawHard, rawHard > hardness ? 3.0 : 5.0);

                st.Hype = hype; st.Build = build; st.Hardness = hardness;
            }
        }

        /// <summary>Phase-locks the beat clock to an onset.</summary>
        void Lock(double t, double z, bool bassy)
        {
            if (st.Period <= 0) return;
            double p = st.Period;
            double k = Math.Round((t - st.BeatAnchor) / p);
            double pred = st.BeatAnchor + k * p;
            double err = t - pred;
            if (Math.Abs(err) < .2 * p)
            {
                double gain = (bassy ? .3 : .05) * Math.Min(1, z / 3);
                st.BeatAnchor = pred + err * gain;
                if (bassy) misses = 0;
            }
            else
            {
                st.BeatAnchor = pred;
                if (bassy && z > 2)
                {
                    if (++misses >= 4) { st.BeatAnchor = t; misses = 0; }
                }
            }
        }

        void EstimateTempo()
        {
            long h = hops;
            int L = (int)Math.Min(h, Hist);
            double mean = 0;
            for (int i = 0; i < L; i++) { acTmp[i] = odf[(h - L + i) % Hist]; mean += acTmp[i]; }
            mean /= L;
            for (int i = 0; i < L; i++) acTmp[i] -= mean;

            int lagMin = (int)(hopRate * 60 / 200), lagMax = (int)(hopRate * 60 / 60) + 1;
            int top = Math.Min(L / 2, lagMax * 2 + 2);
            for (int lag = 0; lag <= top; lag++)
            {
                double s = 0;
                for (int i = lag; i < L; i++) s += acTmp[i] * acTmp[i - lag];
                acBuf[lag] = s / (L - lag);
            }
            if (acBuf[0] <= 1e-12) return;

            int best = -1; double bestScore = 0;
            for (int lag = lagMin; lag <= lagMax && lag * 2 <= top; lag++)
            {
                double bpm = 60 * hopRate / lag;
                double oct = Math.Log(bpm / 120) / Math.Log(2);
                double prior = Math.Exp(-.5 * (oct / .7) * (oct / .7));
                double s = (acBuf[lag] + .5 * acBuf[lag * 2]) * prior;
                if (acBuf[lag] > acBuf[lag - 1] && acBuf[lag] >= acBuf[lag + 1] && s > bestScore) { bestScore = s; best = lag; }
            }
            if (best < 0) return;

            double y0 = acBuf[best - 1], y1 = acBuf[best], y2 = acBuf[best + 1];
            double den = y0 - 2 * y1 + y2;
            double frac = Math.Abs(den) > 1e-12 ? .5 * (y0 - y2) / den : 0;
            double lagF = best + Math.Max(-.5, Math.Min(.5, frac));
            double bpmC = 60 * hopRate / lagF;
            double conf = Clamp01(y1 / acBuf[0] * 1.6);
            st.Confidence = Ema(st.Confidence, conf, .8, 16 * hopDt);

            if (st.Period <= 0)
            {
                if (conf < .1) return;
                SetBpm(bpmC);
                st.BeatAnchor = lastOnsetT;
                return;
            }
            double ratio = bpmC / st.Bpm;
            if (Math.Abs(ratio - 1) < .04)
            {
                SetBpm(st.Bpm + .2 * (bpmC - st.Bpm));
                candCount = 0;
            }
            else if (Math.Abs(ratio - 2) < .08 || Math.Abs(ratio - .5) < .04 || Math.Abs(ratio - 1.5) < .06 || Math.Abs(ratio - 2 / 3.0) < .04)
            {
                // same groove counted differently: keep what we have
            }
            else
            {
                if (candBpm > 0 && Math.Abs(bpmC - candBpm) / candBpm < .04) candCount++;
                else { candBpm = bpmC; candCount = 1; }
                if (candCount >= 8 || (candCount >= 4 && st.Confidence < .2))
                {
                    SetBpm(candBpm);
                    st.BeatAnchor = lastOnsetT;
                    candCount = 0;
                }
            }
        }

        /// <summary>
        /// Where in the beat are the strongest (bass-heavy) hits? Sums the beat-strength curve over
        /// the last seconds at every possible phase and moves the beat clock there.
        /// Without this the clock could lock onto off-beat hi-hats and stay there.
        /// </summary>
        void EstimatePhase()
        {
            if (st.Period <= 0) return;
            long last = hops - 1;
            double ph = st.Period * hopRate;               // hops per beat
            int K = (int)Math.Min(12, Math.Floor(Math.Min(hops, Hist - 2) / ph) - 1);
            if (K < 3) return;
            int steps = (int)Math.Ceiling(ph);
            double best = -1, sum = 0; int bestI = 0;
            for (int i = 0; i < steps; i++)
            {
                double sc = 0, wk = 1;
                for (int k = 0; k < K; k++, wk *= .92)
                {
                    long idx = last - (long)Math.Round(i + k * ph);
                    if (idx < 0) break;
                    sc += wk * beatStr[idx % Hist];
                }
                sum += sc;
                if (sc > best) { best = sc; bestI = i; }
            }
            double mean = sum / steps;
            if (best < (bShort > .25 ? 1.5 : 2.2) * mean || best <= 0) return;   // no clear pulse
            double beatT = st.LastHop - bestI * hopDt;
            double e = (beatT - st.BeatAnchor) / st.Period;
            e -= Math.Round(e);
            if (Math.Abs(e) < .12)
            {
                st.BeatAnchor += e * st.Period * .25;
                phaseVotes = 0;
            }
            else
            {
                if (phaseVotes > 0 && Math.Abs(e - lastPhaseErr) < .1) phaseVotes++; else phaseVotes = 1;
                lastPhaseErr = e;
                if (phaseVotes >= 4) { st.BeatAnchor = beatT; phaseVotes = 0; misses = 0; }
            }
        }

        void SetBpm(double bpm)
        {
            st.Bpm = bpm;
            st.Period = 60 / bpm;
        }

        void Fft()
        {
            for (int size = 2; size <= N; size <<= 1)
            {
                int half = size >> 1, step = N / size;
                for (int i = 0; i < N; i += size)
                {
                    for (int j = 0; j < half; j++)
                    {
                        double wr = cosT[j * step], wi = sinT[j * step];
                        int a = i + j, b = a + half;
                        double xr = re[b] * wr - im[b] * wi;
                        double xi = re[b] * wi + im[b] * wr;
                        re[b] = re[a] - xr; im[b] = im[a] - xi;
                        re[a] += xr; im[a] += xi;
                    }
                }
            }
        }

        double Ema(double prev, double x, double tau) { return prev + (x - prev) * (1 - Math.Exp(-hopDt / tau)); }

        static double Ema(double prev, double x, double tau, double dt) { return prev + (x - prev) * (1 - Math.Exp(-dt / tau)); }

        static double Clamp01(double v) { return v < 0 ? 0 : v > 1 ? 1 : v; }
    }
}
