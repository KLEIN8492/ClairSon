// ClairSon — fenêtre principale et icône de notification (F30–F44).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using ClairSon.Interop;

namespace ClairSon
{
    public sealed class MainForm : Form
    {
        readonly string appDir, dataDir;
        readonly AudioEngine engine;
        readonly AppSettings settings;
        readonly PresetStore presets;
        ProcessingParams cur;
        bool raw, quitting, loading, startHidden;
        float S = 1f;

        // haut
        Label stateLabel, stateMsg;
        Button btnSys, btnPause, btnRaw, btnSettings;
        // ligne 2
        Label lblOut, lblPreset, lblModified;
        ComboBox cbOutput, cbPreset;
        Button btnRefresh, btnPresetMenu;
        ContextMenuStrip presetMenu;
        // bandeaux
        readonly List<Label> banners = new List<Label>();
        // égaliseur
        Label lblEq, lblEqInfo;
        Button btnView, btnFlat;
        EqGraph eqGraph;
        readonly ValueSlider[] band31 = new ValueSlider[31];
        readonly Label[] lab31 = new Label[31];
        readonly ValueSlider[] band10 = new ValueSlider[10];
        readonly Label[] lab10 = new Label[10];
        // droite
        ValueSlider preGain, volume;
        Label lblPre, lblVol, lblPreVal, lblVolVal;
        LevelMeters levelMeters;
        // compresseur
        CheckBox chkComp;
        readonly ValueSlider[] comp = new ValueSlider[6];
        readonly Label[] compLab = new Label[6], compVal = new Label[6];
        CompGraph compGraph;
        GrHistory grHist;
        // icône
        NotifyIcon tray;
        ContextMenuStrip trayMenu;
        ToolStripMenuItem miOpen, miPause, miRaw, miSys, miPresets, miQuit;
        readonly Dictionary<AppState, Icon> icons = new Dictionary<AppState, Icon>();
        AppState trayState = (AppState)(-1);

        readonly Timer uiTimer = new Timer(), saveTimer = new Timer();
        int tick;
        EngineStatus lastStatus = new EngineStatus();
        List<DeviceInfo> outputs = new List<DeviceInfo>();
        string bannerKey = "";

        public MainForm(string appDir, string dataDir, bool startHidden)
        {
            this.appDir = appDir; this.dataDir = dataDir; this.startHidden = startHidden;
            settings = AppSettings.Load(dataDir);
            presets = PresetStore.Load(dataDir);
            cur = settings.Params.Clone();
            cur.ClampAll();
            engine = new AudioEngine(dataDir);

            Text = "ClairSon — son du PC vers les prothèses";
            Font = Theme.Ui;
            BackColor = Theme.Back;
            ForeColor = Theme.Text;
            AutoScaleMode = AutoScaleMode.None;
            DoubleBuffered = true;
            KeyPreview = true;
            using (Graphics g = CreateGraphics()) S = g.DpiX / 96f;
            Icon = MakeIcon(AppState.Active, 32);

            BuildControls();
            BuildTray();
            ApplySettingsToUi();
            PlaceWindow();

            engine.Notify += OnEngineNotify;
            engine.SpeakersIdChanged += delegate(string id) { BeginInvokeSafe(delegate { settings.SpeakersId = id; ScheduleSave(); }); };
            engine.SetSpeakersId(settings.SpeakersId);
            engine.SetVeille(settings.VeilleEnabled, settings.VeilleDelay);
            engine.SetSystemSoundsToAids(settings.SystemSoundsToAids);
            engine.SetAutoRestore(settings.AutoRestoreSpeakers);
            engine.SetOutput(settings.OutputId, settings.OutputName);
            engine.SetParams(cur);   // S3 : le volume reprend le dernier réglage
            engine.SetPause(false);  // F22 : la pause n'est pas mémorisée
            engine.Start();

            uiTimer.Interval = 40;   // ≈ 25 images/s (F32)
            uiTimer.Tick += OnUiTick;
            uiTimer.Start();
            saveTimer.Interval = 800;
            saveTimer.Tick += delegate { saveTimer.Stop(); SaveNow(); };
            Microsoft.Win32.SystemEvents.PowerModeChanged += OnPower;
        }

        int P(double v) { return (int)Math.Round(v * S); }

        // ======================== construction ========================
        Label MakeLabel(string text, bool bold)
        {
            Label l = new Label();
            l.Text = text; l.AutoSize = false; l.ForeColor = Theme.Text; l.BackColor = Color.Transparent;
            l.Font = bold ? Theme.UiBold : Theme.Ui; l.TextAlign = ContentAlignment.MiddleLeft;
            l.UseMnemonic = false;
            Controls.Add(l);
            return l;
        }

        Button MakeButton(string text, string accName, EventHandler click)
        {
            Button b = new Button();
            b.Text = text; Theme.Style(b);
            b.AccessibleName = accName;
            b.Click += click;
            Controls.Add(b);
            return b;
        }

        ValueSlider MakeSlider(string name, string desc, double min, double max, double step, double def, bool vertical)
        {
            ValueSlider s = new ValueSlider();
            s.Min = min; s.Max = max; s.Step = step; s.Default = def; s.Vertical = vertical;
            s.AccessibleName = name; s.AccessibleDescription = desc;
            Controls.Add(s);
            return s;
        }

        void BuildControls()
        {
            stateLabel = MakeLabel("", true);
            stateLabel.TextAlign = ContentAlignment.MiddleCenter;
            stateLabel.ForeColor = Color.Black;
            stateLabel.AccessibleName = "État de ClairSon";
            stateMsg = MakeLabel("", false);
            stateMsg.AutoEllipsis = true;
            stateMsg.AccessibleName = "Détail de l'état et sortie utilisée";

            btnSys = MakeButton("", "Sons de Windows dans les prothèses", delegate { SetSystemSounds(!settings.SystemSoundsToAids); });
            btnPause = MakeButton("", "Mettre les prothèses en pause ou les réactiver", delegate { SetPause(!engine.Paused); });
            btnRaw = MakeButton("", "Comparer son brut et son traité", delegate { SetRaw(!raw); });
            btnSettings = MakeButton("Paramètres", "Paramètres et diagnostic", delegate { ShowSettings(); });

            lblOut = MakeLabel("Sortie", false);
            cbOutput = new ComboBox();
            cbOutput.DropDownStyle = ComboBoxStyle.DropDownList; cbOutput.FlatStyle = FlatStyle.Flat;
            cbOutput.BackColor = Theme.Panel2; cbOutput.ForeColor = Theme.Text; cbOutput.Font = Theme.Ui;
            cbOutput.AccessibleName = "Sortie des prothèses";
            cbOutput.DropDown += delegate { RefreshOutputs(); };
            cbOutput.SelectionChangeCommitted += delegate { OnOutputChosen(); };
            Controls.Add(cbOutput);
            btnRefresh = MakeButton("↻", "Actualiser la liste des sorties", delegate { RefreshOutputs(); });

            lblPreset = MakeLabel("Préréglage", false);
            cbPreset = new ComboBox();
            cbPreset.DropDownStyle = ComboBoxStyle.DropDownList; cbPreset.FlatStyle = FlatStyle.Flat;
            cbPreset.BackColor = Theme.Panel2; cbPreset.ForeColor = Theme.Text; cbPreset.Font = Theme.Ui;
            cbPreset.AccessibleName = "Préréglage";
            cbPreset.SelectionChangeCommitted += delegate { LoadPreset(cbPreset.SelectedItem as string); };
            Controls.Add(cbPreset);
            lblModified = MakeLabel("(modifié)", false);
            lblModified.ForeColor = Theme.Accent;
            lblModified.AccessibleName = "Le préréglage a été modifié";
            presetMenu = new ContextMenuStrip();
            presetMenu.Items.Add("Enregistrer", null, delegate { SavePreset(false); });
            presetMenu.Items.Add("Enregistrer sous…", null, delegate { SavePreset(true); });
            presetMenu.Items.Add("Renommer…", null, delegate { RenamePreset(); });
            presetMenu.Items.Add("Supprimer", null, delegate { DeletePreset(); });
            presetMenu.Opening += delegate
            {
                bool user = !presets.IsBuiltinName(settings.PresetName) && presets.Find(settings.PresetName) != null;
                presetMenu.Items[0].Enabled = user;
                presetMenu.Items[2].Enabled = user;
                presetMenu.Items[3].Enabled = user;
            };
            btnPresetMenu = MakeButton("Gérer ▾", "Gérer les préréglages : enregistrer, enregistrer sous, renommer, supprimer", delegate
            {
                presetMenu.Show(btnPresetMenu, new Point(0, btnPresetMenu.Height));
            });

            lblEq = MakeLabel("Égaliseur", true);
            lblEqInfo = MakeLabel("", false);
            lblEqInfo.ForeColor = Theme.TextDim;
            lblEqInfo.AccessibleName = "Dernière bande modifiée";
            btnView = MakeButton("", "Basculer entre 31 bandes et 10 bandes", delegate { settings.View10 = !settings.View10; UpdateView(); ScheduleSave(); });
            btnFlat = MakeButton("Remettre à plat", "Remettre toutes les bandes de l'égaliseur à 0", delegate
            {
                for (int i = 0; i < 31; i++) cur.Eq[i] = 0;
                OnParamsChanged(true);
            });
            eqGraph = new EqGraph();
            Controls.Add(eqGraph);

            for (int k = 0; k < 31; k++)
            {
                int kk = k;
                string lbl = GraphicEqDesign.Labels[k];
                string hz = lbl.EndsWith("k") ? lbl.Replace("k", " kHz") : lbl + " Hz";
                ValueSlider s = MakeSlider("Bande " + hz, "Gain de la bande " + hz + ", de −15 à +15 dB. Molette : 0,5 dB. Double-clic : 0.", -15, 15, 0.5, 0, true);
                s.ValueChanged += delegate { cur.Eq[kk] = band31[kk].Value; lblEqInfo.Text = "Bande " + hz + " : " + band31[kk].ValueText; OnParamsChanged(true); };
                band31[k] = s;
                Label l = MakeLabel(lbl, false);
                l.TextAlign = ContentAlignment.MiddleCenter; l.ForeColor = Theme.TextDim;
                lab31[k] = l;
            }
            for (int o = 0; o < 10; o++)
            {
                int oo = o;
                string lbl = GraphicEqDesign.OctaveLabels[o];
                string hz = lbl.EndsWith("k") ? lbl.Replace("k", " kHz") : lbl + " Hz";
                ValueSlider s = MakeSlider("Octave " + hz, "Déplace les 3 bandes de l'octave " + hz + " ; affiche leur moyenne. Double-clic : 0.", -15, 15, 0.5, 0, true);
                s.Formatter = delegate(double v) { return Theme.Db1(v) + " dB (moyenne)"; };
                s.ValueChanged += delegate
                {
                    GraphicEqDesign.SetOctave(cur.Eq, oo, band10[oo].Value);
                    lblEqInfo.Text = "Octave " + hz + " : " + Theme.Db1(GraphicEqDesign.OctaveMean(cur.Eq, oo)) + " dB";
                    OnParamsChanged(true);
                };
                band10[o] = s;
                Label l = MakeLabel(lbl, false);
                l.TextAlign = ContentAlignment.MiddleCenter; l.ForeColor = Theme.TextDim;
                lab10[o] = l;
            }

            lblPre = MakeLabel("Pré-gain", false); lblPre.TextAlign = ContentAlignment.MiddleCenter;
            lblVol = MakeLabel("Volume", true); lblVol.TextAlign = ContentAlignment.MiddleCenter;
            lblPreVal = MakeLabel("", false); lblPreVal.TextAlign = ContentAlignment.MiddleCenter;
            lblVolVal = MakeLabel("", false); lblVolVal.TextAlign = ContentAlignment.MiddleCenter;
            preGain = MakeSlider("Pré-gain", "Gain avant l'égaliseur, de −24 à +6 dB par pas de 0,5. Double-clic : 0.", Limits.PreMin, Limits.PreMax, 0.5, 0, true);
            preGain.Accent = Theme.Accent2;
            preGain.ValueChanged += delegate { cur.PreGainDb = preGain.Value; OnParamsChanged(true); };
            volume = MakeSlider("Volume", "Volume envoyé aux prothèses, de −30 à +12 dB par pas de 0,5. Double-clic : 0.", Limits.VolMin, Limits.VolMax, 0.5, 0, true);
            volume.Accent = Theme.Accent2;
            volume.ValueChanged += delegate { cur.VolumeDb = volume.Value; OnParamsChanged(false); };
            levelMeters = new LevelMeters();
            Controls.Add(levelMeters);

            chkComp = new CheckBox();
            chkComp.Text = "Compresseur"; chkComp.Font = Theme.UiBold; chkComp.ForeColor = Theme.Text;
            chkComp.AccessibleName = "Compresseur marche ou arrêt";
            chkComp.CheckedChanged += delegate { if (loading) return; cur.CompOn = chkComp.Checked; OnParamsChanged(true); };
            Controls.Add(chkComp);
            string[] names = { "Seuil", "Taux", "Attaque", "Relâchement", "Genou", "Compensation" };
            double[,] rng = { { Limits.ThrMin, Limits.ThrMax, 0.5, -24 }, { Limits.RatioMin, Limits.RatioMax, 0.1, 3 }, { Limits.AttMin, Limits.AttMax, 1, 10 },
                              { Limits.RelMin, Limits.RelMax, 5, 250 }, { Limits.KneeMin, Limits.KneeMax, 0.5, 6 }, { Limits.MakeupMin, Limits.MakeupMax, 0.5, 0 } };
            string[] desc = { "Seuil du compresseur, de −60 à 0 dB", "Taux de compression, de 1:1 à 20:1", "Temps d'attaque, de 1 à 200 ms",
                              "Temps de relâchement, de 20 à 1000 ms", "Largeur du genou, de 0 à 12 dB", "Gain de compensation, de 0 à 24 dB" };
            for (int i = 0; i < 6; i++)
            {
                int ii = i;
                compLab[i] = MakeLabel(names[i], false);
                ValueSlider s = MakeSlider(names[i], desc[i] + ". Double-clic : valeur par défaut.", rng[i, 0], rng[i, 1], rng[i, 2], rng[i, 3], false);
                s.Bipolar = false;
                if (i == 1) s.Formatter = delegate(double v) { return v.ToString("0.0", Theme.Fr) + ":1"; };
                else if (i == 2 || i == 3) s.Formatter = delegate(double v) { return v.ToString("0", Theme.Fr) + " ms"; };
                s.ValueChanged += delegate { SetCompParam(ii, comp[ii].Value); OnParamsChanged(true); };
                comp[i] = s;
                compVal[i] = MakeLabel("", false);
                compVal[i].TextAlign = ContentAlignment.MiddleRight;
            }
            compGraph = new CompGraph(); Controls.Add(compGraph);
            grHist = new GrHistory(); Controls.Add(grHist);

            // ordre de tabulation logique
            Control[] order = { btnSys, btnPause, btnRaw, btnSettings, cbOutput, btnRefresh, cbPreset, btnPresetMenu, btnView, btnFlat };
            int ti = 0;
            foreach (Control c in order) c.TabIndex = ti++;
            for (int k = 0; k < 31; k++) band31[k].TabIndex = ti++;
            for (int o = 0; o < 10; o++) band10[o].TabIndex = ti++;
            preGain.TabIndex = ti++; volume.TabIndex = ti++; chkComp.TabIndex = ti++;
            for (int i = 0; i < 6; i++) comp[i].TabIndex = ti++;
        }

        void SetCompParam(int i, double v)
        {
            switch (i)
            {
                case 0: cur.Threshold = v; break;
                case 1: cur.Ratio = v; break;
                case 2: cur.AttackMs = v; break;
                case 3: cur.ReleaseMs = v; break;
                case 4: cur.KneeDb = v; break;
                case 5: cur.MakeupDb = v; break;
            }
        }

        double GetCompParam(int i)
        {
            switch (i)
            {
                case 0: return cur.Threshold;
                case 1: return cur.Ratio;
                case 2: return cur.AttackMs;
                case 3: return cur.ReleaseMs;
                case 4: return cur.KneeDb;
                default: return cur.MakeupDb;
            }
        }

        // ======================== mise en page ========================
        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (stateLabel != null) DoLayout();
        }

        void DoLayout()
        {
            if (ClientSize.Width < 100 || ClientSize.Height < 100) return;
            SuspendLayout();
            int W = ClientSize.Width, H = ClientSize.Height;
            int m = P(10), g = P(8);
            int rowH = P(38), topH = P(46);
            int y = m;
            // ligne d'état
            int bw1 = P(130), bw2 = P(150), bw3 = P(200), bw4 = P(215);
            int x = W - m - bw1;
            btnSettings.SetBounds(x, y, bw1, topH); x -= g + bw2;
            btnRaw.SetBounds(x, y, bw2, topH); x -= g + bw3;
            btnPause.SetBounds(x, y, bw3, topH); x -= g + bw4;
            btnSys.SetBounds(x, y, bw4, topH);
            int stateW = P(230);
            stateLabel.SetBounds(m, y, stateW, topH);
            stateMsg.SetBounds(m + stateW + g, y, Math.Max(10, x - g - (m + stateW + g)), topH);
            y += topH + g;
            // sortie et préréglage
            x = m;
            int lw = TextW(lblOut.Text) + P(6);
            lblOut.SetBounds(x, y, lw, rowH); x += lw;
            int outW = Math.Max(P(200), Math.Min(P(360), W / 3));
            cbOutput.SetBounds(x, y + (rowH - cbOutput.Height) / 2, outW, cbOutput.Height); x += outW + P(4);
            btnRefresh.SetBounds(x, y, P(40), rowH); x += P(40) + P(18);
            lw = TextW(lblPreset.Text) + P(6);
            lblPreset.SetBounds(x, y, lw, rowH); x += lw;
            cbPreset.SetBounds(x, y + (rowH - cbPreset.Height) / 2, P(200), cbPreset.Height); x += P(200) + P(6);
            int mw = TextW("(modifié)") + P(6);
            lblModified.SetBounds(x, y, mw, rowH); x += mw;
            btnPresetMenu.SetBounds(x, y, P(100), rowH);
            y += rowH + g;
            // bandeaux
            foreach (Label b in banners) { b.SetBounds(m, y, W - 2 * m, P(34)); y += P(34) + P(4); }
            // section compresseur (bas)
            int compH = P(206);
            int compTop = H - m - compH;
            // colonne de droite : pré-gain, volume, niveaux
            int rightW = P(236);
            int rx = W - m - rightW;
            // en-tête égaliseur
            int eqHeadH = P(34);
            lblEq.SetBounds(m, y, TextW(lblEq.Text) + P(10), eqHeadH);
            int vb = P(160), fb = P(165);
            btnFlat.SetBounds(rx - g - fb, y, fb, eqHeadH);
            btnView.SetBounds(rx - 2 * g - fb - vb, y, vb, eqHeadH);
            lblEqInfo.SetBounds(m + lblEq.Width, y, Math.Max(10, btnView.Left - g - (m + lblEq.Width)), eqHeadH);
            y += eqHeadH + P(4);
            int eqBottom = compTop - g;
            int eqW = rx - g - m;
            int avail = eqBottom - y;
            int labH = Theme.Ui.Height + P(2);
            int slidersH = Math.Max(P(110), (int)(avail * 0.52));
            int graphH = Math.Max(P(60), avail - slidersH - g);
            eqGraph.SetBounds(m, y, eqW, graphH);
            int sy = y + graphH + g;
            int sh = eqBottom - sy - 2 * labH;
            // curseurs 31 bandes : étiquettes en quinconce pour rester lisibles en 11 pt
            for (int k = 0; k < 31; k++)
            {
                int cx = m + (int)((k + 0.5) * eqW / 31.0);
                int sw = Math.Max(P(16), Math.Min(P(30), eqW / 31 - P(2)));
                band31[k].SetBounds(cx - sw / 2, sy, sw, sh);
                int lwid = P(56);
                lab31[k].SetBounds(cx - lwid / 2, sy + sh + (k % 2 == 0 ? 0 : labH), lwid, labH);
            }
            for (int o = 0; o < 10; o++)
            {
                // chaque curseur 10 bandes est centré sur sa bande d'octave
                int c = 2 + 3 * o;
                int cx = m + (int)((c + 0.5) * eqW / 31.0);
                int sw = Math.Max(P(22), Math.Min(P(40), eqW / 12));
                band10[o].SetBounds(cx - sw / 2, sy, sw, sh);
                lab10[o].SetBounds(cx - P(32), sy + sh, P(64), labH);
            }
            // colonne de droite
            int top = btnView.Top;
            int colW = rightW / 3;
            lblPre.SetBounds(rx, top, colW, labH);
            lblVol.SetBounds(rx + colW, top, colW, labH);
            lblPreVal.SetBounds(rx, eqBottom - labH, colW, labH);
            lblVolVal.SetBounds(rx + colW, eqBottom - labH, colW, labH);
            int vsTop = top + labH + P(2), vsH = eqBottom - labH - P(2) - vsTop;
            int vsw = Math.Min(colW - P(8), P(40));
            preGain.SetBounds(rx + (colW - vsw) / 2, vsTop, vsw, vsH);
            volume.SetBounds(rx + colW + (colW - vsw) / 2, vsTop, vsw, vsH);
            levelMeters.SetBounds(rx + 2 * colW, top, rightW - 2 * colW, eqBottom - top);
            // compresseur
            int rowsH = compH / 7;
            chkComp.SetBounds(m, compTop, P(200), rowsH);
            int labW = P(118), valW = P(84), slW = P(170);
            for (int i = 0; i < 6; i++)
            {
                int ry = compTop + rowsH * (i + 1);
                compLab[i].SetBounds(m, ry, labW, rowsH);
                comp[i].SetBounds(m + labW, ry, slW, rowsH);
                compVal[i].SetBounds(m + labW + slW, ry, valW, rowsH);
            }
            int gx = m + labW + slW + valW + P(14);
            int gside = Math.Min(compH, Math.Max(P(150), (W - gx - m) / 2));
            compGraph.SetBounds(gx, compTop, gside, compH);
            grHist.SetBounds(gx + gside + g, compTop, Math.Max(P(80), W - m - (gx + gside + g)), compH);
            ResumeLayout();
            Invalidate();
        }

        int TextW(string s) { return TextRenderer.MeasureText(s, Theme.Ui).Width; }

        void PlaceWindow()
        {
            MinimumSize = new Size(P(960), P(640));
            Rectangle wa = Screen.FromPoint(new Point(settings.WinX == int.MinValue ? 0 : settings.WinX, settings.WinY == int.MinValue ? 0 : settings.WinY)).WorkingArea;
            int w = Math.Min(Math.Max(settings.WinW, 960) , 100000);
            int h = Math.Max(settings.WinH, 640);
            w = Math.Min(P(w), wa.Width); h = Math.Min(P(h), wa.Height);   // jamais plus grande que l'écran
            if (MinimumSize.Width > wa.Width || MinimumSize.Height > wa.Height)
                MinimumSize = new Size(Math.Min(MinimumSize.Width, wa.Width), Math.Min(MinimumSize.Height, wa.Height));
            StartPosition = FormStartPosition.Manual;
            int x = settings.WinX, y = settings.WinY;
            if (x == int.MinValue || y == int.MinValue) { x = wa.Left + (wa.Width - w) / 2; y = wa.Top + (wa.Height - h) / 2; }
            x = Math.Max(wa.Left, Math.Min(x, wa.Right - w));
            y = Math.Max(wa.Top, Math.Min(y, wa.Bottom - h));
            Bounds = new Rectangle(x, y, w, h);
            if (settings.WinMax) WindowState = FormWindowState.Maximized;
        }

        void RememberWindow()
        {
            if (WindowState == FormWindowState.Normal && Visible)
            {
                settings.WinX = Left; settings.WinY = Top;
                settings.WinW = (int)Math.Round(Width / S); settings.WinH = (int)Math.Round(Height / S);
            }
            if (WindowState != FormWindowState.Minimized) settings.WinMax = WindowState == FormWindowState.Maximized;
        }

        protected override void OnResizeEnd(EventArgs e) { base.OnResizeEnd(e); RememberWindow(); ScheduleSave(); }

        // ======================== icône de notification ========================
        void BuildTray()
        {
            trayMenu = new ContextMenuStrip();
            miOpen = new ToolStripMenuItem("Ouvrir", null, delegate { ShowMain(); });
            miOpen.Font = new Font(miOpen.Font, FontStyle.Bold);
            miPause = new ToolStripMenuItem("Pause", null, delegate { SetPause(!engine.Paused); });
            miRaw = new ToolStripMenuItem("Son brut", null, delegate { SetRaw(!raw); });
            miSys = new ToolStripMenuItem("Sons de Windows dans les prothèses", null, delegate { SetSystemSounds(!settings.SystemSoundsToAids); });
            miPresets = new ToolStripMenuItem("Préréglages");
            miQuit = new ToolStripMenuItem("Quitter", null, delegate { Quit(); });
            trayMenu.Items.AddRange(new ToolStripItem[] { miOpen, miPause, miRaw, miSys, miPresets, new ToolStripSeparator(), miQuit });
            trayMenu.Opening += delegate { RefreshTrayMenu(); };
            tray = new NotifyIcon();
            tray.ContextMenuStrip = trayMenu;
            tray.Text = "ClairSon";
            tray.Icon = MakeIcon(AppState.Stopped, 16);
            tray.Visible = true;
            tray.DoubleClick += delegate { ShowMain(); };
            tray.MouseClick += delegate(object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) ShowMain(); };
        }

        void RefreshTrayMenu()
        {
            miPause.Text = engine.Paused ? "Réactiver les prothèses" : "Mettre en pause";
            miRaw.Checked = raw;
            miSys.Checked = settings.SystemSoundsToAids;
            miPresets.DropDownItems.Clear();
            foreach (Preset p in presets.All())
            {
                string name = p.Name;
                ToolStripMenuItem it = new ToolStripMenuItem(name, null, delegate { LoadPreset(name); });
                it.Checked = name == settings.PresetName;
                miPresets.DropDownItems.Add(it);
            }
        }

        Icon MakeIcon(AppState st, int size)
        {
            Icon ic;
            if (size == 16 && icons.TryGetValue(st, out ic)) return ic;
            ic = IconArt.Make(Color.FromArgb(AppStateText.Argb(st)), size);
            if (size == 16) icons[st] = ic;
            return ic;
        }

        public void ShowMain()
        {
            if (!Visible) Show();
            if (WindowState == FormWindowState.Minimized) WindowState = settings.WinMax ? FormWindowState.Maximized : FormWindowState.Normal;
            Activate();
            BringToFront();
        }

        void OnEngineNotify(NotifyKind kind, string text)
        {
            BeginInvokeSafe(delegate
            {
                ToolTipIcon ic = kind == NotifyKind.Error ? ToolTipIcon.Error : (kind == NotifyKind.SoundBack || kind == NotifyKind.SpeakersRestored ? ToolTipIcon.Info : ToolTipIcon.Warning);
                string title = kind == NotifyKind.SoundBack ? "ClairSon : le son revient" : (kind == NotifyKind.Larsen ? "ClairSon : larsen évité" : "ClairSon");
                try { tray.ShowBalloonTip(6000, title, text, ic); } catch { }
            });
        }

        public void BeginInvokeSafe(MethodInvoker a)
        {
            try { if (IsHandleCreated && !IsDisposed) BeginInvoke(a); } catch { }
        }

        // ======================== réglages <-> interface ========================
        void ApplySettingsToUi()
        {
            loading = true;
            RefreshOutputs();
            RefreshPresetCombo();
            SyncSliders();
            UpdateView();
            UpdateToggles();
            loading = false;
            UpdateEqDisplay();
        }

        void SyncSliders()
        {
            bool was = loading; loading = true;
            for (int k = 0; k < 31; k++) band31[k].SetValue(cur.Eq[k]);
            for (int o = 0; o < 10; o++) band10[o].SetValue(GraphicEqDesign.OctaveMean(cur.Eq, o));
            preGain.SetValue(cur.PreGainDb);
            volume.SetValue(cur.VolumeDb);
            chkComp.Checked = cur.CompOn;
            for (int i = 0; i < 6; i++) comp[i].SetValue(GetCompParam(i));
            UpdateValueLabels();
            loading = was;
        }

        void UpdateValueLabels()
        {
            lblPreVal.Text = preGain.ValueText;
            lblVolVal.Text = volume.ValueText;
            for (int i = 0; i < 6; i++) { compVal[i].Text = comp[i].ValueText; comp[i].Enabled = cur.CompOn; }
        }

        void UpdateView()
        {
            bool ten = settings.View10;
            for (int k = 0; k < 31; k++) { band31[k].Visible = !ten; lab31[k].Visible = !ten; }
            for (int o = 0; o < 10; o++) { band10[o].Visible = ten; lab10[o].Visible = ten; }
            btnView.Text = ten ? "Vue 31 bandes" : "Vue 10 bandes";
        }

        void OnParamsChanged(bool soundChanged)
        {
            if (loading) return;
            cur.ClampAll();
            // les deux vues éditent les mêmes valeurs
            bool was = loading; loading = true;
            for (int k = 0; k < 31; k++) band31[k].SetValue(cur.Eq[k]);
            for (int o = 0; o < 10; o++) band10[o].SetValue(GraphicEqDesign.OctaveMean(cur.Eq, o));
            loading = was;
            UpdateValueLabels();
            engine.SetParams(cur);
            UpdateEqDisplay();
            UpdateModified();
            ScheduleSave();
        }

        void UpdateEqDisplay()
        {
            double fs = engine.SampleRate;
            eqGraph.SampleRate = fs;
            eqGraph.FilterGains = GraphicEqDesign.For(fs).Solve(cur.Eq);
            eqGraph.Sliders = (double[])cur.Eq.Clone();
            eqGraph.Dimmed = raw;
            eqGraph.Invalidate();
            compGraph.Params = cur.Clone();
            compGraph.Raw = raw;
            compGraph.Invalidate();
        }

        void UpdateModified()
        {
            Preset p = presets.Find(settings.PresetName);
            lblModified.Visible = p == null || !cur.SameSoundAs(p.Params);
        }

        void RefreshPresetCombo()
        {
            cbPreset.Items.Clear();
            foreach (Preset p in presets.All()) cbPreset.Items.Add(p.Name);
            if (presets.Find(settings.PresetName) == null) settings.PresetName = "Plat";
            cbPreset.SelectedItem = presets.Find(settings.PresetName).Name;
            UpdateModified();
        }

        void LoadPreset(string name)
        {
            Preset p = presets.Find(name);
            if (p == null) return;
            double vol = cur.VolumeDb;   // le volume ne fait pas partie d'un préréglage
            cur = p.Params.Clone();
            cur.VolumeDb = vol;
            settings.PresetName = p.Name;
            SyncSliders();
            RefreshPresetCombo();
            loading = false;
            OnParamsChanged(true);
        }

        string Ask(string title, string prompt, string initial)
        {
            using (Form f = new Form())
            {
                f.Text = title; f.Font = Theme.Ui; f.BackColor = Theme.Panel; f.ForeColor = Theme.Text;
                f.FormBorderStyle = FormBorderStyle.FixedDialog; f.MinimizeBox = false; f.MaximizeBox = false;
                f.StartPosition = FormStartPosition.CenterParent; f.ShowInTaskbar = false;
                f.ClientSize = new Size(P(440), P(150));
                Label l = new Label(); l.Text = prompt; l.SetBounds(P(14), P(12), P(410), P(28)); l.ForeColor = Theme.Text;
                TextBox t = new TextBox(); t.Text = initial; t.SetBounds(P(14), P(44), P(410), P(30)); t.AccessibleName = prompt;
                t.BackColor = Theme.Panel2; t.ForeColor = Theme.Text;
                Button ok = new Button(); ok.Text = "OK"; Theme.Style(ok); ok.SetBounds(P(214), P(98), P(100), P(38)); ok.DialogResult = DialogResult.OK;
                Button no = new Button(); no.Text = "Annuler"; Theme.Style(no); no.SetBounds(P(324), P(98), P(100), P(38)); no.DialogResult = DialogResult.Cancel;
                f.Controls.AddRange(new Control[] { l, t, ok, no });
                f.AcceptButton = ok; f.CancelButton = no;
                return f.ShowDialog(this) == DialogResult.OK ? t.Text.Trim() : null;
            }
        }

        void Info(string text) { MessageBox.Show(this, text, "ClairSon", MessageBoxButtons.OK, MessageBoxIcon.Information); }

        void SavePreset(bool asNew)
        {
            string name = settings.PresetName;
            if (asNew || presets.IsBuiltinName(name) || presets.Find(name) == null)
            {
                name = Ask("Enregistrer le préréglage", "Nom du préréglage :", presets.IsBuiltinName(name) ? name + " (perso)" : name);
                if (string.IsNullOrEmpty(name)) return;
                if (presets.IsBuiltinName(name)) { Info("« " + name + " » est un préréglage fourni : choisissez un autre nom."); return; }
                if (presets.Find(name) != null && MessageBox.Show(this, "Remplacer le préréglage « " + name + " » ?", "ClairSon", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            }
            presets.SaveUser(name, cur);
            settings.PresetName = presets.Find(name).Name;
            SavePresetsNow();
            RefreshPresetCombo();
            ScheduleSave();
        }

        void RenamePreset()
        {
            string old = settings.PresetName;
            string name = Ask("Renommer le préréglage", "Nouveau nom :", old);
            if (string.IsNullOrEmpty(name) || name == old) return;
            if (!presets.Rename(old, name)) { Info("Impossible de renommer : ce nom est déjà pris ou réservé."); return; }
            settings.PresetName = name;
            SavePresetsNow();
            RefreshPresetCombo();
            ScheduleSave();
        }

        void DeletePreset()
        {
            string name = settings.PresetName;
            if (MessageBox.Show(this, "Supprimer le préréglage « " + name + " » ?\nLe son actuel est conservé.", "ClairSon", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            if (!presets.Delete(name)) return;
            settings.PresetName = "Plat";
            SavePresetsNow();
            RefreshPresetCombo();
            ScheduleSave();
        }

        void SavePresetsNow()
        {
            try { presets.Save(dataDir); }
            catch (Exception ex) { Info("Les préréglages n'ont pas pu être enregistrés : " + ex.Message); }
        }

        void RefreshOutputs()
        {
            outputs = engine.ListOutputs();
            string def = engine.DefaultOutputId();
            object keep = cbOutput.SelectedItem;
            cbOutput.BeginUpdate();
            cbOutput.Items.Clear();
            DeviceInfo sel = null;
            foreach (DeviceInfo d in outputs)
            {
                cbOutput.Items.Add(d);
                if (string.Equals(d.Id, settings.OutputId, StringComparison.OrdinalIgnoreCase)) sel = d;
            }
            if (sel == null && settings.OutputName.Length > 0)
            {
                // après un nouvel appairage l'identifiant change : on retrouve la sortie par son nom
                foreach (DeviceInfo d in outputs)
                    if (d.Name == settings.OutputName && !string.Equals(d.Id, def, StringComparison.OrdinalIgnoreCase)) { sel = d; break; }
                if (sel != null) { settings.OutputId = sel.Id; engine.SetOutput(sel.Id, sel.Name); ScheduleSave(); }
            }
            if (sel == null && settings.OutputId.Length > 0)
            {
                DeviceInfo ghost = new DeviceInfo();
                ghost.Id = settings.OutputId; ghost.Name = settings.OutputName + " (absente)";
                cbOutput.Items.Add(ghost);
                sel = ghost;
            }
            cbOutput.SelectedItem = sel;
            cbOutput.EndUpdate();
        }

        void OnOutputChosen()
        {
            DeviceInfo d = cbOutput.SelectedItem as DeviceInfo;
            if (d == null) return;
            string def = engine.DefaultOutputId();
            if (string.Equals(d.Id, def, StringComparison.OrdinalIgnoreCase))
                Info("Cette sortie est la sortie par défaut de Windows. ClairSon capte la sortie par défaut : envoyer le son au même endroit créerait un larsen.\n\nMontage conseillé : sortie par défaut = haut-parleurs du PC (son coupé), et ici la sortie stéréo des prothèses.");
            settings.OutputId = d.Id;
            settings.OutputName = d.Name.Replace(" (absente)", "");
            engine.SetOutput(settings.OutputId, settings.OutputName);
            ScheduleSave();
        }

        void SetPause(bool on)
        {
            engine.SetPause(on);
            UpdateToggles();
        }

        void SetRaw(bool on)
        {
            raw = on;
            engine.SetRaw(on);
            UpdateToggles();
            UpdateEqDisplay();
        }

        void SetSystemSounds(bool on)
        {
            settings.SystemSoundsToAids = on;
            engine.SetSystemSoundsToAids(on);
            UpdateToggles();
            ScheduleSave();
        }

        void UpdateToggles()
        {
            btnSys.Text = "Sons Windows : " + (settings.SystemSoundsToAids ? "oui" : "non");
            Theme.Toggle(btnSys, !settings.SystemSoundsToAids, Theme.Accent2);
            btnPause.Text = engine.Paused ? "Prothèses en pause" : "Prothèses actives";
            Theme.Toggle(btnPause, engine.Paused, Theme.Disabled);
            btnRaw.Text = raw ? "Son brut" : "Son traité";
            Theme.Toggle(btnRaw, raw, Theme.Accent);
            btnPause.AccessibleDescription = engine.Paused ? "En pause : rien n'est envoyé. Cliquer pour réactiver." : "Actives. Cliquer pour mettre en pause.";
            btnRaw.AccessibleDescription = raw ? "Son brut : seul le limiteur agit. Cliquer pour le son traité." : "Son traité. Cliquer pour comparer avec le son brut.";
            btnSys.AccessibleDescription = settings.SystemSoundsToAids ? "Les bips de Windows vont aux prothèses." : "Les bips de Windows restent sur les haut-parleurs du PC.";
        }

        // ======================== rafraîchissement ========================
        void OnUiTick(object sender, EventArgs e)
        {
            tick++;
            MeterSnapshot m = engine.TakeMeters();
            bool visible = Visible && WindowState != FormWindowState.Minimized;
            if (tick % 6 == 0 || tick == 1) UpdateStatus();
            if (!visible) return;
            bool sending = lastStatus.State == AppState.Active;
            levelMeters.Set(m.InPeak, m.OutPeak, m.LimGrDb, sending);
            grHist.Add(m.CompGrDb);
            compGraph.LiveIn = Db.ToDb(m.CompInPeak);
            compGraph.LiveOut = Db.ToDb(m.OutPeak);
            compGraph.LiveLimited = m.LimGrDb > 0.1;
            compGraph.Invalidate();
            eqGraph.SpectrumLive = lastStatus.FramesCaptured > 0;
            engine.Spectrum.Compute(engine.SampleRate, eqGraph.SpecFreqs, eqGraph.SpecDb, 0.75);
            eqGraph.Invalidate();
        }

        void UpdateStatus()
        {
            EngineStatus st = engine.GetStatus();
            bool fsChanged = st.SampleRate != lastStatus.SampleRate;
            lastStatus = st;
            if (fsChanged) UpdateEqDisplay();
            stateLabel.Text = AppStateText.Label(st.State);
            stateLabel.BackColor = Color.FromArgb(AppStateText.Argb(st.State));
            string outName = settings.OutputName.Length > 0 ? settings.OutputName : "aucune";
            stateMsg.Text = "Sortie : " + outName + "  —  " + st.Message;
            stateLabel.AccessibleDescription = st.Message;
            if (st.State != trayState)
            {
                trayState = st.State;
                tray.Icon = MakeIcon(st.State, 16);
            }
            string tt = "ClairSon — " + AppStateText.Label(st.State);
            tray.Text = tt.Length > 63 ? tt.Substring(0, 63) : tt;
            UpdateToggles();
            UpdateBanners(st);
        }

        void UpdateBanners(EngineStatus st)
        {
            List<KeyValuePair<string, Color>> want = new List<KeyValuePair<string, Color>>();
            if (st.State == AppState.Larsen)
                want.Add(new KeyValuePair<string, Color>("Larsen évité : les prothèses sont la sortie par défaut de Windows. Remettez les haut-parleurs du PC en sortie par défaut (icône du son près de l'horloge), ou activez la remise automatique dans Paramètres.", Theme.Warn));
            if (st.VolumeKnown && (st.OutputMuted || st.OutputVolume < 0.01f))
                want.Add(new KeyValuePair<string, Color>("La sortie des prothèses est " + (st.OutputMuted ? "en sourdine" : "à volume nul") + " dans Windows : vous n'entendrez rien. Rétablissez-la dans Windows (ClairSon ne touche jamais ce réglage).", Theme.Bad));
            if (st.HandsFree)
                want.Add(new KeyValuePair<string, Color>("Sortie en mode « mains libres » : qualité téléphone. Dans Teams, choisissez le micro et le haut-parleur du PC, et ici la sortie stéréo des prothèses.", Theme.Warn));
            if (settings.OutputId.Length == 0)
                want.Add(new KeyValuePair<string, Color>("Choisissez la sortie stéréo des prothèses dans la liste « Sortie ».", Theme.Accent2));
            string key = "";
            foreach (KeyValuePair<string, Color> kv in want) key += kv.Key + "|";
            if (key == bannerKey) return;
            bannerKey = key;
            foreach (Label b in banners) { Controls.Remove(b); b.Dispose(); }
            banners.Clear();
            foreach (KeyValuePair<string, Color> kv in want)
            {
                Label b = new Label();
                b.Text = kv.Key; b.BackColor = kv.Value; b.ForeColor = Color.Black; b.Font = Theme.UiBold;
                b.TextAlign = ContentAlignment.MiddleLeft; b.AutoEllipsis = true; b.Padding = new Padding(P(8), 0, P(8), 0);
                b.AccessibleRole = AccessibleRole.Alert; b.AccessibleName = "Avertissement"; b.AccessibleDescription = kv.Key;
                new ToolTip().SetToolTip(b, kv.Key);
                Controls.Add(b);
                banners.Add(b);
            }
            DoLayout();
        }

        void OnPower(object sender, Microsoft.Win32.PowerModeChangedEventArgs e)
        {
            if (e.Mode == Microsoft.Win32.PowerModes.Resume) engine.RequestRestart();   // F9
        }

        // ======================== paramètres ========================
        void ShowSettings()
        {
            using (SettingsForm f = new SettingsForm(this, engine, settings, appDir, S))
            {
                f.ShowDialog(this);
            }
            engine.SetVeille(settings.VeilleEnabled, settings.VeilleDelay);
            engine.SetAutoRestore(settings.AutoRestoreSpeakers);
            SetSystemSounds(settings.SystemSoundsToAids);
            ScheduleSave();
        }

        // ======================== enregistrement et sortie ========================
        void ScheduleSave() { if (loading) return; saveTimer.Stop(); saveTimer.Start(); }

        void SaveNow()
        {
            try
            {
                RememberWindow();
                settings.Params = cur.Clone();
                settings.FirstRunDone = true;
                settings.Save(dataDir);
            }
            catch { }
        }

        protected override void SetVisibleCore(bool value)
        {
            // démarrage réduit dans l'icône (F44) : la fenêtre n'apparaît pas
            if (startHidden && !IsHandleCreated) { CreateHandle(); value = false; startHidden = false; }
            base.SetVisibleCore(value);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            DoLayout();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            // F41 : fermer la fenêtre la réduit dans l'icône ; seul « Quitter » arrête l'application
            if (!quitting && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                RememberWindow();
                Hide();
                SaveNow();
                return;
            }
            base.OnFormClosing(e);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            Shutdown();
            base.OnFormClosed(e);
        }

        bool shutDown;
        void Shutdown()
        {
            if (shutDown) return;
            shutDown = true;
            uiTimer.Stop();
            Microsoft.Win32.SystemEvents.PowerModeChanged -= OnPower;
            SaveNow();
            engine.Stop();
            tray.Visible = false;
            tray.Dispose();
        }

        public void Quit()
        {
            quitting = true;
            Shutdown();
            Close();
            Application.ExitThread();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape) { Close(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }
    }
}
