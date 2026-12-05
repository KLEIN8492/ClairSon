// ClairSon — contrôles d'interface dessinés à la main : thème sombre, contraste élevé, accessibles (F39).
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;

namespace ClairSon
{
    /// <summary>
    /// Thème : quasi monochrome, la couleur porte un sens et un seul.
    /// bleu = vos réglages et la sélection ; vert = le son passe ; orange = attention ; rouge = erreur, limiteur.
    /// </summary>
    public static class Theme
    {
        public static readonly Color Back = Color.FromArgb(17, 18, 20);
        public static readonly Color Panel = Color.FromArgb(23, 24, 27);       // surface 1 : colonnes, cartes
        public static readonly Color Panel2 = Color.FromArgb(30, 32, 35);      // surface 2 : boutons, champs
        public static readonly Color Panel3 = Color.FromArgb(38, 40, 44);      // survol, rails
        public static readonly Color Panel4 = Color.FromArgb(48, 50, 55);      // interrupteur éteint
        public static readonly Color Grid = Color.FromArgb(31, 32, 35);        // trait fin (6 %)
        public static readonly Color GridStrong = Color.FromArgb(44, 45, 49);  // trait marqué (11 %)
        public static readonly Color Text = Color.FromArgb(236, 237, 238);
        public static readonly Color TextDim = Color.FromArgb(154, 158, 166);
        public static readonly Color Faint = Color.FromArgb(104, 108, 116);
        public static readonly Color Accent = Color.FromArgb(91, 157, 255);    // bleu : données, sélection
        public static readonly Color Accent2 = Accent;
        public static readonly Color Warn = Color.FromArgb(240, 162, 59);
        public static readonly Color Bad = Color.FromArgb(240, 82, 82);
        public static readonly Color Good = Color.FromArgb(62, 194, 122);
        public static readonly Color Disabled = Color.FromArgb(74, 77, 83);
        public static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        /// <summary>Échelle d'affichage (DPI / 96), fixée par la fenêtre principale.</summary>
        public static float S = 1f;

        static string family;
        static string Family
        {
            get
            {
                if (family == null)
                {
                    family = "Segoe UI";
                    try { using (Font t = new Font("Segoe UI Variable Text", 10f)) if (t.Name == "Segoe UI Variable Text") family = t.Name; } catch { }
                }
                return family;
            }
        }
        static Font ui, uiBold, big, small, caption, title, huge;
        public static Font Ui { get { if (ui == null) ui = new Font(Family, 10.5f, FontStyle.Regular, GraphicsUnit.Point); return ui; } }
        public static Font UiBold { get { if (uiBold == null) uiBold = new Font("Segoe UI Semibold", 10.5f, FontStyle.Regular, GraphicsUnit.Point); return uiBold; } }
        public static Font Small { get { if (small == null) small = new Font(Family, 9f, FontStyle.Regular, GraphicsUnit.Point); return small; } }
        public static Font Caption { get { if (caption == null) caption = new Font("Segoe UI Semibold", 8f, FontStyle.Regular, GraphicsUnit.Point); return caption; } }
        public static Font Title { get { if (title == null) title = new Font("Segoe UI Semibold", 12f, FontStyle.Regular, GraphicsUnit.Point); return title; } }
        public static Font Big { get { if (big == null) big = new Font("Segoe UI Semibold", 14f, FontStyle.Regular, GraphicsUnit.Point); return big; } }
        public static Font Huge { get { if (huge == null) huge = new Font("Segoe UI Semibold", 20f, FontStyle.Regular, GraphicsUnit.Point); return huge; } }

        public static string Db1(double v)
        {
            string s = v.ToString("0.0", Fr);
            if (v > 0.04) s = "+" + s;
            return s.Replace("-", "−");
        }

        /// <summary>Teinte douce : la couleur à « alpha » % sur le fond (pastilles, bandeaux).</summary>
        public static Color Tint(Color c, Color over, double alpha)
        {
            return Color.FromArgb((int)(over.R + (c.R - over.R) * alpha), (int)(over.G + (c.G - over.G) * alpha), (int)(over.B + (c.B - over.B) * alpha));
        }

        public static GraphicsPath Round(RectangleF r, float radius)
        {
            GraphicsPath gp = new GraphicsPath();
            float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
            if (d <= 0.5f) { gp.AddRectangle(r); return gp; }
            gp.AddArc(r.X, r.Y, d, d, 180, 90);
            gp.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            gp.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            gp.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            gp.CloseFigure();
            return gp;
        }

        public static void Fill(Graphics g, RectangleF r, float radius, Color c)
        {
            using (GraphicsPath gp = Round(r, radius)) using (SolidBrush b = new SolidBrush(c)) g.FillPath(b, gp);
        }

        public static void Stroke(Graphics g, RectangleF r, float radius, Color c, float width)
        {
            using (GraphicsPath gp = Round(r, radius)) using (Pen p = new Pen(c, width)) g.DrawPath(p, gp);
        }

        /// <summary>Bouton système (boîtes de dialogue) aux couleurs du thème.</summary>
        public static void Style(Button b)
        {
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderColor = GridStrong;
            b.FlatAppearance.MouseOverBackColor = Panel3;
            b.FlatAppearance.MouseDownBackColor = Panel4;
            b.BackColor = Panel2; b.ForeColor = Text; b.Font = Ui;
            b.UseVisualStyleBackColor = false;
            b.Cursor = Cursors.Hand;
        }

        public static void Toggle(Button b, bool on, Color onColor)
        {
            b.BackColor = on ? Text : Panel2;
            b.ForeColor = on ? Back : Text;
            b.FlatAppearance.BorderColor = on ? Text : GridStrong;
        }
    }

    /// <summary>Icône dessinée par le programme (pastille de couleur d'état + onde sonore).</summary>
    public static class IconArt
    {
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool DestroyIcon(IntPtr h);

        public static Bitmap Draw(Color c, int size)
        {
            Bitmap bmp = new Bitmap(size, size);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                using (SolidBrush b = new SolidBrush(c)) g.FillEllipse(b, 0.5f, 0.5f, size - 1.5f, size - 1.5f);
                using (Pen p = new Pen(Color.Black, Math.Max(1.6f, size / 10f)))
                {
                    float cx = size * 0.38f, cy = size / 2f;
                    g.DrawArc(p, cx - size * 0.12f, cy - size * 0.12f, size * 0.24f, size * 0.24f, -60, 120);
                    g.DrawArc(p, cx - size * 0.26f, cy - size * 0.26f, size * 0.52f, size * 0.52f, -60, 120);
                }
                using (SolidBrush d = new SolidBrush(Color.Black)) g.FillEllipse(d, size * 0.26f, size * 0.42f, size * 0.16f, size * 0.16f);
            }
            return bmp;
        }

        public static Icon Make(Color c, int size)
        {
            using (Bitmap bmp = Draw(c, size))
            {
                IntPtr h = bmp.GetHicon();
                Icon ic = (Icon)Icon.FromHandle(h).Clone();
                DestroyIcon(h);
                return ic;
            }
        }

        /// <summary>Écrit ClairSon.ico (PNG 256 px dans un conteneur ICO) pour les raccourcis.</summary>
        public static void SaveIco(string path)
        {
            using (Bitmap bmp = Draw(Color.FromArgb(AppStateText.Argb(AppState.Active)), 256))
            using (System.IO.MemoryStream png = new System.IO.MemoryStream())
            {
                bmp.Save(png, System.Drawing.Imaging.ImageFormat.Png);
                byte[] data = png.ToArray();
                using (System.IO.FileStream fs = new System.IO.FileStream(path, System.IO.FileMode.Create))
                using (System.IO.BinaryWriter w = new System.IO.BinaryWriter(fs))
                {
                    w.Write((short)0); w.Write((short)1); w.Write((short)1);
                    w.Write((byte)0); w.Write((byte)0); w.Write((byte)0); w.Write((byte)0);
                    w.Write((short)1); w.Write((short)32); w.Write(data.Length); w.Write(22);
                    w.Write(data);
                }
            }
        }
    }

    public enum SliderLook { Band, Big, Small }

    /// <summary>Curseur : glisser, molette ±pas, double-clic = valeur par défaut, flèches au clavier, valeur au survol.</summary>
    public sealed class ValueSlider : Control
    {
        public double Min = -15, Max = 15, Step = 0.5, Default;
        double value;
        public bool Vertical = true, Bipolar = true;
        /// <summary>Band = curseur d'EQ ; Big = volume ; Small = réglage horizontal fin.</summary>
        public SliderLook Look = SliderLook.Band;
        public string Unit = " dB";
        public Color Accent = Theme.Accent;
        public Func<double, string> Formatter;
        public event EventHandler ValueChanged;
        bool dragging, hover;
        static ToolTip tip;

        public ValueSlider()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            TabStop = true;
            BackColor = Theme.Panel;
            AccessibleRole = AccessibleRole.Slider;
            if (tip == null) { tip = new ToolTip(); tip.InitialDelay = 150; tip.ReshowDelay = 50; }
        }

        public double Value { get { return value; } }

        /// <summary>Change la valeur sans prévenir (mise à jour depuis le programme).</summary>
        public void SetValue(double v)
        {
            v = Db.Clamp(v, Min, Max);
            if (v == value) return;
            value = v;
            AccessibilityNotifyClients(AccessibleEvents.ValueChange, -1);
            Invalidate();
            if (hover) tip.SetToolTip(this, Display(value));
        }

        void UserSet(double v)
        {
            v = Db.Clamp(Math.Round(v / Step) * Step, Min, Max);
            if (v == value) return;
            SetValue(v);
            if (ValueChanged != null) ValueChanged(this, EventArgs.Empty);
        }

        public string Display(double v)
        {
            if (Formatter != null) return Formatter(v);
            return Theme.Db1(v) + Unit;
        }

        public string ValueText { get { return Display(value); } }

        SizeF Cap
        {
            get
            {
                float k = Theme.S;
                if (Look == SliderLook.Big) return Vertical ? new SizeF(34 * k, 14 * k) : new SizeF(18 * k, 30 * k);
                if (Look == SliderLook.Small) return Vertical ? new SizeF(16 * k, 10 * k) : new SizeF(10 * k, 18 * k);
                return Vertical ? new SizeF(Math.Min(22 * k, Width - 2), 10 * k) : new SizeF(10 * k, Math.Min(22 * k, Height - 2));
            }
        }

        Rectangle Track
        {
            get
            {
                SizeF cap = Cap;
                int pad = (int)Math.Ceiling((Vertical ? cap.Height : cap.Width) / 2) + 3;
                return Vertical ? new Rectangle(0, pad, Width, Math.Max(1, Height - 2 * pad)) : new Rectangle(pad, 0, Math.Max(1, Width - 2 * pad), Height);
            }
        }

        double FromPoint(Point p)
        {
            Rectangle t = Track;
            double f = Vertical ? 1 - (p.Y - t.Top) / (double)t.Height : (p.X - t.Left) / (double)t.Width;
            return Min + Db.Clamp(f, 0, 1) * (Max - Min);
        }

        float Pos(double v)
        {
            Rectangle t = Track;
            double f = (v - Min) / (Max - Min);
            return Vertical ? (float)(t.Bottom - f * t.Height) : (float)(t.Left + f * t.Width);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(BackColor);
            Rectangle t = Track;
            bool en = Enabled;
            float k = Theme.S;
            float thick = (Look == SliderLook.Big ? 6 : 4) * k;
            float c = Vertical ? Width / 2f : Height / 2f;
            RectangleF rail = Vertical ? new RectangleF(c - thick / 2, t.Top, thick, t.Height) : new RectangleF(t.Left, c - thick / 2, t.Width, thick);
            Theme.Fill(g, rail, thick / 2, Theme.Panel3);
            if (Bipolar && Min < 0 && Max > 0)
            {
                float z = Pos(0), w = 7 * k;
                using (Pen zp = new Pen(Theme.GridStrong, 1f))
                    if (Vertical) g.DrawLine(zp, c - thick / 2 - w, z, c + thick / 2 + w, z); else g.DrawLine(zp, z, c - thick / 2 - w, z, c + thick / 2 + w);
            }
            float from = Pos(Bipolar ? Math.Max(Min, Math.Min(Max, 0)) : Min), to = Pos(value);
            Color acc = !en ? Theme.Disabled : Accent;
            if (Math.Abs(to - from) > 0.5f)
            {
                RectangleF fr = Vertical ? new RectangleF(c - thick / 2, Math.Min(from, to), thick, Math.Abs(to - from))
                                         : new RectangleF(Math.Min(from, to), c - thick / 2, Math.Abs(to - from), thick);
                Theme.Fill(g, fr, thick / 2, acc);
            }
            SizeF cap = Cap;
            float grow = (hover || dragging) && en ? 1.1f : 1f;
            RectangleF kr = Vertical ? new RectangleF(c - cap.Width * grow / 2, to - cap.Height / 2, cap.Width * grow, cap.Height)
                                     : new RectangleF(to - cap.Width / 2, c - cap.Height * grow / 2, cap.Width, cap.Height * grow);
            Theme.Fill(g, new RectangleF(kr.X, kr.Y + 1 * k, kr.Width, kr.Height), 3 * k, Color.FromArgb(10, 10, 12));
            Theme.Fill(g, kr, 3 * k, en ? Theme.Text : Theme.Disabled);
            if (Focused && ShowFocusCues)
            {
                RectangleF fo = RectangleF.Inflate(kr, 3 * k, 3 * k);
                Theme.Stroke(g, fo, 5 * k, Theme.Accent, 2 * k);
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            if (e.Button == MouseButtons.Left && e.Clicks == 1) { dragging = true; Capture = true; UserSet(FromPoint(e.Location)); }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (dragging) UserSet(FromPoint(e.Location));
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            dragging = false; Capture = false; Invalidate();
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            dragging = false; Capture = false;
            UserSet(Default);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            UserSet(value + Math.Sign(e.Delta) * Step);
            HandledMouseEventArgs h = e as HandledMouseEventArgs;
            if (h != null) h.Handled = true;
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            hover = true; Invalidate();
            tip.SetToolTip(this, AccessibleName + " : " + Display(value));
        }

        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = false; Invalidate(); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        protected override bool IsInputKey(Keys k)
        {
            Keys kc = k & Keys.KeyCode;
            return kc == Keys.Up || kc == Keys.Down || kc == Keys.Left || kc == Keys.Right || base.IsInputKey(k);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            switch (e.KeyCode)
            {
                case Keys.Up: case Keys.Right: UserSet(value + Step); e.Handled = true; break;
                case Keys.Down: case Keys.Left: UserSet(value - Step); e.Handled = true; break;
                case Keys.PageUp: UserSet(value + Step * 6); e.Handled = true; break;
                case Keys.PageDown: UserSet(value - Step * 6); e.Handled = true; break;
                case Keys.Home: case Keys.Delete: UserSet(Default); e.Handled = true; break;
            }
        }

        protected override AccessibleObject CreateAccessibilityInstance() { return new SliderAccessible(this); }

        sealed class SliderAccessible : ControlAccessibleObject
        {
            readonly ValueSlider s;
            public SliderAccessible(ValueSlider s) : base(s) { this.s = s; }
            public override AccessibleRole Role { get { return AccessibleRole.Slider; } }
            public override string Value
            {
                get { return s.ValueText; }
                set
                {
                    double v;
                    string t = (value ?? "").Replace("dB", "").Replace("ms", "").Replace("−", "-").Replace(":1", "").Trim();
                    if (double.TryParse(t, NumberStyles.Float, Theme.Fr, out v) || double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out v)) s.UserSet(v);
                }
            }
        }
    }

    /// <summary>Courbe de l'égaliseur (réponse réelle) sur fond de spectre en direct (F14, F32).</summary>
    public sealed class EqGraph : Control
    {
        public double SampleRate = 48000;
        public double[] FilterGains = new double[31];
        public double[] Sliders = new double[31];
        public bool Dimmed;
        public double[] SpecFreqs = SpectrumAnalyzer.LogFrequencies(160, 20, 20000);
        public double[] SpecDb = new double[160];
        public bool SpectrumLive;
        const double DbRange = 18, SpecTop = 0, SpecBottom = -90;

        public EqGraph()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Panel;
            AccessibleRole = AccessibleRole.Graphic;
            AccessibleName = "Courbe de l'égaliseur et spectre du son envoyé";
            for (int i = 0; i < SpecDb.Length; i++) SpecDb[i] = -120;
        }

        RectangleF Plot { get { float k = Theme.S, l = 44 * k, r = 40 * k, t = 10 * k, b = 22 * k; return new RectangleF(l, t, Width - l - r, Height - t - b); } }

        float X(double f, RectangleF p) { return (float)(p.Left + Math.Log(f / 20.0) / Math.Log(1000.0) * p.Width); }
        float Y(double db, RectangleF p) { return (float)(p.Top + (DbRange - db) / (2 * DbRange) * p.Height); }
        float YS(double db, RectangleF p) { return (float)(p.Top + (SpecTop - db) / (SpecTop - SpecBottom) * p.Height); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            RectangleF p = Plot;
            if (p.Width < 20 || p.Height < 20) return;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            Font f = Theme.Small;
            // zone utile des prothèses : fond vert très léger
            using (SolidBrush z = new SolidBrush(Theme.Tint(Theme.Good, BackColor, 0.06)))
                g.FillRectangle(z, X(250, p), p.Top, X(4000, p) - X(250, p), p.Height);
            using (SolidBrush dim = new SolidBrush(Theme.Faint))
            using (Pen grid = new Pen(Theme.Grid, 1f))
            using (Pen strong = new Pen(Theme.GridStrong, 1.2f))
            {
                // spectre
                if (SpectrumLive)
                {
                    using (GraphicsPath sp = new GraphicsPath())
                    {
                        sp.AddLine(p.Left, p.Bottom, p.Left, p.Bottom);
                        for (int i = 0; i < SpecFreqs.Length; i++)
                        {
                            float y = YS(Math.Max(SpecBottom, Math.Min(SpecTop, SpecDb[i])), p);
                            sp.AddLine(X(SpecFreqs[i], p), y, X(SpecFreqs[i], p), y);
                        }
                        sp.AddLine(p.Right, p.Bottom, p.Right, p.Bottom);
                        sp.CloseFigure();
                        using (SolidBrush sb = new SolidBrush(Color.FromArgb(16, 255, 255, 255))) g.FillPath(sb, sp);
                    }
                }
                double[] fl = { 31.5, 63, 125, 250, 500, 1000, 2000, 4000, 8000, 16000 };
                string[] ft = { "31,5", "63", "125", "250", "500", "1k", "2k", "4k", "8k", "16k" };
                for (int i = 0; i < fl.Length; i++)
                {
                    float x = X(fl[i], p);
                    g.DrawLine(grid, x, p.Top, x, p.Bottom);
                    SizeF sz = g.MeasureString(ft[i], f);
                    g.DrawString(ft[i], f, dim, x - sz.Width / 2, p.Bottom + 2);
                }
                for (int d = -15; d <= 15; d += 5)
                {
                    float y = Y(d, p);
                    g.DrawLine(d == 0 ? strong : grid, p.Left, y, p.Right, y);
                    string s = (d > 0 ? "+" : "") + d.ToString().Replace("-", "−");
                    SizeF sz = g.MeasureString(s, f);
                    g.DrawString(s, f, dim, p.Left - sz.Width - 4, y - sz.Height / 2);
                }
                for (int d = 0; d >= -90; d -= 30)
                {
                    float y = YS(d, p);
                    string s = d.ToString().Replace("-", "−");
                    g.DrawString(s, f, dim, p.Right + 4, y - f.Height / 2f);
                }
                g.DrawString("dB", f, dim, 2, p.Top);
                SizeF dbfs = g.MeasureString("dBFS", f);
                g.DrawString("dBFS", f, dim, Width - dbfs.Width - 2, p.Bottom - dbfs.Height);
                // zone utile des prothèses
                using (Pen useful = new Pen(Theme.Tint(Theme.Good, BackColor, 0.6), 2f * Theme.S))
                {
                    float x0 = X(250, p), x1 = X(4000, p);
                    g.DrawLine(useful, x0, p.Bottom - 1, x1, p.Bottom - 1);
                }
                string leg = "bleu : réponse réelle de l'EQ · gris : spectre de sortie";
                SizeF ls = g.MeasureString(leg, f);
                g.DrawString(leg, f, dim, p.Right - ls.Width, p.Top);
            }
            // réponse réelle
            GraphicEqDesign d0 = GraphicEqDesign.For(SampleRate);
            int n = Math.Max(64, (int)p.Width / 2);
            PointF[] pts = new PointF[n];
            for (int i = 0; i < n; i++)
            {
                double fr = 20 * Math.Pow(1000, i / (double)(n - 1));
                double r = fr < SampleRate * 0.4999 ? d0.ResponseDb(FilterGains, fr) : 0;
                pts[i] = new PointF(X(fr, p), Y(Math.Max(-DbRange, Math.Min(DbRange, r)), p));
            }
            Color cc = Dimmed ? Theme.Disabled : Theme.Accent;
            using (Pen cp = new Pen(cc, 2.5f * Theme.S)) { cp.LineJoin = LineJoin.Round; g.DrawLines(cp, pts); }
            using (SolidBrush mb = new SolidBrush(Dimmed ? Theme.Disabled : Theme.Text))
            {
                for (int k = 0; k < 31; k++)
                {
                    if (GraphicEqDesign.Centers[k] > SampleRate * 0.46) continue;
                    float x = X(GraphicEqDesign.Centers[k], p), y = Y(Sliders[k], p);
                    float r = 2.5f * Theme.S;
                    g.FillEllipse(mb, x - r, y - r, 2 * r, 2 * r);
                }
            }
            if (Dimmed)
            {
                string msg = "Bypass : EQ et compresseur contournés (limiteur actif)";
                SizeF sz = g.MeasureString(msg, Theme.UiBold);
                using (SolidBrush b = new SolidBrush(Theme.Warn)) g.DrawString(msg, Theme.UiBold, b, p.Left + (p.Width - sz.Width) / 2, p.Top + 6);
            }
        }
    }

    /// <summary>Graphe du compresseur : entrée → sortie de la chaîne, tel que calculé par le traitement (F35).</summary>
    public sealed class CompGraph : Control
    {
        public ProcessingParams Params = new ProcessingParams();
        public bool Raw;
        public double LiveIn = -100, LiveOut = -100;
        public bool LiveLimited;

        public CompGraph()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Panel;
            AccessibleRole = AccessibleRole.Graphic;
            AccessibleName = "Graphe du compresseur : niveau d'entrée vers niveau de sortie";
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Font f = Theme.Small;
            float s = f.Height / 20f;
            float side = Math.Min(Width - 44 * s, Height - 30 * s);
            if (side < 30) return;
            RectangleF p = new RectangleF(40 * s, 6 * s, side, side);
            Func<double, float> X = delegate(double db) { return (float)(p.Left + (db + 60) / 60.0 * p.Width); };
            Func<double, float> Y = delegate(double db) { return (float)(p.Bottom - (Math.Max(-60, Math.Min(0, db)) + 60) / 60.0 * p.Height); };
            bool acting = Params.CompOn && !Raw;
            using (SolidBrush dim = new SolidBrush(Theme.TextDim))
            using (Pen grid = new Pen(Theme.Grid, 1f))
            {
                for (int d = -60; d <= 0; d += 12)
                {
                    g.DrawLine(grid, X(d), p.Top, X(d), p.Bottom);
                    g.DrawLine(grid, p.Left, Y(d), p.Right, Y(d));
                    string t = d.ToString().Replace("-", "−");
                    g.DrawString(t, f, dim, p.Left - g.MeasureString(t, f).Width - 2, Y(d) - f.Height / 2f);
                }
                g.DrawString("entrée (dBFS)", f, dim, p.Left, p.Bottom + 2);
                // diagonale « sans traitement »
                using (Pen diag = new Pen(Theme.Faint, 1f) { DashStyle = DashStyle.Dash }) g.DrawLine(diag, X(-60), Y(-60), X(0), Y(0));
                // plafond du limiteur
                using (Pen lim = new Pen(Theme.Bad, 1.5f) { DashStyle = DashStyle.Dot })
                {
                    g.DrawLine(lim, p.Left, Y(Processor.CeilingDb), p.Right, Y(Processor.CeilingDb));
                }
                if (Params.CompOn)
                {
                    // seuil et genou
                    float x0 = X(Params.Threshold - Params.KneeDb / 2), x1 = X(Params.Threshold + Params.KneeDb / 2);
                    using (SolidBrush kb = new SolidBrush(Color.FromArgb(acting ? 26 : 12, Theme.Accent))) g.FillRectangle(kb, x0, p.Top, Math.Max(1, x1 - x0), p.Height);
                    using (Pen tp = new Pen(acting ? Theme.Accent : Theme.Disabled, 1.2f)) g.DrawLine(tp, X(Params.Threshold), p.Top, X(Params.Threshold), p.Bottom);
                }
            }
            // courbe de la chaîne (même fonction que le traitement)
            PointF[] pts = new PointF[121];
            for (int i = 0; i <= 120; i++)
            {
                double x = -60 + i * 0.5;
                pts[i] = new PointF(X(x), Y(CompressorCurve.ChainOutDb(x, Params, Raw)));
            }
            using (Pen cp = new Pen(acting ? Theme.Accent : Theme.Disabled, 2.5f * Theme.S)) { cp.LineJoin = LineJoin.Round; g.DrawLines(cp, pts); }
            using (SolidBrush lb = new SolidBrush(Theme.Bad)) g.DrawString("plafond de sécurité −1 dBFS", f, lb, p.Left + 2, Y(Processor.CeilingDb) + 1);
            if (!acting)
            {
                string t = Raw ? "bypass" : "compresseur off";
                using (SolidBrush b = new SolidBrush(Theme.TextDim)) g.DrawString(t, Theme.UiBold, b, p.Left + 4, p.Top + p.Height * 0.55f);
            }
            // point en direct
            if (LiveIn > -60)
            {
                float lx = X(LiveIn), ly = Y(LiveOut);
                if (LiveLimited)
                {
                    using (SolidBrush b = new SolidBrush(Theme.Bad)) g.FillRectangle(b, lx - 6, ly - 6, 12, 12);
                    using (SolidBrush b = new SolidBrush(Theme.Bad)) g.DrawString("LIMITÉ", Theme.UiBold, b, Math.Min(lx + 8, p.Right - 60 * s), ly + 4);
                }
                else { using (SolidBrush b = new SolidBrush(Theme.Accent)) g.FillEllipse(b, lx - 6, ly - 6, 12, 12); using (Pen rp = new Pen(BackColor, 2f)) g.DrawEllipse(rp, lx - 6, ly - 6, 12, 12); }
            }
        }
    }

    /// <summary>Historique de la réduction de gain du compresseur, 5 dernières secondes (F36).</summary>
    public sealed class GrHistory : Control
    {
        readonly double[] hist = new double[125];
        int pos;
        public GrHistory()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Panel;
            AccessibleRole = AccessibleRole.Graphic;
            AccessibleName = "Historique de la réduction de gain sur 5 secondes";
        }

        public void Add(double grDb)
        {
            hist[pos] = grDb; pos = (pos + 1) % hist.Length;
            AccessibleDescription = "Réduction actuelle " + Theme.Db1(grDb) + " dB";
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Font f = Theme.Small;
            float s = f.Height / 20f;
            RectangleF p = new RectangleF(34 * s, f.Height + 4, Width - 38 * s, Height - f.Height - 10);
            if (p.Height < 10) return;
            using (SolidBrush dim = new SolidBrush(Theme.TextDim))
            using (Pen grid = new Pen(Theme.Grid, 1f))
            {
                g.DrawString("GR — réduction de gain (5 s)", f, dim, 0, 0);
                for (int d = 0; d <= 24; d += 6)
                {
                    float y = p.Top + d / 24f * p.Height;
                    g.DrawLine(grid, p.Left, y, p.Right, y);
                    g.DrawString(d == 0 ? "0" : "−" + d, f, dim, 0, y - f.Height / 2f);
                }
            }
            PointF[] pts = new PointF[hist.Length];
            for (int i = 0; i < hist.Length; i++)
            {
                double v = hist[(pos + i) % hist.Length];
                pts[i] = new PointF(p.Left + i / (float)(hist.Length - 1) * p.Width, p.Top + (float)(Math.Min(24, v) / 24 * p.Height));
            }
            using (GraphicsPath gp = new GraphicsPath())
            {
                gp.AddLine(p.Left, p.Top, p.Left, p.Top);
                gp.AddLines(pts);
                gp.AddLine(p.Right, p.Top, p.Right, p.Top);
                using (SolidBrush b = new SolidBrush(Color.FromArgb(40, Theme.Accent))) g.FillPath(b, gp);
            }
            using (Pen lp = new Pen(Theme.Accent, 2f)) g.DrawLines(lp, pts);
        }
    }

    /// <summary>Indicateurs de niveau d'entrée et de sortie, et voyant du limiteur (F37).</summary>
    public sealed class LevelMeters : Control
    {
        double inDb = -100, outDb = -100, inHold = -100, outHold = -100;
        bool limiting;
        DateTime limUntil;

        public LevelMeters()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Panel;
            AccessibleRole = AccessibleRole.Indicator;
            AccessibleName = "Niveaux d'entrée et de sortie";
        }

        public void Set(double inPeak, double outPeak, double limGrDb, bool sending)
        {
            double i = Db.ToDb(inPeak), o = sending ? Db.ToDb(outPeak) : -100;
            inDb = Math.Max(i, inDb - 1.2);
            outDb = Math.Max(o, outDb - 1.2);
            inHold = Math.Max(inDb, inHold - 0.25);
            outHold = Math.Max(outDb, outHold - 0.25);
            if (limGrDb > 0.1) limUntil = DateTime.UtcNow.AddMilliseconds(400);
            limiting = DateTime.UtcNow < limUntil;
            AccessibleDescription = "Entrée " + Theme.Db1(Math.Max(-60, inDb)) + " dBFS, sortie " + Theme.Db1(Math.Max(-60, outDb)) + " dBFS" + (limiting ? ", limiteur actif" : "");
            Invalidate();
        }

        public bool Limiting { get { return limiting; } }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            Font f = Theme.Small;
            int lh = f.Height;
            float top = lh + 4, bottom = Height - 2 * lh - 10;
            float barW = Math.Max(10, Width / 5f);
            float[] xs = { Width * 0.30f - barW / 2, Width * 0.72f - barW / 2 };
            double[] lv = { inDb, outDb }, hold = { inHold, outHold };
            string[] lab = { "Entrée", "Sortie" };
            using (SolidBrush dim = new SolidBrush(Theme.TextDim))
            {
                for (int k = 0; k < 2; k++)
                {
                    RectangleF r = new RectangleF(xs[k], top, barW, bottom - top);
                    using (SolidBrush bg = new SolidBrush(Theme.Panel2)) g.FillRectangle(bg, r);
                    double v = Math.Max(-60, Math.Min(0, lv[k]));
                    float h = (float)((v + 60) / 60 * r.Height);
                    Color c = v > -3 ? Theme.Bad : (v > -12 ? Theme.Accent : Theme.Good);
                    using (SolidBrush b = new SolidBrush(c)) g.FillRectangle(b, r.Left, r.Bottom - h, r.Width, h);
                    double hv = Math.Max(-60, Math.Min(0, hold[k]));
                    float hy = (float)(r.Bottom - (hv + 60) / 60 * r.Height);
                    using (Pen hp = new Pen(Theme.Text, 2f)) g.DrawLine(hp, r.Left, hy, r.Right, hy);
                    SizeF sz = g.MeasureString(lab[k], f);
                    g.DrawString(lab[k], f, dim, r.Left + r.Width / 2 - sz.Width / 2, 0);
                }
                for (int d = 0; d >= -60; d -= 20)
                {
                    float y = top + (float)(-d / 60.0 * (bottom - top));
                    g.DrawString(d == 0 ? "0" : "−" + (-d), f, dim, Width * 0.5f - g.MeasureString("−60", f).Width / 2, y - lh / 2f);
                }
            }
            // voyant du limiteur : couleur ET texte
            RectangleF led = new RectangleF(4, Height - 2 * lh - 4, Width - 8, 2 * lh);
            using (SolidBrush b = new SolidBrush(limiting ? Theme.Bad : Theme.Panel2)) g.FillRectangle(b, led);
            using (Pen bp = new Pen(limiting ? Theme.Bad : Theme.GridStrong)) g.DrawRectangle(bp, led.X, led.Y, led.Width, led.Height);
            string t = limiting ? "LIMITEUR\nACTIF" : "Limiteur\nau repos";
            StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            using (SolidBrush tb = new SolidBrush(limiting ? Color.White : Theme.TextDim)) g.DrawString(t, limiting ? Theme.UiBold : f, tb, led, sf);
        }
    }
}
