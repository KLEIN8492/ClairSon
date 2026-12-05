// ClairSon.exe — la même application que la version PowerShell, en un seul fichier à double-cliquer.
// Premier lancement (depuis Téléchargements, une clé USB…) : s'installe dans %APPDATA%\ClairSon\programme
// (aucun droit administrateur), vérifie le traitement du son, crée les raccourcis, puis démarre.
//   ClairSon.exe              ouvre ClairSon (ou l'installe)
//   ClairSon.exe /reduit      démarre réduit près de l'horloge (ouverture de session)
//   ClairSon.exe /maj         mise à jour en un double-clic
//   ClairSon.exe /verifier    tests sans matériel audio ; code de sortie 0 = OK
//   ClairSon.exe /desinstaller
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace ClairSon
{
    public static class ExeMain
    {
        public const string ExeManifestUrl = "https://github.com/KLEIN8492/ClairSon/releases/latest/download/manifest-exe.txt";

        [DllImport("shcore.dll")] static extern int SetProcessDpiAwareness(int value);
        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool DeleteFile(string path);

        static string InstallDir { get { return Path.Combine(Program.DefaultDataDir(), "programme"); } }

        static string EmbeddedVersion()
        {
            Version v = Assembly.GetExecutingAssembly().GetName().Version;
            return v.Major + "." + v.Minor + "." + Math.Max(0, v.Build);
        }

        static bool SameDir(string a, string b)
        {
            return string.Equals(Path.GetFullPath(a).TrimEnd('\\', '/'), Path.GetFullPath(b).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);
        }

        [STAThread]
        public static int Main(string[] args)
        {
            string a = args.Length > 0 ? args[0].Trim().ToLowerInvariant() : "";
            string self = Path.GetFullPath(Application.ExecutablePath);
            string selfDir = Path.GetDirectoryName(self);

            if (a == "/verifier")
            {
                try { return Program.Verify(selfDir, delegate(string l) { Console.Out.WriteLine(l); }); }
                catch (Exception ex) { Console.Error.WriteLine(ex.ToString()); return 3; }
            }

            try { SetProcessDpiAwareness(1); } catch { try { SetProcessDPIAware(); } catch { } }
            string appDir = InstallDir;
            Shortcuts.ExePath = Path.Combine(appDir, "ClairSon.exe");

            try
            {
                if (a == "/maj-lancer" && args.Length > 1)
                {
                    appDir = args[1];
                    Shortcuts.ExePath = Path.Combine(appDir, "ClairSon.exe");
                    return UpdateForm.RunUpdate(appDir);
                }
                if (!SameDir(selfDir, appDir)) return Install(self, appDir);
                if (a == "/maj")
                {
                    // l'exe installé va être remplacé : la mise à jour tourne depuis une copie
                    string runner = Path.Combine(appDir, "cache", "ClairSon-maj.exe");
                    Directory.CreateDirectory(Path.GetDirectoryName(runner));
                    File.Copy(self, runner, true);
                    Process.Start(new ProcessStartInfo(runner, "/maj-lancer \"" + appDir + "\"") { UseShellExecute = false, WorkingDirectory = appDir });
                    return 0;
                }
                if (a == "/desinstaller") return Uninstall();

                WriteVersion(appDir);
                return Program.Run(appDir, Program.DefaultDataDir(), a == "/reduit");
            }
            catch (Exception ex)
            {
                Program.LogError(Program.DefaultDataDir(), "ClairSon.exe " + a, ex);
                MessageBox.Show("ClairSon n'a pas pu démarrer :\n\n" + ex.Message, "ClairSon", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
        }

        static void WriteVersion(string appDir)
        {
            string p = Path.Combine(appDir, "VERSION");
            string v = EmbeddedVersion();
            try { if (!File.Exists(p) || File.ReadAllText(p).Trim() != v) File.WriteAllText(p, v + "\r\n", Encoding.ASCII); } catch { }
        }

        /// <summary>Retire la marque « venu d'Internet » : sinon Windows redemanderait confirmation à chaque démarrage.</summary>
        static void Unmark(string file)
        {
            try { DeleteFile(file + ":Zone.Identifier"); } catch { }
        }

        static int Install(string self, string appDir)
        {
            bool created;
            using (Mutex m = new Mutex(true, "Local\\ClairSon-Installation", out created))
            {
                if (!created) return 0;   // double-clic répété : une installation est déjà en cours
                try { Application.EnableVisualStyles(); } catch { }
                InstallForm f = new InstallForm(self, appDir);
                Application.Run(f);
                if (f.Error != null)
                {
                    MessageBox.Show("L'installation de ClairSon a échoué :\n\n" + f.Error + "\n\nRien d'autre n'a été modifié.", "ClairSon", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return 1;
                }
                Process.Start(new ProcessStartInfo(Path.Combine(appDir, "ClairSon.exe")) { UseShellExecute = false, WorkingDirectory = appDir });
                return 0;
            }
        }

        /// <summary>Étapes de l'installation (fil de travail ; report = texte affiché).</summary>
        internal static void DoInstall(string self, string appDir, Action<string> report)
        {
            WindowsUpdateHost host = new WindowsUpdateHost();
            report("Fermeture de ClairSon s'il est ouvert…");
            if (!host.RequestAppQuit()) throw new Exception("ClairSon est ouvert et ne s'est pas fermé. Quittez-le (clic droit sur l'icône près de l'horloge > Quitter) puis recommencez.");

            report("Copie de ClairSon…");
            bool first = !File.Exists(Path.Combine(appDir, "VERSION"));
            Directory.CreateDirectory(appDir);
            string target = Path.Combine(appDir, "ClairSon.exe");
            File.Copy(self, target, true);
            Unmark(target);
            WriteVersion(appDir);
            string src = Path.Combine(appDir, Updater.SourceFile);
            if (!File.Exists(src))
                File.WriteAllText(src, "# ClairSon.exe — adresse du manifeste de mise à jour (une ligne, sans # au début).\r\n" + ExeManifestUrl + "\r\n", new UTF8Encoding(true));

            report("Vérification du traitement du son (quelques secondes, aucun son n'est joué)…");
            StringBuilder fails = new StringBuilder();
            int code = Program.Verify(appDir, delegate(string l) { if (l.IndexOf("ÉCHEC", StringComparison.Ordinal) >= 0 && fails.Length < 500) fails.AppendLine(l); });
            if (code != 0) throw new Exception("les tests de ClairSon ont échoué sur ce PC.\n" + fails);

            report("Création des raccourcis…");
            Shortcuts.CreateDesktop(appDir);
            if (first || Shortcuts.AutoStartEnabled) Shortcuts.SetAutoStart(appDir, true);
        }

        static int Uninstall()
        {
            if (MessageBox.Show("Désinstaller ClairSon ?\n\nClairSon sera fermé et ses raccourcis (Bureau, démarrage automatique) supprimés.",
                    "ClairSon", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return 0;
            new WindowsUpdateHost().RequestAppQuit();
            Shortcuts.RemoveAll();
            MessageBox.Show("ClairSon est désinstallé.\n\nVos réglages et le programme restent dans le dossier qui va s'ouvrir : vous pouvez le supprimer.",
                "ClairSon", MessageBoxButtons.OK, MessageBoxIcon.Information);
            try { Process.Start("explorer.exe", "\"" + Path.GetDirectoryName(Program.DefaultDataDir()) + "\""); } catch { }
            return 0;
        }
    }

    /// <summary>Petite fenêtre pendant l'installation de ClairSon.exe.</summary>
    sealed class InstallForm : Form
    {
        readonly Label msg;
        readonly string self, appDir;
        public string Error;

        public InstallForm(string self, string appDir)
        {
            this.self = self; this.appDir = appDir;
            float s;
            using (Graphics g = CreateGraphics()) s = g.DpiX / 96f;
            Text = "Installation de ClairSon";
            Font = Theme.Ui; BackColor = Theme.Back; ForeColor = Theme.Text;
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; MinimizeBox = false; ControlBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            try { Icon = IconArt.Make(Color.FromArgb(AppStateText.Argb(AppState.Active)), 32); } catch { }
            ClientSize = new Size((int)(520 * s), (int)(130 * s));
            msg = new Label(); msg.SetBounds((int)(16 * s), (int)(16 * s), (int)(488 * s), (int)(66 * s));
            msg.Text = "Préparation…"; msg.AccessibleName = "Progression de l'installation";
            ProgressBar bar = new ProgressBar(); bar.SetBounds((int)(16 * s), (int)(92 * s), (int)(488 * s), (int)(18 * s)); bar.Style = ProgressBarStyle.Marquee;
            Controls.AddRange(new Control[] { msg, bar });
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Thread t = new Thread(delegate()
            {
                try { ExeMain.DoInstall(self, appDir, delegate(string text) { try { BeginInvoke((MethodInvoker)delegate { msg.Text = text; }); } catch { } }); }
                catch (Exception ex) { Error = ex.Message; Program.LogError(Program.DefaultDataDir(), "installation de ClairSon.exe", ex); }
                try { BeginInvoke((MethodInvoker)delegate { Close(); }); } catch { }
            });
            t.IsBackground = true;
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
        }
    }
}
