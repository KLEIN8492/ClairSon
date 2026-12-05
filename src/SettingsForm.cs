// ClairSon — paramètres et diagnostic copiable (F45, F46).
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace ClairSon
{
    public sealed class SettingsForm : Form
    {
        readonly AudioEngine engine;
        readonly AppSettings settings;
        readonly string appDir;
        readonly float S;
        CheckBox chkAuto, chkRestore, chkVeille, chkSys;
        NumericUpDown numDelay;
        TextBox diag;
        Label lblDuck;
        Button btnDuck;
        readonly Timer refresh = new Timer();

        int P(double v) { return (int)Math.Round(v * S); }

        public SettingsForm(Form owner, AudioEngine engine, AppSettings settings, string appDir, float scale)
        {
            this.engine = engine; this.settings = settings; this.appDir = appDir; S = scale;
            Text = "ClairSon — paramètres et diagnostic";
            Font = Theme.Ui; BackColor = Theme.Back; ForeColor = Theme.Text;
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.Sizable; MinimizeBox = false; ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            Rectangle wa = Screen.FromControl(owner).WorkingArea;
            ClientSize = new Size(Math.Min(P(860), wa.Width - 40), Math.Min(P(700), wa.Height - 60));
            MinimumSize = new Size(Math.Min(P(640), wa.Width), Math.Min(P(520), wa.Height));

            FlowLayoutPanel left = new FlowLayoutPanel();
            left.FlowDirection = FlowDirection.TopDown; left.WrapContents = false; left.AutoScroll = true;
            left.Dock = DockStyle.Fill; left.Padding = new Padding(P(14));
            left.BackColor = Theme.Back;
            Controls.Add(left);

            chkAuto = Check(left, "Démarrer ClairSon à l'ouverture de session (réduit, sans fenêtre)", Shortcuts.AutoStartEnabled);
            chkRestore = Check(left, "Larsen : remettre automatiquement les haut-parleurs du PC en sortie par défaut, puis reprendre", settings.AutoRestoreSpeakers);
            chkVeille = Check(left, "Veille automatique : couper l'envoi quand il n'y a plus de son (les prothèses repassent en mode normal)", settings.VeilleEnabled);
            FlowLayoutPanel delayRow = new FlowLayoutPanel();
            delayRow.AutoSize = true; delayRow.Margin = new Padding(P(28), 0, 0, P(4));
            Label dl = new Label(); dl.Text = "Délai avant la veille (secondes) :"; dl.AutoSize = true; dl.ForeColor = Theme.Text; dl.Margin = new Padding(0, P(6), P(8), 0);
            numDelay = new NumericUpDown();
            numDelay.Minimum = 1; numDelay.Maximum = 60; numDelay.DecimalPlaces = 0;
            numDelay.Value = (decimal)Db.Clamp(Math.Round(settings.VeilleDelay), 1, 60);
            numDelay.Width = P(80); numDelay.BackColor = Theme.Panel2; numDelay.ForeColor = Theme.Text;
            numDelay.AccessibleName = "Délai avant la veille, en secondes";
            delayRow.Controls.Add(dl); delayRow.Controls.Add(numDelay);
            left.Controls.Add(delayRow);
            Note(left, "À savoir : le tout début du son qui réveille les prothèses est perdu (reconnexion de 0,5 à 2 s). Pendant une conversation, un délai de 3 s peut être court : 10 à 20 s évitent les coupures entre les phrases.");
            chkSys = Check(left, "Sons de Windows (bips, notifications) dans les prothèses", settings.SystemSoundsToAids);
            Note(left, "Sur « non », l'envoi est coupé pendant chaque son de Windows (voix comprise) puis reprend 0,15 s après. Les sons joués par Teams, Outlook ou le navigateur passent toujours.");

            Heading(left, "Réduction des autres sons pendant un appel");
            lblDuck = new Label(); lblDuck.AutoSize = true; lblDuck.MaximumSize = new Size(P(780), 0); lblDuck.ForeColor = Theme.Text;
            left.Controls.Add(lblDuck);
            btnDuck = new Button(); btnDuck.Text = "Ne plus réduire les autres sons (réglage Windows de l'utilisateur)"; Theme.Style(btnDuck);
            btnDuck.AutoSize = true; btnDuck.Padding = new Padding(P(6), P(3), P(6), P(3));
            btnDuck.Click += delegate
            {
                if (WinInfo.DisableDucking()) MessageBox.Show(this, "C'est fait : Windows ne réduira plus les autres sons pendant les appels. Aucun volume n'a été modifié.", "ClairSon");
                UpdateDuck();
            };
            left.Controls.Add(btnDuck);
            UpdateDuck();

            Heading(left, "Rappel du montage");
            Note(left, "1. Sortie par défaut de Windows : les haut-parleurs du PC, son coupé.\n2. Teams : micro et haut-parleur DU PC (sinon les prothèses passent en « mains libres »).\n3. ClairSon capte la sortie par défaut et envoie le son corrigé à la sortie STÉRÉO des prothèses.\n4. Ne mettez jamais les prothèses en sortie par défaut : ce serait un larsen (ClairSon l'empêche).");

            Heading(left, "Diagnostic");
            diag = new TextBox();
            diag.Multiline = true; diag.ReadOnly = true; diag.ScrollBars = ScrollBars.Vertical;
            diag.BackColor = Theme.Panel; diag.ForeColor = Theme.Text; diag.Font = new Font("Consolas", 11f);
            diag.Size = new Size(P(780), P(260));
            diag.AccessibleName = "Diagnostic";
            left.Controls.Add(diag);
            FlowLayoutPanel btns = new FlowLayoutPanel(); btns.AutoSize = true;
            Button copy = new Button(); copy.Text = "Copier le diagnostic"; Theme.Style(copy); copy.AutoSize = true;
            copy.Click += delegate { try { Clipboard.SetText(DiagText()); copy.Text = "Copié ✓"; } catch { } };
            Button log = new Button(); log.Text = "Ouvrir le journal des coupures"; Theme.Style(log); log.AutoSize = true;
            log.Click += delegate
            {
                string p = engine.CutLogPath;
                if (File.Exists(p)) Process.Start("notepad.exe", "\"" + p + "\"");
                else MessageBox.Show(this, "Aucune coupure n'a encore été enregistrée.", "ClairSon");
            };
            Button close = new Button(); close.Text = "Fermer"; Theme.Style(close); close.AutoSize = true;
            close.Click += delegate { Close(); };
            btns.Controls.Add(copy); btns.Controls.Add(log); btns.Controls.Add(close);
            left.Controls.Add(btns);
            CancelButton = close;

            refresh.Interval = 1000;
            refresh.Tick += delegate { diag.Text = DiagText(); };
            refresh.Start();
            diag.Text = DiagText();
        }

        CheckBox Check(Control parent, string text, bool value)
        {
            CheckBox c = new CheckBox();
            c.Text = text; c.Checked = value; c.AutoSize = true; c.MaximumSize = new Size(P(800), 0);
            c.ForeColor = Theme.Text; c.Margin = new Padding(0, P(6), 0, P(4));
            parent.Controls.Add(c);
            return c;
        }

        void Note(Control parent, string text)
        {
            Label l = new Label();
            l.Text = text; l.AutoSize = true; l.MaximumSize = new Size(P(790), 0);
            l.ForeColor = Theme.TextDim; l.Margin = new Padding(P(28), 0, 0, P(8));
            parent.Controls.Add(l);
        }

        void Heading(Control parent, string text)
        {
            Label l = new Label();
            l.Text = text; l.AutoSize = true; l.Font = Theme.UiBold; l.ForeColor = Theme.Text;
            l.Margin = new Padding(0, P(14), 0, P(4));
            parent.Controls.Add(l);
        }

        void UpdateDuck()
        {
            int pref = WinInfo.DuckingPreference();
            lblDuck.Text = "Windows, quand un appel commence : « " + WinInfo.DuckingText(pref) + " ». " +
                (pref == 3 ? "Le son capté n'est pas atténué." : "Le son des autres applications capté par ClairSon peut être atténué pendant un appel Teams. L'envoi de ClairSon, lui, n'est jamais atténué.");
            btnDuck.Visible = pref != 3 && pref != -1;
        }

        string DiagText()
        {
            EngineStatus s = engine.GetStatus();
            StringBuilder b = new StringBuilder();
            b.AppendLine("ClairSon " + Program.Version + " — " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            b.AppendLine("État                 : " + AppStateText.Label(s.State) + " — " + s.Message);
            b.AppendLine("Sortie (prothèses)   : " + (s.OutputName.Length > 0 ? s.OutputName : "aucune"));
            b.AppendLine("Format de sortie     : " + (s.RenderFormat.Length > 0 ? s.RenderFormat : "(envoi arrêté)"));
            b.AppendLine("Source               : " + RoutingForm.Describe(settings) + " (" + settings.SourceKind + ")");
            b.AppendLine("Son capté            : " + s.CaptureName);
            b.AppendLine("Format capté         : " + s.CaptureFormat);
            b.AppendLine("Latence ajoutée      : " + s.LatencyMs.ToString("0", Theme.Fr) + " ms (file + limiteur)");
            b.AppendLine("Trames captées       : " + s.FramesCaptured.ToString("N0", Theme.Fr));
            b.AppendLine("Silences comblés     : " + s.SilenceFills);
            b.AppendLine("Sauts de dérive      : " + s.Jumps);
            b.AppendLine("Discontinuités       : " + s.Discontinuities);
            b.AppendLine("Volume Windows sortie: " + (s.VolumeKnown ? Math.Round(s.OutputVolume * 100) + " %" + (s.OutputMuted ? " (SOURDINE)" : "") : "inconnu"));
            b.AppendLine("Mode mains libres    : " + (s.HandsFree ? "OUI" : "non"));
            b.AppendLine("Sons de Windows      : " + (settings.SystemSoundsToAids ? "envoyés aux prothèses" : "retenus") +
                         " ; session « Sons système » " + (s.SysSessionFound ? "suivie" : "pas encore vue") +
                         ", " + s.SysEvents + " changement(s), " + (s.SysSoundActive ? "joue" : "silencieuse") + (s.SysGateClosed ? ", envoi coupé" : ""));
            b.AppendLine("Veille               : " + (settings.VeilleEnabled ? "après " + settings.VeilleDelay + " s" : "désactivée") +
                         " ; dernier son il y a " + s.SecondsSinceSignal.ToString("0.0", Theme.Fr) + " s");
            b.AppendLine("Réduction des sons   : " + WinInfo.DuckingText(WinInfo.DuckingPreference()));
            b.AppendLine("Démarrage auto       : " + (Shortcuts.AutoStartEnabled ? "oui" : "non"));
            b.AppendLine("Windows              : " + WinInfo.WindowsVersion());
            b.AppendLine("Dossier application  : " + appDir);
            b.AppendLine("Journal des coupures : " + engine.CutLogPath);
            return b.ToString();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            refresh.Stop();
            settings.AutoRestoreSpeakers = chkRestore.Checked;
            settings.VeilleEnabled = chkVeille.Checked;
            settings.VeilleDelay = (double)numDelay.Value;
            settings.SystemSoundsToAids = chkSys.Checked;
            if (chkAuto.Checked != Shortcuts.AutoStartEnabled)
            {
                try { Shortcuts.SetAutoStart(appDir, chkAuto.Checked); }
                catch (Exception ex) { MessageBox.Show(this, "Le démarrage automatique n'a pas pu être modifié : " + ex.Message, "ClairSon"); }
            }
            base.OnFormClosing(e);
        }
    }
}
