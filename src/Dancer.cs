using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace MusicClaude
{
    /// <summary>
    /// Clawd's brain: turns the music state into dance moves on the beat, and runs the live events
    /// (drop, build-up, on fire, spotlight, ...) with their particles. Platform-neutral.
    /// The canvas is measured in sprite pixels: CanvasW x CanvasH, Clawd's feet at (CenterX, FloorY).
    /// </summary>
    public sealed class Dancer
    {
        public const float CanvasW = 44, CanvasH = 40, CenterX = 22, FloorY = 36;

        enum Mood { Idle, Sleep, Dance }
        enum Move { Bob, Sway, Tap, Step, Wave, Shuffle, Jump, Headbang, RaiseRoof, Twist, Spin, Backflip, Helicopter, JumpingJack, HardJump, HopAround, KickShuffle, FistPump }

        static readonly Move[][] Pool =
        {
            new[] { Move.Bob, Move.Sway, Move.Tap },
            new[] { Move.Step, Move.Wave, Move.Shuffle, Move.Bob },
            new[] { Move.Jump, Move.Headbang, Move.RaiseRoof, Move.Twist },
            new[] { Move.Spin, Move.Backflip, Move.Helicopter, Move.JumpingJack, Move.Jump },
            // hard mode (hardtek, hardstyle, hard techno): jumping around like crazy
            new[] { Move.HopAround, Move.HardJump, Move.KickShuffle, Move.FistPump, Move.HopAround, Move.HardJump, Move.Backflip },
        };
        static readonly string[] LevelNames = { "chillt", "groovt", "geht ab", "ESKALIERT", "RASTET KOMPLETT AUS" };
        static readonly Color HardRed = Color.FromArgb(255, 60, 50);
        static readonly double[] LevelUp = { .38, .62, .86 };
        static readonly Color[] Party =
        {
            Color.FromArgb(255, 94, 94), Color.FromArgb(255, 200, 60), Color.FromArgb(90, 220, 120),
            Color.FromArgb(80, 170, 255), Color.FromArgb(200, 110, 255), Color.FromArgb(255, 130, 200),
        };

        sealed class Particle
        {
            public int Kind; // 0 note, 1 confetti, 2 spark, 3 z, 4 flame, 5 heart, 6 code text, 7 smoke
            public float X, Y, Vx, Vy, Rot, Vr, Life, Age, Size;
            public string T;
            public Color C;
        }

        sealed class Ring { public float X, Y; public double Start; public Color C; public float Max; }

        readonly Random rnd = new Random();
        readonly List<Particle> parts = new List<Particle>();
        readonly List<Ring> rings = new List<Ring>();

        public bool Effects = true;
        public string Status = "";

        Mood mood = Mood.Idle;
        double moodStart, lastT = double.NaN;
        MusicState ms = new MusicState();
        int seenOnsets, seenBass, seenDrops;
        bool wasPlaying;

        int level;
        Move move = Move.Bob;
        long phrase = long.MinValue, lastBeat = long.MinValue;
        double crazyUntil, discoUntil, spotlightUntil, nextSpotlight;
        double blendStart = -10; Pose blendFrom;
        double pulse;
        double hotSince = -1, coolSince = -1; bool shades;
        bool bpmShown; double buildBubbleAt = -100;
        double trickStart = -10; int trickKind;
        double nextBlink, blinkUntil, lookUntil; float lookDx;
        double nextFidget;

        string bubble; double bubbleStart, bubbleDur; Color bubbleColor; bool bubbleBig;
        float discoAngle; float discoLevel, spotLevel, floorGlow;
        Pose pose = Pose.Rest;

        // hard mode: Clawd hops around, left and right (sprite pixels from his home spot)
        bool hard;
        float travel, hopFrom, hopTo, travelTarget;
        long nextTargetBeat;
        float shake, raveFlash; bool raveLeft;

        /// <summary>Let Clawd hop across the screen in hard mode (otherwise only inside his own window).</summary>
        public bool ScreenHop = true;
        /// <summary>How far Clawd may hop from home, in sprite pixels; the window sets this from the screen size.</summary>
        public float TravelMin = -60, TravelMax = 60;
        /// <summary>Horizontal offset of the whole window from home, in sprite pixels.</summary>
        public float Travel { get { return ScreenHop ? travel : 0; } }
        public bool IsHard { get { return hard && mood == Mood.Dance; } }

        /// <summary>The window took over the current position as the new home (e.g. when dragged).</summary>
        public void ResetTravel() { travel = hopFrom = hopTo = travelTarget = 0; }

        float TravelLo { get { return ScreenHop ? Math.Min(0, TravelMin) : -9; } }
        float TravelHi { get { return ScreenHop ? Math.Max(0, TravelMax) : 9; } }

        public Pose CurrentPose { get { return pose; } }
        public bool IsSleeping { get { return mood == Mood.Sleep; } }
        public bool IsBusy { get { return mood == Mood.Dance || parts.Count > 0 || rings.Count > 0 || bubble != null || lap != Lap.None || flying != null; } }
        public bool IsWorking { get { return lap == Lap.Typing; } }

        // ================= the laptop =================
        // No music: Clawd gets his laptop out and codes. Music starts (or he has had enough): he throws it away.

        enum Lap { None, Typing, Throwing }
        sealed class FlyingLaptop { public float X, Y, Vx, Vy, Rot, Vr; public bool Landed; public double LandedAt; }

        static readonly Color LidColor = Color.FromArgb(196, 201, 212), LidDark = Color.FromArgb(120, 126, 140), BaseColor = Color.FromArgb(78, 82, 94);
        static readonly string[] CodeBits = { "</>", "{}", ";", "01", "/>", "{ }" };

        Lap lap = Lap.None;
        double lapStart, typeUntil, nextCode, lapThrownAt = -100;
        bool lapThisIdle, throwForMusic;
        int throwDir = 1;
        float lapLift;                 // 0 = held at the belly, 1 = over his head
        FlyingLaptop flying;

        void StartTyping(double now)
        {
            lap = Lap.Typing; lapStart = now; lapThisIdle = true;
            typeUntil = now + 25 + rnd.NextDouble() * 20;
            nextCode = now + 1;
            Blend(now);
        }

        void ThrowLaptop(double now, bool forMusic)
        {
            if (lap != Lap.Typing) return;
            lap = Lap.Throwing; lapStart = now; throwForMusic = forMusic;
            throwDir = rnd.Next(2) == 0 ? -1 : 1;
            Say(forMusic ? "FEIERABEND!" : "ARGH!", now, 1.4, forMusic ? Color.FromArgb(120, 220, 255) : HardRed, !forMusic);
            Blend(now);
        }

        /// <summary>Typing away, a little lean, eyes on the screen. The last seconds: mashing the keys, getting angry.</summary>
        Pose TypingPose(double now)
        {
            var p = Pose.Rest;
            double left = typeUntil - now;
            bool angry = left < 3 && !ms.Playing;
            bool thinking = !angry && Math.Sin((now - lapStart) * .9) > .75;
            float k = (float)Math.Sin(now * (angry ? 40 : 22));
            p.BodyY = .35f;
            if (!thinking)
            {
                p.ArmL = -.35f + .25f * Math.Max(0, k);
                p.ArmR = -.35f + .25f * Math.Max(0, -k);
            }
            else { p.ArmL = p.ArmR = -.2f; p.EyeDX = .5f; }
            if (angry)
            {
                p.Eyes = Eyes.Hard;
                p.X = (float)(rnd.NextDouble() - .5) * .5f;
                p.BodyY = .5f;
            }
            else if (now < blinkUntil) p.Eyes = Eyes.Closed;
            return p;
        }

        /// <summary>Wind up (laptop over the head), let go, follow through.</summary>
        Pose ThrowPose(double now, Pose under)
        {
            double t = now - lapStart;
            var p = Pose.Rest;
            if (t < .45)
            {
                float q = Smooth((float)(t / .45));
                lapLift = q;
                p.ArmL = p.ArmR = -.3f + 1.4f * q;
                p.BodyY = .6f * q;
                p.X = -throwDir * .8f * q;
                p.Rot = -throwDir * 8 * q;
                p.Eyes = Eyes.Hard;
            }
            else
            {
                if (flying == null && lap == Lap.Throwing)
                {
                    // let go: it flies off in an arc, spinning
                    flying = new FlyingLaptop
                    {
                        X = CenterX + pose.X, Y = FloorY - 13 + pose.Y,
                        Vx = throwDir * 15, Vy = -17, Rot = 0, Vr = throwDir * 720,
                    };
                    lapThrownAt = now;
                }
                float q = (float)((t - .45) / .5);
                if (q > 1) q = 1;
                p.ArmL = p.ArmR = 1.1f - .9f * q;
                p.Rot = throwDir * 16 * (1 - q);
                p.X = throwDir * .8f * (1 - q);
                p.BodyY = .4f * (1 - q);
                p.Eyes = throwForMusic ? Eyes.Happy : Eyes.Hard;
            }
            return p;
        }

        void UpdateLaptop(double now, double dt)
        {
            if (lap == Lap.Typing)
            {
                if (now > nextCode && Effects && Math.Sin((now - lapStart) * .9) <= .75)
                {
                    nextCode = now + .6 + rnd.NextDouble() * .8;
                    var c = NewP(6, CenterX + pose.X + (float)(rnd.NextDouble() - .5) * 6, FloorY - 6);
                    c.T = CodeBits[rnd.Next(CodeBits.Length)];
                    c.Vx = (float)(rnd.NextDouble() - .5) * 2; c.Vy = -4 - (float)rnd.NextDouble() * 2;
                    c.Life = 1.6f; c.C = rnd.Next(3) == 0 ? Color.FromArgb(222, 136, 109) : Color.FromArgb(150, 230, 170);
                }
                if (now > typeUntil && !ms.Playing) ThrowLaptop(now, false);
            }
            if (lap == Lap.Throwing && now - lapStart > .95) { lap = Lap.None; lapLift = 0; Blend(now); }

            var f = flying;
            if (f == null) return;
            float fdt = (float)dt;
            if (!f.Landed)
            {
                f.Vy += 50 * fdt;
                f.X += f.Vx * fdt; f.Y += f.Vy * fdt; f.Rot += f.Vr * fdt;
                if (f.X < -6 || f.X > CanvasW + 6) { flying = null; return; }
                if (f.Y >= FloorY - .6f)
                {
                    // crash
                    f.Landed = true; f.LandedAt = now; f.Y = FloorY - .6f; f.Rot = 0;
                    shake = Math.Max(shake, .5f);
                    if (Effects)
                    {
                        Sparks(f.X, FloorY - 2, 12, now);
                        for (int i = 0; i < 8; i++)
                        {
                            var d = NewP(2, f.X + (float)(rnd.NextDouble() - .5) * 6, FloorY - 1.5f);
                            d.Vx = (float)(rnd.NextDouble() - .5) * 18; d.Vy = -6 - (float)rnd.NextDouble() * 10;
                            d.Life = .9f; d.C = rnd.Next(2) == 0 ? LidColor : BaseColor;
                        }
                        for (int i = 0; i < 6; i++)
                        {
                            var sm = NewP(7, f.X + (float)(rnd.NextDouble() - .5) * 5, FloorY - 2);
                            sm.Vx = (float)(rnd.NextDouble() - .5) * 2; sm.Vy = -2.5f - (float)rnd.NextDouble() * 2;
                            sm.Life = 1.6f + (float)rnd.NextDouble(); sm.Size = 1.2f + (float)rnd.NextDouble();
                        }
                    }
                    rings.Add(new Ring { X = f.X, Y = FloorY, Start = now, C = Color.FromArgb(140, 255, 255, 255), Max = 9 });
                }
            }
            else if (now - f.LandedAt > 3) flying = null;
        }

        /// <summary>Laptop seen from behind: silver lid with a little orange sticker, dark base. (x, y) = bottom middle of the base.</summary>
        static void DrawLaptop(Graphics g, float x, float y, float u, float rot, int alpha, bool glow, bool broken)
        {
            var st = g.Save();
            g.SmoothingMode = SmoothingMode.None;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.TranslateTransform(x, y);
            if (rot != 0) { g.TranslateTransform(0, -1.6f * u); g.RotateTransform(rot); g.TranslateTransform(0, 1.6f * u); }
            using (var lid = new SolidBrush(Color.FromArgb(alpha, LidColor)))
            using (var dark = new SolidBrush(Color.FromArgb(alpha, LidDark)))
            using (var bas = new SolidBrush(Color.FromArgb(alpha, BaseColor)))
            using (var sticker = new SolidBrush(Color.FromArgb(alpha, Sprite.Body)))
            {
                if (!broken)
                {
                    if (glow)
                        using (var gl = new SolidBrush(Color.FromArgb(alpha * 110 / 255, 170, 220, 255)))
                            g.FillRectangle(gl, -4.4f * u, -3.4f * u, 8.8f * u, .5f * u);
                    g.FillRectangle(dark, -4.2f * u, -3.2f * u, 8.4f * u, 2.6f * u);
                    g.FillRectangle(lid, -3.9f * u, -2.9f * u, 7.8f * u, 2.1f * u);
                    g.FillRectangle(sticker, -.5f * u, -2.2f * u, 1 * u, .8f * u);
                    g.FillRectangle(bas, -4.8f * u, -.8f * u, 9.6f * u, .8f * u);
                }
                else
                {
                    // lid snapped off and lying crooked next to the base, with a crack
                    g.FillRectangle(bas, -4.8f * u, -.7f * u, 9.6f * u, .7f * u);
                    var s2 = g.Save();
                    g.TranslateTransform(2.5f * u, -.9f * u);
                    g.RotateTransform(-14);
                    g.FillRectangle(dark, -4.2f * u, -.6f * u, 8.4f * u, .9f * u);
                    g.FillRectangle(lid, -3.9f * u, -.45f * u, 7.8f * u, .6f * u);
                    g.Restore(s2);
                    using (var crack = new SolidBrush(Color.FromArgb(alpha, 30, 30, 30)))
                    {
                        g.FillRectangle(crack, -1 * u, -.7f * u, .4f * u, .7f * u);
                        g.FillRectangle(crack, 1.5f * u, -.7f * u, .4f * u, .4f * u);
                    }
                }
            }
            g.Restore(st);
        }

        public Dancer()
        {
            Say("SPIEL MUSIK AB!", 0, 4, Color.White, false);
        }

        // ================= public actions =================

        /// <summary>Clicked: a trick, a wake-up, or a little hello.</summary>
        public void Poke(double now)
        {
            if (mood == Mood.Sleep) { SetMood(Mood.Idle, now); lapThisIdle = false; Say("!", now, 1.2, Color.FromArgb(255, 220, 80), true); return; }
            if (lap == Lap.Typing) { typeUntil = now; ThrowLaptop(now, false); return; }
            if (lap == Lap.Throwing) return;
            trickStart = now;
            trickKind = rnd.Next(2);
            string[] words = { "WOOO!", "YEAH!", "LET'S GO!", "HI!", "\u266A\u266A\u266A" };
            Say(words[rnd.Next(words.Length)], now, 1.3, Party[rnd.Next(Party.Length)], false);
            Sparks(CenterX - 10, FloorY - 5, 6, now);
            Sparks(CenterX + 10, FloorY - 5, 6, now);
        }

        // ================= update =================

        public void Update(double now, MusicState state)
        {
            double dt = double.IsNaN(lastT) ? 0 : Math.Max(0, Math.Min(.1, now - lastT));
            lastT = now;
            ms = state;

            HandleEvents(now);

            Pose p;
            if (mood == Mood.Dance) p = DancePose(now, dt);
            else if (mood == Mood.Sleep) p = SleepPose(now);
            else p = IdlePose(now);

            // the laptop story: start coding when it's quiet, throw it away when the music starts
            if (mood == Mood.Idle && lap == Lap.None && !lapThisIdle && now - moodStart > 4 && now - lapThrownAt > 8) StartTyping(now);
            if (lap == Lap.Typing && now > nextBlink) { blinkUntil = now + .13; nextBlink = now + 2.5 + rnd.NextDouble() * 3; }
            if (lap == Lap.Typing) p = TypingPose(now);
            else if (lap == Lap.Throwing) p = ThrowPose(now, p);
            UpdateLaptop(now, dt);

            // a click trick plays on top of everything
            double tt = now - trickStart;
            if (tt < .8)
            {
                float q = (float)(tt / .8);
                if (trickKind == 0) { p.Y = Math.Min(p.Y, -7 * 4 * q * (1 - q)); p.Rot = -360 * Smooth(q); }
                else { p.Y = Math.Min(p.Y, -4 * 4 * q * (1 - q)); p.Spin = Smooth(q); }
                p.ArmL = p.ArmR = 1; p.Eyes = Eyes.Happy;
            }

            // smooth hand-over between moves
            double bt = now - blendStart;
            if (bt < .25) p = Pose.Lerp(blendFrom, p, Smooth((float)(bt / .25)));

            // not dancing: drift back home
            if (mood != Mood.Dance)
            {
                travel += (0 - travel) * (float)(1 - Math.Exp(-dt * 1.5));
                hopFrom = hopTo = travel;
                hard = false;
            }
            travel = Math.Max(TravelLo, Math.Min(TravelHi, travel));
            if (!ScreenHop) p.X += travel;

            // hard mode: every kick shakes him, and he looks like he means it
            if (shake > .02f)
            {
                p.X += (float)(rnd.NextDouble() - .5) * shake * 1.4f;
                p.Rot += (float)(rnd.NextDouble() - .5) * shake * 7;
            }
            shake *= (float)Math.Exp(-dt * 10);
            if (hard && mood == Mood.Dance && (p.Eyes == Eyes.Open || p.Eyes == Eyes.Happy) && !shades) p.Eyes = Eyes.Hard;
            p.Shades = shades && mood == Mood.Dance;
            pose = p;

            UpdateEffects(now, dt);
        }

        void SetMood(Mood m, double now)
        {
            if (m == mood) return;
            Blend(now);
            mood = m; moodStart = now;
        }

        void Blend(double now) { blendFrom = pose; blendStart = now; }

        void HandleEvents(double now)
        {
            bool playing = ms.Playing;
            if (playing && !wasPlaying)
            {
                bool slept = mood == Mood.Sleep;
                SetMood(Mood.Dance, now);
                phrase = long.MinValue;
                bpmShown = false;
                if (lap == Lap.Typing) ThrowLaptop(now, true);
                else Say(slept ? "!" : "\u266A", now, 1.2, Color.FromArgb(255, 220, 80), true);
                Notes(4, now);
                nextSpotlight = now + 40 + rnd.NextDouble() * 40;
            }
            else if (!playing && wasPlaying)
            {
                SetMood(Mood.Idle, now);
                lapThisIdle = false;
                Say("?", now, 1.6, Color.White, true);
                shades = false; hotSince = -1; crazyUntil = 0; discoUntil = 0; spotlightUntil = 0;
            }
            wasPlaying = playing;

            if (ms.Drops != seenDrops)
            {
                seenDrops = ms.Drops;
                if (playing)
                {
                    double beats = ms.Period > 0 ? ms.Period * 16 : 8;
                    crazyUntil = now + beats;
                    discoUntil = now + beats;
                    Say("DROP!", now, 1.8, Color.FromArgb(255, 80, 200), true);
                    if (Effects)
                    {
                        Confetti(70, now);
                        AddRing(now, Color.FromArgb(255, 220, 80), 18);
                        AddRing(now + .12, Color.FromArgb(255, 80, 200), 22);
                    }
                    Blend(now);
                    move = Move.Backflip;
                    phrase = CurrentPhrase(now);
                    level = hard ? 4 : 3;
                }
            }
            if (ms.BassHits != seenBass)
            {
                seenBass = ms.BassHits;
                if (playing && hard && mood == Mood.Dance)
                {
                    shake = 1;
                    if (Effects) AddRing(now, Color.FromArgb(150, 255, 70, 60), 14);
                }
                else if (playing && level >= 2 && Effects && ms.BassHits % 2 == 0) AddRing(now, Color.FromArgb(110, 255, 255, 255), 12);
                floorGlow = 1;
            }
            if (ms.Onsets != seenOnsets)
            {
                seenOnsets = ms.Onsets;
                pulse = Math.Max(pulse, Math.Min(1, ms.OnsetStrength / 4));
            }

            if (playing && !bpmShown && ms.Confidence > .4 && ms.Bpm > 0 && now - ms.PlayingSince > 4 && bubble == null)
            {
                bpmShown = true;
                Say(Math.Round(ms.Bpm) + " BPM", now, 2, Color.FromArgb(120, 220, 255), false);
            }

            // on fire: stayed wild for a while -> shades
            if (playing && ms.Hype > .72)
            {
                coolSince = -1;
                if (hotSince < 0) hotSince = now;
                if (!shades && now - hotSince > 18)
                {
                    shades = true;
                    Say("ON FIRE!", now, 2, Color.FromArgb(255, 150, 40), true);
                    Flames(24, now);
                }
            }
            else
            {
                hotSince = -1;
                if (shades)
                {
                    if (coolSince < 0) coolSince = now;
                    if (now - coolSince > 6 || !playing) shades = false;
                }
            }

            // a spotlight now and then while grooving
            if (playing && mood == Mood.Dance && level >= 1 && now > nextSpotlight && now > crazyUntil)
            {
                spotlightUntil = now + (ms.Period > 0 ? ms.Period * 8 : 4);
                nextSpotlight = now + 50 + rnd.NextDouble() * 50;
            }

            if (playing && ms.Build > .6 && now - buildBubbleAt > 12 && bubble == null)
            {
                buildBubbleAt = now;
                Say("...!", now, 1.5, Color.FromArgb(255, 230, 120), false);
            }

            if (mood == Mood.Idle && lap == Lap.None && now - moodStart > 30 && now - lapThrownAt > 10) SetMood(Mood.Sleep, now);
        }

        long CurrentPhrase(double now)
        {
            return (long)Math.Floor(DanceBeat(now) / 8);
        }

        /// <summary>Beat count Clawd dances to: very fast tempos (drum and bass) are danced in half time, except in hard mode.</summary>
        double DanceBeat(double now)
        {
            double bp = ms.BeatPos(now);
            return ms.Bpm > (hard ? 205 : 150) ? bp / 2 : bp;  // hard music: full speed!
        }

        // ================= poses =================

        Pose IdlePose(double now)
        {
            var p = Pose.Rest;
            double t = now - moodStart;
            p.BodyY = (float)(.15 + .15 * Math.Sin(now * 2.2));
            if (now > nextBlink) { blinkUntil = now + .13; nextBlink = now + 2.5 + rnd.NextDouble() * 3; }
            if (now < blinkUntil) p.Eyes = Eyes.Closed;
            if (now > lookUntil)
            {
                lookDx = rnd.Next(3) == 0 ? 0 : (rnd.Next(2) == 0 ? -.5f : .5f);
                lookUntil = now + 1.2 + rnd.NextDouble() * 2.5;
            }
            p.EyeDX = lookDx;
            // a little fidget: stretch the arms or hop
            if (t > 3 && now > nextFidget) nextFidget = now + 7 + rnd.NextDouble() * 8;
            double f = nextFidget - now;
            if (f > 6.2 && t > 3)
            {
                float q = (float)((7 - f) / .8); if (q < 0) q = 0; if (q > 1) q = 1;
                float s = (float)Math.Sin(Math.PI * q);
                p.ArmL = p.ArmR = s; p.Y = -1.2f * s; p.Eyes = Eyes.Happy;
            }
            return p;
        }

        Pose SleepPose(double now)
        {
            var p = Pose.Rest;
            p.Eyes = Eyes.Closed;
            p.BodyY = (float)(.7 + .3 * Math.Sin(now * 1.4));
            p.ArmL = p.ArmR = -.4f;
            return p;
        }

        Pose DancePose(double now, double dt)
        {
            pulse *= Math.Exp(-dt * 7);
            if (ms.Period <= 0 || ms.Confidence < .18) return Freestyle(now);

            double bp = DanceBeat(now);
            long b = (long)Math.Floor(bp);
            float ph = (float)(bp - b);

            if (b != lastBeat)
            {
                lastBeat = b;
                OnBeat(b, now);
            }

            long ph8 = (long)Math.Floor(bp / 8);
            if (ph8 != phrase)
            {
                phrase = ph8;
                ChooseLevel(now);
                if (Array.IndexOf(Pool[level], move) < 0 || rnd.NextDouble() < .6)
                {
                    Move next = move;
                    var pool = Pool[level];
                    for (int i = 0; i < 6 && next == move; i++) next = pool[rnd.Next(pool.Length)];
                    if (next != move) { Blend(now); move = next; }
                }
            }

            float amp = (float)(.75 + .45 * ms.Hype);
            var p = MovePose(move, b, ph, amp);

            // hopping from spot to spot
            if (hopFrom != hopTo)
            {
                travel = hopFrom + (hopTo - hopFrom) * Smooth(ph);
                float arc = 4 * ph * (1 - ph);
                p.Y = Math.Min(p.Y, -2.5f * arc);
                p.Rot += Math.Sign(hopTo - hopFrom) * 9 * arc;
            }

            // build-up: trembling, arms creeping up, eyes wide
            float build = (float)ms.Build;
            if (build > .12)
            {
                float j = .5f * build;
                p.X += (float)(rnd.NextDouble() - .5) * j;
                p.Y += (float)(rnd.NextDouble() - .5) * j * .5f;
                p.ArmL = Math.Max(p.ArmL, build); p.ArmR = Math.Max(p.ArmR, build);
                if (build > .5) p.Eyes = Eyes.Wide;
            }
            return p;
        }

        void ChooseLevel(double now)
        {
            double h = ms.Hype;
            bool wasHard = hard;
            if (!hard && ms.Hardness > .62 && h > .55) hard = true;
            else if (hard && (ms.Hardness < .45 || h < .4)) hard = false;
            if (hard && !wasHard)
            {
                Say("HARD MODE!", now, 1.8, HardRed, true);
                if (Effects) { Flames(26, now); AddRing(now, HardRed, 20); AddRing(now + .1, Color.FromArgb(255, 255, 255), 24); }
            }
            if (hard) { level = 4; Status = LevelNames[4]; return; }
            if (level > 3) level = 3;

            int target = 0;
            for (int i = 0; i < LevelUp.Length; i++) if (h > LevelUp[i]) target = i + 1;
            if (now < crazyUntil) level = 3;
            else if (target > level) level = target;
            else if (target < level && h < LevelUp[level - 1] - .06) level = target;
            Status = LevelNames[level];
        }

        void OnBeat(long b, double now)
        {
            floorGlow = Math.Max(floorGlow, .6f);

            // where does this beat's hop go?
            hopFrom = travel; hopTo = travel;
            if (hard && (move == Move.HopAround || move == Move.HardJump))
            {
                float lo = TravelLo, hi = TravelHi;
                if (b >= nextTargetBeat || Math.Abs(travelTarget - travel) < 1)
                {
                    // a new spot, preferably a good bit away from here
                    for (int i = 0; i < 4; i++)
                    {
                        travelTarget = lo + (float)rnd.NextDouble() * (hi - lo);
                        if (Math.Abs(travelTarget - travel) > (hi - lo) * .25f) break;
                    }
                    nextTargetBeat = b + 4 + rnd.Next(5);
                }
                float maxStep = move == Move.HopAround ? 6 : 3;
                hopTo = travel + Math.Max(-maxStep, Math.Min(maxStep, travelTarget - travel));
            }
            else if (!hard && Math.Abs(travel) > .3f)
                hopTo = travel - Math.Max(-4, Math.Min(4, travel));   // hop back home
            if (hard)
            {
                raveLeft = !raveLeft; raveFlash = 1;
                if (Effects && b % 4 == 0) Sparks(CenterX + (raveLeft ? -11 : 11), FloorY - 2, 4, now);
            }

            if (!Effects) return;
            if (b % 2 == 0) Notes(1, now);
            if (level >= 3 && b % 4 == 0)
            {
                float side = rnd.Next(2) == 0 ? -1 : 1;
                Sparks(CenterX + pose.X + side * (10 + (float)rnd.NextDouble() * 3), FloorY - 3, 5, now);
            }
        }

        Pose Freestyle(double now)
        {
            var p = Pose.Rest;
            float k = (float)pulse;
            p.BodyY = 1.0f * k;
            p.Rot = (float)Math.Sin(now * 2.4) * 5;
            p.ArmL = p.ArmR = .5f * k;
            p.Eyes = k > .5 ? Eyes.Happy : Eyes.Open;
            if (ms.Hype > .6) p.Y = -2 * k;
            return p;
        }

        static Pose MovePose(Move m, long b, float p, float amp)
        {
            var o = Pose.Rest;
            bool even = (b & 1) == 0;
            float bump = (float)(Math.Cos(2 * Math.PI * p) + 1) / 2;     // 1 on the beat, 0 between
            float hit = (float)Math.Exp(-p * 6);                          // sharp kick on the beat
            float arc = 4 * p * (1 - p);                                  // 0 on beats, 1 in the middle
            float alt = (float)Math.Cos(Math.PI * (b + p));               // +1 on even beats, -1 on odd
            switch (m)
            {
                case Move.Bob:
                    o.BodyY = .9f * bump * amp;
                    o.ArmL = o.ArmR = -.25f + .25f * (1 - bump);
                    if ((b & 7) >= 6) o.Eyes = Eyes.Happy;
                    break;
                case Move.Sway:
                    o.Rot = 7 * alt * amp;
                    o.X = .7f * alt * amp;
                    o.BodyY = .5f * bump;
                    o.ArmL = .3f * Math.Max(0, alt); o.ArmR = .3f * Math.Max(0, -alt);
                    break;
                case Move.Tap:
                    o.BodyY = .6f * bump * amp;
                    o.LegR = .9f * (float)Math.Max(0, Math.Sin(2 * Math.PI * p));
                    o.EyeDX = .5f;
                    break;
                case Move.Step:
                {
                    float e = Smooth(p);
                    o.X = 1.6f * amp * (even ? -1 + 2 * e : 1 - 2 * e);
                    if (even) o.LegR = (float)Math.Sin(Math.PI * p); else o.LegL = (float)Math.Sin(Math.PI * p);
                    o.BodyY = .6f * bump;
                    o.Rot = -o.X * 2.5f;
                    o.ArmL = .2f * (1 - bump); o.ArmR = .2f * (1 - bump);
                    break;
                }
                case Move.Wave:
                {
                    float a = .5f + .5f * alt;
                    o.ArmL = a; o.ArmR = 1 - a;
                    o.BodyY = .6f * bump * amp;
                    o.Rot = (a - .5f) * 8;
                    o.Eyes = Eyes.Happy;
                    break;
                }
                case Move.Shuffle:
                {
                    float q = (p * 2) % 1; bool first = p < .5f;
                    float lift = (float)Math.Sin(Math.PI * q);
                    if (first) o.LegL = lift; else o.LegR = lift;
                    o.X = .9f * (float)Math.Sin(Math.PI * (b + p)) * amp;
                    o.BodyY = .5f * (float)(Math.Cos(4 * Math.PI * p) + 1) / 2;
                    o.ArmL = o.ArmR = .3f * o.BodyY;
                    break;
                }
                case Move.Jump:
                {
                    o.Y = -3.5f * arc * amp;
                    float land = p < .14f ? 1 - p / .14f : 0;
                    o.SY = 1 - .22f * land + .07f * arc;
                    o.SX = 1 + .18f * land;
                    o.LegL = o.LegR = .5f * arc;
                    o.ArmL = o.ArmR = arc;
                    o.Eyes = Eyes.Happy;
                    break;
                }
                case Move.Headbang:
                    o.BodyY = 1.2f * hit;
                    o.SY = 1 - .1f * hit;
                    o.Rot = (even ? 1 : -1) * 11 * hit * amp;
                    o.ArmL = o.ArmR = .7f - 1.1f * hit;
                    o.Eyes = hit > .45f ? Eyes.Closed : Eyes.Open;
                    break;
                case Move.RaiseRoof:
                    o.ArmL = o.ArmR = .35f + .75f * hit;
                    o.BodyY = .8f * bump;
                    o.X = .4f * alt;
                    o.Eyes = Eyes.Happy;
                    break;
                case Move.Twist:
                    o.Rot = 12 * alt * amp;
                    o.X = -1.1f * alt * amp;
                    o.BodyY = .7f * bump;
                    if (even) o.LegL = .7f * arc; else o.LegR = .7f * arc;
                    o.ArmL = .5f * Math.Max(0, -alt); o.ArmR = .5f * Math.Max(0, alt);
                    break;
                case Move.Spin:
                {
                    float s = ((b & 1) + p) / 2;
                    o.Spin = Smooth(s);
                    o.Y = -1.8f * arc;
                    o.ArmL = o.ArmR = .5f;
                    o.Eyes = Eyes.Happy;
                    break;
                }
                case Move.Backflip:
                {
                    float c = (b & 3) + p;
                    if (c < 2)
                    {
                        o.BodyY = .5f * bump + (c > 1 ? (c - 1) * .8f : 0);
                        o.ArmL = o.ArmR = c > 1 ? -.4f * (c - 1) : .2f;
                        if (c < .15f) { o.SY = .82f + 1.2f * c; o.SX = 1.15f - c; }
                    }
                    else
                    {
                        float q = (c - 2) / 2;
                        o.Y = -8 * 4 * q * (1 - q);
                        o.Rot = -360 * Smooth(q);
                        o.ArmL = o.ArmR = 1;
                        o.LegL = o.LegR = .6f * (float)Math.Sin(Math.PI * q);
                        o.Eyes = Eyes.Happy;
                    }
                    break;
                }
                case Move.Helicopter:
                {
                    int hb = (int)Math.Floor((b + p) * 2);
                    bool up = (hb & 1) == 0;
                    o.ArmL = up ? 1.1f : -.4f; o.ArmR = up ? -.4f : 1.1f;
                    o.X = .45f * (float)Math.Sin(2 * Math.PI * 4 * (b + p));
                    o.Y = -1.2f * arc;
                    o.BodyY = .4f * bump;
                    o.Rot = 4 * (float)Math.Sin(2 * Math.PI * 2 * (b + p));
                    o.Eyes = Eyes.Happy;
                    break;
                }
                case Move.JumpingJack:
                {
                    float q = (p * 2) % 1;
                    float a2 = 4 * q * (1 - q);
                    o.Y = -2.2f * a2;
                    o.ArmL = o.ArmR = -.3f + 1.4f * a2;
                    o.Spread = a2;
                    o.Eyes = Eyes.Happy;
                    break;
                }
                case Move.HardJump: // jumpstyle: a big jump every beat, legs kicking out
                {
                    o.Y = -4.5f * arc * amp;
                    float land = p < .12f ? 1 - p / .12f : 0;
                    o.SY = 1 - .28f * land + .1f * arc;
                    o.SX = 1 + .22f * land;
                    if (even) { o.LegL = 1.1f * arc; o.ArmR = 1.2f * arc; o.ArmL = -.3f; }
                    else { o.LegR = 1.1f * arc; o.ArmL = 1.2f * arc; o.ArmR = -.3f; }
                    o.Rot = (even ? -7 : 7) * arc;
                    break;
                }
                case Move.HopAround: // hops from spot to spot (the travel itself is added by DancePose)
                {
                    o.Y = -3.2f * arc * amp;
                    float land = p < .12f ? 1 - p / .12f : 0;
                    o.SY = 1 - .25f * land + .08f * arc;
                    o.SX = 1 + .2f * land;
                    o.Spread = .8f * land;
                    o.ArmL = o.ArmR = .3f + .9f * arc;
                    o.LegL = o.LegR = .6f * arc;
                    break;
                }
                case Move.KickShuffle: // hardstyle shuffle: kick out a leg every half beat
                {
                    float q = (p * 2) % 1; bool first = p < .5f;
                    float k = (float)Math.Sin(Math.PI * q);
                    if (first) { o.LegL = 1.2f * k; o.X = -.9f * k; o.ArmR = .9f * k; o.ArmL = -.3f; }
                    else { o.LegR = 1.2f * k; o.X = .9f * k; o.ArmL = .9f * k; o.ArmR = -.3f; }
                    o.BodyY = .7f * (1 - k);
                    o.Y = -.8f * k;
                    o.Rot = (first ? -5 : 5) * k;
                    break;
                }
                case Move.FistPump: // fist in the air on every kick, both on every fourth
                {
                    bool both = (b & 3) == 3;
                    float up = .2f + 1.1f * hit;
                    o.ArmL = both || even ? up : -.2f;
                    o.ArmR = both || !even ? up : -.2f;
                    o.BodyY = 1.1f * hit;
                    o.SY = 1 - .1f * hit;
                    o.Y = -1.2f * arc;
                    o.Rot = (even ? 5 : -5) * hit;
                    break;
                }
            }
            return o;
        }

        static float Smooth(float x) { if (x < 0) x = 0; if (x > 1) x = 1; return x * x * (3 - 2 * x); }

        // ================= effects =================

        void Say(string text, double now, double dur, Color c, bool big)
        {
            bubble = text; bubbleStart = now; bubbleDur = dur; bubbleColor = c; bubbleBig = big;
        }

        void AddRing(double start, Color c, float max)
        {
            rings.Add(new Ring { X = CenterX + pose.X, Y = FloorY, Start = start, C = c, Max = max });
        }

        Particle NewP(int kind, float x, float y)
        {
            var p = new Particle { Kind = kind, X = x, Y = y, Size = 1, Life = 1.5f };
            parts.Add(p);
            return p;
        }

        void Notes(int n, double now)
        {
            if (!Effects) return;
            for (int i = 0; i < n; i++)
            {
                float side = rnd.Next(2) == 0 ? -1 : 1;
                var p = NewP(0, CenterX + pose.X + side * (6 + (float)rnd.NextDouble() * 3), FloorY - 9 + pose.Y);
                p.Vx = side * (1.5f + (float)rnd.NextDouble() * 2);
                p.Vy = -5 - (float)rnd.NextDouble() * 3;
                p.Life = 1.6f + (float)rnd.NextDouble() * .6f;
                p.C = Party[rnd.Next(Party.Length)];
                p.Size = .4f;
            }
        }

        void Confetti(int n, double now)
        {
            for (int i = 0; i < n; i++)
            {
                var p = NewP(1, CenterX + (float)(rnd.NextDouble() - .5) * 6, FloorY - 10);
                double a = -Math.PI / 2 + (rnd.NextDouble() - .5) * 2.4;
                float v = 14 + (float)rnd.NextDouble() * 16;
                p.Vx = (float)Math.Cos(a) * v; p.Vy = (float)Math.Sin(a) * v;
                p.Rot = (float)rnd.NextDouble() * 360; p.Vr = (float)(rnd.NextDouble() - .5) * 900;
                p.Life = 2.2f + (float)rnd.NextDouble();
                p.C = Party[rnd.Next(Party.Length)];
            }
        }

        void Sparks(float x, float y, int n, double now)
        {
            if (!Effects) return;
            for (int i = 0; i < n; i++)
            {
                var p = NewP(2, x, y);
                double a = rnd.NextDouble() * Math.PI * 2;
                float v = 5 + (float)rnd.NextDouble() * 9;
                p.Vx = (float)Math.Cos(a) * v; p.Vy = (float)Math.Sin(a) * v - 4;
                p.Life = .5f + (float)rnd.NextDouble() * .4f;
                p.C = Color.FromArgb(255, 240, 150);
            }
        }

        void Flames(int n, double now)
        {
            if (!Effects) return;
            for (int i = 0; i < n; i++)
            {
                var p = NewP(4, CenterX + (float)(rnd.NextDouble() - .5) * 16, FloorY - (float)rnd.NextDouble() * 2);
                p.Vx = (float)(rnd.NextDouble() - .5) * 2; p.Vy = -6 - (float)rnd.NextDouble() * 6;
                p.Life = .7f + (float)rnd.NextDouble() * .6f;
                p.Size = 1.2f + (float)rnd.NextDouble();
            }
        }

        void UpdateEffects(double now, double dt)
        {
            float fdt = (float)dt;
            for (int i = parts.Count - 1; i >= 0; i--)
            {
                var p = parts[i];
                p.Age += fdt;
                if (p.Age >= p.Life || p.Y > CanvasH + 2 || p.X < -2 || p.X > CanvasW + 2) { parts.RemoveAt(i); continue; }
                if (p.Kind == 1) { p.Vy += 30 * fdt; p.Vx *= (float)Math.Exp(-fdt * 1.5); p.Vy *= (float)Math.Exp(-fdt * 1.2); }
                else if (p.Kind == 2) p.Vy += 20 * fdt;
                else if (p.Kind == 0 || p.Kind == 3 || p.Kind == 6 || p.Kind == 7) p.Vx *= (float)Math.Exp(-fdt * 1.2);
                p.X += p.Vx * fdt; p.Y += p.Vy * fdt; p.Rot += p.Vr * fdt;
            }
            rings.RemoveAll(r => now - r.Start > .7);

            // sleeping: Zzz
            if (mood == Mood.Sleep && Effects && (int)(now / 1.6) != (int)((now - dt) / 1.6))
            {
                var z = NewP(3, CenterX + 6, FloorY - 11);
                z.Vx = 1.5f; z.Vy = -2.5f; z.Life = 2.4f; z.C = Color.White;
            }
            // on fire: a few flames keep coming
            if (shades && Effects && mood == Mood.Dance && rnd.NextDouble() < dt * 6) Flames(1, now);

            if (bubble != null && now - bubbleStart > bubbleDur) bubble = null;

            float discoTarget = now < discoUntil && Effects ? 1 : 0;
            discoLevel += (discoTarget - discoLevel) * (float)(1 - Math.Exp(-dt * 4));
            discoAngle += fdt * (40 + 60 * discoLevel);
            float spotTarget = now < spotlightUntil && Effects ? 1 : 0;
            spotLevel += (spotTarget - spotLevel) * (float)(1 - Math.Exp(-dt * 3));
            floorGlow *= (float)Math.Exp(-dt * 5);
            raveFlash *= (float)Math.Exp(-dt * 6);
        }

        // ================= drawing =================

        /// <summary>Draws the whole scene; (ox, oy) = top-left of the canvas in pixels, u = pixels per sprite pixel.</summary>
        public void Draw(Graphics g, float ox, float oy, float u, double now)
        {
            float fx = ox + CenterX * u, fy = oy + FloorY * u;

            if (discoLevel > .02f) DrawDisco(g, ox, oy, u);
            if (spotLevel > .02f) DrawSpotlight(g, ox, oy, u);
            if (IsHard && Effects && raveFlash > .03f) DrawRave(g, ox, oy, u);

            // shadow: smaller and lighter while in the air
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float air = Math.Min(1, -pose.Y / 8);
            if (air < 0) air = 0;
            float sw = (13 - 6 * air) * u, sh = 1.6f * u;
            using (var b = new SolidBrush(Color.FromArgb((int)(70 * (1 - .6f * air)), 0, 0, 0)))
                g.FillEllipse(b, fx + pose.X * u - sw / 2, fy - sh / 2, sw, sh);
            if (floorGlow > .03f && mood == Mood.Dance && Effects && u >= 1)
            {
                float gw = 18 * u, gh = 3 * u;
                using (var b = new SolidBrush(Color.FromArgb((int)(90 * floorGlow), 255, 200, 120)))
                    g.FillEllipse(b, fx - gw / 2, fy - gh / 2, gw, gh);
            }

            foreach (var r in rings)
            {
                double a = now - r.Start;
                if (a < 0) continue;
                float q = (float)(a / .7);
                float w = r.Max * 2 * q * u, h = w * .28f;
                if (w < 4 || h < 2) continue; // GDI+ on Windows throws on degenerate ellipses
                using (var pen = new Pen(Color.FromArgb((int)(r.C.A * (1 - q)), r.C), Math.Max(1, u * .6f)))
                    g.DrawEllipse(pen, ox + r.X * u - w / 2, fy - h / 2, w, h);
            }

            Sprite.DrawClawd(g, u, fx, fy, pose);

            // the laptop: held in front of him, lifted over his head, or flying / smashed
            if (lap == Lap.Typing || (lap == Lap.Throwing && flying == null))
            {
                float by = Math.Max(-.5f, Math.Min(1.4f, pose.BodyY));
                float lx = fx + pose.X * u, ly = fy + (pose.Y - 1.8f + by - 11 * lapLift) * u;
                DrawLaptop(g, lx, ly, u, -throwDir * 20 * lapLift * (lap == Lap.Throwing ? 1 : 0), 255,
                    lap == Lap.Typing && Math.Sin(now * 7) > -.6, false);
            }
            if (flying != null)
            {
                int a = flying.Landed ? (int)(255 * Math.Max(0, Math.Min(1, (3 - (now - flying.LandedAt)) / .8))) : 255;
                if (a > 0) DrawLaptop(g, ox + flying.X * u, oy + (flying.Y + .6f) * u, u, flying.Rot, a, false, flying.Landed);
            }

            g.SmoothingMode = SmoothingMode.None;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            foreach (var p in parts) DrawParticle(g, p, ox, oy, u);

            if (bubble != null) DrawBubble(g, ox, oy, u, now);
        }

        void DrawParticle(Graphics g, Particle p, float ox, float oy, float u)
        {
            float life = p.Age / p.Life;
            int alpha = (int)(255 * Math.Min(1, (1 - life) * 3));
            if (alpha <= 0) return;
            float x = ox + p.X * u, y = oy + p.Y * u;
            switch (p.Kind)
            {
                case 0:
                    PixelFont.DrawOutlined(g, "\u266A", x, y, u * p.Size * 1.2f, Color.FromArgb(alpha, p.C), Color.FromArgb(alpha / 2, 0, 0, 0));
                    break;
                case 1:
                {
                    var st = g.Save();
                    g.TranslateTransform(x, y);
                    g.RotateTransform(p.Rot);
                    float sq = (float)Math.Abs(Math.Cos(p.Rot * .05));
                    using (var b = new SolidBrush(Color.FromArgb(alpha, p.C))) g.FillRectangle(b, -u * .6f, -u * .4f * sq, u * 1.2f, u * .8f * sq + 1);
                    g.Restore(st);
                    break;
                }
                case 2:
                    using (var b = new SolidBrush(Color.FromArgb(alpha, p.C))) g.FillRectangle(b, x, y, u * .7f, u * .7f);
                    break;
                case 3:
                {
                    float s = u * (.35f + .35f * life);
                    PixelFont.DrawOutlined(g, "Z", x, y, s, Color.FromArgb(alpha, 255, 255, 255), Color.FromArgb(alpha / 2, 0, 0, 0));
                    break;
                }
                case 6:
                    PixelFont.DrawOutlined(g, p.T ?? "", x, y, u * .35f, Color.FromArgb(alpha, p.C), Color.FromArgb(alpha / 2, 0, 0, 0));
                    break;
                case 7:
                {
                    float s = u * p.Size * (1 + life);
                    using (var b = new SolidBrush(Color.FromArgb(alpha * 90 / 255, 90, 90, 95))) g.FillRectangle(b, x - s / 2, y - s / 2, s, s);
                    break;
                }
                case 4:
                {
                    Color c = life < .3f ? Color.FromArgb(alpha, 255, 240, 120) : life < .6f ? Color.FromArgb(alpha, 255, 150, 40) : Color.FromArgb(alpha, 220, 60, 30);
                    float s = u * p.Size * (1 - life * .6f);
                    using (var b = new SolidBrush(c)) g.FillRectangle(b, x - s / 2, y - s / 2, s, s);
                    break;
                }
            }
        }

        void DrawBubble(Graphics g, float ox, float oy, float u, double now)
        {
            double age = now - bubbleStart;
            float pop = age < .15 ? (float)(.6 + .4 * age / .15) : 1;
            if (age < .3 && age >= .15) pop = 1 + .08f * (float)Math.Sin((age - .15) / .15 * Math.PI);
            float fade = (float)Math.Min(1, (bubbleDur - age) / .25);
            if (fade <= 0) return;
            int a = (int)(255 * fade);

            float px = u * (bubbleBig ? .8f : .5f) * pop;
            string text = bubble;
            float tw = PixelFont.Width(text) * px, th = 7 * px;
            float pad = u * .9f;
            float cx = ox + CenterX * u, cy = oy + 8 * u;
            float bx = cx - tw / 2 - pad, by = cy - th / 2 - pad, bw = tw + pad * 2, bh = th + pad * 2;
            if (bx < ox + u * .5f) bx = ox + u * .5f;

            using (var dark = new SolidBrush(Color.FromArgb(a, 25, 25, 25)))
            using (var fill = new SolidBrush(Color.FromArgb((int)(a * .92f), 255, 255, 255)))
            {
                // pixel box with notched corners + a little tail
                float s = Math.Max(1, u * .5f);
                g.FillRectangle(dark, bx + s, by - s, bw - 2 * s, bh + 2 * s);
                g.FillRectangle(dark, bx - s, by + s, bw + 2 * s, bh - 2 * s);
                g.FillRectangle(dark, bx, by, bw, bh);
                g.FillRectangle(dark, cx - s * 2, by + bh, s * 4, s * 2);
                g.FillRectangle(dark, cx - s, by + bh + s * 2, s * 2, s * 2);
                g.FillRectangle(fill, bx + s, by, bw - 2 * s, bh);
                g.FillRectangle(fill, bx, by + s, bw, bh - 2 * s);
                g.FillRectangle(fill, cx - s, by + bh, s * 2, s * 1.5f);
            }
            Color tc = bubbleColor.GetBrightness() > .85f ? Color.FromArgb(a, 30, 30, 30) : Color.FromArgb(a, bubbleColor);
            float txx = bx + pad, tyy = by + pad;
            if (bubbleColor.GetBrightness() <= .85f)
                using (var sh = new SolidBrush(Color.FromArgb(a / 3, 0, 0, 0))) PixelFont.Draw(g, text, txx + px * .5f, tyy + px * .5f, px, sh);
            using (var tb = new SolidBrush(tc)) PixelFont.Draw(g, text, txx, tyy, px, tb);
        }

        void DrawDisco(Graphics g, float ox, float oy, float u)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float sx = ox + CenterX * u, sy = oy + 1 * u;
            float len = (FloorY + 2) * u;
            for (int i = 0; i < 6; i++)
            {
                double a = (discoAngle * (i % 2 == 0 ? 1 : -1.3) + i * 60) * Math.PI / 180;
                double dir = Math.PI / 2 + Math.Sin(a) * .9;
                double w = .09;
                var pts = new[]
                {
                    new PointF(sx, sy),
                    new PointF(sx + (float)(Math.Cos(dir - w) * len), sy + (float)(Math.Sin(dir - w) * len)),
                    new PointF(sx + (float)(Math.Cos(dir + w) * len), sy + (float)(Math.Sin(dir + w) * len)),
                };
                Color c = Party[i % Party.Length];
                using (var b = new SolidBrush(Color.FromArgb((int)(55 * discoLevel), c))) g.FillPolygon(b, pts);
            }
            // the disco ball
            float r = 2.2f * u;
            using (var b = new SolidBrush(Color.FromArgb((int)(255 * discoLevel), 200, 205, 215))) g.FillEllipse(b, sx - r, sy - r * .6f, r * 2, r * 2);
            using (var b = new SolidBrush(Color.FromArgb((int)(255 * discoLevel), 255, 255, 255)))
            {
                int k = (int)(discoAngle / 20) % 4;
                g.FillRectangle(b, sx - r * .5f + k * r * .25f, sy, u * .6f, u * .6f);
            }
        }

        /// <summary>Red and white beams from the top corners, swapping sides on every beat.</summary>
        void DrawRave(Graphics g, float ox, float oy, float u)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float fx = ox + (CenterX + pose.X) * u, fy = oy + FloorY * u;
            for (int i = 0; i < 2; i++)
            {
                bool left = (i == 0) == raveLeft;
                float sx = left ? ox + 2 * u : ox + (CanvasW - 2) * u;
                Color c = i == 0 ? HardRed : Color.White;
                int a = (int)((i == 0 ? 75 : 40) * raveFlash);
                var pts = new[] { new PointF(sx - u * .5f, oy), new PointF(sx + u * .5f, oy), new PointF(fx + 7 * u, fy), new PointF(fx - 7 * u, fy) };
                using (var b = new SolidBrush(Color.FromArgb(a, c))) g.FillPolygon(b, pts);
            }
            using (var b = new SolidBrush(Color.FromArgb((int)(80 * raveFlash), HardRed)))
                g.FillEllipse(b, fx - 11 * u, fy - 1.8f * u, 22 * u, 3.6f * u);
        }

        void DrawSpotlight(Graphics g, float ox, float oy, float u)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float cx = ox + (CenterX + pose.X) * u, top = oy, fy = oy + FloorY * u;
            var pts = new[]
            {
                new PointF(cx - 2 * u, top), new PointF(cx + 2 * u, top),
                new PointF(cx + 10 * u, fy), new PointF(cx - 10 * u, fy),
            };
            using (var b = new SolidBrush(Color.FromArgb((int)(45 * spotLevel), 255, 250, 220))) g.FillPolygon(b, pts);
            using (var b = new SolidBrush(Color.FromArgb((int)(60 * spotLevel), 255, 250, 220))) g.FillEllipse(b, cx - 10 * u, fy - 1.6f * u, 20 * u, 3.2f * u);
        }
    }
}
