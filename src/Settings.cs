using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace MusicClaude
{
    /// <summary>Tiny key=value settings file in %APPDATA%\MusicClaude\settings.ini.</summary>
    public sealed class Settings
    {
        public int Size = 1;              // index into Sizes
        public double Sensitivity = 1;    // 0.6 low, 1 normal, 1.6 high
        public bool Effects = true;
        public bool ClickThrough;
        public bool ScreenHop = true;     // hard mode: hop across the screen
        public int X = int.MinValue, Y = int.MinValue;

        public static readonly float[] Sizes = { 3, 5, 7, 9 };
        public static readonly string[] SizeNames = { "Klein", "Mittel", "Groß", "XXL" };

        static string Dir { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MusicClaude"); } }
        static string FilePath { get { return Path.Combine(Dir, "settings.ini"); } }

        public static Settings Load()
        {
            var s = new Settings();
            try
            {
                if (!File.Exists(FilePath)) return s;
                var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var line in File.ReadAllLines(FilePath))
                {
                    int i = line.IndexOf('=');
                    if (i > 0) d[line.Substring(0, i).Trim()] = line.Substring(i + 1).Trim();
                }
                s.Size = Math.Max(0, Math.Min(Sizes.Length - 1, Int(d, "size", s.Size)));
                s.Sensitivity = Math.Max(.3, Math.Min(3, Dbl(d, "sensitivity", s.Sensitivity)));
                s.Effects = Int(d, "effects", 1) != 0;
                s.ClickThrough = Int(d, "clickthrough", 0) != 0;
                s.ScreenHop = Int(d, "screenhop", 1) != 0;
                s.X = Int(d, "x", int.MinValue);
                s.Y = Int(d, "y", int.MinValue);
            }
            catch { }
            return s;
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Dir);
                File.WriteAllLines(FilePath, new[]
                {
                    "size=" + Size,
                    "sensitivity=" + Sensitivity.ToString(CultureInfo.InvariantCulture),
                    "effects=" + (Effects ? 1 : 0),
                    "clickthrough=" + (ClickThrough ? 1 : 0),
                    "screenhop=" + (ScreenHop ? 1 : 0),
                    "x=" + X,
                    "y=" + Y,
                });
            }
            catch { }
        }

        static int Int(Dictionary<string, string> d, string k, int def)
        {
            string v; int r;
            return d.TryGetValue(k, out v) && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out r) ? r : def;
        }

        static double Dbl(Dictionary<string, string> d, string k, double def)
        {
            string v; double r;
            return d.TryGetValue(k, out v) && double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out r) ? r : def;
        }

        // ---------- start with Windows (HKCU Run key) ----------
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

        public static bool Autostart
        {
            get
            {
                try
                {
                    using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey))
                        return k != null && k.GetValue("MusicClaude") != null;
                }
                catch { return false; }
            }
            set
            {
                try
                {
                    using (var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(RunKey))
                    {
                        if (value) k.SetValue("MusicClaude", "\"" + System.Windows.Forms.Application.ExecutablePath + "\"");
                        else k.DeleteValue("MusicClaude", false);
                    }
                }
                catch { }
            }
        }
    }
}
