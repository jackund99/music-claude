using System;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace MusicClaude
{
    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            bool created;
            using (var single = new Mutex(true, "MusicClaude.SingleInstance", out created))
            {
                if (!created) return; // already dancing
                Native.EnableDpiAwareness();
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                Application.ThreadException += (s, e) => Log(e.Exception);
                AppDomain.CurrentDomain.UnhandledException += (s, e) => Log(e.ExceptionObject as Exception);

                var w = new PetWindow();
                w.Start(Array.IndexOf(args, "--demo") >= 0);
                Application.Run();
                GC.KeepAlive(single);
            }
        }

        static void Log(Exception ex)
        {
            try
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MusicClaude");
                Directory.CreateDirectory(dir);
                File.AppendAllText(Path.Combine(dir, "error.log"), DateTime.Now.ToString("s") + "  " + ex + Environment.NewLine);
            }
            catch { }
        }
    }
}
