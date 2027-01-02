using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace DesertEagle
{
    /// <summary>Ce qui est affiché. Une vue est un jeu de filtres tout prêt ; chaque filtre peut ensuite être changé.</summary>
    sealed class StartupFilter
    {
        public enum View { Essential, New, Off, All }
        public enum Doubt { Any, UnknownPublisher, MissingFile }

        public View Scope;
        public readonly bool[] Kinds = { true, true, true, true };
        public readonly bool[] Levels = { true, true, true };
        public bool WithWindowsOnly;
        /// <summary>0 : tous, 1 : Microsoft, 2 : autres.</summary>
        public int Publisher;
        /// <summary>0 : tous, 1 : activés, 2 : désactivés.</summary>
        public int State;
        public Doubt ToCheck;

        public static StartupFilter For(View view)
        {
            var f = new StartupFilter { Scope = view, WithWindowsOnly = view == View.Essential };
            if (view == View.Essential) f.Levels[1] = f.Levels[2] = false;
            return f;
        }

        public bool Accepts(StartupItem i, StartupMemory memory)
        {
            if (!Kinds[(int)i.Kind] || !Levels[(int)i.Sensitivity] || WithWindowsOnly && !i.WithWindows) return false;
            if (Scope == View.New && !i.IsNew && !i.CameBack) return false;
            // Windows livre de nombreux services et tâches déjà coupés : on ne montre que ceux que l'utilisateur a coupés
            if (Scope == View.Off && (i.Enabled || i.Sensitivity != Sensitivity.Normal && !memory.Cuts.ContainsKey(i.Id))) return false;
            if (Publisher != 0 && i.IsMicrosoft != (Publisher == 1)) return false;
            if (State != 0 && i.Enabled != (State == 1)) return false;
            if (ToCheck == Doubt.UnknownPublisher && !i.UnknownPublisher || ToCheck == Doubt.MissingFile && !i.FileMissing) return false;
            return true;
        }

        public string Save() => string.Join(",", new[] { (int)Scope, WithWindowsOnly ? 1 : 0, Publisher, State, (int)ToCheck }
            .Concat(Kinds.Concat(Levels).Select(b => b ? 1 : 0)));

        public static StartupFilter Load(string text)
        {
            int[] n = (text ?? "").Split(',').Select(p => int.TryParse(p, out int v) ? v : -1).ToArray();
            if (n.Length != 12 || n.Any(v => v < 0) || n[0] > 3 || n[2] > 2 || n[3] > 2 || n[4] > 2) return For(View.Essential);
            var f = new StartupFilter { Scope = (View)n[0], WithWindowsOnly = n[1] == 1, Publisher = n[2], State = n[3], ToCheck = (Doubt)n[4] };
            for (int i = 0; i < 4; i++) f.Kinds[i] = n[5 + i] == 1;
            for (int i = 0; i < 3; i++) f.Levels[i] = n[9 + i] == 1;
            return f;
        }
    }

    /// <summary>La liste de tout ce qui se lance avec Windows. Elle est lue à l'ouverture de la fenêtre, jamais avant.</summary>
    sealed class StartupForm : Form
    {
        readonly StartupMemory memory = StartupMemory.Load();
        readonly bool admin = StartupUser.IsAdmin;
        readonly int parent;
        readonly float scale;

        readonly Dictionary<StartupFilter.View, RadioButton> views = new Dictionary<StartupFilter.View, RadioButton>();
        readonly CheckBox[] kinds = new CheckBox[4], levels = new CheckBox[3];
        readonly CheckBox withWindows = new Check { AutoSize = true }, cutAgain = new Check { AutoSize = true };
        readonly Choice publisher = new Choice(), state = new Choice(), doubt = new Choice();
        readonly TextBox search = new TextBox { BorderStyle = BorderStyle.None, Dock = DockStyle.Fill };
        readonly Label count = new Label { AutoSize = true }, details = new Label { Dock = DockStyle.Fill, AutoEllipsis = true };
        readonly DataGridView grid = new SmoothGrid();
        readonly Button refresh = new Button { AutoSize = true }, openFolder = new Button { AutoSize = true, Enabled = false };
        readonly ToolTip tips = Theme.Tips();
        Control banner;
        Process parentProcess;
        readonly Dictionary<string, Bitmap> icons = new Dictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase);

        StartupFilter filter;
        StartupScan scan;
        List<StartupItem> shown = new List<StartupItem>();
        int sortColumn = 1;
        bool descending, filling, busy, abandoned;

        public static string Title => L.T("startup.title", AppInfo.Name);

        /// <param name="parent">L'icône de notification : quand elle s'arrête (mise à jour, désinstallation), la fenêtre aussi. 0 : aucune.</param>
        public StartupForm(int parent)
        {
            this.parent = parent;
            using (Graphics g = CreateGraphics()) scale = g.DpiX / 96f;
            AutoScaleMode = AutoScaleMode.None;
            Font = new Font("Segoe UI", 9f);
            Theme.Refresh();
            Text = Title;
            try { Icon = Icon.ExtractAssociatedIcon(AppInfo.CurrentExe); } catch { }
            StartPosition = FormStartPosition.CenterScreen;
            Rectangle screen = Screen.PrimaryScreen.WorkingArea;
            Size = new Size(Math.Min(S(1120), screen.Width), Math.Min(S(720), screen.Height));
            MinimumSize = new Size(Math.Min(S(760), screen.Width), Math.Min(S(460), screen.Height));

            filter = StartupFilter.Load(memory.Get("filter"));
            BuildLayout();
            ShowFilter();

            Shown += async (s, e) => await Rescan();
            FormClosing += (s, e) => Remember();
            ApplyTheme();
            HandleCreated += (s, e) => Theme.TitleBar(this);
            SystemEvents.UserPreferenceChanged += OnPreferenceChanged;
            if (parent != 0) Shown += (s, e) => FollowParent();
        }

        void OnPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
        {
            if (e.Category == UserPreferenceCategory.General && !IsDisposed && Theme.Refresh()) ApplyTheme();
        }

        void ApplyTheme()
        {
            Theme.Apply(this);
            if (IsHandleCreated) Theme.TitleBar(this);
            if (banner != null) banner.BackColor = Theme.Banner;
            details.ForeColor = Theme.Muted;
            grid.BackgroundColor = Theme.Surface;
            grid.GridColor = Theme.Line;
            grid.DefaultCellStyle.BackColor = Theme.Surface;
            grid.DefaultCellStyle.ForeColor = grid.DefaultCellStyle.SelectionForeColor = Theme.Text;
            grid.DefaultCellStyle.SelectionBackColor = Theme.Selection;
            DataGridViewCellStyle header = grid.ColumnHeadersDefaultCellStyle;
            header.BackColor = header.SelectionBackColor = Theme.Back;
            header.ForeColor = header.SelectionForeColor = Theme.Muted;
            Theme.ScrollBars(grid);
            ColorViews();
        }

        int S(int pixels) => (int)Math.Round(pixels * scale);

        /// <summary>Windows prévient de la fin de l'icône de notification : rien à surveiller d'ici là.</summary>
        void FollowParent()
        {
            try
            {
                parentProcess = Process.GetProcessById(parent);
                parentProcess.SynchronizingObject = this;
                parentProcess.Exited += (s, e) => Abandon();
                parentProcess.EnableRaisingEvents = true;
            }
            catch (ArgumentException) { Abandon(); } // déjà arrêtée
            catch (Exception ex) { Log.Write(L.T("log.error", ex.Message)); }
        }

        void Abandon()
        {
            abandoned = true;
            Close();
        }

        // ------------------------------------------------- mise en page

        void BuildLayout()
        {
            var page = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new Padding(S(14), S(12), S(14), S(10)) };
            page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            // Vues et recherche
            var top = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, Margin = Padding.Empty };
            top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            FlowLayoutPanel viewRow = Row();
            foreach (StartupFilter.View view in Enum.GetValues(typeof(StartupFilter.View)))
            {
                var b = new RadioButton
                {
                    Appearance = Appearance.Button, FlatStyle = FlatStyle.Flat, AutoSize = true, AutoCheck = false, Font = new Font(Font.FontFamily, 10f),
                    Padding = new Padding(S(10), S(3), S(10), S(3)), Margin = new Padding(0, 0, S(8), S(8)), Text = L.T("startup.view." + view),
                };
                b.Click += (s, e) => { filter = StartupFilter.For(view); search.Clear(); ShowFilter(); };
                tips.SetToolTip(b, L.T("startup.viewTip." + view));
                views[view] = b;
                viewRow.Controls.Add(b);
            }
            top.Controls.Add(viewRow, 0, 0);
            FlowLayoutPanel searchRow = Row();
            searchRow.WrapContents = false;
            searchRow.Dock = DockStyle.None;
            searchRow.Controls.Add(Caption("startup.search"));
            search.AccessibleName = L.T("startup.search");
            search.TextChanged += (s, e) => Apply();
            var field = new Field { Width = S(210), Height = search.PreferredHeight + S(10), Padding = new Padding(1), Margin = Padding.Empty };
            var inside = new Panel { Dock = DockStyle.Fill, Padding = new Padding(S(5), S(4), S(5), 0) };
            inside.Controls.Add(search);
            search.BackColorChanged += (s, e) => inside.BackColor = search.BackColor;
            field.Controls.Add(inside);
            searchRow.Controls.Add(field);
            top.Controls.Add(searchRow, 1, 0);

            // Filtres
            FlowLayoutPanel kindRow = Row();
            kindRow.Controls.Add(Caption("startup.show"));
            for (int i = 0; i < kinds.Length; i++) kindRow.Controls.Add(kinds[i] = FilterBox("startup.kind." + (StartupKind)i));
            kindRow.Controls.Add(new Field { Width = S(1), Height = S(18), Margin = new Padding(S(4), S(5), S(14), 0) });
            for (int i = 0; i < levels.Length; i++)
            {
                kindRow.Controls.Add(levels[i] = FilterBox("startup.level." + (Sensitivity)i));
                tips.SetToolTip(levels[i], L.T("startup.levelTip." + (Sensitivity)i));
            }

            FlowLayoutPanel choiceRow = Row();
            withWindows.Text = L.T("startup.withWindows");
            withWindows.Margin = new Padding(0, S(5), S(14), 0);
            withWindows.CheckedChanged += (s, e) => ReadFilter();
            choiceRow.Controls.Add(withWindows);
            AddChoice(choiceRow, publisher, "startup.publisher", "startup.any", "startup.publisher.microsoft", "startup.publisher.others");
            AddChoice(choiceRow, state, "startup.state", "startup.any", "startup.state.on", "startup.state.off");
            AddChoice(choiceRow, doubt, "startup.check", "startup.check.none", "startup.check.publisher", "startup.check.missing");
            count.Font = new Font(Font, FontStyle.Bold);
            count.Margin = new Padding(0, S(6), 0, S(6));

            BuildGrid();

            // Bas de page
            details.Padding = new Padding(0, S(6), 0, 0);
            details.UseMnemonic = false;
            FlowLayoutPanel bottom = Row();
            refresh.Text = L.T("startup.refresh");
            refresh.Click += async (s, e) => await Rescan();
            openFolder.Text = L.T("startup.openFolder");
            openFolder.Click += (s, e) => OpenFolder();
            cutAgain.Text = L.T("startup.cutAgain");
            cutAgain.Checked = memory.CutAgain;
            cutAgain.Margin = new Padding(S(10), S(6), 0, 0);
            cutAgain.CheckedChanged += (s, e) => { memory.CutAgain = cutAgain.Checked; SaveMemory(); };
            tips.SetToolTip(cutAgain, L.T("startup.cutAgainTip"));
            foreach (Button b in new[] { refresh, openFolder }) { b.Padding = new Padding(S(6), S(1), S(6), S(1)); b.Margin = new Padding(0, S(2), S(8), 0); }
            bottom.Controls.AddRange(new Control[] { refresh, openFolder, cutAgain });

            Action<Control> AddRow = c => { page.RowStyles.Add(new RowStyle(SizeType.AutoSize)); page.Controls.Add(c, 0, page.RowStyles.Count - 1); };
            if (!admin) AddRow(PartialListBanner());
            AddRow(top);
            AddRow(kindRow);
            AddRow(choiceRow);
            AddRow(count);
            page.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            page.Controls.Add(grid, 0, page.RowStyles.Count - 1);
            page.RowStyles.Add(new RowStyle(SizeType.Absolute, S(62)));
            page.Controls.Add(details, 0, page.RowStyles.Count - 1);
            AddRow(bottom);
            page.RowCount = page.RowStyles.Count;
            Controls.Add(page);
            ActiveControl = search;
        }

        static FlowLayoutPanel Row() => new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Fill, Margin = Padding.Empty };

        Label Caption(string key) => new Label { AutoSize = true, Text = L.T(key), Tag = "muted", Margin = new Padding(0, S(6), S(6), 0) };

        CheckBox FilterBox(string key)
        {
            var box = new Check { AutoSize = true, Text = L.T(key), Margin = new Padding(0, S(5), S(14), 0) };
            box.CheckedChanged += (s, e) => ReadFilter();
            return box;
        }

        void AddChoice(FlowLayoutPanel row, Choice box, string caption, params string[] choices)
        {
            box.Font = Font;
            box.Fill(choices.Select(c => L.T(c)).ToArray());
            box.Margin = new Padding(0, S(3), S(16), 0);
            box.AccessibleName = L.T(caption);
            box.SelectedIndexChanged += (s, e) => ReadFilter();
            row.Controls.Add(Caption(caption));
            row.Controls.Add(box);
        }

        Control PartialListBanner()
        {
            FlowLayoutPanel banner = Row();
            this.banner = banner;
            banner.Margin = new Padding(0, 0, 0, S(10));
            banner.Padding = new Padding(S(8), S(4), S(8), S(6));
            banner.Controls.Add(new Label { AutoSize = true, Text = L.T("startup.partial"), Margin = new Padding(0, S(7), S(10), 0) });
            var b = new Button { AutoSize = true, Text = L.T("startup.allow") };
            b.Click += (s, e) => { if (StartupWindow.Start(parent, true)) { Remember(); abandoned = true; Close(); } };
            banner.Controls.Add(b);
            return banner;
        }

        sealed class SmoothGrid : DataGridView { public SmoothGrid() { DoubleBuffered = true; } }

        void BuildGrid()
        {
            grid.Dock = DockStyle.Fill;
            grid.Margin = Padding.Empty;
            grid.VirtualMode = true;
            grid.ReadOnly = true;
            grid.AllowUserToAddRows = grid.AllowUserToDeleteRows = grid.AllowUserToResizeRows = false;
            grid.RowHeadersVisible = false;
            grid.MultiSelect = false;
            grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            grid.BorderStyle = BorderStyle.None;
            grid.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
            grid.EnableHeadersVisualStyles = false;
            grid.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
            grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
            grid.ColumnHeadersHeight = S(30);
            grid.RowTemplate.Height = S(30);
            grid.ShowCellToolTips = false; // remplacées par les bulles de l'appli
            grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;

            int[] weights = { 0, 34, 13, 20, 21, 12, 15 };
            string[] columns = { "on", "name", "kind", "publisher", "when", "level", "mark" };
            for (int i = 0; i < columns.Length; i++)
            {
                var c = new DataGridViewTextBoxColumn { HeaderText = L.T("startup.column." + columns[i]), SortMode = DataGridViewColumnSortMode.Programmatic };
                if (i == 0) { c.AutoSizeMode = DataGridViewAutoSizeColumnMode.None; c.Width = S(64); c.Resizable = DataGridViewTriState.False; }
                else { c.FillWeight = weights[i]; c.MinimumWidth = S(60); }
                if (i == 1) c.DefaultCellStyle.Padding = new Padding(S(26), 0, 0, 0);
                grid.Columns.Add(c);
            }

            grid.CellValueNeeded += (s, e) => { if (e.RowIndex < shown.Count) e.Value = CellText(shown[e.RowIndex], e.ColumnIndex); };
            grid.CellMouseEnter += (s, e) => tips.SetToolTip(grid, TipFor(e.RowIndex, e.ColumnIndex));
            grid.CellMouseLeave += (s, e) => tips.SetToolTip(grid, null);
            grid.CellPainting += PaintCell;
            grid.CellClick += (s, e) => { if (e.ColumnIndex == 0 && e.RowIndex >= 0) Toggle(e.RowIndex); };
            grid.KeyDown += (s, e) =>
            {
                if (e.KeyCode != Keys.Space || grid.CurrentRow == null) return;
                e.Handled = true;
                Toggle(grid.CurrentRow.Index);
            };
            grid.ColumnHeaderMouseClick += (s, e) =>
            {
                descending = sortColumn == e.ColumnIndex && !descending;
                sortColumn = e.ColumnIndex;
                Apply();
            };
            grid.SelectionChanged += (s, e) => ShowDetails();
        }

        /// <summary>La raison d'un verrou, ou le texte entier d'une case trop étroite pour lui.</summary>
        string TipFor(int row, int column)
        {
            if (row >= shown.Count || column < 0) return null;
            if (row >= 0 && column == 0) return shown[row].LockReason;
            DataGridViewColumn c = grid.Columns[column];
            string text = row < 0 ? c.HeaderText : CellText(shown[row], column);
            int room = c.Width - c.DefaultCellStyle.Padding.Left - S(row < 0 ? 24 : 6);
            return TextRenderer.MeasureText(text, grid.Font).Width > room ? text : null;
        }

        string CellText(StartupItem i, int column)
        {
            switch (column)
            {
                case 0: return L.T(i.Enabled ? "startup.on" : "startup.off");
                case 1: return i.Name;
                case 2: return L.T("startup.one." + i.Kind);
                case 3: return i.UnknownPublisher ? L.T("startup.unknown") : i.Publisher;
                case 4: return i.When;
                case 5: return L.T("startup.level1." + i.Sensitivity);
                default: return L.T(i.CameBack ? "startup.mark.back" : i.IsNew ? "startup.mark.new" : i.FileMissing ? "startup.mark.missing" : "startup.mark.none");
            }
        }

        void PaintCell(object sender, DataGridViewCellPaintingEventArgs e)
        {
            if (e.RowIndex < 0 || e.RowIndex >= shown.Count) return;
            StartupItem i = shown[e.RowIndex];
            if (e.ColumnIndex == 0)
            {
                e.PaintBackground(e.CellBounds, true);
                int w = S(34), h = S(18);
                var r = new Rectangle(e.CellBounds.X + (e.CellBounds.Width - w) / 2, e.CellBounds.Y + (e.CellBounds.Height - h) / 2, w, h);
                Color color = busy || i.Sensitivity == Sensitivity.Locked ? Theme.Locked : i.Enabled ? Theme.Accent : Theme.Off;
                SmoothingMode before = e.Graphics.SmoothingMode;
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using (var path = new GraphicsPath())
                using (var brush = new SolidBrush(color))
                using (var on = new SolidBrush(Theme.OnAccent))
                using (var pen = new Pen(color, Math.Max(1f, scale)))
                {
                    path.AddArc(r.X, r.Y, h, h, 90, 180);
                    path.AddArc(r.Right - h, r.Y, h, h, 270, 180);
                    path.CloseFigure();
                    if (i.Enabled) e.Graphics.FillPath(brush, path);
                    e.Graphics.DrawPath(pen, path);
                    int knob = h - S(8);
                    e.Graphics.FillEllipse(i.Enabled ? on : brush, i.Enabled ? r.Right - knob - S(4) : r.X + S(4), r.Y + S(4), knob, knob);
                }
                e.Graphics.SmoothingMode = before;
                e.Handled = true;
                return;
            }
            if (e.ColumnIndex == 6) e.CellStyle.ForeColor = e.CellStyle.SelectionForeColor = i.CameBack || i.FileMissing && !i.IsNew ? Theme.Warning : Theme.Accent;
            else if (!i.Enabled || busy) e.CellStyle.ForeColor = e.CellStyle.SelectionForeColor = Theme.Muted;
            e.Paint(e.CellBounds, DataGridViewPaintParts.All);
            if (e.ColumnIndex == 1 && IconOf(i) is Bitmap icon)
                e.Graphics.DrawImage(icon, new Rectangle(e.CellBounds.X + S(6), e.CellBounds.Y + (e.CellBounds.Height - S(16)) / 2, S(16), S(16)));
            e.Handled = true;
        }

        /// <summary>Lue quand la ligne s'affiche, et une seule fois par fichier.</summary>
        Bitmap IconOf(StartupItem i)
        {
            if (i.FilePath == null || i.FileMissing) return null;
            if (icons.TryGetValue(i.FilePath, out Bitmap known)) return known;
            Bitmap image = null;
            try { using (Icon icon = Icon.ExtractAssociatedIcon(i.FilePath)) image = icon?.ToBitmap(); } catch { }
            return icons[i.FilePath] = image;
        }

        // ------------------------------------------------- lecture

        async Task Rescan()
        {
            if (busy) return;
            SetBusy(true);
            count.Text = L.T("startup.reading");
            try
            {
                scan = await OnStaThread(() => StartupScan.Run(memory));
                if (memory.CutAgain) await CutWhatCameBack();
                if (IsDisposed) return;
                SetBusy(false);
                ShowFilter();
                if (scan.Errors.Count > 0) details.Text = L.T("startup.notRead", string.Join(", ", scan.Errors));
                else if (memory.Known.Count == 0) details.Text = L.T("startup.firstVisit");
            }
            catch (Exception ex)
            {
                Log.Write(L.T("log.error", ex));
                if (IsDisposed) return;
                SetBusy(false);
                count.Text = ex.Message;
            }
        }

        async Task CutWhatCameBack()
        {
            foreach (StartupItem i in scan.Items.Where(i => i.CameBack && i.Sensitivity != Sensitivity.Locked && memory.Cuts.ContainsKey(i.Id)).ToList())
                try
                {
                    await OnStaThread(() => { StartupSwitch.Write(i.Id, false); return true; });
                    i.Enabled = i.CameBack = false;
                    Log.Write(L.T("log.startupCutAgain", i.Name));
                }
                catch (Exception ex) { Log.Write(L.T("log.error", i.Name + ": " + ex.Message)); }
        }

        static Task<T> OnStaThread<T>(Func<T> work)
        {
            var done = new TaskCompletionSource<T>();
            var thread = new Thread(() => { try { done.SetResult(work()); } catch (Exception ex) { done.SetException(ex); } }) { IsBackground = true, Priority = ThreadPriority.BelowNormal };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            return done.Task;
        }

        void SetBusy(bool on)
        {
            busy = on;
            refresh.Enabled = grid.Enabled = !on;
            UseWaitCursor = on;
            grid.Invalidate();
        }

        // ------------------------------------------------- filtres

        /// <summary>Met les cases et les listes au diapason du filtre, puis affiche.</summary>
        void ShowFilter()
        {
            filling = true;
            for (int i = 0; i < kinds.Length; i++) kinds[i].Checked = filter.Kinds[i];
            for (int i = 0; i < levels.Length; i++) levels[i].Checked = filter.Levels[i];
            withWindows.Checked = filter.WithWindowsOnly;
            publisher.SelectedIndex = filter.Publisher;
            state.SelectedIndex = filter.State;
            doubt.SelectedIndex = (int)filter.ToCheck;
            filling = false;
            Apply();
        }

        void ReadFilter()
        {
            if (filling) return;
            for (int i = 0; i < kinds.Length; i++) filter.Kinds[i] = kinds[i].Checked;
            for (int i = 0; i < levels.Length; i++) filter.Levels[i] = levels[i].Checked;
            filter.WithWindowsOnly = withWindows.Checked;
            filter.Publisher = publisher.SelectedIndex;
            filter.State = state.SelectedIndex;
            filter.ToCheck = (StartupFilter.Doubt)doubt.SelectedIndex;
            Apply();
        }

        void Apply()
        {
            // « L'essentiel » et « Tout » ne sont que des réglages : un filtre changé à la main les éteint.
            ColorViews();
            if (scan == null || filling) return;

            string selected = Current?.Id, text = search.Text.Trim();
            IEnumerable<StartupItem> rows = scan.Items.Where(i => filter.Accepts(i, memory) && (text.Length == 0 || Matches(i, text)));
            Func<StartupItem, string> key = i => CellText(i, sortColumn);
            rows = descending ? rows.OrderByDescending(key, StringComparer.CurrentCultureIgnoreCase) : rows.OrderBy(key, StringComparer.CurrentCultureIgnoreCase);
            shown = ((IOrderedEnumerable<StartupItem>)rows).ThenBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase).ToList();

            foreach (DataGridViewColumn c in grid.Columns)
                c.HeaderCell.SortGlyphDirection = c.Index != sortColumn ? SortOrder.None : descending ? SortOrder.Descending : SortOrder.Ascending;
            grid.RowCount = shown.Count;
            int row = Math.Max(0, shown.FindIndex(i => i.Id == selected));
            if (shown.Count > 0) grid.CurrentCell = grid.Rows[row].Cells[1];
            grid.Invalidate();
            foreach (var v in views)
                v.Value.Text = L.T("startup.view." + v.Key) + " (" + scan.Items.Count(i => StartupFilter.For(v.Key).Accepts(i, memory)) + ")";
            ShowDetails();
            ShowCount();
        }

        void ColorViews()
        {
            if (filter == null) return;
            bool preset = filter.Save() == StartupFilter.For(filter.Scope).Save();
            foreach (var v in views)
            {
                RadioButton b = v.Value;
                b.Checked = v.Key == filter.Scope && (preset || filter.Scope == StartupFilter.View.New || filter.Scope == StartupFilter.View.Off);
                b.ForeColor = b.Checked ? Theme.OnAccent : Theme.Text;
                b.BackColor = b.FlatAppearance.CheckedBackColor = b.Checked ? Theme.Accent : Theme.Surface;
                b.FlatAppearance.MouseOverBackColor = b.Checked ? Theme.Accent : Theme.Hover;
            }
        }

        void ShowCount() => count.Text = L.T("startup.count", shown.Count, scan.Items.Count);

        static bool Matches(StartupItem i, string text)
        {
            CompareInfo compare = CultureInfo.CurrentCulture.CompareInfo;
            return new[] { i.Name, i.Description, i.Publisher, i.Command, i.Id, i.FilePath ?? "" }
                .Any(t => compare.IndexOf(t, text, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0);
        }

        StartupItem Current => grid.CurrentRow != null && grid.CurrentRow.Index < shown.Count ? shown[grid.CurrentRow.Index] : null;

        void ShowDetails()
        {
            StartupItem i = Current;
            openFolder.Enabled = i?.FilePath != null && !i.FileMissing && Path.IsPathRooted(i.FilePath);
            details.ForeColor = Theme.Muted;
            details.Text = i == null ? "" : i.Name + (i.Description.Length > 0 && i.Description != i.Name ? " – " + i.Description : "") + (i.LockReason != null ? " – " + i.LockReason : "") + "\n"
                + L.T("startup.command") + " " + i.Command + "\n" + L.T("startup.location") + " " + i.Location;
            tips.SetToolTip(details, details.Text);
        }

        void OpenFolder()
        {
            StartupItem i = Current;
            if (i?.FilePath == null) return;
            try { Process.Start("explorer.exe", "/select,\"" + i.FilePath + "\""); }
            catch (Exception ex) { Say(ex.Message); }
        }

        // ------------------------------------------------- interrupteur

        async void Toggle(int row)
        {
            if (busy || row >= shown.Count) return;
            StartupItem i = shown[row];
            if (i.Sensitivity == Sensitivity.Locked) { Say(L.T("startup.locked", i.Name, i.LockReason)); return; }
            if (i.Enabled && i.Sensitivity == Sensitivity.Sensitive &&
                !AskForm.Ask(this, L.T("startup.sensitiveTitle"), L.T("startup.sensitiveAsk", i.Name), scale))
                return;

            SetBusy(true);
            string problem = null;
            try { await OnStaThread(() => { Switch(i, !i.Enabled, memory); return true; }); }
            catch (UnauthorizedAccessException) { problem = L.T(admin ? "startup.refused" : "startup.needsAdmin", i.Name); }
            catch (System.Security.SecurityException) { problem = L.T(admin ? "startup.refused" : "startup.needsAdmin", i.Name); }
            catch (Exception ex) { problem = i.Name + ": " + ex.Message; }
            if (IsDisposed) return;
            SetBusy(false);
            // La ligne reste en place, même si elle ne répond plus au filtre : on peut se raviser tout de suite
            foreach (var v in views)
                v.Value.Text = L.T("startup.view." + v.Key) + " (" + scan.Items.Count(x => StartupFilter.For(v.Key).Accepts(x, memory)) + ")";
            grid.InvalidateRow(row);
            grid.Focus();
            if (problem != null) { Log.Write(L.T("log.error", problem)); Say(problem); }
            else Say(L.T(i.Enabled ? "startup.nowOn" : "startup.nowOff", i.Name), false);
        }

        void Say(string text, bool warning = true)
        {
            details.ForeColor = warning ? Theme.Warning : Theme.Accent;
            details.Text = text;
            tips.SetToolTip(details, text);
        }

        /// <summary>Coupe ou remet un élément, et retient de quoi revenir en arrière avant d'y toucher.</summary>
        public static void Switch(StartupItem i, bool on, StartupMemory memory)
        {
            if (i.Sensitivity == Sensitivity.Locked) throw new InvalidOperationException(i.LockReason);
            bool wasCut = memory.Cuts.ContainsKey(i.Id);
            if (!on)
            {
                memory.Cuts[i.Id] = new StartupMemory.Cut { ServiceStart = i.ServiceStart, Name = i.Name };
                memory.Save();
            }
            try { StartupSwitch.Write(i.Id, on, i.ServiceStart); }
            catch
            {
                if (!on && !wasCut) { memory.Cuts.Remove(i.Id); memory.Save(); }
                throw;
            }
            i.Enabled = on;
            i.CameBack = false;
            if (on) memory.Cuts.Remove(i.Id);
            if (memory.Known.Count > 0) memory.Known[i.Id] = on; // vide : première visite, tout sera retenu à la fermeture
            memory.Save();
            Log.Write(L.T(on ? "log.startupOn" : "log.startupOff", i.Name, i.Id));
        }

        // ------------------------------------------------- mémoire

        /// <summary>Fin de la visite : ce qui est dans la liste n'est plus nouveau.</summary>
        void Remember()
        {
            if (abandoned || scan == null || busy) return;
            memory.Options["filter"] = filter.Save();
            if (admin && scan.Errors.Count == 0)
            {
                memory.Known.Clear(); // oublie ce qui a été désinstallé
                memory.SeenAll = true;
            }
            foreach (StartupItem i in scan.Items)
            {
                memory.Known[i.Id] = i.Enabled;
                if (i.Enabled) memory.Cuts.Remove(i.Id); // réactivé, et laissé ainsi en connaissance de cause
                // Coupé ailleurs (Gestionnaire des tâches, autre outil) : surveillé comme le reste
                else if (i.CutByUser && (i.Sensitivity == Sensitivity.Normal || i.Kind == StartupKind.Program) && !memory.Cuts.ContainsKey(i.Id))
                    memory.Cuts[i.Id] = new StartupMemory.Cut { ServiceStart = i.ServiceStart, Name = i.Name };
            }
            SaveMemory();
        }

        void SaveMemory()
        {
            try { memory.Save(); }
            catch (Exception ex) { Log.Write(L.T("log.settingsWrite", ex.Message)); }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                SystemEvents.UserPreferenceChanged -= OnPreferenceChanged;
                parentProcess?.Dispose();
                tips.Dispose();
                foreach (Bitmap b in icons.Values) b?.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    /// <summary>Ouvre la fenêtre, et donne la même liste en ligne de commande.</summary>
    static class StartupWindow
    {
        /// <summary>
        /// Lance la fenêtre en administrateur : sans ces droits, Windows cache une partie des tâches et refuse
        /// de couper ce qui concerne tous les utilisateurs. Renvoie faux si l'utilisateur a refusé.
        /// </summary>
        public static bool Start(int parent, bool asAdmin)
        {
            try
            {
                Process.Start(new ProcessStartInfo(AppInfo.CurrentExe, $"--startup --parent {parent} --user {StartupUser.Sid}")
                {
                    UseShellExecute = true, Verb = asAdmin ? "runas" : "", WorkingDirectory = Environment.SystemDirectory,
                })?.Dispose();
                return true;
            }
            catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223) { return false; } // refusé par l'utilisateur
        }

        static volatile bool opening;

        /// <summary>Depuis l'icône : ramène la fenêtre déjà ouverte, sinon l'ouvre (liste partielle en cas de refus).</summary>
        public static void OpenFromTray()
        {
            if (opening || BringToFront()) return; // un double-clic ne demande pas deux fois les droits
            opening = true;
            int me;
            using (Process p = Process.GetCurrentProcess()) me = p.Id;
            var thread = new Thread(() =>
            {
                try { if (!Start(me, true)) Start(me, false); }
                catch (Exception ex) { Log.Write(L.T("log.error", ex.Message)); }
                Thread.Sleep(1500); // le temps que la fenêtre apparaisse
                opening = false;
            }) { IsBackground = true };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
        }

        public static bool BringToFront()
        {
            IntPtr window = FindWindow(null, StartupForm.Title);
            if (window == IntPtr.Zero) return false;
            SwitchToThisWindow(window, true);
            return true;
        }

        public static int Run(string[] args)
        {
            Func<string, string> After = flag =>
            {
                int i = Array.FindIndex(args, a => string.Equals(a, flag, StringComparison.OrdinalIgnoreCase));
                return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
            };
            StartupUser.Use(After("--user"));

            string list = After("--startup-list"), on = After("--startup-on"), off = After("--startup-off");
            if (list != null || on != null || off != null)
            {
                StartupMemory memory = StartupMemory.Load();
                StartupScan scan = StartupScan.Run(memory);
                if (on != null || off != null)
                    StartupForm.Switch(scan.Items.First(i => string.Equals(i.Id, on ?? off, StringComparison.OrdinalIgnoreCase)), on != null, memory);
                if (list != null)
                    File.WriteAllLines(list, new[] { "Id\tName\tKind\tEnabled\tWithWindows\tSensitivity\tPublisher\tFile\tMissing\tWhen\tDescription" }.Concat(scan.Items.Select(i =>
                        string.Join("\t", new object[] { i.Id, i.Name, i.Kind, i.Enabled, i.WithWindows, i.Sensitivity, i.Publisher, i.FilePath, i.FileMissing, i.When, i.Description }
                            .Select(v => Convert.ToString(v, CultureInfo.InvariantCulture).Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' '))))));
                return scan.Errors.Count == 0 ? 0 : 1;
            }

            int.TryParse(After("--parent"), out int parent);
            using (new Mutex(true, @"Local\DesertEagle_Startup" + (StartupUser.IsAdmin ? "_Admin" : ""), out bool first))
            {
                if (first) Application.Run(new StartupForm(parent));
                else BringToFront();
            }
            return 0;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr FindWindow(string className, string title);
        [DllImport("user32.dll")]
        static extern void SwitchToThisWindow(IntPtr window, bool altTab);
    }
}
