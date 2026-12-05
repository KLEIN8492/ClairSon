// ClairSon — routing audio : ce que ClairSon traite (source) et où il l'envoie (sortie des prothèses).
// Source : tout le PC (sortie par défaut) | une application (Teams…) | câble virtuel VB-CABLE (ou une autre entrée).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;
using ClairSon.Interop;

namespace ClairSon
{
    public sealed class RoutingForm : Form
    {
        readonly AudioEngine engine;
        readonly AppSettings settings;
        readonly string workDir;
        readonly float S;
        Segmented seg;
        Label explain, cableState, outWarn;
        ComboBox cbApp, cbInput, cbOutput;
        FlatButton btnAppRefresh, btnInstall, btnDefault, btnOutRefresh, ok, cancel;
        List<DeviceInfo> inputs = new List<DeviceInfo>(), outputs = new List<DeviceInfo>();
        bool busy;

        int P(double v) { return (int)Math.Round(v * S); }

        public RoutingForm(AudioEngine engine, AppSettings settings, string workDir, float scale)
        {
            this.engine = engine; this.settings = settings; this.workDir = workDir; S = scale;
            Text = "Routing audio — ClairSon";
            Font = Theme.Ui; BackColor = Theme.Back; ForeColor = Theme.Text;
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(P(640), P(590));
            KeyPreview = true;

            int x = P(24), w = P(592), y = P(20);
            Caption("SOURCE — CE QUE CLAIRSON TRAITE", x, y, w); y += P(26);
            seg = new Segmented(); seg.Items = new string[] { "Tout le PC", "Une application", "Câble virtuel" };
            seg.AccessibleName = "Source du son";
            seg.SetBounds(x, y, Math.Min(w, seg.PreferredWidth() + P(30)), P(42)); Controls.Add(seg); y += P(52);
            explain = new Label(); explain.SetBounds(x, y, w, P(60)); explain.ForeColor = Theme.TextDim; explain.Font = Theme.Small; Controls.Add(explain); y += P(64);

            // application
            cbApp = Combo.Make("Application à traiter"); cbApp.SetBounds(x, y, w - P(130), P(32)); Controls.Add(cbApp);
            btnAppRefresh = Btn("Actualiser", ButtonKind.Ghost, x + w - P(120), y, P(120), P(34)); btnAppRefresh.Click += delegate { FillApps(); };

            // câble / entrée
            cableState = new Label(); cableState.SetBounds(x, y, w, P(26)); cableState.Font = Theme.UiBold; Controls.Add(cableState);
            cbInput = Combo.Make("Entrée à traiter"); cbInput.SetBounds(x, y + P(30), w, P(32)); Controls.Add(cbInput);
            btnInstall = Btn("Installer VB-CABLE (droits admin)…", ButtonKind.Primary, x, y + P(72), P(300), P(38));
            btnInstall.Help = "Télécharge le pilote officiel VB-Audio, vérifie sa signature et lance son installateur.";
            btnInstall.Click += delegate { InstallCable(); };
            btnDefault = Btn("Faire de CABLE Input la sortie par défaut de Windows", ButtonKind.Normal, x, y + P(72), w, P(38));
            btnDefault.Click += delegate { MakeCableDefault(); };
            y += P(130);

            Line(y); y += P(18);
            Caption("SORTIE — VOS PROTHÈSES", x, y, w); y += P(26);
            cbOutput = Combo.Make("Sortie des prothèses"); cbOutput.SetBounds(x, y, w - P(130), P(32)); Controls.Add(cbOutput);
            btnOutRefresh = Btn("Actualiser", ButtonKind.Ghost, x + w - P(120), y, P(120), P(34)); btnOutRefresh.Click += delegate { FillOutputs(); };
            y += P(42);
            outWarn = new Label(); outWarn.SetBounds(x, y, w, P(44)); outWarn.Font = Theme.Small; outWarn.ForeColor = Theme.Warn; Controls.Add(outWarn);

            cancel = Btn("Annuler", ButtonKind.Ghost, P(640) - P(24) - P(260) - P(10), ClientSize.Height - P(62), P(130), P(40));
            ok = Btn("Appliquer", ButtonKind.Normal, P(640) - P(24) - P(130), ClientSize.Height - P(62), P(130), P(40));
            ok.On = true;
            cancel.Click += delegate { DialogResult = DialogResult.Cancel; };
            ok.Click += delegate { Apply(); };
            cbOutput.SelectionChangeCommitted += delegate { UpdateWarn(); };
            seg.SelectedChanged += delegate { UpdateMode(); UpdateWarn(); };

            seg.SelectedIndex = settings.SourceKind == "app" ? 1 : settings.SourceKind == "entree" ? 2 : 0;
            FillApps(); FillInputs(); FillOutputs();
            UpdateMode(); UpdateWarn();
        }

        void Caption(string t, int x, int y, int w)
        {
            Label l = new Label(); l.Text = t; l.Font = Theme.Caption; l.ForeColor = Theme.Faint; l.SetBounds(x, y, w, P(20)); Controls.Add(l);
        }

        void Line(int y)
        {
            Panel p = new Panel(); p.BackColor = Theme.Grid; p.SetBounds(P(24), y, P(592), 1); Controls.Add(p);
        }

        FlatButton Btn(string t, ButtonKind k, int x, int y, int w, int h)
        {
            FlatButton b = new FlatButton(); b.Text = t; b.Kind = k; b.SetBounds(x, y, w, h); Controls.Add(b); return b;
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape && !busy) DialogResult = DialogResult.Cancel;
        }

        void UpdateMode()
        {
            int m = seg.SelectedIndex;
            bool app = m == 1, cab = m == 2;
            cbApp.Visible = btnAppRefresh.Visible = app;
            cableState.Visible = cbInput.Visible = cab;
            DeviceInfo c = VirtualCable.FindOutputSide(inputs);
            btnInstall.Visible = cab && c == null;
            btnDefault.Visible = cab && c != null;
            if (m == 0)
                explain.Text = "ClairSon capte tout ce que joue la sortie par défaut de Windows (montage conseillé : haut-parleurs du PC, son coupé). Aucune installation.";
            else if (app)
                explain.Text = "ClairSon ne traite que l'application choisie (et ses sous-processus) ; le reste du PC n'est pas envoyé aux prothèses. Laissez l'application sur les haut-parleurs du PC. Aucune installation. Liste : applications ayant joué du son.";
            else
                explain.Text = "Routing virtuel : dans Teams (Haut-parleur) ou dans Windows, choisissez « CABLE Input ». ClairSon lit « CABLE Output », traite et envoie aux prothèses. Pilote VB-CABLE (VB-Audio, gratuit, signé Microsoft).";
            cableState.Text = c != null ? "VB-CABLE installé — entrée : " + c.Name : "VB-CABLE n'est pas installé sur ce PC.";
            cableState.ForeColor = c != null ? Theme.Good : Theme.Warn;
        }

        void FillApps()
        {
            List<AudioApp> apps = engine.ListApps();
            cbApp.Items.Clear();
            AudioApp sel = null;
            foreach (AudioApp a in apps) { cbApp.Items.Add(a); if (string.Equals(a.Exe, settings.SourceApp, StringComparison.OrdinalIgnoreCase)) sel = a; }
            if (sel == null && settings.SourceApp.Length > 0)
            {
                sel = new AudioApp(); sel.Exe = settings.SourceApp; sel.Name = (settings.SourceAppName.Length > 0 ? settings.SourceAppName : settings.SourceApp) + " (fermé)";
                cbApp.Items.Add(sel);
            }
            if (sel == null)
                foreach (AudioApp a in apps) if (a.Exe.IndexOf("teams", StringComparison.OrdinalIgnoreCase) >= 0) { sel = a; break; }
            if (sel != null) cbApp.SelectedItem = sel; else if (cbApp.Items.Count > 0) cbApp.SelectedIndex = 0;
        }

        void FillInputs()
        {
            inputs = engine.ListInputs();
            cbInput.Items.Clear();
            DeviceInfo sel = null;
            foreach (DeviceInfo d in inputs) { cbInput.Items.Add(d); if (string.Equals(d.Id, settings.SourceDeviceId, StringComparison.OrdinalIgnoreCase)) sel = d; }
            if (sel == null) sel = VirtualCable.FindOutputSide(inputs);
            if (sel != null) cbInput.SelectedItem = sel; else if (cbInput.Items.Count > 0) cbInput.SelectedIndex = 0;
        }

        void FillOutputs()
        {
            outputs = engine.ListOutputs();
            cbOutput.Items.Clear();
            DeviceInfo sel = null;
            foreach (DeviceInfo d in outputs)
            {
                if (VirtualCable.FindInputSide(new List<DeviceInfo> { d }) != null) continue;   // jamais le câble comme sortie (boucle)
                cbOutput.Items.Add(d);
                if (string.Equals(d.Id, settings.OutputId, StringComparison.OrdinalIgnoreCase)) sel = d;
            }
            if (sel == null && settings.OutputName.Length > 0)
                foreach (object o in cbOutput.Items) { DeviceInfo d = (DeviceInfo)o; if (d.Name == settings.OutputName) { sel = d; break; } }
            if (sel != null) cbOutput.SelectedItem = sel;
        }

        void UpdateWarn()
        {
            DeviceInfo d = cbOutput.SelectedItem as DeviceInfo;
            string def = engine.DefaultOutputId();
            if (d == null) outWarn.Text = "Choisissez la sortie STÉRÉO des prothèses.";
            else if (d.HandsFree) outWarn.Text = "Sortie « mains libres » : qualité téléphone. Choisissez plutôt la sortie stéréo des prothèses.";
            else if (seg.SelectedIndex == 0 && string.Equals(d.Id, def, StringComparison.OrdinalIgnoreCase))
                outWarn.Text = "Cette sortie est la sortie par défaut de Windows : avec la source « Tout le PC », ce serait un larsen. Mettez les haut-parleurs du PC en sortie par défaut.";
            else outWarn.Text = "";
        }

        void InstallCable()
        {
            if (busy) return;
            busy = true;
            foreach (Control c in Controls) c.Enabled = false;
            cableState.Enabled = true; cableState.ForeColor = Theme.TextDim;
            Thread t = new Thread(delegate()
            {
                string msg;
                bool okInst = VirtualCable.Install(workDir, delegate(string r) { Ui(delegate { cableState.Text = r; }); }, out msg);
                Ui(delegate
                {
                    busy = false;
                    foreach (Control c in Controls) c.Enabled = true;
                    FillInputs(); FillOutputs(); UpdateMode();
                    MessageBox.Show(this, msg, "VB-CABLE", MessageBoxButtons.OK, okInst ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
                });
            });
            t.IsBackground = true; t.SetApartmentState(ApartmentState.STA); t.Start();
        }

        void Ui(MethodInvoker a) { try { if (IsHandleCreated && !IsDisposed) BeginInvoke(a); } catch { } }

        void MakeCableDefault()
        {
            DeviceInfo cin = VirtualCable.FindInputSide(engine.ListOutputs());
            if (cin == null) { MessageBox.Show(this, "« CABLE Input » est introuvable. Redémarrez le PC après l'installation.", "ClairSon"); return; }
            string msg = Devices.SetDefault(cin.Id)
                ? "« CABLE Input » est maintenant la sortie par défaut : tout le son du PC passe par ClairSon. Les haut-parleurs du PC ne jouent plus rien."
                : "Windows a refusé le changement. Faites-le à la main : icône du son près de l'horloge > « CABLE Input ».";
            MessageBox.Show(this, msg, "ClairSon", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        void Apply()
        {
            int m = seg.SelectedIndex;
            if (m == 1)
            {
                AudioApp a = cbApp.SelectedItem as AudioApp;
                if (a == null) { MessageBox.Show(this, "Aucune application dans la liste : lancez-la, faites-lui jouer un son, puis « Actualiser ».", "ClairSon"); return; }
                settings.SourceKind = "app"; settings.SourceApp = a.Exe; settings.SourceAppName = a.Name.Replace(" (fermé)", "");
            }
            else if (m == 2)
            {
                DeviceInfo d = cbInput.SelectedItem as DeviceInfo;
                if (d == null) { MessageBox.Show(this, "Aucune entrée : installez VB-CABLE d'abord.", "ClairSon"); return; }
                settings.SourceKind = "entree"; settings.SourceDeviceId = d.Id; settings.SourceDeviceName = d.Name;
            }
            else settings.SourceKind = "pc";
            DeviceInfo o = cbOutput.SelectedItem as DeviceInfo;
            if (o != null) { settings.OutputId = o.Id; settings.OutputName = o.Name; }
            DialogResult = DialogResult.OK;
        }

        public static string Describe(AppSettings s)
        {
            if (s.SourceKind == "app") return s.SourceAppName.Length > 0 ? s.SourceAppName : s.SourceApp;
            if (s.SourceKind == "entree") return s.SourceDeviceName.IndexOf("CABLE", StringComparison.OrdinalIgnoreCase) >= 0 ? "Câble virtuel" : s.SourceDeviceName;
            return "Tout le PC";
        }
    }
}
