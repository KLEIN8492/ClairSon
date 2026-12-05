// ClairSon — point d'entrée : une seule instance, démarrage réduit, journal d'erreur (F43, F44, F47).
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace ClairSon
{
    public static class Program
    {
        public const string InstanceName = "Local\\ClairSon-Instance";
        public const string ShowEventName = "Local\\ClairSon-Afficher";
        public const string QuitEventName = "Local\\ClairSon-Quitter";
        public static string Version = "0.0.0";

        [DllImport("kernel32.dll")] static extern IntPtr GetConsoleWindow();
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);

        /// <summary>Filet de sécurité : cache la console si PowerShell a été lancé autrement que par les raccourcis.</summary>
        public static void HideConsole()
        {
            try { IntPtr h = GetConsoleWindow(); if (h != IntPtr.Zero) ShowWindow(h, 0); } catch { }
        }

        /// <summary>Supprime les anciennes versions compilées du cache (celles encore chargées sont ignorées).</summary>
        public static void CleanCache(string cacheDir, string keep)
        {
            try
            {
                foreach (string f in Directory.GetFiles(cacheDir, "ClairSon-*.dll"))
                    if (!string.Equals(Path.GetFullPath(f), Path.GetFullPath(keep), StringComparison.OrdinalIgnoreCase))
                        try { File.Delete(f); } catch { }
            }
            catch { }
        }

        [DllImport("shcore.dll")] static extern int SetProcessDpiAwareness(int value);
        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

        public static string DefaultDataDir()
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ClairSon");
        }

        public static void LogError(string dataDir, string what, Exception ex)
        {
            try
            {
                string dir = Path.Combine(dataDir, "journaux");
                Directory.CreateDirectory(dir);
                File.AppendAllText(Path.Combine(dir, "erreurs.log"),
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + what + Environment.NewLine + ex + Environment.NewLine + Environment.NewLine, Encoding.UTF8);
            }
            catch { }
        }

        /// <summary>Lance l'application. Renvoie 0 si tout va bien.</summary>
        public static int Run(string appDir, string dataDir, bool minimized)
        {
            try { Version = File.ReadAllText(Path.Combine(appDir, "VERSION")).Trim(); } catch { }
            bool created;
            Mutex instance = new Mutex(true, InstanceName, out created);
            if (!created)
            {
                // F43 : un second lancement ramène la fenêtre existante
                try { using (EventWaitHandle ev = EventWaitHandle.OpenExisting(ShowEventName)) ev.Set(); } catch { }
                return 0;
            }
            try
            {
                try { SetProcessDpiAwareness(1); } catch { try { SetProcessDPIAware(); } catch { } }
                Directory.CreateDirectory(dataDir);
                try { Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false); } catch { }
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                Application.ThreadException += delegate(object s, ThreadExceptionEventArgs e) { LogError(dataDir, "erreur d'interface", e.Exception); };
                AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs e) { LogError(dataDir, "erreur fatale", e.ExceptionObject as Exception); };

                MainForm form = new MainForm(appDir, dataDir, minimized);
                EventWaitHandle showEv = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
                EventWaitHandle quitEv = new EventWaitHandle(false, EventResetMode.AutoReset, QuitEventName);
                Thread watcher = new Thread(delegate()
                {
                    WaitHandle[] hs = { showEv, quitEv };
                    while (true)
                    {
                        int i = WaitHandle.WaitAny(hs);
                        if (i == 0) form.BeginInvokeSafe(delegate { form.ShowMain(); });
                        else { form.BeginInvokeSafe(delegate { form.Quit(); }); break; }
                    }
                });
                watcher.IsBackground = true;
                watcher.Start();
                Application.Run(form);
                return 0;
            }
            catch (Exception ex)
            {
                LogError(dataDir, "démarrage impossible", ex);
                try { MessageBox.Show("ClairSon n'a pas pu démarrer :\n\n" + ex.Message + "\n\nDétails : " + Path.Combine(dataDir, "journaux", "erreurs.log"), "ClairSon", MessageBoxButtons.OK, MessageBoxIcon.Error); } catch { }
                return 1;
            }
            finally
            {
                try { instance.ReleaseMutex(); } catch { }
                instance.Dispose();
            }
        }

        /// <summary>Vérification à l'installation et avant une mise à jour : tests sans matériel audio.</summary>
        public static int Verify(string appDir, Action<string> log)
        {
            string scratch = Path.Combine(appDir, "cache", "tests");
            try
            {
                Directory.CreateDirectory(scratch);
                SelfTest.ScratchRoot = scratch;
                return SelfTest.RunAll(log, false) == 0 ? 0 : 2;
            }
            finally { try { Directory.Delete(scratch, true); } catch { } }
        }
    }
}
