// ClairSon — composants d'interface dessinés à la main, accessibles au clavier et aux lecteurs d'écran.
// Bouton, interrupteur en phrase, sélecteur segmenté, cartes de profils, pastille d'état, bandeau, vu-mètre.
// Mouvement : seulement là où il explique (interrupteur qui glisse, bouton qui s'enfonce), jamais au clavier.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace ClairSon
{
    /// <summary>Base : double tampon, survol, appui, focus, clic au clavier.</summary>
    public abstract class KitControl : Control
    {
        protected bool Hover, Pressed;
        public string Help;   // phrase d'aide affichée en bas de la fenêtre

        protected KitControl()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint
                   | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Theme.Back; ForeColor = Theme.Text; Font = Theme.Ui;
        }

        protected float K { get { return Theme.S; } }

        protected static void Smooth(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        }

        protected static void DrawText(Graphics g, string t, Font f, Color c, RectangleF r, StringAlignment h)
        {
            using (StringFormat sf = new StringFormat(StringFormatFlags.NoWrap))
            using (SolidBrush b = new SolidBrush(c))
            {
                sf.Alignment = h; sf.LineAlignment = StringAlignment.Center; sf.Trimming = StringTrimming.EllipsisCharacter;
                g.DrawString(t ?? "", f, b, r, sf);
            }
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); Hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); Hover = false; Pressed = false; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button == MouseButtons.Left) { Pressed = true; Invalidate(); } }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); Pressed = false; Invalidate(); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }
        protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate(); }

        protected void FocusRing(Graphics g, RectangleF r, float radius)
        {
            if (Focused && ShowFocusCues) Theme.Stroke(g, RectangleF.Inflate(r, -1, -1), radius, Theme.Accent, 2 * K);
        }
    }

    public enum ButtonKind { Normal, Ghost, Quiet, Primary, Link }
    public enum ButtonIcon { None, Pause, Play, Chevron }

    /// <summary>Bouton plat : s'enfonce légèrement à l'appui (retour immédiat), contour bleu au focus clavier.</summary>
    public sealed class FlatButton : KitControl
    {
        ButtonKind kind;
        bool on;
        public ButtonIcon Icon;
        public ButtonKind Kind { get { return kind; } set { kind = value; Invalidate(); } }
        /// <summary>État « enclenché » : rempli en clair.</summary>
        public bool On { get { return on; } set { if (on == value) return; on = value; Invalidate(); AccessibilityNotifyClients(AccessibleEvents.StateChange, -1); } }

        public FlatButton()
        {
            SetStyle(ControlStyles.Selectable, true);
            TabStop = true; Cursor = Cursors.Hand;
            AccessibleRole = AccessibleRole.PushButton;
        }

        public int PreferredWidth()
        {
            int w = TextRenderer.MeasureText(Text, Font).Width + (int)(28 * K);
            if (Icon == ButtonIcon.Pause || Icon == ButtonIcon.Play) w += (int)(22 * K);
            if (Icon == ButtonIcon.Chevron) w += (int)(16 * K);
            return w;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; Smooth(g);
            g.Clear(Parent != null ? Parent.BackColor : Theme.Back);
            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            if (Pressed && Enabled) r = RectangleF.Inflate(r, -1.2f * K, -1.2f * K);   // ≈ scale(0.97)
            float rad = 8 * K;
            bool filled = on || kind == ButtonKind.Primary && on;
            Color bg, fg, border;
            if (filled) { bg = Theme.Text; fg = Theme.Back; border = Theme.Text; }
            else if (kind == ButtonKind.Normal) { bg = Hover ? Theme.Panel3 : Theme.Panel2; fg = Theme.Text; border = Theme.GridStrong; }
            else if (kind == ButtonKind.Ghost) { bg = Hover ? Theme.Panel2 : Color.Empty; fg = Hover ? Theme.Text : Theme.TextDim; border = Theme.GridStrong; }
            else if (kind == ButtonKind.Primary) { bg = Hover ? Theme.Panel3 : Theme.Panel2; fg = Theme.Text; border = Theme.Accent; }
            else if (kind == ButtonKind.Link) { bg = Color.Empty; fg = Hover ? Theme.Text : Theme.Accent; border = Color.Empty; }
            else { bg = Hover ? Theme.Panel2 : Color.Empty; fg = Hover ? Theme.Text : Theme.TextDim; border = Color.Empty; }
            if (!Enabled) { fg = Theme.Disabled; }
            if (!bg.IsEmpty) Theme.Fill(g, r, rad, bg);
            if (!border.IsEmpty) Theme.Stroke(g, r, rad, border, 1f);
            RectangleF tr = r;
            if (Icon == ButtonIcon.Pause || Icon == ButtonIcon.Play)
            {
                float sz = 12 * K, tw = TextRenderer.MeasureText(Text, Font).Width;
                float x0 = r.X + (r.Width - (sz + 8 * K + tw)) / 2, y0 = r.Y + (r.Height - sz) / 2;
                using (SolidBrush b = new SolidBrush(fg))
                {
                    if (Icon == ButtonIcon.Pause)
                    {
                        g.FillRectangle(b, x0 + 1 * K, y0, 3.5f * K, sz);
                        g.FillRectangle(b, x0 + 7.5f * K, y0, 3.5f * K, sz);
                    }
                    else g.FillPolygon(b, new PointF[] { new PointF(x0 + 1 * K, y0), new PointF(x0 + sz, y0 + sz / 2), new PointF(x0 + 1 * K, y0 + sz) });
                }
                tr = new RectangleF(x0 + sz + 8 * K, r.Y, tw + 4, r.Height);
                DrawText(g, base.Text, Font, fg, tr, StringAlignment.Near);
            }
            else if (Icon == ButtonIcon.Chevron)
            {
                DrawText(g, base.Text, Font, fg, new RectangleF(r.X, r.Y, r.Width - 12 * K, r.Height), StringAlignment.Center);
                float cx = r.Right - 16 * K, cy = r.Y + r.Height / 2;
                using (Pen p = new Pen(fg, 1.5f * K)) g.DrawLines(p, new PointF[] { new PointF(cx - 4 * K, cy - 2 * K), new PointF(cx, cy + 2 * K), new PointF(cx + 4 * K, cy - 2 * K) });
            }
            else DrawText(g, base.Text, Font, fg, r, StringAlignment.Center);
            FocusRing(g, r, rad);
        }

        protected override bool IsInputKey(Keys k) { return (k & Keys.KeyCode) == Keys.Enter || base.IsInputKey(k); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) { e.Handled = true; OnClick(EventArgs.Empty); }
        }

        protected override AccessibleObject CreateAccessibilityInstance() { return new Acc(this); }
        sealed class Acc : ControlAccessibleObject
        {
            readonly FlatButton b;
            public Acc(FlatButton b) : base(b) { this.b = b; }
            public override string Name { get { return b.AccessibleName ?? b.Text; } }
            public override AccessibleStates State { get { return base.State | (b.on ? AccessibleStates.Pressed : 0); } }
            public override void DoDefaultAction() { b.OnClick(EventArgs.Empty); }
        }
    }

    /// <summary>Ligne « titre + explication + interrupteur ». Toute la ligne est cliquable.</summary>
    public sealed class SwitchRow : KitControl
    {
        bool check;
        float knob;   // 0 = arrêt, 1 = marche (animé)
        readonly Timer anim = new Timer();
        double animStart; float animFrom;
        public string Subtitle = "";
        public bool TopLine = true;
        public event EventHandler CheckedChanged;

        public SwitchRow()
        {
            SetStyle(ControlStyles.Selectable, true);
            TabStop = true; Cursor = Cursors.Hand;
            AccessibleRole = AccessibleRole.CheckButton;
            anim.Interval = 15;
            anim.Tick += delegate
            {
                double t = Math.Min(1, (Environment.TickCount - animStart) / 180.0);
                double ease = 1 - Math.Pow(1 - t, 3);   // ease-out : réagit tout de suite
                float target = check ? 1 : 0;
                knob = (float)(animFrom + (target - animFrom) * ease);
                if (t >= 1) { knob = target; anim.Stop(); }
                Invalidate();
            };
        }

        public bool Checked
        {
            get { return check; }
            set { if (check == value) return; check = value; knob = value ? 1 : 0; Invalidate(); AccessibilityNotifyClients(AccessibleEvents.StateChange, -1); }
        }

        void UserToggle()
        {
            if (!Enabled) return;
            check = !check;
            animFrom = knob; animStart = Environment.TickCount; anim.Start();
            AccessibilityNotifyClients(AccessibleEvents.StateChange, -1);
            if (CheckedChanged != null) CheckedChanged(this, EventArgs.Empty);
        }

        protected override void OnClick(EventArgs e) { base.OnClick(e); Focus(); UserToggle(); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) { e.Handled = true; UserToggle(); }
        }
        protected override bool IsInputKey(Keys k) { return (k & Keys.KeyCode) == Keys.Enter || base.IsInputKey(k); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; Smooth(g);
            g.Clear(BackColor);
            if (TopLine) using (Pen p = new Pen(Theme.Grid)) g.DrawLine(p, 0, 0, Width, 0);
            float sw = 44 * K, sh = 26 * K;
            RectangleF tr = new RectangleF(Width - sw - 2 * K, (Height - sh) / 2, sw, sh);
            float textW = tr.Left - 12 * K;
            bool sub = !string.IsNullOrEmpty(Subtitle);
            float lh = Theme.Ui.GetHeight(g), sh2 = Theme.Small.GetHeight(g);
            float y0 = (Height - (sub ? lh + sh2 : lh)) / 2;
            DrawText(g, base.Text, Theme.UiBold, Enabled ? Theme.Text : Theme.Disabled, new RectangleF(0, y0, textW, lh), StringAlignment.Near);
            if (sub) DrawText(g, Subtitle, Theme.Small, Theme.TextDim, new RectangleF(0, y0 + lh, textW, sh2), StringAlignment.Near);
            Color track = Enabled ? Theme.Tint(Theme.Accent, Theme.Panel4, knob) : Theme.Panel3;
            Theme.Fill(g, tr, sh / 2, track);
            float d = sh - 6 * K;
            float kx = tr.X + 3 * K + knob * (sw - 6 * K - d);
            using (SolidBrush b = new SolidBrush(Enabled ? Theme.Text : Theme.Disabled)) g.FillEllipse(b, kx, tr.Y + 3 * K, d, d);
            if (Focused && ShowFocusCues) Theme.Stroke(g, RectangleF.Inflate(tr, 3 * K, 3 * K), sh / 2 + 3 * K, Theme.Accent, 2 * K);
        }

        protected override AccessibleObject CreateAccessibilityInstance() { return new Acc(this); }
        sealed class Acc : ControlAccessibleObject
        {
            readonly SwitchRow r;
            public Acc(SwitchRow r) : base(r) { this.r = r; }
            public override string Name { get { return r.AccessibleName ?? r.Text; } }
            public override string Description { get { return r.Subtitle; } }
            public override AccessibleRole Role { get { return AccessibleRole.CheckButton; } }
            public override AccessibleStates State { get { return base.State | (r.check ? AccessibleStates.Checked : 0); } }
            public override void DoDefaultAction() { r.UserToggle(); }
        }
    }

    /// <summary>Sélecteur segmenté (onglets, vues). Flèches gauche/droite au clavier.</summary>
    public sealed class Segmented : KitControl
    {
        string[] items = new string[0];
        int sel, hot = -1;
        public bool Small;
        /// <summary>Pastille de couleur optionnelle après le texte (ex. compresseur en marche = vert).</summary>
        public Color[] Dots;
        public event EventHandler SelectedChanged;

        public Segmented()
        {
            SetStyle(ControlStyles.Selectable, true);
            TabStop = true; Cursor = Cursors.Hand;
            AccessibleRole = AccessibleRole.PageTabList;
        }

        public string[] Items { get { return items; } set { items = value ?? new string[0]; Dots = null; Invalidate(); } }
        public int SelectedIndex
        {
            get { return sel; }
            set { if (value == sel || value < 0 || value >= items.Length) return; sel = value; Invalidate(); AccessibilityNotifyClients(AccessibleEvents.Selection, sel); }
        }

        Font F { get { return Small ? Theme.Small : Theme.Ui; } }
        float Pad { get { return (Small ? 12 : 16) * K; } }
        float DotW(int i) { return Dots != null && i < Dots.Length && !Dots[i].IsEmpty ? 14 * K : 0; }

        public int PreferredWidth()
        {
            float w = 8 * K;
            for (int i = 0; i < items.Length; i++) w += TextRenderer.MeasureText(items[i], F).Width + 2 * Pad + DotW(i);
            return (int)Math.Ceiling(w);
        }

        RectangleF Seg(int i)
        {
            float total = 0; float[] ws = new float[items.Length];
            for (int j = 0; j < items.Length; j++) { ws[j] = TextRenderer.MeasureText(items[j], F).Width + 2 * Pad + DotW(j); total += ws[j]; }
            float scale = (Width - 8 * K) / Math.Max(1, total);
            float x = 4 * K;
            for (int j = 0; j < i; j++) x += ws[j] * scale;
            return new RectangleF(x, 4 * K, ws[i] * scale, Height - 8 * K);
        }

        int HitTest(Point p) { for (int i = 0; i < items.Length; i++) if (Seg(i).Contains(p)) return i; return -1; }

        void Pick(int i)
        {
            if (i < 0 || i >= items.Length || i == sel) return;
            sel = i; Invalidate();
            AccessibilityNotifyClients(AccessibleEvents.Selection, sel);
            if (SelectedChanged != null) SelectedChanged(this, EventArgs.Empty);
        }

        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); int h = HitTest(e.Location); if (h != hot) { hot = h; Invalidate(); } }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hot = -1; }
        protected override void OnMouseClick(MouseEventArgs e) { base.OnMouseClick(e); Focus(); Pick(HitTest(e.Location)); }
        protected override bool IsInputKey(Keys k) { Keys c = k & Keys.KeyCode; return c == Keys.Left || c == Keys.Right || base.IsInputKey(k); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Left) { Pick(sel - 1); e.Handled = true; }
            if (e.KeyCode == Keys.Right) { Pick(sel + 1); e.Handled = true; }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; Smooth(g);
            g.Clear(Parent != null ? Parent.BackColor : Theme.Back);
            RectangleF all = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            Theme.Fill(g, all, 10 * K, Theme.Panel);
            Theme.Stroke(g, all, 10 * K, Theme.GridStrong, 1f);
            for (int i = 0; i < items.Length; i++)
            {
                RectangleF r = Seg(i);
                bool on = i == sel;
                if (on) { Theme.Fill(g, r, 7 * K, Theme.Panel3); Theme.Stroke(g, r, 7 * K, Theme.GridStrong, 1f); }
                else if (i == hot) Theme.Fill(g, r, 7 * K, Theme.Panel2);
                Color fg = !Enabled ? Theme.Disabled : on ? Theme.Text : (i == hot ? Theme.Text : Theme.TextDim);
                float dw = DotW(i);
                RectangleF tr = new RectangleF(r.X, r.Y, r.Width - dw, r.Height);
                if (dw > 0) tr.X += dw / 2 - 2 * K;
                DrawText(g, items[i], F, fg, tr, StringAlignment.Center);
                if (dw > 0)
                {
                    float tw = TextRenderer.MeasureText(items[i], F).Width;
                    float cx = tr.X + tr.Width / 2 + tw / 2 + 6 * K, cy = r.Y + r.Height / 2, d = 7 * K;
                    using (SolidBrush b = new SolidBrush(Dots[i])) g.FillEllipse(b, cx, cy - d / 2, d, d);
                }
                if (on && Focused && ShowFocusCues) Theme.Stroke(g, r, 7 * K, Theme.Accent, 2 * K);
            }
        }

        protected override AccessibleObject CreateAccessibilityInstance() { return new Acc(this); }
        sealed class Acc : ControlAccessibleObject
        {
            readonly Segmented s;
            public Acc(Segmented s) : base(s) { this.s = s; }
            public override string Value { get { return s.sel < s.items.Length ? s.items[s.sel] : ""; } }
        }
    }

    public sealed class ProfileItem
    {
        public string Name, Desc;
        public ProfileItem(string n, string d) { Name = n; Desc = d; }
    }

    /// <summary>Profils en cartes (nom + à quoi il sert). Le choisi a un contour bleu ; « modifié » s'il a été retouché.</summary>
    public sealed class ProfileList : KitControl
    {
        List<ProfileItem> items = new List<ProfileItem>();
        string selected = "";
        bool modified;
        int hot = -1;
        float scroll;
        public event Action<string> Picked;

        public ProfileList()
        {
            SetStyle(ControlStyles.Selectable, true);
            TabStop = true; Cursor = Cursors.Hand;
            AccessibleRole = AccessibleRole.List;
            AccessibleName = "Profils";
        }

        public void SetItems(List<ProfileItem> l, string sel, bool mod)
        {
            items = l; selected = sel ?? ""; modified = mod;
            EnsureVisible(Index(selected));
            Invalidate();
            AccessibleDescription = selected + (modified ? " (modifié)" : "");
        }

        public void SetModified(bool mod) { if (mod == modified) return; modified = mod; Invalidate(); AccessibleDescription = selected + (modified ? " (modifié)" : ""); }

        int Index(string n) { for (int i = 0; i < items.Count; i++) if (items[i].Name == n) return i; return -1; }
        float CardH { get { return 50 * K; } }
        float Gap { get { return 5 * K; } }
        float ContentH { get { return items.Count * (CardH + Gap) - Gap; } }
        float MaxScroll { get { return Math.Max(0, ContentH - Height); } }
        RectangleF Card(int i) { return new RectangleF(0.5f, i * (CardH + Gap) - scroll + 0.5f, Width - (MaxScroll > 0 ? 8 * K : 0) - 1.5f, CardH); }

        void EnsureVisible(int i)
        {
            if (i < 0) return;
            float top = i * (CardH + Gap), bottom = top + CardH;
            if (top < scroll) scroll = top;
            if (bottom > scroll + Height) scroll = bottom - Height;
            scroll = Math.Max(0, Math.Min(MaxScroll, scroll));
        }

        int HitTest(Point p) { for (int i = 0; i < items.Count; i++) if (Card(i).Contains(p)) return i; return -1; }

        void Pick(int i)
        {
            if (i < 0 || i >= items.Count) return;
            EnsureVisible(i); Invalidate();
            if (Picked != null) Picked(items[i].Name);
        }

        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); int h = HitTest(e.Location); if (h != hot) { hot = h; Invalidate(); } }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hot = -1; }
        protected override void OnMouseClick(MouseEventArgs e) { base.OnMouseClick(e); Focus(); Pick(HitTest(e.Location)); }
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            scroll = Math.Max(0, Math.Min(MaxScroll, scroll - Math.Sign(e.Delta) * (CardH + Gap)));
            Invalidate();
            HandledMouseEventArgs h = e as HandledMouseEventArgs; if (h != null) h.Handled = true;
        }
        protected override void OnResize(EventArgs e) { base.OnResize(e); scroll = Math.Max(0, Math.Min(MaxScroll, scroll)); }
        protected override bool IsInputKey(Keys k) { Keys c = k & Keys.KeyCode; return c == Keys.Up || c == Keys.Down || base.IsInputKey(k); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            int i = Index(selected);
            if (e.KeyCode == Keys.Up) { Pick(Math.Max(0, i - 1)); e.Handled = true; }
            if (e.KeyCode == Keys.Down) { Pick(Math.Min(items.Count - 1, i + 1)); e.Handled = true; }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; Smooth(g);
            g.Clear(BackColor);
            float lh = Theme.UiBold.GetHeight(g), sh = Theme.Small.GetHeight(g);
            for (int i = 0; i < items.Count; i++)
            {
                RectangleF r = Card(i);
                if (r.Bottom < 0 || r.Top > Height) continue;
                bool on = items[i].Name == selected;
                Color bg = on ? Theme.Tint(Theme.Accent, Theme.Panel2, 0.10) : (i == hot ? Theme.Panel3 : Theme.Panel2);
                Theme.Fill(g, r, 10 * K, bg);
                Theme.Stroke(g, r, 10 * K, on ? Theme.Accent : Theme.Grid, 1f);
                float pad = 12 * K, y0 = r.Y + (r.Height - lh - sh) / 2;
                float tagW = 0;
                if (on && modified)
                {
                    string tag = "modifié";
                    float tw = TextRenderer.MeasureText(tag, Theme.Small).Width + 12 * K, th = 20 * K;
                    RectangleF tr = new RectangleF(r.Right - pad - tw, r.Y + (r.Height - th) / 2, tw, th);
                    Theme.Fill(g, tr, th / 2, Theme.Tint(Theme.Accent, bg, 0.18));
                    DrawText(g, tag, Theme.Small, Theme.Accent, tr, StringAlignment.Center);
                    tagW = tw + 8 * K;
                }
                DrawText(g, items[i].Name, Theme.UiBold, Theme.Text, new RectangleF(r.X + pad, y0, r.Width - 2 * pad - tagW, lh), StringAlignment.Near);
                DrawText(g, items[i].Desc, Theme.Small, Theme.TextDim, new RectangleF(r.X + pad, y0 + lh, r.Width - 2 * pad - tagW, sh), StringAlignment.Near);
                if (on && Focused && ShowFocusCues) Theme.Stroke(g, RectangleF.Inflate(r, -2, -2), 9 * K, Theme.Accent, 2 * K);
            }
            if (MaxScroll > 0)
            {
                float h = Height * Height / ContentH, y = scroll / MaxScroll * (Height - h);
                Theme.Fill(g, new RectangleF(Width - 4 * K, y, 4 * K, h), 2 * K, Theme.Panel4);
            }
        }
    }

    /// <summary>Pastille d'état : point + libellé, teinte douce de la couleur d'état.</summary>
    public sealed class StatusPill : KitControl
    {
        Color color = Theme.TextDim;
        public Color StateColor { get { return color; } set { if (color == value) return; color = value; Invalidate(); } }
        public StatusPill() { AccessibleRole = AccessibleRole.StatusBar; Font = Theme.Title; }

        public int PreferredWidth() { return TextRenderer.MeasureText(Text, Font).Width + (int)(46 * K); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; Smooth(g);
            g.Clear(Parent != null ? Parent.BackColor : Theme.Back);
            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            Theme.Fill(g, r, r.Height / 2, Theme.Tint(color, Theme.Back, 0.15));
            float d = 10 * K, cx = 16 * K, cy = Height / 2f;
            using (SolidBrush halo = new SolidBrush(Theme.Tint(color, Theme.Back, 0.35))) g.FillEllipse(halo, cx - d / 2 - 4 * K, cy - d / 2 - 4 * K, d + 8 * K, d + 8 * K);
            using (SolidBrush b = new SolidBrush(color)) g.FillEllipse(b, cx - d / 2, cy - d / 2, d, d);
            DrawText(g, base.Text, Font, color, new RectangleF(cx + d / 2 + 10 * K, 0, Width - cx - d / 2 - 14 * K, Height), StringAlignment.Near);
        }
    }

    /// <summary>Bandeau d'avertissement : fond teinté, trait de couleur à gauche, texte clair, action facultative.</summary>
    public sealed class Banner : KitControl
    {
        public Color Hue = Theme.Warn;
        public string Action;   // ex. « Configurer » : la bannière entière devient cliquable
        public Banner() { AccessibleRole = AccessibleRole.Alert; }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; Smooth(g);
            g.Clear(Parent != null ? Parent.BackColor : Theme.Back);
            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            Theme.Fill(g, r, 8 * K, Theme.Tint(Hue, Theme.Back, Hover && Action != null ? 0.2 : 0.13));
            Theme.Fill(g, new RectangleF(r.X, r.Y, 3 * K, r.Height), 1.5f * K, Hue);
            float aw = 0;
            if (!string.IsNullOrEmpty(Action))
            {
                aw = TextRenderer.MeasureText(Action, Theme.UiBold).Width + 20 * K;
                DrawText(g, Action + " ›", Theme.UiBold, Hue, new RectangleF(r.Right - aw - 8 * K, r.Y, aw, r.Height), StringAlignment.Far);
            }
            DrawText(g, base.Text, Theme.Ui, Theme.Text, new RectangleF(r.X + 14 * K, r.Y, r.Width - 28 * K - aw, r.Height), StringAlignment.Near);
        }
    }

    /// <summary>Vu-mètre de sortie horizontal + témoin « LIMITÉ » (rouge quand le limiteur agit).</summary>
    public sealed class OutMeter : KitControl
    {
        double db = -90, hold = -90; int holdTicks; bool limiting, live;
        public OutMeter() { AccessibleRole = AccessibleRole.Indicator; AccessibleName = "Niveau envoyé aux prothèses"; }

        public void Set(double peakLin, double limGrDb, bool sending)
        {
            double d = Db.ToDb(peakLin);
            db = sending ? (d > db ? d : Math.Max(d, db - 1.5)) : -90;
            if (db >= hold) { hold = db; holdTicks = 25; } else if (--holdTicks <= 0) hold = Math.Max(db, hold - 1);
            limiting = sending && limGrDb > 0.1; live = sending;
            AccessibleDescription = (sending ? Theme.Db1(Math.Max(-60, db)) + " dBFS" : "rien n'est envoyé") + (limiting ? ", limiteur actif" : "");
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; Smooth(g);
            g.Clear(BackColor);
            string tag = "LIMITÉ";
            float tw = TextRenderer.MeasureText(tag, Theme.Caption).Width + 12 * K, th = 20 * K;
            RectangleF tr = new RectangleF(Width - tw - 1, (Height - th) / 2, tw, th);
            if (limiting) Theme.Fill(g, tr, 4 * K, Theme.Bad);
            else Theme.Stroke(g, tr, 4 * K, Theme.GridStrong, 1f);
            DrawText(g, tag, Theme.Caption, limiting ? Theme.Back : Theme.Faint, tr, StringAlignment.Center);
            float bh = 6 * K;
            RectangleF bar = new RectangleF(0, (Height - bh) / 2, tr.Left - 10 * K, bh);
            Theme.Fill(g, bar, bh / 2, Theme.Panel3);
            if (live)
            {
                double f = Math.Max(0, Math.Min(1, (db + 60) / 60));
                if (f > 0.01) Theme.Fill(g, new RectangleF(bar.X, bar.Y, (float)(bar.Width * f), bh), bh / 2, Theme.Good);
                double fh = Math.Max(0, Math.Min(1, (hold + 60) / 60));
                if (fh > 0.02) using (SolidBrush b = new SolidBrush(Theme.Text)) g.FillRectangle(b, bar.X + (float)(bar.Width * fh) - 1.5f * K, bar.Y - 2 * K, 2 * K, bh + 4 * K);
            }
        }
    }

    /// <summary>Légende sous les curseurs de l'EQ : Graves / Médiums (zone utile) / Aigus, alignée sur les bandes.</summary>
    public sealed class ZoneStrip : KitControl
    {
        public float[] Splits = { 0.35f, 0.75f };   // fractions de largeur (fin des graves, fin des médiums)
        public ZoneStrip() { AccessibleRole = AccessibleRole.StaticText; Font = Theme.Small; }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; Smooth(g);
            g.Clear(BackColor);
            float gap = 6 * K;
            float[] xs = { 0, Splits[0] * Width, Splits[1] * Width, Width };
            string[] t = { "Graves", "Médiums — zone utile 250 Hz–4 kHz", "Aigus" };
            for (int i = 0; i < 3; i++)
            {
                float x0 = xs[i] + (i > 0 ? gap / 2 : 0), x1 = xs[i + 1] - (i < 2 ? gap / 2 : 0);
                bool voice = i == 1;
                using (Pen p = new Pen(voice ? Theme.Good : Theme.GridStrong, 2 * K)) g.DrawLine(p, x0, 1 * K, x1, 1 * K);
                DrawText(g, t[i], Font, voice ? Theme.Text : Theme.TextDim, new RectangleF(x0, 3 * K, x1 - x0, Height - 3 * K), StringAlignment.Center);
            }
        }
    }

    /// <summary>Liste déroulante aux couleurs du thème (dessinée par le programme).</summary>
    public static class Combo
    {
        public static ComboBox Make(string accName)
        {
            ComboBox cb = new ComboBox();
            cb.DropDownStyle = ComboBoxStyle.DropDownList; cb.FlatStyle = FlatStyle.Flat;
            cb.BackColor = Theme.Panel2; cb.ForeColor = Theme.Text; cb.Font = Theme.Ui;
            cb.DrawMode = DrawMode.OwnerDrawFixed;
            cb.ItemHeight = (int)(26 * Theme.S);
            cb.AccessibleName = accName;
            cb.DrawItem += delegate(object s, DrawItemEventArgs e)
            {
                bool sel = (e.State & DrawItemState.Selected) != 0;
                bool edit = (e.State & DrawItemState.ComboBoxEdit) != 0;
                using (SolidBrush b = new SolidBrush(sel && !edit ? Theme.Tint(Theme.Accent, Theme.Panel2, 0.25) : Theme.Panel2)) e.Graphics.FillRectangle(b, e.Bounds);
                if (e.Index < 0) return;
                string t = cb.GetItemText(cb.Items[e.Index]);
                TextRenderer.DrawText(e.Graphics, t, cb.Font, new Rectangle(e.Bounds.X + (int)(8 * Theme.S), e.Bounds.Y, e.Bounds.Width - (int)(10 * Theme.S), e.Bounds.Height),
                    Theme.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            };
            return cb;
        }
    }

    /// <summary>Surface simple (carte ou colonne) : fond, coins arrondis facultatifs, trait.</summary>
    public sealed class Surface : Panel
    {
        public float Radius;
        public Color Border = Theme.Grid;
        public bool LeftLine, RightLine, TopLine, BottomLine;
        public Surface()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Panel;
        }
        protected override void OnPaintBackground(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (Radius > 0)
            {
                g.Clear(Parent != null ? Parent.BackColor : Theme.Back);
                RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
                Theme.Fill(g, r, Radius, BackColor);
                Theme.Stroke(g, r, Radius, Border, 1f);
            }
            else
            {
                g.Clear(BackColor);
                using (Pen p = new Pen(Border))
                {
                    if (LeftLine) g.DrawLine(p, 0, 0, 0, Height);
                    if (RightLine) g.DrawLine(p, Width - 1, 0, Width - 1, Height);
                    if (TopLine) g.DrawLine(p, 0, 0, Width, 0);
                    if (BottomLine) g.DrawLine(p, 0, Height - 1, Width, Height - 1);
                }
            }
        }
    }
}
