using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace MusicClaude
{
    public enum Eyes { Open, Closed, Happy, Wide, Hard }

    /// <summary>Everything that changes how Clawd looks in one frame. Units are sprite pixels, y grows downwards.</summary>
    public struct Pose
    {
        public float X, Y;        // whole-body offset (Y < 0 = in the air)
        public float BodyY;       // knee bend: body goes down, legs get shorter (0..1.3)
        public float Rot;         // degrees, around the middle of the body
        public float SX, SY;      // squash and stretch around the feet
        public float Spin;        // 0..1 = one full turn around the vertical axis
        public float ArmL, ArmR;  // -0.5 low, 0 rest, 1 straight up
        public float LegL, LegR;  // lift of the left / right leg pair (0..1)
        public float Spread;      // outer legs move outwards (0..1)
        public float EyeDX;       // look left / right
        public Eyes Eyes;
        public bool Shades;

        public static Pose Rest
        {
            get { var p = new Pose(); p.SX = 1; p.SY = 1; return p; }
        }

        public static Pose Lerp(Pose a, Pose b, float t)
        {
            var p = new Pose();
            p.X = L(a.X, b.X, t); p.Y = L(a.Y, b.Y, t); p.BodyY = L(a.BodyY, b.BodyY, t);
            p.Rot = L(a.Rot, b.Rot, t); p.SX = L(a.SX, b.SX, t); p.SY = L(a.SY, b.SY, t);
            p.Spin = t < .5f ? a.Spin : b.Spin;
            p.ArmL = L(a.ArmL, b.ArmL, t); p.ArmR = L(a.ArmR, b.ArmR, t);
            p.LegL = L(a.LegL, b.LegL, t); p.LegR = L(a.LegR, b.LegR, t);
            p.Spread = L(a.Spread, b.Spread, t); p.EyeDX = L(a.EyeDX, b.EyeDX, t);
            p.Eyes = t < .5f ? a.Eyes : b.Eyes;
            p.Shades = t < .5f ? a.Shades : b.Shades;
            return p;
        }

        static float L(float a, float b, float t) { return a + (b - a) * t; }
    }

    /// <summary>
    /// Draws Clawd from rectangles, so every limb can move on its own.
    /// Layout (sprite pixels, origin = ground between the feet):
    /// body 12 x 7, two eyes 1 x 2, arms 2 x 2 on the sides, four legs 1 x 2.
    /// </summary>
    public static class Sprite
    {
        public static readonly Color Body = Color.FromArgb(222, 136, 109);   // #DE886D
        public static readonly Color Eye = Color.FromArgb(20, 20, 20);

        static readonly float[] LegXs = { -5, -3, 2, 4 };

        public static void DrawClawd(Graphics g, float u, float footX, float footY, Pose p)
        {
            var saved = g.Save();
            g.SmoothingMode = SmoothingMode.None;
            g.PixelOffsetMode = PixelOffsetMode.Half;

            float tx = footX + p.X * u, ty = footY + p.Y * u;
            bool plain = p.Rot == 0 && p.SX == 1 && p.SY == 1 && p.Spin == 0;
            if (plain) { tx = (float)Math.Round(tx); ty = (float)Math.Round(ty); }
            g.TranslateTransform(tx, ty);
            if (p.Rot != 0)
            {
                g.TranslateTransform(0, -5 * u);
                g.RotateTransform(p.Rot);
                g.TranslateTransform(0, 5 * u);
            }
            float spinX = (float)Math.Cos(p.Spin * Math.PI * 2);
            if (Math.Abs(spinX) < .12f) spinX = spinX < 0 ? -.12f : .12f;
            float sx = (p.SX == 0 ? 1 : p.SX) * spinX, sy = p.SY == 0 ? 1 : p.SY;
            g.ScaleTransform(sx, sy);

            // a slightly darker body while Clawd shows its side during a spin
            Color body = Body;
            if (Math.Abs(spinX) < .6f)
            {
                float k = .75f + .25f * Math.Abs(spinX) / .6f;
                body = Color.FromArgb((int)(Body.R * k), (int)(Body.G * k), (int)(Body.B * k));
            }

            float by = Clamp(p.BodyY, -0.5f, 1.4f);
            using (var b = new SolidBrush(body))
            {
                // legs
                for (int i = 0; i < 4; i++)
                {
                    float lx = LegXs[i];
                    if (i == 0) lx -= p.Spread; else if (i == 3) lx += p.Spread;
                    float lift = Clamp(i < 2 ? p.LegL : p.LegR, 0, 1.2f);
                    float top = -2 + by, bottom = -lift;
                    if (bottom - top < .4f) bottom = top + .4f;
                    Fill(g, b, u, lx, top, 1, bottom - top);
                }
                // body
                Fill(g, b, u, -6, -9 + by, 12, 7);
                // arms
                DrawArm(g, b, u, -8, p.ArmL, by);
                DrawArm(g, b, u, 6, p.ArmR, by);
            }

            using (var e = new SolidBrush(Eye))
            {
                if (p.Shades) DrawShades(g, e, u, by);
                else
                {
                    float dx = Clamp(p.EyeDX, -1, 1);
                    DrawEye(g, e, u, -4 + dx, by, p.Eyes, true);
                    DrawEye(g, e, u, 3 + dx, by, p.Eyes, false);
                }
            }
            g.Restore(saved);
        }

        static void DrawArm(Graphics g, Brush b, float u, float x, float a, float by)
        {
            float top, bottom;
            if (a >= 0) { a = Math.Min(a, 1.2f); top = -6 - 3.5f * a; bottom = -4 - 2f * a; }
            else { a = Math.Max(a, -1); top = -6 - a; bottom = -4 - a; }
            Fill(g, b, u, x, top + by, 2, bottom - top);
        }

        static void DrawEye(Graphics g, Brush b, float u, float x, float by, Eyes kind, bool left)
        {
            switch (kind)
            {
                case Eyes.Hard: // > <  (pointing at each other)
                {
                    float outer = left ? x - .3f : x + .7f, inner = left ? x + .4f : x;
                    Fill(g, b, u, outer, -7.3f + by, .6f, .7f);
                    Fill(g, b, u, inner, -6.6f + by, .6f, .7f);
                    Fill(g, b, u, outer, -5.9f + by, .6f, .7f);
                    break;
                }
                case Eyes.Closed:
                    Fill(g, b, u, x - .25f, -5.5f + by, 1.5f, .5f);
                    break;
                case Eyes.Happy: // a little ^
                    Fill(g, b, u, x - .5f, -6f + by, .5f, .6f);
                    Fill(g, b, u, x, -6.6f + by, 1, .6f);
                    Fill(g, b, u, x + 1, -6f + by, .5f, .6f);
                    break;
                case Eyes.Wide:
                    Fill(g, b, u, x - .25f, -7.5f + by, 1.5f, 2.5f);
                    break;
                default:
                    Fill(g, b, u, x, -7 + by, 1, 2);
                    break;
            }
        }

        static void DrawShades(Graphics g, Brush b, float u, float by)
        {
            Fill(g, b, u, -5.5f, -7.5f + by, 11, .7f);      // frame
            Fill(g, b, u, -5.5f, -7.5f + by, 4.5f, 2.5f);   // left lens
            Fill(g, b, u, 1f, -7.5f + by, 4.5f, 2.5f);      // right lens
            using (var w = new SolidBrush(Color.FromArgb(230, 255, 255, 255)))
            {
                Fill(g, w, u, -4.8f, -7f + by, .8f, .6f);
                Fill(g, w, u, 1.7f, -7f + by, .8f, .6f);
            }
        }

        static void Fill(Graphics g, Brush b, float u, float x, float y, float w, float h)
        {
            g.FillRectangle(b, x * u, y * u, w * u, h * u);
        }

        static float Clamp(float v, float lo, float hi) { return v < lo ? lo : v > hi ? hi : v; }

        /// <summary>A plain Clawd for icons.</summary>
        public static Bitmap Icon(int size)
        {
            var bmp = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                float u = size / 16f;
                DrawClawd(g, u, size / 2f, size / 2f + 4.5f * u, Pose.Rest);
            }
            return bmp;
        }
    }
}
