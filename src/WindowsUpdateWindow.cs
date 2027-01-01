using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace DesertEagle
{
    /// <summary>
    /// La fenêtre Windows Update : l'état de chaque élément, le blocage et le rétablissement.
    /// Elle tourne dans son propre processus administrateur, pour que Windows ne pose sa question qu'une fois.
    /// Si l'utilisateur refuse, elle s'ouvre quand même, en lecture seule.
    /// </summary>
    sealed class WindowsUpdateWindow : Form
    {
        static readonly bool Dark = UsesDarkTheme();
        static readonly Color Back = Dark ? Color.FromArgb(32, 32, 32) : Color.FromArgb(243, 243, 243);
        static readonly Color Card = Dark ? Color.FromArgb(45, 45, 45) : Color.White;
        static readonly Color Ink = Dark ? Color.White : Color.FromArgb(27, 27, 27);
        static readonly Color Dim = Dark ? Color.FromArgb(190, 190, 190) : Color.FromArgb(95, 95, 95);
        static readonly Color Green = Dark ? Color.FromArgb(108, 203, 95) : Color.FromArgb(15, 123, 15);
        static readonly Color Amber = Dark ? Color.FromArgb(252, 185, 60) : Color.FromArgb(157, 93, 0);
        static readonly Color Red = Dark ? Color.FromArgb(255, 153, 164) : Color.FromArgb(196, 43, 28);
        static readonly Color Accent = Color.FromArgb(0, 95, 184);

        readonly bool admin = WindowsUpdate.IsAdmin;
        readonly float scale;
        readonly Label head = new Label(), detail = new Label();
        readonly Button restoreAll, blockAll, elevate, refresh, log;
        readonly Panel list = new Panel { AutoScroll = true };
        readonly Font text, strong, title;
        bool busy;

        public WindowsUpdateWindow()
        {
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) scale = g.DpiX / 96f;
            text = new Font("Segoe UI", S(13), GraphicsUnit.Pixel);
            strong = new Font("Segoe UI Semibold", S(14), GraphicsUnit.Pixel);
            title = new Font("Segoe UI Semibold", S(24), GraphicsUnit.Pixel);

            Text = L.T("wu.window");
            Icon = Icon.ExtractAssociatedIcon(AppInfo.CurrentExe);
            Font = text; BackColor = Back; ForeColor = Ink;
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.FixedSingle; MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            int height = Math.Min(S(760), Screen.PrimaryScreen.WorkingArea.Height - S(60));
            ClientSize = new Size(S(600), height);

            int pad = S(24), width = ClientSize.Width - 2 * pad;
            head.SetBounds(pad, S(18), width, S(36)); head.Font = title;
            detail.SetBounds(pad, S(56), width, S(22)); detail.ForeColor = Dim;
            restoreAll = NewButton(L.T("wu.restoreAll"), true);
            blockAll = NewButton(L.T("wu.blockAll"), false);
            elevate = NewButton(L.T("wu.elevate"), true);
            refresh = NewButton(L.T("wu.refresh"), false);
            log = NewButton(L.T("wu.log"), false);
            int half = (width - S(12)) / 2, top = S(92);
            restoreAll.SetBounds(pad, top, half, S(40));
            blockAll.SetBounds(pad + half + S(12), top, half, S(40));
            elevate.SetBounds(pad, top, width, S(40));
            list.SetBounds(pad, S(148), ClientSize.Width - pad - S(6), height - S(148) - S(58));
            refresh.SetBounds(pad, height - S(46), S(170), S(32));
            log.SetBounds(pad + S(182), height - S(46), S(150), S(32));
            restoreAll.Visible = blockAll.Visible = admin;
            elevate.Visible = !admin;
            Controls.AddRange(new Control[] { head, detail, restoreAll, blockAll, elevate, list, refresh, log });

            restoreAll.Click += (s, e) => Change(true, null);
            blockAll.Click += (s, e) => Change(false, null);
            elevate.Click += (s, e) => { if (WindowsUpdate.RunElevated("--windows-update", false) != null) Close(); };
            refresh.Click += (s, e) => Check();
            log.Click += (s, e) => { try { Process.Start(new ProcessStartInfo(Log.FilePath) { UseShellExecute = true }); } catch { } };
            Shown += (s, e) => { Activate(); Check(); };
            // Un changement interrompu laisserait Windows Update à moitié bloqué.
            FormClosing += (s, e) => { if (busy && e.CloseReason == CloseReason.UserClosing) e.Cancel = true; };
            if (Dark)
            {
                HandleCreated += (s, e) => Native.DarkTitleBar(Handle);
                list.HandleCreated += (s, e) => Native.DarkScrollBar(list.Handle);
            }
        }

        int S(int n) => (int)Math.Round(n * scale);

        static bool UsesDarkTheme()
        {
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                return k?.GetValue("AppsUseLightTheme") is int light && light == 0;
        }

        Button NewButton(string label, bool primary)
        {
            var b = new Button { Text = label, FlatStyle = FlatStyle.Flat, BackColor = primary ? Accent : Card, ForeColor = primary ? Color.White : Ink, Font = text, UseVisualStyleBackColor = false };
            b.FlatAppearance.BorderColor = primary ? Accent : Dark ? Color.FromArgb(80, 80, 80) : Color.FromArgb(200, 200, 200);
            return b;
        }

        // ---------- Ouverture ----------

        /// <summary>Ouvre la fenêtre en administrateur, ou en lecture seule si l'utilisateur refuse la question de Windows.</summary>
        public static void OpenElevated()
        {
            IntPtr open = Native.FindWindow(null, L.T("wu.window"));
            if (open != IntPtr.Zero)
            {
                Native.ShowWindowAsync(open, Native.SW_RESTORE);
                Native.SetForegroundWindow(open);
                return;
            }
            try
            {
                if (WindowsUpdate.RunElevated("--windows-update", false) == null)
                    Process.Start(new ProcessStartInfo(AppInfo.CurrentExe, "--windows-update" + WindowsUpdate.Options(null)) { UseShellExecute = false });
            }
            catch (Exception ex) { Log.Write(L.T("log.error", ex.Message)); }
        }

        /// <summary>Avant une désinstallation : sans DesertEagle, plus rien ne permettrait de rétablir simplement. Faux s'il faut tout arrêter.</summary>
        public static bool OfferRestore()
        {
            if (!WindowsUpdate.LooksBlocked) return true;
            DialogResult answer = MessageBox.Show(L.T("wu.askUninstall", AppInfo.Name), AppInfo.Name, MessageBoxButtons.YesNoCancel, MessageBoxIcon.Warning);
            if (answer != DialogResult.Yes) return answer == DialogResult.No;
            int? code = null;
            try { code = WindowsUpdate.RunElevated("--windows-update-on", true); }
            catch (Exception ex) { Log.Write(L.T("log.error", ex.Message)); }
            if (code == 0 || code == WindowsUpdate.RebootCode) return true;
            MessageBox.Show(L.T("wu.restoreFailed", AppInfo.Name), AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return false;
        }

        // ---------- Actions ----------

        void Say(string headline, string line, Color ink) { head.Text = headline; head.ForeColor = ink; detail.Text = line; }

        void SetBusy(bool on)
        {
            busy = on;
            foreach (Button b in new[] { restoreAll, blockAll, elevate, refresh }) b.Enabled = !on;
            foreach (Row r in list.Controls.OfType<Row>()) r.Enabled = !on;
            UseWaitCursor = on;
        }

        async void Check()
        {
            if (busy) return;
            SetBusy(true);
            Say(L.T("wu.checking"), L.T("wu.checkingDetail"), Ink);
            try { await ShowState(false); }
            finally { SetBusy(false); }
        }

        async void Change(bool enable, string[] ids)
        {
            if (busy) return;
            if (!enable && MessageBox.Show(this, L.T("wu.askBlock"), Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            SetBusy(true);
            Say(L.T(enable ? "wu.working.on" : "wu.working.off"), L.T("wu.workingDetail"), Ink);
            try
            {
                int code = await Task.Run(() => WindowsUpdate.Apply(enable, ids));
                List<Component> state = await ShowState(code == WindowsUpdate.RebootCode);
                if (code == WindowsUpdate.IncompleteCode)
                    Say(L.T("wu.head.incomplete"), L.T("wu.sub.incomplete", state.Count(c => (ids == null || ids.Contains(c.Id)) && (enable ? c.Restorable : c.Blockable && c.Health != Health.Blocked))), Red);
            }
            catch (Exception ex)
            {
                Log.Write(L.T("log.error", ex.Message));
                await ShowState(false);
                Say(L.T("wu.head.failed"), ex.Message, Red);
            }
            finally { SetBusy(false); }
        }

        async Task<List<Component>> ShowState(bool reboot)
        {
            List<Component> state = await Task.Run(() => WindowsUpdate.Snapshot());
            Fill(state);
            int blocked = state.Count(c => c.Health == Health.Blocked), unknown = state.Count(c => c.Health == Health.Unknown), warnings = state.Count(c => c.Health == Health.Warning);
            bool all = WindowsUpdate.FullyBlocked(state);
            string after = reboot ? L.T("wu.sub.reboot") : null;
            if (all) Say(L.T("wu.head.blocked"), after ?? L.T("wu.sub.blocked"), Red);
            else if (blocked > 0) Say(L.T("wu.head.partial"), after ?? L.T("wu.sub.partial", blocked), Amber);
            else if (unknown > 0) Say(L.T("wu.head.good"), L.T("wu.sub.unknown", unknown), Amber);
            else Say(L.T("wu.head.good"), after ?? (warnings > 0 ? L.T("wu.sub.warning", warnings) : L.T("wu.sub.good")), warnings > 0 || reboot ? Amber : Green);
            restoreAll.Visible = admin && state.Any(c => c.Restorable);
            blockAll.Visible = admin && !all;
            // Un seul bouton utile : il prend toute la largeur.
            int pad = S(24), width = ClientSize.Width - 2 * pad, half = (width - S(12)) / 2;
            bool both = restoreAll.Visible && blockAll.Visible;
            restoreAll.Width = both ? half : width;
            blockAll.SetBounds(both ? pad + half + S(12) : pad, blockAll.Top, both ? half : width, blockAll.Height);
            return state;
        }

        void Fill(List<Component> state)
        {
            Point scroll = list.AutoScrollPosition;
            list.SuspendLayout();
            foreach (Control c in list.Controls.Cast<Control>().ToList()) c.Dispose();
            list.AutoScrollPosition = Point.Empty;
            int y = 0, width = ClientSize.Width - 2 * S(24);
            foreach (var section in state.GroupBy(c => c.Section))
            {
                list.Controls.Add(new Label { Text = L.T("wu.section." + section.Key), Font = text, ForeColor = Dim, Bounds = new Rectangle(0, y + S(6), width, S(24)) });
                y += S(32);
                foreach (Component c in section)
                {
                    list.Controls.Add(new Row(this, c) { Bounds = new Rectangle(0, y, width, S(54)) });
                    y += S(58);
                }
            }
            list.ResumeLayout();
            list.AutoScrollPosition = new Point(0, -scroll.Y);
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing) { text.Dispose(); strong.Dispose(); title.Dispose(); }
        }

        /// <summary>Un élément : pastille d'état, nom, détail, et le bouton qui agit sur lui seul.</summary>
        sealed class Row : Panel
        {
            readonly WindowsUpdateWindow owner;
            readonly Component item;
            readonly Button action;

            public Row(WindowsUpdateWindow owner, Component item)
            {
                this.owner = owner; this.item = item;
                BackColor = Card; DoubleBuffered = true; ResizeRedraw = true;
                AccessibleName = item.Title + ", " + item.Detail;
                bool restore = item.Health == Health.Blocked;
                if (!owner.admin || !(restore ? item.Restorable : item.Blockable && item.Health == Health.Good)) return;
                action = owner.NewButton(L.T(restore ? "wu.restore" : "wu.block"), false);
                action.AccessibleName = action.Text + ", " + item.Title;
                action.Click += (s, e) => owner.Change(restore, new[] { item.Id });
                Controls.Add(action);
            }

            protected override void OnLayout(LayoutEventArgs e)
            {
                base.OnLayout(e);
                action?.SetBounds(Width - owner.S(104), (Height - owner.S(30)) / 2, owner.S(92), owner.S(30));
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);
                Graphics g = e.Graphics;
                Color ink = item.Health == Health.Good ? Green : item.Health == Health.Blocked ? Red : item.Health == Health.Warning ? Amber : Dim;
                DrawMark(g, new RectangleF(owner.S(14), (Height - owner.S(20)) / 2f, owner.S(20), owner.S(20)), ink);
                int left = owner.S(46), right = action == null ? owner.S(12) : owner.S(112);
                const TextFormatFlags flags = TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
                TextRenderer.DrawText(g, item.Title, owner.strong, new Rectangle(left, owner.S(6), Width - left - right, owner.S(22)), Ink, flags);
                TextRenderer.DrawText(g, item.Detail, owner.text, new Rectangle(left, owner.S(27), Width - left - right, owner.S(20)), item.Health == Health.Good ? Dim : ink, flags);
            }

            /// <summary>Une forme par état, pour ne pas compter sur la seule couleur.</summary>
            void DrawMark(Graphics g, RectangleF r, Color ink)
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                float u = r.Width / 20f;
                Func<float, float, PointF> at = (x, y) => new PointF(r.X + x * u, r.Y + y * u);
                using (var fill = new SolidBrush(ink))
                using (var pen = new Pen(Card, 2 * u) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                {
                    g.FillEllipse(fill, r);
                    switch (item.Health)
                    {
                        case Health.Good: g.DrawLines(pen, new[] { at(6, 10.5f), at(9, 13.5f), at(14.2f, 7) }); break;
                        case Health.Blocked: g.DrawLine(pen, at(7, 7), at(13, 13)); g.DrawLine(pen, at(13, 7), at(7, 13)); break;
                        case Health.Warning: g.DrawLine(pen, at(10, 5.5f), at(10, 10.8f)); g.DrawLine(pen, at(10, 14.2f), at(10, 14.3f)); break;
                        default: g.DrawLine(pen, at(6.5f, 10), at(13.5f, 10)); break;
                    }
                }
            }
        }
    }
}
