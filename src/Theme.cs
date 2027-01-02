using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace DesertEagle
{
    /// <summary>Les couleurs de l'appli : claires ou sombres, comme le mode des applications choisi dans Windows.</summary>
    static class Theme
    {
        public static bool Dark { get; private set; }

        public static Color Back => Dark ? Color.FromArgb(32, 32, 32) : Color.FromArgb(250, 250, 250);
        public static Color Surface => Dark ? Color.FromArgb(43, 43, 43) : Color.White;
        public static Color Hover => Dark ? Color.FromArgb(58, 58, 58) : Color.FromArgb(236, 236, 236);
        public static Color Selection => Dark ? Color.FromArgb(38, 62, 84) : Color.FromArgb(221, 235, 250);
        public static Color Text => Dark ? Color.FromArgb(242, 242, 242) : Color.FromArgb(26, 26, 26);
        public static Color Muted => Dark ? Color.FromArgb(172, 172, 172) : Color.FromArgb(96, 96, 96);
        public static Color Border => Dark ? Color.FromArgb(78, 78, 78) : Color.FromArgb(200, 200, 200);
        public static Color Line => Dark ? Color.FromArgb(56, 56, 56) : Color.FromArgb(235, 235, 235);
        public static Color Accent => Dark ? Color.FromArgb(96, 205, 255) : Color.FromArgb(0, 95, 184);
        public static Color OnAccent => Dark ? Color.Black : Color.White;
        public static Color Warning => Dark ? Color.FromArgb(252, 200, 92) : Color.FromArgb(157, 93, 0);
        public static Color Banner => Dark ? Color.FromArgb(67, 53, 25) : Color.FromArgb(255, 244, 206);
        public static Color Off => Dark ? Color.FromArgb(160, 160, 160) : Color.FromArgb(120, 120, 120);
        public static Color Locked => Dark ? Color.FromArgb(92, 92, 92) : Color.FromArgb(190, 190, 190);

        /// <summary>Relit le réglage de Windows. Vrai s'il a changé. Les menus suivent aussitôt.</summary>
        public static bool Refresh()
        {
            bool before = Dark;
            try
            {
                using (RegistryKey k = StartupUser.Open(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                    Dark = !SystemInformation.HighContrast && k?.GetValue("AppsUseLightTheme") is int light && light == 0;
            }
            catch { Dark = false; }
            ToolStripManager.Renderer = Dark ? new DarkRenderer() : new ToolStripProfessionalRenderer();
            return Dark != before;
        }

        /// <summary>Barre de titre. À rappeler à chaque changement de thème.</summary>
        public static void TitleBar(Form form)
        {
            int on = Dark ? 1 : 0;
            try { if (DwmSetWindowAttribute(form.Handle, 20, ref on, 4) != 0) DwmSetWindowAttribute(form.Handle, 19, ref on, 4); } catch { } // 19 : avant Windows 10 2004
        }

        /// <summary>Barres de défilement : Windows n'en propose de sombres que par ces fonctions non documentées. Sinon, elles restent claires.</summary>
        public static void ScrollBars(Control owner)
        {
            if (Environment.OSVersion.Platform != PlatformID.Win32NT) return;
            foreach (ScrollBar bar in owner.Controls.OfType<ScrollBar>())
                try
                {
                    if (Dark) { SetPreferredAppMode(1); AllowDarkModeForWindow(bar.Handle, true); }
                    SetWindowTheme(bar.Handle, Dark ? "DarkMode_Explorer" : "Explorer", null);
                }
                catch { }
        }

        /// <summary>Colore une fenêtre et tout ce qu'elle contient.</summary>
        public static void Apply(Control c)
        {
            switch (c)
            {
                case Field _: c.BackColor = Border; break;
                case TextBox _: c.BackColor = Surface; c.ForeColor = Text; break;
                case Button b: Flat(b); b.BackColor = Surface; b.ForeColor = Text; break;
                case Label _: c.ForeColor = c.Tag as string == "muted" ? Muted : Text; break;
                case RadioButton r: Flat(r); break;
                case CheckBox _: c.ForeColor = Text; break;
                case Form _: c.BackColor = Back; c.ForeColor = Text; break;
            }
            foreach (Control child in c.Controls) Apply(child);
            c.Invalidate();
        }

        static void Flat(ButtonBase b)
        {
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderColor = Border;
            b.FlatAppearance.MouseOverBackColor = b.FlatAppearance.MouseDownBackColor = Hover;
        }

        /// <summary>Bulle aux couleurs de l'appli, sur plusieurs lignes : tout texte coupé s'y lit en entier.</summary>
        public static ToolTip Tips()
        {
            const TextFormatFlags flags = TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.TextBoxControl;
            var font = new Font("Segoe UI", 9f);
            var tips = new ToolTip { OwnerDraw = true, AutoPopDelay = 30_000, InitialDelay = 400, ReshowDelay = 100 };
            tips.Popup += (s, e) =>
            {
                Size size = TextRenderer.MeasureText(tips.GetToolTip(e.AssociatedControl), font, new Size(font.Height * 32, int.MaxValue), flags);
                e.ToolTipSize = new Size(size.Width + font.Height, size.Height + font.Height * 2 / 3);
            };
            tips.Draw += (s, e) =>
            {
                using (var back = new SolidBrush(Surface)) e.Graphics.FillRectangle(back, e.Bounds);
                using (var pen = new Pen(Border)) e.Graphics.DrawRectangle(pen, 0, 0, e.Bounds.Width - 1, e.Bounds.Height - 1);
                TextRenderer.DrawText(e.Graphics, e.ToolTipText, font, Rectangle.Inflate(e.Bounds, -font.Height / 2, -font.Height / 3), Text, flags);
            };
            return tips;
        }

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
        static extern int SetWindowTheme(IntPtr window, string app, string ids);
        [DllImport("uxtheme.dll", EntryPoint = "#135")]
        static extern int SetPreferredAppMode(int mode);
        [DllImport("uxtheme.dll", EntryPoint = "#133")]
        static extern bool AllowDarkModeForWindow(IntPtr window, bool allow);

        sealed class DarkColors : ProfessionalColorTable
        {
            public override Color ToolStripDropDownBackground => Surface;
            public override Color ImageMarginGradientBegin => Surface;
            public override Color ImageMarginGradientMiddle => Surface;
            public override Color ImageMarginGradientEnd => Surface;
            public override Color MenuBorder => Border;
            public override Color MenuItemBorder => Hover;
            public override Color MenuItemSelected => Hover;
            public override Color MenuItemSelectedGradientBegin => Hover;
            public override Color MenuItemSelectedGradientEnd => Hover;
            public override Color SeparatorDark => Border;
            public override Color SeparatorLight => Border;
        }

        sealed class DarkRenderer : ToolStripProfessionalRenderer
        {
            public DarkRenderer() : base(new DarkColors()) { RoundedEdges = false; }

            protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
            {
                e.TextColor = e.Item.Enabled ? Theme.Text : Muted;
                // Le texte grisé d'origine ignore la couleur demandée
                TextRenderer.DrawText(e.Graphics, e.Text, e.TextFont, e.TextRectangle, e.TextColor, e.TextFormat);
            }

            protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e) { e.ArrowColor = Theme.Text; base.OnRenderArrow(e); }

            protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e) =>
                Tick(e.Graphics, e.ImageRectangle, Accent);
        }

        public static void Tick(Graphics g, Rectangle r, Color color)
        {
            SmoothingMode before = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var pen = new Pen(color, Math.Max(1.5f, r.Width / 8f)))
                g.DrawLines(pen, new[] { At(r, .22f, .52f), At(r, .42f, .72f), At(r, .78f, .30f) });
            g.SmoothingMode = before;
        }

        static PointF At(Rectangle r, float x, float y) => new PointF(r.X + r.Width * x, r.Y + r.Height * y);
    }

    /// <summary>Un cadre d'un pixel autour d'une zone de saisie.</summary>
    sealed class Field : Panel { }

    /// <summary>Case à cocher aux couleurs de l'appli (celle de Windows reste claire en mode sombre).</summary>
    sealed class Check : CheckBox
    {
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Parent?.BackColor ?? Theme.Back);
            int size = Math.Min(Height - 2, Font.Height - 1), y = (Height - size) / 2;
            var box = new Rectangle(0, y, size, size);
            using (var back = new SolidBrush(Checked ? Theme.Accent : Theme.Surface)) e.Graphics.FillRectangle(back, box);
            using (var pen = new Pen(Checked ? Theme.Accent : Theme.Off)) e.Graphics.DrawRectangle(pen, box);
            if (Checked) Theme.Tick(e.Graphics, box, Theme.OnAccent);
            var text = new Rectangle(size + Font.Height / 4, 0, Width - size - Font.Height / 4, Height);
            TextRenderer.DrawText(e.Graphics, Text, Font, text, Enabled ? ForeColor : Theme.Muted, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPrefix);
            if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(e.Graphics, text, ForeColor, Theme.Back);
        }

        public override Size GetPreferredSize(Size proposed)
        {
            Size text = TextRenderer.MeasureText(Text, Font);
            return new Size(text.Width + Font.Height * 5 / 4 + 2, text.Height + 4);
        }
    }

    /// <summary>Liste de choix : un bouton qui ouvre un menu (la liste déroulante de Windows reste claire en mode sombre).</summary>
    sealed class Choice : Button
    {
        string[] choices = new string[0];
        int selected = -1;
        public event EventHandler SelectedIndexChanged;

        public void Fill(string[] items)
        {
            choices = items;
            AutoSize = false;
            TextAlign = ContentAlignment.MiddleLeft;
            Width = Font.Height * 5 / 2 + items.Max(i => TextRenderer.MeasureText(i, Font).Width);
            Height = Font.Height * 7 / 4;
        }

        public int SelectedIndex
        {
            get => selected;
            set
            {
                if (selected == value) return;
                selected = value;
                Text = choices[value];
                SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            var menu = new ContextMenuStrip();
            for (int i = 0; i < choices.Length; i++)
            {
                int index = i;
                menu.Items.Add(new ToolStripMenuItem(choices[i], null, (s, a) => SelectedIndex = index) { Checked = i == selected });
            }
            menu.Closed += (s, a) => BeginInvoke((Action)menu.Dispose);
            menu.Show(this, 0, Height);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            int w = Font.Height / 2, x = Width - w * 2, y = (Height - w / 2) / 2;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var pen = new Pen(Theme.Muted, 1.5f)) e.Graphics.DrawLines(pen, new[] { new Point(x, y), new Point(x + w / 2, y + w / 2), new Point(x + w, y) });
        }
    }

    /// <summary>Question par oui ou non, aux couleurs de l'appli. « Non » est la réponse par défaut.</summary>
    sealed class AskForm : Form
    {
        AskForm(string title, string text, float scale)
        {
            Func<int, int> S = n => (int)Math.Round(n * scale);
            Text = title;
            Font = new Font("Segoe UI", 9.5f);
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = ShowInTaskbar = ShowIcon = false;
            StartPosition = FormStartPosition.CenterParent;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;

            var page = new TableLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 1, Padding = new Padding(S(20), S(18), S(20), S(14)) };
            page.Controls.Add(new Label { AutoSize = true, MaximumSize = new Size(S(420), 0), Text = text, UseMnemonic = false, Margin = new Padding(0, 0, 0, S(18)) });
            var row = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Anchor = AnchorStyles.Right, Margin = Padding.Empty };
            var yes = new Button { Text = L.T("startup.yes"), DialogResult = DialogResult.Yes, Size = new Size(S(110), S(32)), Margin = new Padding(0, 0, S(8), 0) };
            var no = new Button { Text = L.T("startup.no"), DialogResult = DialogResult.No, Size = new Size(S(110), S(32)), Margin = Padding.Empty };
            row.Controls.AddRange(new Control[] { yes, no });
            page.Controls.Add(row);
            Controls.Add(page);
            AcceptButton = CancelButton = no;
            ActiveControl = no;
            Theme.Apply(this);
            HandleCreated += (s, e) => Theme.TitleBar(this);
        }

        public static bool Ask(IWin32Window owner, string title, string text, float scale)
        {
            using (var f = new AskForm(title, text, scale)) return f.ShowDialog(owner) == DialogResult.Yes;
        }
    }
}
