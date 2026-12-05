// ClairSon — fenêtre principale (maquette v3) et icône de notification (F30–F44).
// En-tête : état + phrase + source/sortie. Colonne gauche : volume, profils, bypass.
// Droite : onglets EQ | Compresseur. Pied : aide contextuelle (survol), Paramètres, Aide.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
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

        const string DefaultHelp = "Survolez un réglage pour son explication. Molette : pas fin · double-clic : valeur par défaut · flèches au clavier.";

        // zones
        Surface hdr, left, ftr, cardGraph, cardFaders, cardComp, cardCurve;
        // en-tête
        StatusPill pill;
        Label lblSentence, lblRoute;
        FlatButton btnChange, btnPause;
        // colonne gauche
        FlatButton btnVolDown, btnVolUp, btnManage, btnSaveAs, btnRevert;
        ValueSlider volume;
        Label lblVolVal;
        OutMeter outMeter;
        ProfileList profiles;
        SwitchRow swBypass, swSys;
        ContextMenuStrip presetMenu;
        // droite
        Segmented tabs, segView;
        Label lblInfo;
        FlatButton btnFlat;
        readonly List<Banner> banners = new List<Banner>();
        EqGraph eqGraph;
        ValueSlider preGain;
        Label lblPre, lblPreVal;
        Panel faderSep;
        readonly ValueSlider[] band31 = new ValueSlider[31];
        readonly Label[] lab31 = new Label[31];
        readonly ValueSlider[] band10 = new ValueSlider[10];
        readonly Label[] lab10 = new Label[10];
        ZoneStrip zones;
        SwitchRow swComp;
        readonly ValueSlider[] comp = new ValueSlider[6];
        readonly Label[] compLab = new Label[6], compVal = new Label[6];
        CompGraph compGraph;
        GrHistory grHist;
        Label lblCurve;
        // pied
        Label lblHelpMark, lblHelp;
        FlatButton btnSettings, btnHelp;
        // icône
        NotifyIcon tray;
        ContextMenuStrip trayMenu;
        ToolStripMenuItem miOpen, miPause, miRaw, miSys, miRouting, miPresets, miQuit;
        readonly Dictionary<AppState, Icon> icons = new Dictionary<AppState, Icon>();
        AppState trayState = (AppState)(-1);

        readonly Timer uiTimer = new Timer(), saveTimer = new Timer();
        int tick;
        double grShown;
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

            using (Graphics g = CreateGraphics()) S = g.DpiX / 96f;
            Theme.S = S;   // avant toute création de contrôle (tailles des curseurs, listes)
            Text = "ClairSon — son du PC vers les prothèses";
            Font = Theme.Ui;
            BackColor = Theme.Back;
            ForeColor = Theme.Text;
            AutoScaleMode = AutoScaleMode.None;
            DoubleBuffered = true;
            KeyPreview = true;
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
            engine.SetSource(settings.SourceKind, settings.SourceApp, settings.SourceAppName, settings.SourceDeviceId);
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
        Surface MakeSurface(Control parent, Color back, float radius)
        {
            Surface s = new Surface();
            s.BackColor = back; s.Radius = radius * S;
            parent.Controls.Add(s);
            return s;
        }

        Label MakeLabel(Control parent, string text, Font font, Color color)
        {
            Label l = new Label();
            l.Text = text; l.AutoSize = false; l.ForeColor = color; l.BackColor = Color.Transparent;
            l.Font = font; l.TextAlign = ContentAlignment.MiddleLeft; l.UseMnemonic = false;
            parent.Controls.Add(l);
            return l;
        }

        FlatButton MakeButton(Control parent, string text, ButtonKind kind, string help, EventHandler click)
        {
            FlatButton b = new FlatButton();
            b.Text = text; b.Kind = kind; b.Help = help; b.AccessibleDescription = help;
            b.Click += click;
            parent.Controls.Add(b);
            return b;
        }

        ValueSlider MakeSlider(Control parent, string name, string desc, double min, double max, double step, double def, bool vertical, SliderLook look)
        {
            ValueSlider s = new ValueSlider();
            s.Min = min; s.Max = max; s.Step = step; s.Default = def; s.Vertical = vertical; s.Look = look;
            s.AccessibleName = name; s.AccessibleDescription = desc;
            parent.Controls.Add(s);
            return s;
        }

        SwitchRow MakeSwitch(Control parent, string text, string sub, string help)
        {
            SwitchRow r = new SwitchRow();
            r.Text = text; r.Subtitle = sub; r.Help = help; r.AccessibleName = text;
            parent.Controls.Add(r);
            return r;
        }

        void BuildControls()
        {
            hdr = MakeSurface(this, Theme.Back, 0); hdr.BottomLine = true;
            left = MakeSurface(this, Theme.Panel, 0); left.RightLine = true;
            ftr = MakeSurface(this, Theme.Back, 0); ftr.TopLine = true;
            cardGraph = MakeSurface(this, Theme.Panel, 10);
            cardFaders = MakeSurface(this, Theme.Panel, 10);
            cardComp = MakeSurface(this, Theme.Panel, 10);
            cardCurve = MakeSurface(this, Theme.Panel, 10);

            // ---- en-tête ----
            pill = new StatusPill(); pill.AccessibleName = "État de ClairSon";
            pill.Help = "Vert : le son est envoyé aux prothèses. Bleu : veille (rien à envoyer). Orange : attente ou larsen évité. Rouge : erreur.";
            hdr.Controls.Add(pill);
            lblSentence = MakeLabel(hdr, "", Theme.Title, Theme.Text); lblSentence.AutoEllipsis = true;
            lblRoute = MakeLabel(hdr, "", Theme.Small, Theme.TextDim); lblRoute.AutoEllipsis = true;
            lblRoute.AccessibleName = "Source et sortie";
            btnChange = MakeButton(hdr, "Changer la source ou la sortie", ButtonKind.Link,
                "Routing audio : tout le PC, une application (Teams…) ou le câble virtuel VB-CABLE, et la sortie des prothèses.", delegate { ShowRouting(); });
            btnPause = MakeButton(hdr, "Mettre en pause", ButtonKind.Normal,
                "Pause : plus rien n'est envoyé aux prothèses (le PC continue de jouer normalement).", delegate { SetPause(!engine.Paused); });
            btnPause.Icon = ButtonIcon.Pause;

            // ---- colonne gauche ----
            Label capVol = MakeLabel(left, "VOLUME DE SORTIE", Theme.Caption, Theme.Faint); capVol.Name = "capVol";
            btnVolDown = MakeButton(left, "−", ButtonKind.Normal, "Baisser le volume de 1 dB.", delegate { NudgeVolume(-1); });
            btnVolDown.AccessibleName = "Baisser le volume";
            btnVolUp = MakeButton(left, "+", ButtonKind.Normal, "Monter le volume de 1 dB.", delegate { NudgeVolume(1); });
            btnVolUp.AccessibleName = "Monter le volume";
            volume = MakeSlider(left, "Volume de sortie", "Volume envoyé aux prothèses, de −30 à +12 dB. Le limiteur −1 dBFS protège toujours les oreilles.",
                Limits.VolMin, Limits.VolMax, 0.5, 0, false, SliderLook.Big);
            volume.Bipolar = false;
            volume.ValueChanged += delegate { cur.VolumeDb = volume.Value; OnParamsChanged(false); };
            lblVolVal = MakeLabel(left, "", Theme.Huge, Theme.Text);
            outMeter = new OutMeter(); left.Controls.Add(outMeter);

            Label capProf = MakeLabel(left, "PROFILS", Theme.Caption, Theme.Faint); capProf.Name = "capProf";
            btnManage = MakeButton(left, "Gérer", ButtonKind.Quiet, "Enregistrer, renommer ou supprimer le profil utilisateur choisi.", delegate
            {
                presetMenu.Show(btnManage, new Point(0, btnManage.Height));
            });
            btnManage.Icon = ButtonIcon.Chevron;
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
            profiles = new ProfileList();
            profiles.Help = "Un profil = EQ + compresseur. Le volume n'en fait pas partie. « modifié » : retouché depuis son chargement.";
            profiles.Picked += delegate(string n)
            {
                // recliquer le profil en cours ne doit pas effacer les retouches : « Revenir à l'original » le fait
                if (n == settings.PresetName && IsModified()) { lblInfo.Text = "Retouches conservées · « Revenir à l'original » pour les annuler"; return; }
                LoadPreset(n);
            };
            left.Controls.Add(profiles);
            btnSaveAs = MakeButton(left, "Enregistrer sous…", ButtonKind.Primary, "Enregistrer le réglage actuel comme nouveau profil.", delegate { SavePreset(true); });
            btnRevert = MakeButton(left, "Revenir à l'original", ButtonKind.Ghost, "Annuler les retouches : recharger le profil tel qu'il était enregistré.", delegate { LoadPreset(settings.PresetName); });

            swBypass = MakeSwitch(left, "Bypass", "EQ et compresseur off (limiteur toujours actif)",
                "Bypass : compare avec le son d'origine. Le limiteur −1 dBFS reste actif.");
            swBypass.CheckedChanged += delegate { SetRaw(swBypass.Checked); };
            swSys = MakeSwitch(left, "Sons système → prothèses", "Bips et notifications Windows",
                "Coupé : les bips et notifications de Windows restent sur les haut-parleurs du PC.");
            swSys.CheckedChanged += delegate { SetSystemSounds(swSys.Checked); };

            // ---- droite : barre d'onglets ----
            tabs = new Segmented(); tabs.Items = new string[] { "EQ", "Compresseur" };
            tabs.AccessibleName = "Section"; tabs.Help = "EQ : égaliseur graphique 31 bandes. Compresseur : resserre l'écart entre sons faibles et forts.";
            tabs.SelectedChanged += delegate { UpdatePane(); };
            Controls.Add(tabs);
            lblInfo = MakeLabel(this, "", Theme.Small, Theme.TextDim); lblInfo.AutoEllipsis = true;
            lblInfo.AccessibleName = "Dernier réglage modifié";
            segView = new Segmented(); segView.Small = true; segView.Items = new string[] { "10 bandes", "31 bandes" };
            segView.AccessibleName = "Vue de l'EQ"; segView.Help = "10 bandes : une par octave (déplace 3 bandes à la fois). 31 bandes : tiers d'octave.";
            segView.SelectedChanged += delegate { settings.View10 = segView.SelectedIndex == 0; UpdateView(); ScheduleSave(); };
            Controls.Add(segView);
            btnFlat = MakeButton(this, "Flat", ButtonKind.Ghost, "Remettre toutes les bandes de l'EQ à 0 dB.", delegate
            {
                for (int i = 0; i < 31; i++) cur.Eq[i] = 0;
                lblInfo.Text = "EQ remis à plat";
                OnParamsChanged(true);
            });

            // ---- EQ ----
            eqGraph = new EqGraph(); cardGraph.Controls.Add(eqGraph);
            lblPre = MakeLabel(cardFaders, "Pré-gain", Theme.Small, Theme.TextDim); lblPre.TextAlign = ContentAlignment.MiddleCenter;
            lblPreVal = MakeLabel(cardFaders, "", Theme.Small, Theme.Text); lblPreVal.TextAlign = ContentAlignment.MiddleCenter;
            preGain = MakeSlider(cardFaders, "Pré-gain", "Gain avant l'EQ, de −24 à +6 dB : baissez-le si vous boostez beaucoup de bandes.", Limits.PreMin, Limits.PreMax, 0.5, 0, true, SliderLook.Band);
            preGain.ValueChanged += delegate { cur.PreGainDb = preGain.Value; lblInfo.Text = "Pré-gain : " + preGain.ValueText; OnParamsChanged(true); };
            faderSep = new Panel(); faderSep.BackColor = Theme.Grid; cardFaders.Controls.Add(faderSep);
            for (int k = 0; k < 31; k++)
            {
                int kk = k;
                string lbl = GraphicEqDesign.Labels[k];
                string hz = lbl.EndsWith("k") ? lbl.Replace("k", " kHz") : lbl + " Hz";
                ValueSlider s = MakeSlider(cardFaders, "Bande " + hz, "Bande " + hz + " : de −15 à +15 dB.", -15, 15, 0.5, 0, true, SliderLook.Band);
                s.ValueChanged += delegate { cur.Eq[kk] = band31[kk].Value; lblInfo.Text = "Bande " + hz + " : " + band31[kk].ValueText; OnParamsChanged(true); };
                band31[k] = s;
                Label l = MakeLabel(cardFaders, lbl, Theme.Caption, Theme.TextDim);
                l.TextAlign = ContentAlignment.MiddleCenter;
                lab31[k] = l;
            }
            for (int o = 0; o < 10; o++)
            {
                int oo = o;
                string lbl = GraphicEqDesign.OctaveLabels[o];
                string hz = lbl.EndsWith("k") ? lbl.Replace("k", " kHz") : lbl + " Hz";
                ValueSlider s = MakeSlider(cardFaders, "Octave " + hz, "Octave " + hz + " : déplace ses 3 bandes ; affiche leur moyenne.", -15, 15, 0.5, 0, true, SliderLook.Band);
                s.Formatter = delegate(double v) { return Theme.Db1(v) + " dB (moyenne)"; };
                s.ValueChanged += delegate
                {
                    GraphicEqDesign.SetOctave(cur.Eq, oo, band10[oo].Value);
                    lblInfo.Text = "Octave " + hz + " : " + Theme.Db1(GraphicEqDesign.OctaveMean(cur.Eq, oo)) + " dB";
                    OnParamsChanged(true);
                };
                band10[o] = s;
                Label l = MakeLabel(cardFaders, lbl, Theme.Small, Theme.TextDim);
                l.TextAlign = ContentAlignment.MiddleCenter;
                lab10[o] = l;
            }
            zones = new ZoneStrip();
            zones.Help = "La voix se joue surtout entre 250 Hz et 4 kHz : c'est là que l'EQ aide le plus à comprendre.";
            cardFaders.Controls.Add(zones);

            // ---- compresseur ----
            swComp = MakeSwitch(cardComp, "Compresseur", "", "Compresseur : rapproche les sons faibles et forts (voix plus régulière, moins de sursauts).");
            swComp.TopLine = false;
            swComp.CheckedChanged += delegate { if (loading) return; cur.CompOn = swComp.Checked; OnParamsChanged(true); };
            string[] names = { "Seuil", "Ratio", "Attaque", "Release", "Knee", "Makeup" };
            double[,] rng = { { Limits.ThrMin, Limits.ThrMax, 0.5, -24 }, { Limits.RatioMin, Limits.RatioMax, 0.1, 3 }, { Limits.AttMin, Limits.AttMax, 1, 10 },
                              { Limits.RelMin, Limits.RelMax, 5, 250 }, { Limits.KneeMin, Limits.KneeMax, 0.5, 6 }, { Limits.MakeupMin, Limits.MakeupMax, 0.5, 0 } };
            string[] desc = { "Seuil : niveau au-dessus duquel le compresseur agit (−60 à 0 dB).",
                              "Ratio : force de la compression (1:1 = rien, 20:1 = très fort).",
                              "Attaque : vitesse de réaction quand le son monte (1 à 200 ms).",
                              "Release : vitesse de retour quand le son redescend (20 à 1000 ms).",
                              "Knee : douceur de l'entrée en compression (0 = franc, 12 dB = très doux).",
                              "Makeup : gain ajouté après compression (0 à 24 dB)." };
            for (int i = 0; i < 6; i++)
            {
                int ii = i;
                compLab[i] = MakeLabel(cardComp, names[i], Theme.Ui, Theme.Text);
                ValueSlider s = MakeSlider(cardComp, names[i], desc[i], rng[i, 0], rng[i, 1], rng[i, 2], rng[i, 3], false, SliderLook.Small);
                s.Bipolar = false;
                if (i == 1) s.Formatter = delegate(double v) { return v.ToString("0.0", Theme.Fr) + ":1"; };
                else if (i == 2 || i == 3) s.Formatter = delegate(double v) { return v.ToString("0", Theme.Fr) + " ms"; };
                s.ValueChanged += delegate { SetCompParam(ii, comp[ii].Value); OnParamsChanged(true); };
                comp[i] = s;
                compVal[i] = MakeLabel(cardComp, "", Theme.Ui, Theme.Text);
                compVal[i].TextAlign = ContentAlignment.MiddleRight;
            }
            grHist = new GrHistory(); cardComp.Controls.Add(grHist);
            compGraph = new CompGraph(); cardCurve.Controls.Add(compGraph);
            lblCurve = MakeLabel(cardCurve, "Courbe de transfert (makeup et volume inclus). Point = signal actuel.", Theme.Small, Theme.TextDim);
            lblCurve.TextAlign = ContentAlignment.MiddleCenter;

            // ---- pied ----
            lblHelpMark = MakeLabel(ftr, "?", Theme.UiBold, Theme.Faint); lblHelpMark.TextAlign = ContentAlignment.MiddleCenter;
            lblHelp = MakeLabel(ftr, DefaultHelp, Theme.Small, Theme.TextDim); lblHelp.AutoEllipsis = true;
            lblHelp.AccessibleName = "Aide contextuelle";
            btnSettings = MakeButton(ftr, "Paramètres", ButtonKind.Quiet, "Veille, démarrage avec Windows, mises à jour et diagnostic.", delegate { ShowSettings(); });
            btnHelp = MakeButton(ftr, "Aide", ButtonKind.Quiet, "Ouvrir le mode d'emploi.", delegate { OpenManual(); });

            // ordre de tabulation logique
            int ti = 0;
            hdr.TabIndex = ti++; left.TabIndex = ti++; tabs.TabIndex = ti++; segView.TabIndex = ti++; btnFlat.TabIndex = ti++;
            cardGraph.TabIndex = ti++; cardFaders.TabIndex = ti++; cardComp.TabIndex = ti++; cardCurve.TabIndex = ti++; ftr.TabIndex = ti++;
            btnChange.TabIndex = 0; btnPause.TabIndex = 1;
            Control[] lorder = { btnVolDown, volume, btnVolUp, btnManage, profiles, btnSaveAs, btnRevert, swBypass, swSys };
            for (int i = 0; i < lorder.Length; i++) lorder[i].TabIndex = i;
            int fi = 0;
            preGain.TabIndex = fi++;
            for (int k = 0; k < 31; k++) band31[k].TabIndex = fi++;
            for (int o = 0; o < 10; o++) band10[o].TabIndex = fi++;
            swComp.TabIndex = 0;
            for (int i = 0; i < 6; i++) comp[i].TabIndex = i + 1;

            HookHelp(this);
        }

        // aide contextuelle : le survol d'un contrôle affiche son explication dans le pied de fenêtre
        void HookHelp(Control root)
        {
            foreach (Control c in root.Controls)
            {
                Control cc = c;
                string help = null;
                KitControl k = c as KitControl;
                if (k != null && !string.IsNullOrEmpty(k.Help)) help = k.Help;
                else if (c is ValueSlider) help = c.AccessibleDescription + " Molette : pas fin · double-clic : valeur par défaut.";
                if (help != null)
                {
                    string h = help;
                    cc.MouseEnter += delegate { lblHelp.Text = h; lblHelp.ForeColor = Theme.Text; };
                    cc.MouseLeave += delegate { lblHelp.Text = DefaultHelp; lblHelp.ForeColor = Theme.TextDim; };
                    cc.GotFocus += delegate { lblHelp.Text = h; lblHelp.ForeColor = Theme.Text; };
                }
                if (c.Controls.Count > 0) HookHelp(c);
            }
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

        void NudgeVolume(double db)
        {
            volume.SetValue(Math.Round(cur.VolumeDb + db));
            cur.VolumeDb = volume.Value;
            OnParamsChanged(false);
        }

        // ======================== mise en page ========================
        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (hdr != null) DoLayout();
        }

        static Control Child(Control parent, string name) { foreach (Control c in parent.Controls) if (c.Name == name) return c; return null; }

        void DoLayout()
        {
            if (ClientSize.Width < 200 || ClientSize.Height < 200) return;
            SuspendLayout();
            int W = ClientSize.Width, H = ClientSize.Height;
            int hdrH = P(76), ftrH = P(44), leftW = P(360), pad = P(24);

            // ---- en-tête ----
            hdr.SetBounds(0, 0, W, hdrH);
            int pw = pill.PreferredWidth();
            pill.SetBounds(pad, (hdrH - P(34)) / 2, pw, P(34));
            int bpw = Math.Max(P(170), btnPause.PreferredWidth());
            btnPause.SetBounds(W - pad - bpw, (hdrH - P(40)) / 2, bpw, P(40));
            int tx = pill.Right + P(16), tw = Math.Max(P(50), btnPause.Left - P(16) - tx);
            lblSentence.SetBounds(tx, P(12), tw, P(28));
            int rw = Math.Min(tw - P(10), TextRenderer.MeasureText(lblRoute.Text, Theme.Small).Width + P(4));
            int cw = btnChange.PreferredWidth();
            if (rw + cw > tw) rw = Math.Max(P(40), tw - cw);
            lblRoute.SetBounds(tx, P(42), rw, P(22));
            btnChange.SetBounds(tx + rw + P(4), P(40), Math.Min(cw, Math.Max(0, tw - rw)), P(26));

            // ---- pied ----
            ftr.SetBounds(0, H - ftrH, W, ftrH);
            int qb = Math.Max(P(90), btnSettings.PreferredWidth()), hb = Math.Max(P(64), btnHelp.PreferredWidth());
            btnHelp.SetBounds(W - pad - hb, P(6), hb, ftrH - P(12));
            btnSettings.SetBounds(btnHelp.Left - P(6) - qb, P(6), qb, ftrH - P(12));
            lblHelpMark.SetBounds(pad - P(6), 0, P(20), ftrH);
            lblHelp.SetBounds(pad + P(18), 0, Math.Max(10, btnSettings.Left - P(12) - pad - P(18)), ftrH);

            // ---- colonne gauche ----
            int LH = H - hdrH - ftrH;
            left.SetBounds(0, hdrH, leftW, LH);
            int iw = leftW - 2 * pad;
            Child(left, "capVol").SetBounds(pad, P(18), iw, P(18));
            int vb = P(44);
            btnVolDown.SetBounds(pad, P(42), vb, vb);
            btnVolUp.SetBounds(leftW - pad - vb, P(42), vb, vb);
            volume.SetBounds(btnVolDown.Right + P(10), P(42), btnVolUp.Left - P(10) - btnVolDown.Right - P(10), vb);
            lblVolVal.SetBounds(pad - P(3), P(96), P(132), P(44));
            outMeter.SetBounds(pad + P(136), P(106), iw - P(136), P(24));
            Child(left, "capProf").SetBounds(pad, P(160), iw / 2, P(24));
            int mw = btnManage.PreferredWidth();
            btnManage.SetBounds(leftW - pad - mw, P(156), mw, P(30));
            int swH = P(62);
            swSys.SetBounds(pad, LH - P(14) - swH, iw, swH);
            swBypass.SetBounds(pad, swSys.Top - swH, iw, swH);
            int byT = swBypass.Top - P(16) - P(40);
            int half = (iw - P(8)) / 2;
            btnSaveAs.SetBounds(pad, byT, half, P(40));
            btnRevert.SetBounds(pad + half + P(8), byT, iw - half - P(8), P(40));
            profiles.SetBounds(pad, P(192), iw, Math.Max(P(60), byT - P(12) - P(192)));

            // ---- droite ----
            int rx = leftW + pad, rwid = W - leftW - 2 * pad;
            int y = hdrH + P(16);
            foreach (Banner b in banners) { b.SetBounds(rx, y, rwid, P(40)); y += P(48); }
            int tabsW = tabs.PreferredWidth() + P(16);
            tabs.SetBounds(rx, y, tabsW, P(42));
            int fw = Math.Max(P(64), btnFlat.PreferredWidth());
            btnFlat.SetBounds(rx + rwid - fw, y + P(4), fw, P(34));
            int svw = segView.PreferredWidth() + P(8);
            segView.SetBounds(btnFlat.Left - P(10) - svw, y + P(4), svw, P(34));
            bool eq = tabs.SelectedIndex == 0;
            int infoRight = eq ? segView.Left - P(12) : rx + rwid;
            lblInfo.SetBounds(tabs.Right + P(16), y, Math.Max(10, infoRight - tabs.Right - P(16)), P(42));
            int top = y + P(42) + P(16), bottom = H - ftrH - P(20);
            int avail = bottom - top, gap = P(16);

            // EQ : graphe + curseurs
            int graphH = Math.Max(P(120), (int)(avail * 0.40));
            cardGraph.SetBounds(rx, top, rwid, graphH);
            eqGraph.SetBounds(P(10), P(10), rwid - P(20), graphH - P(20));
            int fy = top + graphH + gap;
            cardFaders.SetBounds(rx, fy, rwid, Math.Max(P(120), bottom - fy));
            LayoutFaders(cardFaders.Width, cardFaders.Height);

            // compresseur : réglages + courbe
            int lw = Math.Max(P(330), (rwid - gap) / 2);
            cardComp.SetBounds(rx, top, lw, avail);
            cardCurve.SetBounds(rx + lw + gap, top, rwid - lw - gap, avail);
            LayoutComp(lw, avail);
            int cvw = cardCurve.Width, cvh = cardCurve.Height;
            int side = Math.Max(P(100), Math.Min(cvw - P(32), cvh - P(72)));
            compGraph.SetBounds((cvw - side) / 2, P(16), side, side);
            lblCurve.SetBounds(P(12), compGraph.Bottom + P(8), cvw - P(24), P(40));

            ResumeLayout();
            Invalidate(true);
        }

        void LayoutFaders(int cw, int ch)
        {
            int ip = P(14);
            int valH = P(20), labH = P(20), zoneH = P(24);
            int sTop = ip + valH, sH = Math.Max(P(40), ch - sTop - labH - zoneH - ip);
            int colW = P(64);
            lblPreVal.SetBounds(ip, ip, colW, valH);
            preGain.SetBounds(ip + (colW - P(28)) / 2, sTop, P(28), sH);
            lblPre.SetBounds(ip - P(4), sTop + sH, colW + P(8), labH);
            faderSep.SetBounds(ip + colW + P(10), ip, 1, ch - 2 * ip);
            int bx = ip + colW + P(22), bw = cw - bx - ip;
            for (int k = 0; k < 31; k++)
            {
                int cx = bx + (int)((k + 0.5) * bw / 31.0);
                int sw = Math.Max(P(14), Math.Min(P(26), bw / 31 - P(3)));
                band31[k].SetBounds(cx - sw / 2, sTop, sw, sH);
                int lwid = Math.Max(P(20), bw / 31 + P(10));
                lab31[k].SetBounds(cx - lwid / 2, sTop + sH, lwid, labH);
                // étiquettes trop serrées : une sur deux, la voisine reste lisible au survol
                lab31[k].Visible = !settings.View10 && (bw / 31 >= P(30) || k % 2 == 0);
            }
            for (int o = 0; o < 10; o++)
            {
                int cx = bx + (int)((o + 0.5) * bw / 10.0);
                int sw = Math.Max(P(22), Math.Min(P(34), bw / 10 - P(10)));
                band10[o].SetBounds(cx - sw / 2, sTop, sw, sH);
                lab10[o].SetBounds(cx - P(32), sTop + sH, P(64), labH);
            }
            zones.SetBounds(bx, sTop + sH + labH, bw, zoneH);
            // zone utile 250 Hz–4 kHz : bandes 11 à 23 (31 bandes), octaves 3 à 7 (10 bandes)
            zones.Splits = settings.View10 ? new float[] { 3 / 10f, 8 / 10f } : new float[] { 11 / 31f, 24 / 31f };
            zones.Invalidate();
        }

        void LayoutComp(int cw, int ch)
        {
            int ip = P(18);
            swComp.SetBounds(ip, P(8), cw - 2 * ip, P(62));
            int rowH = P(40), y = P(80);
            int labW = P(76), valW = P(76);
            for (int i = 0; i < 6; i++)
            {
                compLab[i].SetBounds(ip, y, labW, rowH);
                comp[i].SetBounds(ip + labW, y, cw - 2 * ip - labW - valW, rowH);
                compVal[i].SetBounds(cw - ip - valW, y, valW, rowH);
                y += rowH;
            }
            y += P(10);
            grHist.SetBounds(ip, y, cw - 2 * ip, Math.Max(P(50), ch - y - ip));
        }

        void UpdatePane()
        {
            bool eq = tabs.SelectedIndex == 0;
            cardGraph.Visible = cardFaders.Visible = segView.Visible = btnFlat.Visible = eq;
            cardComp.Visible = cardCurve.Visible = !eq;
            if (lblInfo.Text.Length == 0 || lblInfo.Tag == null)
            {
                lblInfo.Text = eq ? "Glissez un curseur · molette = 0,5 dB · double-clic = 0" : "Le point sur la courbe suit le signal en direct.";
            }
            DoLayout();
        }

        void PlaceWindow()
        {
            MinimumSize = new Size(P(1040), P(700));
            Rectangle wa = Screen.FromPoint(new Point(settings.WinX == int.MinValue ? 0 : settings.WinX, settings.WinY == int.MinValue ? 0 : settings.WinY)).WorkingArea;
            int w = Math.Max(settings.WinW, 1040);
            int h = Math.Max(settings.WinH, 700);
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
            miRaw = new ToolStripMenuItem("Bypass", null, delegate { SetRaw(!raw); });
            miSys = new ToolStripMenuItem("Sons système → prothèses", null, delegate { SetSystemSounds(!settings.SystemSoundsToAids); });
            miRouting = new ToolStripMenuItem("Routing audio…", null, delegate { ShowMain(); ShowRouting(); });
            miPresets = new ToolStripMenuItem("Profils");
            miQuit = new ToolStripMenuItem("Quitter", null, delegate { Quit(); });
            trayMenu.Items.AddRange(new ToolStripItem[] { miOpen, miPause, miRaw, miSys, miPresets, miRouting, new ToolStripSeparator(), miQuit });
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
            miPause.Text = engine.Paused ? "Reprendre" : "Mettre en pause";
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
            ResolveOutput();
            RefreshPresetList();
            SyncSliders();
            segView.SelectedIndex = settings.View10 ? 0 : 1;
            UpdateView();
            UpdateToggles();
            loading = false;
            UpdatePane();
            UpdateEqDisplay();
        }

        void SyncSliders()
        {
            bool was = loading; loading = true;
            for (int k = 0; k < 31; k++) band31[k].SetValue(cur.Eq[k]);
            for (int o = 0; o < 10; o++) band10[o].SetValue(GraphicEqDesign.OctaveMean(cur.Eq, o));
            preGain.SetValue(cur.PreGainDb);
            volume.SetValue(cur.VolumeDb);
            swComp.Checked = cur.CompOn;
            for (int i = 0; i < 6; i++) comp[i].SetValue(GetCompParam(i));
            UpdateValueLabels();
            loading = was;
        }

        void UpdateValueLabels()
        {
            lblPreVal.Text = preGain.ValueText;
            lblVolVal.Text = volume.ValueText;
            for (int i = 0; i < 6; i++)
            {
                compVal[i].Text = comp[i].ValueText;
                comp[i].Enabled = cur.CompOn;
                compLab[i].ForeColor = cur.CompOn ? Theme.Text : Theme.Disabled;
                compVal[i].ForeColor = cur.CompOn ? Theme.Text : Theme.Disabled;
            }
            // pastille verte sur l'onglet quand le compresseur agit (couleur = signal qui passe)
            tabs.Dots = new Color[] { Color.Empty, cur.CompOn && !raw ? Theme.Good : Color.Empty };
            tabs.Invalidate();
        }

        void UpdateView()
        {
            bool ten = settings.View10;
            for (int k = 0; k < 31; k++) { band31[k].Visible = !ten; lab31[k].Visible = !ten; }
            for (int o = 0; o < 10; o++) { band10[o].Visible = ten; lab10[o].Visible = ten; }
            if (cardFaders.Width > 0) LayoutFaders(cardFaders.Width, cardFaders.Height);
        }

        void OnParamsChanged(bool soundChanged)
        {
            if (loading) return;
            cur.ClampAll();
            lblInfo.Tag = "touché";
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

        bool IsModified()
        {
            Preset p = presets.Find(settings.PresetName);
            return p == null || !cur.SameSoundAs(p.Params);
        }

        void UpdateModified()
        {
            bool mod = IsModified();
            profiles.SetModified(mod);
            btnRevert.Enabled = mod && presets.Find(settings.PresetName) != null;
        }

        static string ProfileDesc(Preset p)
        {
            if (!p.BuiltIn) return "Profil utilisateur";
            switch (p.Name)
            {
                case "Plat": return "Aucune correction";
                case "Graves +": return "Graves +6 à +8 dB sous 200 Hz";
                case "Voix claire": return "Présence 1–4 kHz, intelligibilité";
                case "Teams": return "Coupe-bas + voix, compresseur 3:1";
                default: return "Profil fourni";
            }
        }

        void RefreshPresetList()
        {
            if (presets.Find(settings.PresetName) == null) settings.PresetName = "Plat";
            List<ProfileItem> l = new List<ProfileItem>();
            foreach (Preset p in presets.All()) l.Add(new ProfileItem(p.Name, ProfileDesc(p)));
            profiles.SetItems(l, presets.Find(settings.PresetName).Name, IsModified());
            UpdateModified();
        }

        void LoadPreset(string name)
        {
            Preset p = presets.Find(name);
            if (p == null) return;
            double vol = cur.VolumeDb;   // le volume ne fait pas partie d'un profil
            cur = p.Params.Clone();
            cur.VolumeDb = vol;
            settings.PresetName = p.Name;
            SyncSliders();
            RefreshPresetList();
            loading = false;
            lblInfo.Text = "Profil « " + p.Name + " » chargé";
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
                name = Ask("Enregistrer le profil", "Nom du profil :", presets.IsBuiltinName(name) ? name + " (perso)" : name);
                if (string.IsNullOrEmpty(name)) return;
                if (presets.IsBuiltinName(name)) { Info("« " + name + " » est un profil fourni : choisissez un autre nom."); return; }
                if (presets.Find(name) != null && MessageBox.Show(this, "Remplacer le profil « " + name + " » ?", "ClairSon", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            }
            presets.SaveUser(name, cur);
            settings.PresetName = presets.Find(name).Name;
            SavePresetsNow();
            RefreshPresetList();
            ScheduleSave();
        }

        void RenamePreset()
        {
            string old = settings.PresetName;
            string name = Ask("Renommer le profil", "Nouveau nom :", old);
            if (string.IsNullOrEmpty(name) || name == old) return;
            if (!presets.Rename(old, name)) { Info("Impossible de renommer : ce nom est déjà pris ou réservé."); return; }
            settings.PresetName = name;
            SavePresetsNow();
            RefreshPresetList();
            ScheduleSave();
        }

        void DeletePreset()
        {
            string name = settings.PresetName;
            if (MessageBox.Show(this, "Supprimer le profil « " + name + " » ?\nLe son actuel est conservé.", "ClairSon", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            if (!presets.Delete(name)) return;
            settings.PresetName = "Plat";
            SavePresetsNow();
            RefreshPresetList();
            ScheduleSave();
        }

        void SavePresetsNow()
        {
            try { presets.Save(dataDir); }
            catch (Exception ex) { Info("Les profils n'ont pas pu être enregistrés : " + ex.Message); }
        }

        /// <summary>Après un nouvel appairage l'identifiant Bluetooth change : on retrouve la sortie par son nom.</summary>
        void ResolveOutput()
        {
            outputs = engine.ListOutputs();
            string def = engine.DefaultOutputId();
            foreach (DeviceInfo d in outputs)
                if (string.Equals(d.Id, settings.OutputId, StringComparison.OrdinalIgnoreCase)) return;
            if (settings.OutputName.Length == 0) return;
            foreach (DeviceInfo d in outputs)
                if (d.Name == settings.OutputName && !string.Equals(d.Id, def, StringComparison.OrdinalIgnoreCase))
                {
                    settings.OutputId = d.Id; engine.SetOutput(d.Id, d.Name); ScheduleSave();
                    return;
                }
        }

        void ShowRouting()
        {
            using (RoutingForm f = new RoutingForm(engine, settings, dataDir, S))
            {
                if (f.ShowDialog(this) != DialogResult.OK) return;
            }
            engine.SetSource(settings.SourceKind, settings.SourceApp, settings.SourceAppName, settings.SourceDeviceId);
            engine.SetOutput(settings.OutputId, settings.OutputName);
            SaveNow();
            UpdateStatus();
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
            UpdateValueLabels();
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
            swSys.Checked = settings.SystemSoundsToAids;
            swBypass.Checked = raw;
            bool paused = engine.Paused;
            string t = paused ? "Reprendre" : "Mettre en pause";
            if (btnPause.Text != t)
            {
                btnPause.Text = t;
                btnPause.Icon = paused ? ButtonIcon.Play : ButtonIcon.Pause;
                btnPause.Kind = paused ? ButtonKind.Primary : ButtonKind.Normal;
                btnPause.Invalidate();
                if (hdr.Width > 0) DoLayout();
            }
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
            outMeter.Set(m.OutPeak, m.LimGrDb, sending);
            if (tabs.SelectedIndex == 1)
            {
                grHist.Add(m.CompGrDb);
                compGraph.LiveIn = Db.ToDb(m.CompInPeak);
                compGraph.LiveOut = Db.ToDb(m.OutPeak);
                compGraph.LiveLimited = m.LimGrDb > 0.1;
                compGraph.Invalidate();
                grShown = Math.Max(m.CompGrDb, grShown * 0.9);
                if (tick % 5 == 0)
                {
                    string sub = !cur.CompOn ? "Off : le signal passe sans compression" :
                        raw ? "Contourné (bypass)" :
                        "Genou " + (cur.KneeDb >= 3 ? "souple" : "franc") + " · GR actuelle " + (grShown > 0.05 ? "−" + grShown.ToString("0.0", Theme.Fr) : "0,0") + " dB";
                    if (swComp.Subtitle != sub) { swComp.Subtitle = sub; swComp.Invalidate(); }
                }
            }
            else
            {
                eqGraph.SpectrumLive = lastStatus.FramesCaptured > 0;
                engine.Spectrum.Compute(engine.SampleRate, eqGraph.SpecFreqs, eqGraph.SpecDb, 0.75);
                eqGraph.Invalidate();
            }
        }

        void UpdateStatus()
        {
            EngineStatus st = engine.GetStatus();
            bool fsChanged = st.SampleRate != lastStatus.SampleRate;
            lastStatus = st;
            if (fsChanged) UpdateEqDisplay();
            string label = AppStateText.Label(st.State);
            Color col = Color.FromArgb(AppStateText.Argb(st.State));
            bool relayout = false;
            if (pill.Text != label) { pill.Text = label; relayout = true; }
            pill.StateColor = col;
            pill.AccessibleDescription = st.Message;
            if (lblSentence.Text != st.Message) lblSentence.Text = st.Message;
            string outName = settings.OutputName.Length > 0 ? settings.OutputName : "aucune";
            string route = "Source : " + RoutingForm.Describe(settings) + "   ·   Sortie : " + outName;
            if (st.State == AppState.Active && st.LatencyMs > 0) route += "   ·   latence " + st.LatencyMs.ToString("0", Theme.Fr) + " ms";
            if (lblRoute.Text != route) { lblRoute.Text = route; relayout = true; }
            if (st.State != trayState)
            {
                trayState = st.State;
                tray.Icon = MakeIcon(st.State, 16);
            }
            string tt = "ClairSon — " + label;
            tray.Text = tt.Length > 63 ? tt.Substring(0, 63) : tt;
            UpdateToggles();
            if (!UpdateBanners(st) && relayout) DoLayout();
        }

        sealed class BannerSpec
        {
            public string Text, Action; public Color Hue; public MethodInvoker Do;
            public BannerSpec(string t, Color h, string a, MethodInvoker d) { Text = t; Hue = h; Action = a; Do = d; }
        }

        bool UpdateBanners(EngineStatus st)
        {
            List<BannerSpec> want = new List<BannerSpec>();
            if (settings.OutputId.Length == 0)
                want.Add(new BannerSpec("Aucune sortie choisie : indiquez la sortie stéréo des prothèses.", Theme.Accent, "Configurer", delegate { ShowRouting(); }));
            if (st.State == AppState.Larsen)
                want.Add(new BannerSpec("Larsen évité : les prothèses sont la sortie par défaut de Windows. Remettez les haut-parleurs du PC en sortie par défaut, ou passez par le câble virtuel.", Theme.Warn, "Routing", delegate { ShowRouting(); }));
            if (st.VolumeKnown && (st.OutputMuted || st.OutputVolume < 0.01f))
                want.Add(new BannerSpec("La sortie des prothèses est " + (st.OutputMuted ? "en sourdine" : "à volume nul") + " dans Windows : rétablissez-la (ClairSon ne touche jamais ce réglage).", Theme.Bad, null, null));
            if (st.HandsFree)
                want.Add(new BannerSpec("Sortie en mode « mains libres » : qualité téléphone. Choisissez la sortie stéréo des prothèses.", Theme.Warn, "Routing", delegate { ShowRouting(); }));
            string key = "";
            foreach (BannerSpec b in want) key += b.Text + "|";
            if (key == bannerKey) return false;
            bannerKey = key;
            foreach (Banner b in banners) { Controls.Remove(b); b.Dispose(); }
            banners.Clear();
            foreach (BannerSpec spec in want)
            {
                Banner b = new Banner();
                b.Text = spec.Text; b.Hue = spec.Hue; b.Action = spec.Action;
                b.AccessibleName = "Avertissement"; b.AccessibleDescription = spec.Text; b.Help = spec.Text;
                if (spec.Do != null) { MethodInvoker d = spec.Do; b.Cursor = Cursors.Hand; b.Click += delegate { d(); }; }
                string h = spec.Text;
                b.MouseEnter += delegate { lblHelp.Text = h; lblHelp.ForeColor = Theme.Text; };
                b.MouseLeave += delegate { lblHelp.Text = DefaultHelp; lblHelp.ForeColor = Theme.TextDim; };
                Controls.Add(b);
                banners.Add(b);
            }
            DoLayout();
            return true;
        }

        void OnPower(object sender, Microsoft.Win32.PowerModeChangedEventArgs e)
        {
            if (e.Mode == Microsoft.Win32.PowerModes.Resume) engine.RequestRestart();   // F9
        }

        // ======================== paramètres et aide ========================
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

        /// <summary>Mode d'emploi : à côté du programme (paquet zip) ou extrait de l'exe (ressource intégrée).</summary>
        void OpenManual()
        {
            try
            {
                string path = Path.Combine(appDir, "MODE-EMPLOI.txt");
                if (!File.Exists(path))
                {
                    path = Path.Combine(dataDir, "MODE-EMPLOI.txt");
                    using (Stream s = typeof(MainForm).Assembly.GetManifestResourceStream("ClairSon.MODE-EMPLOI.txt"))
                    {
                        if (s == null) { Info("Le mode d'emploi est introuvable. Il est aussi sur la page GitHub de ClairSon."); return; }
                        using (FileStream f = File.Create(path)) s.CopyTo(f);
                    }
                }
                Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
            }
            catch (Exception ex) { Info("Le mode d'emploi n'a pas pu s'ouvrir : " + ex.Message); }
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
            // premier lancement : on commence par le routing (source + sortie des prothèses)
            if (settings.OutputId.Length == 0) BeginInvokeSafe(delegate { ShowRouting(); });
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
