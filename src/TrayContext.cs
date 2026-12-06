using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using Microsoft.Win32;

namespace DesertEagle
{
    /// <summary>Icône de la zone de notification, menu et boucle de surveillance.</summary>
    sealed class TrayContext : ApplicationContext
    {
        const int ScanIntervalMs = 1500;
        static readonly TimeSpan UpdateCheckInterval = TimeSpan.FromHours(24);

        readonly Settings settings = Settings.Load();
        readonly NotifyIcon tray = new NotifyIcon();
        readonly ContextMenuStrip menu = new ContextMenuStrip();
        readonly Dictionary<ToolStripMenuItem, Rule> ruleItems = new Dictionary<ToolStripMenuItem, Rule>();
        readonly Timer scanTimer = new Timer { Interval = ScanIntervalMs };
        readonly Timer updateTimer = new Timer();
        ToolStripMenuItem autoUpdateItem;
        DateTime signInWindowEnd;
        bool keepMenuOpen;
        UpdateInfo pendingUpdate;
        bool updating;

        public TrayContext(bool justInstalled)
        {
            signInWindowEnd = DateTime.Now.AddSeconds(settings.SignInWatchSeconds);
            if (AppInfo.IsInstalledCopy) Installer.SetAutostart(true); // pas en mode --portable

            BuildMenu();
            // Le menu reste ouvert quand on bascule un interrupteur
            menu.ItemClicked += (s, e) =>
                keepMenuOpen = e.ClickedItem is ToolStripMenuItem mi && ruleItems.ContainsKey(mi);
            menu.Closing += (s, e) =>
            {
                if (e.CloseReason == ToolStripDropDownCloseReason.ItemClicked && keepMenuOpen) e.Cancel = true;
                keepMenuOpen = false;
            };

            tray.Icon = LoadTrayIcon();
            tray.Text = $"{AppInfo.Name} {AppInfo.VersionText}";
            tray.ContextMenuStrip = menu;
            tray.MouseUp += (s, e) => { if (e.Button == MouseButtons.Left) ShowMenu(); };
            tray.BalloonTipClicked += (s, e) => { if (pendingUpdate != null) InstallUpdate(pendingUpdate); };
            tray.Visible = true;

            SystemEvents.SessionSwitch += OnSessionSwitch;

            scanTimer.Tick += (s, e) => Scan();
            scanTimer.Start();
            Scan();

            if (AppInfo.UpdatesConfigured)
            {
                updateTimer.Interval = 30_000; // premier contrôle 30 s après le démarrage
                updateTimer.Tick += async (s, e) =>
                {
                    updateTimer.Interval = (int)UpdateCheckInterval.TotalMilliseconds;
                    if (settings.AutoUpdateCheck) await CheckForUpdate(manual: false);
                };
                updateTimer.Start();
            }

            Log.Write(L.T("log.started", AppInfo.VersionText));
            if (justInstalled)
                tray.ShowBalloonTip(5000, AppInfo.Name,
                    L.T("balloon.installed", AppInfo.VersionText), ToolTipIcon.Info);
        }

        // ---------------------------------------------------------------- menu

        void BuildMenu()
        {
            menu.Items.Add(new ToolStripMenuItem($"{AppInfo.Name} {AppInfo.VersionText}") { Enabled = false });
            menu.Items.Add(new ToolStripSeparator());

            foreach (Rule rule in Rules.All)
            {
                var item = new ToolStripMenuItem(rule.Label) { CheckOnClick = true, Checked = settings.IsEnabled(rule) };
                item.CheckedChanged += (s, e) =>
                {
                    settings.RuleEnabled[rule.Id] = item.Checked;
                    settings.Save();
                    Scan();
                };
                ruleItems[item] = rule;
                menu.Items.Add(item);
            }

            menu.Items.Add(new ToolStripSeparator());

            var updates = new ToolStripMenuItem(L.T("menu.updates"));
            if (AppInfo.UpdatesConfigured)
            {
                var check = new ToolStripMenuItem(L.T("menu.checkUpdate"));
                check.Click += async (s, e) => await CheckForUpdate(manual: true);
                autoUpdateItem = new ToolStripMenuItem(L.T("menu.autoCheck")) { CheckOnClick = true, Checked = settings.AutoUpdateCheck };
                autoUpdateItem.CheckedChanged += (s, e) => { settings.AutoUpdateCheck = autoUpdateItem.Checked; settings.Save(); };
                var page = new ToolStripMenuItem(L.T("menu.projectPage"));
                page.Click += (s, e) => OpenUrl(AppInfo.RepositoryUrl);
                updates.DropDownItems.AddRange(new ToolStripItem[] { check, autoUpdateItem, new ToolStripSeparator(), page });
            }
            else
            {
                updates.DropDownItems.Add(new ToolStripMenuItem(L.T("menu.updatesUnavailable")) { Enabled = false });
            }
            menu.Items.Add(updates);
            menu.Items.Add(BuildLanguageMenu());

            var openLog = new ToolStripMenuItem(L.T("menu.openLog"));
            openLog.Click += (s, e) => { if (File.Exists(Log.FilePath)) OpenUrl(Log.FilePath); };
            menu.Items.Add(openLog);

            var uninstall = new ToolStripMenuItem(L.T("menu.uninstall"));
            uninstall.Click += (s, e) => Uninstall();
            menu.Items.Add(uninstall);

            menu.Items.Add(new ToolStripSeparator());
            var quit = new ToolStripMenuItem(L.T("menu.quit"));
            quit.Click += (s, e) => Quit(removeAutostart: true);
            menu.Items.Add(quit);
        }

        /// <summary>Reconstruit le menu (après un changement de langue).</summary>
        void RebuildMenu()
        {
            var old = new List<ToolStripItem>();
            foreach (ToolStripItem i in menu.Items) old.Add(i);
            menu.Items.Clear();
            foreach (ToolStripItem i in old) i.Dispose();
            ruleItems.Clear();
            BuildMenu();
        }

        ToolStripMenuItem BuildLanguageMenu()
        {
            var root = new ToolStripMenuItem(L.T("menu.language"));
            var auto = new ToolStripMenuItem(L.T("menu.languageAuto", L.NativeName(L.SystemLanguage)))
            {
                Checked = string.Equals(settings.Language, "auto", StringComparison.OrdinalIgnoreCase) || string.IsNullOrEmpty(settings.Language),
            };
            auto.Click += (s, e) => SetLanguage("auto");
            root.DropDownItems.Add(auto);
            root.DropDownItems.Add(new ToolStripSeparator());
            foreach (LanguageOption option in L.Available)
            {
                string code = option.Code;
                var item = new ToolStripMenuItem(option.NativeName)
                {
                    Checked = string.Equals(settings.Language, code, StringComparison.OrdinalIgnoreCase),
                };
                item.Click += (s, e) => SetLanguage(code);
                root.DropDownItems.Add(item);
            }
            return root;
        }

        void SetLanguage(string code)
        {
            settings.Language = code;
            settings.Save();
            L.Apply(code);
            Log.Write(L.T("log.language", code));
            // Reconstruit après la fermeture du menu en cours
            BeginInvokeOnUi(RebuildMenu);
        }

        void BeginInvokeOnUi(Action action)
        {
            var t = new Timer { Interval = 1 };
            t.Tick += (s, e) => { t.Stop(); t.Dispose(); action(); };
            t.Start();
        }

        void ShowMenu()
        {
            MethodInfo show = typeof(NotifyIcon).GetMethod("ShowContextMenu", BindingFlags.Instance | BindingFlags.NonPublic);
            show?.Invoke(tray, null);
        }

        static Icon LoadTrayIcon()
        {
            int cx = Native.GetSystemMetrics(Native.SM_CXSMICON);
            int cy = Native.GetSystemMetrics(Native.SM_CYSMICON);
            try
            {
                // 32512 = identifiant de l'icône d'application intégrée par le compilateur (ApplicationIcon)
                IntPtr h = Native.LoadImage(Native.GetModuleHandle(null), new IntPtr(32512), Native.IMAGE_ICON, cx, cy, 0);
                if (h != IntPtr.Zero) return Icon.FromHandle(h);
            }
            catch { }
            try
            {
                using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("DesertEagle.ico"))
                    if (s != null) return new Icon(s, cx, cy);
            }
            catch { }
            try { return Icon.ExtractAssociatedIcon(AppInfo.CurrentExe); } catch { }
            return SystemIcons.Application;
        }

        // ------------------------------------------------------------ surveillance

        void OnSessionSwitch(object sender, SessionSwitchEventArgs e)
        {
            if (e.Reason == SessionSwitchReason.SessionLogon ||
                e.Reason == SessionSwitchReason.ConsoleConnect ||
                e.Reason == SessionSwitchReason.RemoteConnect)
            {
                signInWindowEnd = DateTime.Now.AddSeconds(settings.SignInWatchSeconds);
            }
        }

        void Scan()
        {
            bool inSignInWindow = DateTime.Now < signInWindowEnd;
            List<Rule> active = Rules.All
                .Where(r => settings.IsEnabled(r) && (!r.OnlyAfterSignIn || inSignInWindow))
                .ToList();
            Scanner.Run(active);
        }

        // ------------------------------------------------------------ mises à jour

        async System.Threading.Tasks.Task CheckForUpdate(bool manual)
        {
            if (updating) return;
            try
            {
                UpdateInfo update = await Updater.CheckAsync();
                if (update == null)
                {
                    if (manual)
                        MessageBox.Show(L.T("msg.upToDate", AppInfo.VersionText), AppInfo.Name,
                            MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                pendingUpdate = update;
                if (manual)
                {
                    DialogResult answer = MessageBox.Show(
                        L.T("msg.updateAsk", update.Version, AppInfo.VersionText),
                        AppInfo.Name, MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                    if (answer == DialogResult.Yes) InstallUpdate(update);
                }
                else
                {
                    tray.ShowBalloonTip(10000, AppInfo.Name,
                        L.T("balloon.updateAvailable", update.Version), ToolTipIcon.Info);
                }
            }
            catch (Exception ex)
            {
                Log.Write(L.T("log.updateCheck", ex.Message));
                if (manual)
                    MessageBox.Show(L.T("msg.updateCheckFailed", ex.Message), AppInfo.Name,
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        async void InstallUpdate(UpdateInfo update)
        {
            if (updating) return;
            updating = true;
            try
            {
                await Updater.DownloadAndStartAsync(update);
                Quit(removeAutostart: false); // la nouvelle version prend le relais
            }
            catch (Exception ex)
            {
                updating = false;
                Log.Write(L.T("log.update", ex.Message));
                MessageBox.Show(L.T("msg.updateFailed", ex.Message), AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        // ------------------------------------------------------------ sortie

        void Uninstall()
        {
            DialogResult answer = MessageBox.Show(
                L.T("msg.uninstallAsk", AppInfo.Name),
                AppInfo.Name, MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (answer != DialogResult.Yes) return;
            Shutdown();
            Installer.Uninstall();
            ExitThread();
        }

        void Quit(bool removeAutostart)
        {
            if (removeAutostart)
            {
                Installer.SetAutostart(false);
                Log.Write(L.T("log.quit"));
            }
            Shutdown();
            ExitThread();
        }

        void Shutdown()
        {
            scanTimer.Stop();
            updateTimer.Stop();
            SystemEvents.SessionSwitch -= OnSessionSwitch;
            tray.Visible = false;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                tray.Dispose();
                menu.Dispose();
                scanTimer.Dispose();
                updateTimer.Dispose();
            }
            base.Dispose(disposing);
        }

        static void OpenUrl(string target)
        {
            try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); } catch { }
        }
    }
}
