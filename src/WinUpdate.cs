// ClairSon — mise à jour sous Windows : téléchargement par le proxy de l'entreprise, fenêtre de progression (F50, F51).
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace ClairSon
{
    public sealed class WindowsUpdateHost : IUpdateHost
    {
        public Action<string> OnReport;

        static WebClient Client()
        {
            try { ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12 | (SecurityProtocolType)12288; }   // TLS 1.2 et 1.3
            catch { ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; }
            WebClient wc = new WebClient();
            IWebProxy proxy = WebRequest.GetSystemWebProxy();
            proxy.Credentials = CredentialCache.DefaultCredentials;   // proxy d'entreprise avec authentification Windows
            wc.Proxy = proxy;
            wc.UseDefaultCredentials = true;
            wc.Encoding = Encoding.UTF8;
            wc.Headers[HttpRequestHeader.UserAgent] = "ClairSon-MiseAJour";
            wc.Headers[HttpRequestHeader.CacheControl] = "no-cache";
            return wc;
        }

        public string Fetch(string url)
        {
            using (WebClient wc = Client()) return wc.DownloadString(url);
        }

        public void Download(string url, string destFile)
        {
            using (WebClient wc = Client()) wc.DownloadFile(url, destFile);
        }

        public bool VerifyStaging(string stagingDir, out string error)
        {
            error = null;
            ProcessStartInfo si;
            if (Shortcuts.ExePath != null)
                si = new ProcessStartInfo(Path.Combine(stagingDir, "ClairSon.exe"), "/verifier");
            else
                si = PsVerify(stagingDir);
            si.UseShellExecute = false; si.CreateNoWindow = true;
            si.RedirectStandardOutput = true; si.RedirectStandardError = true;
            si.WorkingDirectory = stagingDir;
            using (Process p = Process.Start(si))
            {
                // lecture asynchrone de stderr : évite un blocage si les deux tampons se remplissent
                System.Text.StringBuilder errBuf = new System.Text.StringBuilder();
                p.ErrorDataReceived += delegate(object s, DataReceivedEventArgs e) { if (e.Data != null) lock (errBuf) errBuf.AppendLine(e.Data); };
                p.BeginErrorReadLine();
                string outText = p.StandardOutput.ReadToEnd();
                if (!p.WaitForExit(180000)) { try { p.Kill(); } catch { } error = "la vérification ne s'est pas terminée."; return false; }
                p.WaitForExit();
                string errText; lock (errBuf) errText = errBuf.ToString();
                if (p.ExitCode != 0)
                {
                    string all = (errText + "\n" + outText).Trim();
                    error = all.Length > 600 ? all.Substring(0, 600) + "…" : all;
                    return false;
                }
            }
            return true;
        }

        static ProcessStartInfo PsVerify(string stagingDir)
        {
            string ps = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), @"WindowsPowerShell\v1.0\powershell.exe");
            return new ProcessStartInfo(ps,
                "-NoProfile -NonInteractive -ExecutionPolicy RemoteSigned -File \"" + Path.Combine(stagingDir, "ClairSon.ps1") + "\" -Verifier");
        }

        static bool InstanceRunning()
        {
            Mutex m;
            if (!Mutex.TryOpenExisting(Program.InstanceName, out m)) return false;
            m.Dispose();
            return true;
        }

        public bool RequestAppQuit()
        {
            if (!InstanceRunning()) return true;
            try { using (EventWaitHandle ev = EventWaitHandle.OpenExisting(Program.QuitEventName)) ev.Set(); }
            catch { return false; }
            for (int i = 0; i < 100; i++)
            {
                Thread.Sleep(200);
                if (!InstanceRunning()) { Thread.Sleep(500); return true; }
            }
            return false;
        }

        public bool LaunchApp(string appDir)
        {
            string exe, args;
            Shortcuts.Command(appDir, "ClairSon.ps1", "", out exe, out args);
            ProcessStartInfo si = new ProcessStartInfo(exe, args);
            si.UseShellExecute = false; si.CreateNoWindow = true; si.WorkingDirectory = appDir;
            Process p;
            try { p = Process.Start(si); } catch { return false; }
            for (int i = 0; i < 150; i++)
            {
                Thread.Sleep(200);
                if (InstanceRunning()) return true;
            }
            // version exe bloquée : on l'arrête pour libérer le fichier avant de remettre l'ancienne version
            if (Shortcuts.ExePath != null) try { if (p != null && !p.HasExited) { p.Kill(); p.WaitForExit(5000); } } catch { }
            return false;
        }

        public void Report(string message) { if (OnReport != null) OnReport(message); }
    }

    /// <summary>Petite fenêtre de mise à jour (jamais de console).</summary>
    public sealed class UpdateForm : Form
    {
        readonly Label msg;
        readonly ProgressBar bar;
        readonly Button close;
        readonly string appDir;

        public UpdateForm(string appDir)
        {
            this.appDir = appDir;
            float s;
            using (Graphics g = CreateGraphics()) s = g.DpiX / 96f;
            Text = "Mise à jour de ClairSon";
            Font = Theme.Ui; BackColor = Theme.Back; ForeColor = Theme.Text;
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size((int)(560 * s), (int)(210 * s));
            msg = new Label(); msg.SetBounds((int)(16 * s), (int)(16 * s), (int)(528 * s), (int)(110 * s));
            msg.Text = "Préparation…"; msg.AccessibleName = "Progression de la mise à jour";
            bar = new ProgressBar(); bar.SetBounds((int)(16 * s), (int)(132 * s), (int)(528 * s), (int)(18 * s)); bar.Style = ProgressBarStyle.Marquee;
            close = new Button(); close.Text = "Fermer"; Theme.Style(close); close.SetBounds((int)(424 * s), (int)(160 * s), (int)(120 * s), (int)(38 * s));
            close.Enabled = false; close.Click += delegate { Close(); };
            Controls.AddRange(new Control[] { msg, bar, close });
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Thread t = new Thread(Work);
            t.IsBackground = true;
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
        }

        void Say(string text) { try { BeginInvoke((MethodInvoker)delegate { msg.Text = text; }); } catch { } }

        void Work()
        {
            WindowsUpdateHost host = new WindowsUpdateHost();
            host.OnReport = Say;
            Updater u = new Updater(host);
            UpdateResult r;
            try { r = u.Run(appDir); }
            catch (Exception ex) { r = UpdateResult.Failed; Say("Erreur : " + ex.Message); }
            string text = u.Message ?? "";
            try
            {
                string log = Path.Combine(Program.DefaultDataDir(), "journaux", "mises-a-jour.log");
                Directory.CreateDirectory(Path.GetDirectoryName(log));
                File.AppendAllText(log, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + r + "  " + text + Environment.NewLine, Encoding.UTF8);
            }
            catch { }
            try
            {
                BeginInvoke((MethodInvoker)delegate
                {
                    msg.Text = text;
                    bar.Style = ProgressBarStyle.Continuous;
                    bar.Value = r == UpdateResult.Updated || r == UpdateResult.UpToDate ? 100 : 0;
                    close.Enabled = true;
                    close.Focus();
                    if (r == UpdateResult.Failed || r == UpdateResult.RolledBack) msg.ForeColor = Theme.Warn;
                });
            }
            catch { }
        }

        public static int RunUpdate(string appDir)
        {
            try { Application.EnableVisualStyles(); } catch { }
            Application.Run(new UpdateForm(appDir));
            return 0;
        }
    }
}
