using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;
using BinaryRulez;
using Timer = System.Windows.Forms.Timer;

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
        readonly Timer startupTimer = new Timer { Interval = 120_000 }; // une seule fois, quand la session est installée
        ToolStripMenuItem autoUpdateItem;
        DateTime signInWindowEnd;
        bool keepMenuOpen;
        readonly UpdateMenu updates;

        public TrayContext(bool justInstalled)
        {
            signInWindowEnd = DateTime.Now.AddSeconds(settings.SignInWatchSeconds);
            if (AppInfo.IsInstalledCopy) // pas en mode --portable
            {
                Installer.SetAutostart(true);
                Installer.RemoveReplacedCopy();
            }

            updates = new UpdateMenu(tray, AppInfo.Name, AppInfo.Version, FindUpdate, () => L.Current == Language.French)
            {
                LogError = (what, ex) => Log.Write(L.T(what == "Update" ? "log.update" : "log.updateCheck", ex.Message)),
            };
            updates.Started += () => Quit(removeAutostart: false); // la nouvelle version prend le relais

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
                    if (settings.AutoUpdateCheck) await updates.Search(false);
                };
                updateTimer.Start();
            }

            startupTimer.Tick += (s, e) => { startupTimer.Stop(); CheckStartup(); };
            startupTimer.Start();

            Log.Write(L.T("log.started", AppInfo.VersionText));
            if (justInstalled)
                updates.Notify(AppInfo.Name, L.T("balloon.installed", AppInfo.VersionText));
        }

        // ---------------------------------------------------------------- menu

        void BuildMenu()
        {
            menu.Items.Add(new ToolStripMenuItem($"{AppInfo.Name} {AppInfo.VersionText}") { Enabled = false });
            menu.Items.Add(new ToolStripSeparator());

            var startup = new ToolStripMenuItem(L.T("menu.startup"));
            startup.Click += (s, e) => StartupWindow.OpenFromTray();
            menu.Items.Add(startup);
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

            if (AppInfo.UpdatesConfigured)
            {
                updates.AddTo(menu.Items);
                autoUpdateItem = new ToolStripMenuItem(L.T("menu.autoCheck")) { CheckOnClick = true, Checked = settings.AutoUpdateCheck };
                autoUpdateItem.CheckedChanged += (s, e) => { settings.AutoUpdateCheck = autoUpdateItem.Checked; settings.Save(); };
                menu.Items.Add(autoUpdateItem);
                var page = new ToolStripMenuItem(L.T("menu.projectPage"));
                page.Click += (s, e) => OpenUrl(AppInfo.RepositoryUrl);
                menu.Items.Add(page);
                menu.Items.Add(new ToolStripSeparator());
            }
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

        /// <summary>Prévient si un élément coupé dans « Démarrage de Windows » s'est réactivé tout seul.</summary>
        void CheckStartup()
        {
            SynchronizationContext ui = SynchronizationContext.Current;
            var thread = new Thread(() =>
            {
                try
                {
                    List<string> back = StartupMemory.CheckCuts();
                    if (back.Count == 0) return;
                    string names = string.Join(", ", back.Take(3)) + (back.Count > 3 ? "…" : "");
                    ui.Post(_ => updates.Notify(L.T("balloon.cameBack"), L.T("balloon.cameBackText", names), ToolTipIcon.Info, StartupWindow.OpenFromTray), null);
                }
                catch (Exception ex) { Log.Write(L.T("log.error", ex.Message)); }
            }) { IsBackground = true };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
        }

        // ------------------------------------------------------------ mises à jour

        static AppUpdate FindUpdate()
        {
            UpdateInfo update = Updater.CheckAsync().GetAwaiter().GetResult();
            return update == null ? null : new AppUpdate(update.Version, () => Updater.DownloadAndStartAsync(update).GetAwaiter().GetResult());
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
            startupTimer.Stop();
            SystemEvents.SessionSwitch -= OnSessionSwitch;
            tray.Visible = false;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                tray.Dispose();
                updates.Dispose();
                menu.Dispose();
                scanTimer.Dispose();
                updateTimer.Dispose();
                startupTimer.Dispose();
            }
            base.Dispose(disposing);
        }

        static void OpenUrl(string target)
        {
            try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); } catch { }
        }
    }
}
