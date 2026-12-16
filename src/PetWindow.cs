using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace MusicClaude
{
    /// <summary>
    /// The dancing Clawd: a borderless per-pixel-alpha window that stays above all apps,
    /// never steals focus, and can be dragged around. Also owns the tray icon and the menu.
    /// </summary>
    public sealed class PetWindow : Form
    {
        readonly Settings S;
        readonly Stopwatch clock = Stopwatch.StartNew();
        readonly BeatAnalyzer analyzer = new BeatAnalyzer();
        readonly AudioCapture audio;
        readonly Dancer dancer = new Dancer();
        readonly Timer timer = new Timer();
        NotifyIcon tray;
        ContextMenuStrip menu;
        Icon trayIcon;
        IntPtr trayIconHandle;

        // drawing surface: a 32-bit DIB that GDI+ paints into and UpdateLayeredWindow shows
        IntPtr memDC, dib, oldBmp;
        Bitmap surface;
        int surfW, surfH;
        float unit;
        int winX, winY;
        bool hidden;

        bool mouseDown, dragging;
        Point downPt; int downWinX, downWinY;
        double lastTopmost, lastTrayText;
        bool passThrough;   // current WS_EX_TRANSPARENT state

        public PetWindow()
        {
            S = Settings.Load();
            audio = new AudioCapture(analyzer, clock);
            analyzer.Sensitivity = S.Sensitivity;
            dancer.Effects = S.Effects;
            dancer.ScreenHop = S.ScreenHop;

            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            Text = "Music Claude";
            timer.Tick += delegate { Tick(); };
            MouseDown += OnDown;
            MouseMove += OnMove;
            MouseUp += OnUp;
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= Native.WS_EX_LAYERED | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOPMOST;
                if (S != null && S.ClickThrough) cp.ExStyle |= Native.WS_EX_TRANSPARENT;
                return cp;
            }
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_MOUSEACTIVATE) { m.Result = new IntPtr(Native.MA_NOACTIVATE); return; }
            base.WndProc(ref m);
        }

        double Now { get { return clock.Elapsed.TotalSeconds; } }

        public void Start(bool demo)
        {
            audio.Demo = demo;
            ApplySize(false);
            PlaceInitially();
            CreateHandle();
            Render();
            Native.ShowWindow(Handle, 4 /* SW_SHOWNOACTIVATE */);
            BuildTray();
            audio.Start();
            timer.Interval = 16;
            timer.Start();
        }

        // ================= size & position =================

        static float DpiScale()
        {
            try { using (var g = Graphics.FromHwnd(IntPtr.Zero)) return g.DpiX / 96f; }
            catch { return 1; }
        }

        int WinW { get { return (int)Math.Ceiling(Dancer.CanvasW * unit); } }
        int WinH { get { return (int)Math.Ceiling(Dancer.CanvasH * unit); } }

        void ApplySize(bool keepFeet)
        {
            float fx = winX + Dancer.CenterX * unit, fy = winY + Dancer.FloorY * unit;
            unit = (float)Math.Round(Settings.Sizes[S.Size] * DpiScale());
            if (keepFeet)
            {
                winX = (int)Math.Round(fx - Dancer.CenterX * unit);
                winY = (int)Math.Round(fy - Dancer.FloorY * unit);
            }
        }

        void PlaceInitially()
        {
            if (S.X != int.MinValue && S.Y != int.MinValue)
            {
                var feet = new Point(S.X, S.Y);
                foreach (var sc in Screen.AllScreens)
                    if (sc.Bounds.Contains(feet))
                    {
                        winX = (int)Math.Round(S.X - Dancer.CenterX * unit);
                        winY = (int)Math.Round(S.Y - Dancer.FloorY * unit);
                        return;
                    }
            }
            var wa = Screen.PrimaryScreen.WorkingArea;
            winX = wa.Right - WinW - (int)(6 * unit);
            winY = wa.Bottom - (int)Math.Round(Dancer.FloorY * unit) - 2;
        }

        void SavePosition()
        {
            S.X = (int)Math.Round(winX + Dancer.CenterX * unit);
            S.Y = (int)Math.Round(winY + Dancer.FloorY * unit);
            S.Save();
        }

        /// <summary>How far Clawd may hop from home in hard mode: along the screen, never off it.</summary>
        void UpdateTravelRange()
        {
            float feetX = winX + Dancer.CenterX * unit;
            var wa = Screen.FromPoint(new Point((int)feetX, winY + (int)(Dancer.FloorY * unit) - 4)).WorkingArea;
            dancer.TravelMin = Math.Max(-70, (wa.Left - feetX) / unit + 10);
            dancer.TravelMax = Math.Min(70, (wa.Right - feetX) / unit - 10);
        }

        int TravelPx { get { return (int)Math.Round(dancer.Travel * unit); } }

        // ================= frame loop =================

        void Tick()
        {
            double now = Now;
            var st = analyzer.Snapshot();
            UpdateTravelRange();
            dancer.Update(now, st);
            if (!hidden) Render();

            UpdateHitTest();

            int want = dancer.IsBusy || mouseDown ? 16 : dancer.IsSleeping ? 66 : 33;
            if (timer.Interval != want) timer.Interval = want;

            if (now - lastTopmost > 2)
            {
                lastTopmost = now;
                if (!hidden) Native.SetWindowPos(Handle, Native.HWND_TOPMOST, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
            }
            if (now - lastTrayText > 1 && tray != null)
            {
                lastTrayText = now;
                string t = "Music Claude \u2013 " + StatusText(st);
                tray.Text = t.Length > 63 ? t.Substring(0, 63) : t;
            }
        }

        string StatusText(MusicState st)
        {
            if (audio.Demo) return "Demo-Modus";
            if (audio.Error != null) return "Kein Ton: " + audio.Error;
            if (!st.Playing) return dancer.IsSleeping ? "schläft" : dancer.IsWorking ? "arbeitet am Laptop" : "wartet auf Musik";
            if (st.Period > 0 && st.Confidence > .2) return Math.Round(st.Bpm) + " BPM, " + dancer.Status;
            return "hört zu \u266A";
        }

        void EnsureSurface(int w, int h)
        {
            if (surface != null && w == surfW && h == surfH) return;
            FreeSurface();
            var bmi = new Native.BITMAPINFOHEADER();
            bmi.biSize = 40; bmi.biWidth = w; bmi.biHeight = -h; bmi.biPlanes = 1; bmi.biBitCount = 32;
            IntPtr screen = Native.GetDC(IntPtr.Zero);
            memDC = Native.CreateCompatibleDC(screen);
            Native.ReleaseDC(IntPtr.Zero, screen);
            IntPtr bits;
            dib = Native.CreateDIBSection(memDC, ref bmi, 0, out bits, IntPtr.Zero, 0);
            oldBmp = Native.SelectObject(memDC, dib);
            surface = new Bitmap(w, h, w * 4, PixelFormat.Format32bppPArgb, bits);
            surfW = w; surfH = h;
        }

        void FreeSurface()
        {
            if (surface != null) { surface.Dispose(); surface = null; }
            if (memDC != IntPtr.Zero)
            {
                Native.SelectObject(memDC, oldBmp);
                Native.DeleteDC(memDC);
                memDC = IntPtr.Zero;
            }
            if (dib != IntPtr.Zero) { Native.DeleteObject(dib); dib = IntPtr.Zero; }
        }

        void Render()
        {
            if (!IsHandleCreated) return;
            int w = WinW, h = WinH;
            EnsureSurface(w, h);
            using (var g = Graphics.FromImage(surface))
            {
                g.Clear(Color.Transparent);
                dancer.Draw(g, 0, 0, unit, Now);
            }
            var dst = new Native.POINT(winX + TravelPx, winY);
            var size = new Native.SIZE(w, h);
            var src = new Native.POINT(0, 0);
            var blend = new Native.BLENDFUNCTION { BlendOp = Native.AC_SRC_OVER, SourceConstantAlpha = 255, AlphaFormat = Native.AC_SRC_ALPHA };
            Native.UpdateLayeredWindow(Handle, IntPtr.Zero, ref dst, ref size, memDC, ref src, 0, ref blend, Native.ULW_ALPHA);
        }

        // ================= mouse =================

        void OnDown(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Right) { ShowMenu(Cursor.Position); return; }
            if (e.Button != MouseButtons.Left) return;
            mouseDown = true; dragging = false;
            if (dancer.Travel != 0) { winX += TravelPx; dancer.ResetTravel(); }   // where he is now becomes home
            downPt = Cursor.Position; downWinX = winX; downWinY = winY;
            Capture = true;
        }

        void OnMove(object sender, MouseEventArgs e)
        {
            if (!mouseDown) return;
            var p = Cursor.Position;
            int dx = p.X - downPt.X, dy = p.Y - downPt.Y;
            if (!dragging && Math.Abs(dx) + Math.Abs(dy) > 5) dragging = true;
            if (dragging) { winX = downWinX + dx; winY = downWinY + dy; Render(); }
        }

        void OnUp(object sender, MouseEventArgs e)
        {
            if (!mouseDown) return;
            mouseDown = false; Capture = false;
            if (dragging) { dragging = false; SavePosition(); }
            else dancer.Poke(Now);
        }

        // ================= tray & menu =================

        void BuildTray()
        {
            using (var bmp = Sprite.Icon(32))
            {
                trayIconHandle = bmp.GetHicon();
                trayIcon = Icon.FromHandle(trayIconHandle);
            }
            menu = new ContextMenuStrip();
            menu.Opening += delegate { FillMenu(); };
            FillMenu();
            tray = new NotifyIcon { Icon = trayIcon, Text = "Music Claude", ContextMenuStrip = menu, Visible = true };
            tray.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) SetHidden(!hidden); };
        }

        void ShowMenu(Point p)
        {
            // NotifyIcon's own way of opening its menu brings it to the foreground first, so the menu
            // closes again when you click somewhere else (a no-activate window can't do that itself).
            try
            {
                var m = typeof(NotifyIcon).GetMethod("ShowContextMenu", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                if (m != null && tray != null) { m.Invoke(tray, null); return; }
            }
            catch { }
            menu.Show(p);
        }

        void FillMenu()
        {
            menu.Items.Clear();
            var head = new ToolStripMenuItem("\u266A Music Claude: " + StatusText(analyzer.Snapshot())) { Enabled = false };
            menu.Items.Add(head);
            menu.Items.Add(new ToolStripSeparator());

            var size = new ToolStripMenuItem("Größe");
            for (int i = 0; i < Settings.Sizes.Length; i++)
            {
                int idx = i;
                size.DropDownItems.Add(new ToolStripMenuItem(Settings.SizeNames[i], null, delegate
                {
                    S.Size = idx; ApplySize(true); S.Save(); SavePosition(); Render();
                }) { Checked = S.Size == i });
            }
            menu.Items.Add(size);

            var sens = new ToolStripMenuItem("Wie wild?");
            AddSens(sens, "Entspannt", .6);
            AddSens(sens, "Normal", 1);
            AddSens(sens, "Party", 1.6);
            AddSens(sens, "Komplett eskalieren", 2.6);
            menu.Items.Add(sens);

            menu.Items.Add(new ToolStripMenuItem("Effekte (Konfetti, Disco, Noten)", null, delegate
            {
                S.Effects = !S.Effects; dancer.Effects = S.Effects; S.Save();
            }) { Checked = S.Effects });

            menu.Items.Add(new ToolStripMenuItem("Bei harter Musik über den Bildschirm hüpfen", null, delegate
            {
                S.ScreenHop = !S.ScreenHop; dancer.ScreenHop = S.ScreenHop; S.Save();
            }) { Checked = S.ScreenHop, ToolTipText = "Hardtek, Hardstyle, Hard Techno: Clawd springt die Taskleiste entlang." });

            menu.Items.Add(new ToolStripMenuItem("Klicks durchlassen", null, delegate
            {
                S.ClickThrough = !S.ClickThrough; S.Save(); ApplyClickThrough();
            }) { Checked = S.ClickThrough, ToolTipText = "Clawd ignoriert die Maus. Einstellungen dann über das Tray-Symbol." });

            menu.Items.Add(new ToolStripMenuItem("Demo-Modus (ohne Musik testen)", null, delegate
            {
                audio.Demo = !audio.Demo;
            }) { Checked = audio.Demo });

            menu.Items.Add(new ToolStripMenuItem("Mit Windows starten", null, delegate
            {
                Settings.Autostart = !Settings.Autostart;
            }) { Checked = Settings.Autostart });

            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(new ToolStripMenuItem(hidden ? "Clawd zeigen" : "Clawd verstecken", null, delegate { SetHidden(!hidden); }));
            menu.Items.Add(new ToolStripMenuItem("Position zurücksetzen", null, delegate
            {
                S.X = S.Y = int.MinValue; PlaceInitially(); SavePosition(); SetHidden(false); Render();
            }));
            menu.Items.Add(new ToolStripMenuItem("Beenden", null, delegate { Quit(); }));
        }

        void AddSens(ToolStripMenuItem parent, string name, double v)
        {
            parent.DropDownItems.Add(new ToolStripMenuItem(name, null, delegate
            {
                S.Sensitivity = v; analyzer.Sensitivity = v; S.Save();
            }) { Checked = Math.Abs(S.Sensitivity - v) < .01 });
        }

        void ApplyClickThrough()
        {
            SetPassThrough(S.ClickThrough);
        }

        /// <summary>
        /// Only Clawd himself catches the mouse. Disco beams, confetti and bubbles let clicks through
        /// to the windows behind them, so he never gets in the way.
        /// </summary>
        void UpdateHitTest()
        {
            if (S.ClickThrough || hidden) { SetPassThrough(true); return; }
            if (mouseDown || dragging) { SetPassThrough(false); return; }
            var pose = dancer.CurrentPose;
            float fx = winX + TravelPx + (Dancer.CenterX + pose.X) * unit, fy = winY + (Dancer.FloorY + pose.Y) * unit;
            var body = RectangleF.FromLTRB(fx - 9 * unit, fy - 13 * unit, fx + 9 * unit, fy + 1.5f * unit);
            SetPassThrough(!body.Contains(Cursor.Position));
        }

        void SetPassThrough(bool on)
        {
            if (!IsHandleCreated || on == passThrough) return;
            passThrough = on;
            int ex = Native.GetWindowLong(Handle, Native.GWL_EXSTYLE);
            ex = on ? ex | Native.WS_EX_TRANSPARENT : ex & ~Native.WS_EX_TRANSPARENT;
            Native.SetWindowLong(Handle, Native.GWL_EXSTYLE, ex);
        }

        void SetHidden(bool h)
        {
            hidden = h;
            Native.ShowWindow(Handle, h ? 0 /* SW_HIDE */ : 4 /* SW_SHOWNOACTIVATE */);
            if (!h) Render();
        }

        void Quit()
        {
            timer.Stop();
            audio.Dispose();
            if (tray != null) { tray.Visible = false; tray.Dispose(); }
            if (trayIcon != null) trayIcon.Dispose();
            if (trayIconHandle != IntPtr.Zero) Native.DestroyIcon(trayIconHandle);
            FreeSurface();
            Application.Exit();
        }
    }
}
