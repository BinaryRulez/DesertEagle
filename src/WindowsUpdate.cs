using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security;
using System.Security.AccessControl;
using System.Security.Principal;
using System.ServiceProcess;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32;

namespace DesertEagle
{
    enum Health { Good, Warning, Blocked, Unknown }

    /// <summary>Une ligne de l'état du système : un élément dont Windows Update a besoin.</summary>
    sealed class Component
    {
        /// <summary>Identifiant passé en ligne de commande pour agir sur cet élément seul.</summary>
        public string Id;
        /// <summary>Clé « wu.section.&lt;Section&gt; » dans Strings.cs.</summary>
        public string Section;
        public string Title, Detail;
        public Health Health;
        /// <summary>DesertEagle sait bloquer cet élément (vrai aussi quand il l'est déjà).</summary>
        public bool Blockable;
        /// <summary>Bloqué, et DesertEagle sait le rétablir.</summary>
        public bool Restorable;
    }

    /// <summary>
    /// État de tout ce dont Windows Update a besoin, blocage et rétablissement.
    /// Même méthode que MAJ 3 Clics (UpdateLock.cs), pour que chaque appli sache défaire le blocage de l'autre.
    /// Les changements passent par une tâche temporaire lancée par le compte SYSTEM : certaines tâches
    /// planifiées et clés de registre sont fermées même aux administrateurs.
    /// </summary>
    static class WindowsUpdate
    {
        sealed class Service
        {
            public string Name, Start, Dll, Group;
            /// <summary>Ne sert qu'aux mises à jour : peut être bloqué. Les autres servent aussi au reste de Windows.</summary>
            public bool Ours;
            /// <summary>Absent de certaines éditions de Windows.</summary>
            public bool Optional;
            public string Title => L.T("wu.svc." + Name);
            public string Key => @"SYSTEM\CurrentControlSet\Services\" + Name;
        }

        static readonly Service[] Services =
        {
            new Service { Name = "wuauserv", Start = "demand", Dll = "wuaueng.dll", Group = "netsvcs", Ours = true },
            new Service { Name = "UsoSvc", Start = "delayed-auto", Dll = "usosvc.dll", Group = "netsvcs", Ours = true, Optional = true },
            new Service { Name = "WaaSMedicSvc", Start = "demand", Dll = "WaaSMedicSvc.dll", Group = "wusvcs", Ours = true, Optional = true },
            new Service { Name = "uhssvc", Start = "delayed-auto", Ours = true, Optional = true },
            new Service { Name = "BITS", Start = "demand", Dll = "qmgr.dll", Group = "netsvcs" },
            new Service { Name = "DoSvc", Start = "delayed-auto", Optional = true },
            new Service { Name = "CryptSvc", Start = "auto" },
            new Service { Name = "TrustedInstaller", Start = "demand" },
            new Service { Name = "msiserver", Start = "demand" },
        };

        const string Wu = @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate", Au = Wu + @"\AU",
            Explorer = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\Explorer",
            UserWu = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\WindowsUpdate",
            Ux = @"SOFTWARE\Microsoft\WindowsUpdate\UX\Settings",
            Ifeo = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Image File Execution Options\";

        static readonly string[] WuValues = { "DisableWindowsUpdateAccess", "SetDisableUXWUAccess", "DoNotConnectToWindowsUpdateInternetLocations",
            "WUServer", "WUStatusServer", "UpdateServiceUrlAlternate", "PauseFeatureUpdates", "PauseQualityUpdates" };
        static readonly string[] AuValues = { "NoAutoUpdate", "UseWUServer", "AUOptions" };
        static readonly string[] PauseValues = { "PauseUpdatesExpiryTime", "PauseUpdatesStartTime", "PauseFeatureUpdatesStartTime",
            "PauseFeatureUpdatesEndTime", "PauseQualityUpdatesStartTime", "PauseQualityUpdatesEndTime" };
        static readonly string[] Programs = { "wuauclt.exe", "UsoClient.exe", "MoUsoCoreWorker.exe", "usocoreworker.exe", "MusNotification.exe",
            "MusNotificationUx.exe", "upfc.exe", "SIHClient.exe", "WaaSMedicAgent.exe" };
        /// <summary>Seules tâches actives d'office sur tous les Windows. D'autres sont désactivées par Microsoft : elles ne prouvent rien.</summary>
        static readonly string[] Tasks = { @"\Microsoft\Windows\WindowsUpdate\Scheduled Start", @"\Microsoft\Windows\UpdateOrchestrator\Schedule Scan" };
        /// <summary>Protégée par Windows : on essaie, sans en faire une erreur.</summary>
        const string MedicTask = @"\Microsoft\Windows\WaaSMedic\PerformRemediation";
        const string UpdateServer = "slscr.update.microsoft.com";
        const int MinimumFreeGb = 10;

        static string Sys32 => Environment.SystemDirectory;
        static string Hosts => Path.Combine(Sys32, @"drivers\etc\hosts");
        static string PolicyFile => Path.Combine(Sys32, @"GroupPolicy\Machine\Registry.pol");
        static string Download => Path.Combine(Path.GetDirectoryName(Sys32), "SoftwareDistribution");

        /// <summary>Compte dont on regarde les stratégies : celui de la session, même si un autre administrateur a validé la question de Windows.</summary>
        public static string UserSid = CurrentSid();

        static string CurrentSid() { using (var id = WindowsIdentity.GetCurrent()) return id.User.Value; }

        public static bool IsAdmin
        {
            get { using (var id = WindowsIdentity.GetCurrent()) return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator); }
        }

        /// <summary>
        /// Contrôle immédiat, pour le menu. On ne pose jamais la question à Windows Update lui-même :
        /// un programme administrateur qui l'interroge remet en route un service seulement désactivé.
        /// </summary>
        public static bool LooksBlocked =>
            Dword(Services[0].Key, "Start") == 4 || Dword(Au, "NoAutoUpdate") == 1 || Dword(Wu, "DisableWindowsUpdateAccess") == 1;

        // ---------- État du système ----------

        public static List<Component> Snapshot()
        {
            var list = new List<Component>();
            foreach (var s in Services.Where(s => s.Ours)) Look(list, "services", s.Name, s.Title, c => LookService(c, s));
            Look(list, "settings", "policies", null, c =>
            {
                c.Blockable = true;
                var names = Policies();
                if (names.Count > 0) Blocked(c, string.Join(", ", names));
            });
            Look(list, "settings", "grouppolicy", null, c =>
            {
                if (File.Exists(PolicyFile) && PolicyFileFilter(File.ReadAllBytes(PolicyFile), IsBlockingPolicy, out int n) != null && n > 0) Blocked(c, L.T("wu.n.settings", n));
            });
            Look(list, "settings", "pause", null, c =>
            {
                if (DateTime.TryParse(Value(Ux, "PauseUpdatesExpiryTime") as string, out var until) && until > DateTime.Now) Blocked(c, L.T("wu.until", until.ToShortDateString()));
            });
            Look(list, "settings", "tasks", null, c =>
            {
                c.Blockable = true;
                var states = Tasks.Select(TaskEnabled).ToList();
                int off = states.Count(s => s == false);
                if (off > 0) Blocked(c, L.T("wu.n.disabled", off));
                // Sans droits administrateur, Windows cache ces tâches.
                else if (!IsAdmin && states.Contains(null)) Unknown(c);
            });
            Look(list, "access", "folder", null, c =>
            {
                if (File.Exists(Download)) Blocked(c, L.T("wu.folder.file"));
                else if (Directory.Exists(Download) && Directory.GetAccessControl(Download, AccessControlSections.Access).GetAccessRules(true, false, typeof(SecurityIdentifier))
                    .Cast<FileSystemAccessRule>().Any(r => r.AccessControlType == AccessControlType.Deny)) Blocked(c, L.T("wu.locked"));
            });
            Look(list, "access", "programs", null, c =>
            {
                var stopped = Programs.Where(p => Value(Ifeo + p, "Debugger") != null).ToList();
                if (stopped.Count > 0) Blocked(c, L.T("wu.programs.stopped", string.Join(", ", stopped)));
            });
            Look(list, "access", "hosts", null, c =>
            {
                if (!File.Exists(Hosts)) return;
                CleanHosts(ReadRaw(Hosts), out int n);
                if (n > 0) Blocked(c, L.T("wu.n.hosts", n));
            });
            Look(list, "access", "firewall", null, c =>
            {
                var rules = FirewallRules();
                if (rules.Count > 0) Blocked(c, string.Join(", ", rules.Select(r => (string)r.Name).Distinct()));
            });
            Look(list, "access", "server", null, LookServer);
            foreach (var s in Services.Where(s => !s.Ours)) Look(list, "shared", s.Name, s.Title, c => LookService(c, s));
            Look(list, "conditions", "disk", null, c =>
            {
                long free = new DriveInfo(Path.GetPathRoot(Sys32)).AvailableFreeSpace >> 30;
                c.Detail = L.T("wu.disk.free", free);
                if (free < MinimumFreeGb) { c.Health = Health.Warning; c.Detail = L.T("wu.disk.low", free, MinimumFreeGb); }
            });
            Look(list, "conditions", "reboot", null, c =>
            {
                const string cv = @"SOFTWARE\Microsoft\Windows\CurrentVersion\";
                if (KeyExists(cv + @"WindowsUpdate\Auto Update\RebootRequired") || KeyExists(cv + @"Component Based Servicing\RebootPending")) { c.Health = Health.Warning; c.Detail = L.T("wu.reboot.needed"); }
            });
            return list;
        }

        /// <summary>Tout ce que « Tout bloquer » sait bloquer l'est déjà.</summary>
        public static bool FullyBlocked(List<Component> snapshot) => snapshot.Where(c => c.Blockable).All(c => c.Health == Health.Blocked);

        /// <summary>Une vérification impossible ne doit pas cacher les autres.</summary>
        static void Look(List<Component> list, string section, string id, string title, Action<Component> look)
        {
            var c = new Component { Id = id, Section = section, Title = title ?? L.T("wu." + id), Detail = L.T("wu." + id + ".ok") };
            try { look(c); }
            catch (Exception ex)
            {
                Unknown(c);
                if (IsAdmin) Log.Write(c.Title + " : " + ex.Message);
            }
            if (c.Detail != null) list.Add(c);
        }

        static void Blocked(Component c, string detail) { c.Health = Health.Blocked; c.Detail = detail; c.Restorable = true; }
        static void Unknown(Component c) { c.Health = Health.Unknown; c.Detail = L.T(IsAdmin ? "wu.unknown" : "wu.needAdmin"); }

        static void LookService(Component c, Service s)
        {
            c.Detail = null; // un service facultatif absent n'a pas de ligne
            if (!KeyExists(s.Key))
            {
                if (s.Optional) return;
                Blocked(c, L.T("wu.service.missing")); c.Restorable = false;
                return;
            }
            c.Blockable = s.Ours;
            int start = Dword(s.Key, "Start");
            var problems = new List<string>();
            if (start == 4) problems.Add(L.T("wu.service.disabled"));
            bool? locked = KeyLocked(s.Key);
            if (locked == true || (s.Dll != null && StripDeny(ServiceSddl(s.Name)) != null)) problems.Add(L.T("wu.locked"));
            bool repairable = true;
            if (s.Dll != null)
            {
                if (!File.Exists(Path.Combine(Sys32, s.Dll)))
                {
                    repairable = FindBackup(s.Dll) != null;
                    problems.Add(L.T(repairable ? "wu.file.renamed" : "wu.file.missing", s.Dll));
                }
                object image = Value(s.Key, "ImagePath"), dll = Value(s.Key + @"\Parameters", "ServiceDll"), account = Value(s.Key, "ObjectName");
                if (ChangedCommand(image, s)) problems.Add(L.T("wu.service.command", image));
                if (ChangedDll(dll, s)) problems.Add(L.T("wu.service.dll", dll ?? "-"));
                if (ChangedAccount(account)) problems.Add(L.T("wu.service.account", account));
            }
            if (problems.Count > 0) { Blocked(c, string.Join(" · ", problems)); c.Restorable = repairable || problems.Count > 1; return; }
            if (locked == null || start < 0) { Unknown(c); return; }
            bool running;
            using (var sc = new ServiceController(s.Name)) running = sc.Status == ServiceControllerStatus.Running;
            c.Detail = L.T(running ? "wu.service.running" : start == 3 ? "wu.service.demand" : "wu.service.auto");
        }

        static bool ChangedCommand(object image, Service s) => ((image as string) ?? "").IndexOf("svchost.exe -k " + s.Group, StringComparison.OrdinalIgnoreCase) < 0;
        static bool ChangedDll(object dll, Service s) => !string.Equals(Path.GetFileName((dll as string) ?? ""), s.Dll, StringComparison.OrdinalIgnoreCase);
        static bool ChangedAccount(object account) => !string.Equals((account as string) ?? "LocalSystem", "LocalSystem", StringComparison.OrdinalIgnoreCase);

        /// <summary>Le serveur répond-il ? Un DNS filtrant (box, Pi-hole...) le détourne sans rien changer sur le PC.</summary>
        static void LookServer(Component c)
        {
            try
            {
                var dns = Dns.GetHostAddressesAsync(UpdateServer);
                if (!dns.Wait(5000)) throw new System.TimeoutException();
                if (dns.Result.All(a => IPAddress.IsLoopback(a) || a.Equals(IPAddress.Any) || a.Equals(IPAddress.IPv6Any))) { Blocked(c, L.T("wu.server.diverted")); c.Restorable = false; return; }
                using (var tcp = new TcpClient())
                    if (!tcp.ConnectAsync(dns.Result, 443).Wait(5000)) throw new System.TimeoutException();
            }
            catch (Exception ex) when (ex is AggregateException || ex is System.TimeoutException) { c.Health = Health.Warning; c.Detail = L.T("wu.server.silent"); }
        }

        static List<string> Policies()
        {
            var list = WuValues.Where(v => IsBlockingPolicy(Wu, v, Value(Wu, v))).Concat(AuValues.Where(v => IsBlockingPolicy(Au, v, Value(Au, v)))).ToList();
            AddCommon(list, Registry.LocalMachine);
            using (var user = Registry.Users.OpenSubKey(UserSid))
                if (user != null)
                {
                    AddCommon(list, user);
                    using (var k = user.OpenSubKey(UserWu)) if (Set(k?.GetValue("DisableWindowsUpdateAccess"))) list.Add("DisableWindowsUpdateAccess");
                }
            return list.Distinct().ToList();
        }

        static void AddCommon(List<string> list, RegistryKey root)
        {
            using (var k = root.OpenSubKey(Explorer))
            {
                if (Set(k?.GetValue("NoWindowsUpdate"))) list.Add("NoWindowsUpdate");
                if (ShowPage(k?.GetValue("SettingsPageVisibility") as string) != null) list.Add("SettingsPageVisibility");
            }
        }

        static bool Set(object v) => v is int i ? i != 0 : v is string s && s.Trim().Length > 0;

        public static bool IsBlockingPolicy(string key, string name, object value)
        {
            if (key.Equals(Au, StringComparison.OrdinalIgnoreCase) && AuValues.Contains(name, StringComparer.OrdinalIgnoreCase))
                // AUOptions : 1 = jamais, 2 = prévenir sans rien télécharger. Les autres valeurs laissent les mises à jour arriver.
                return name.Equals("AUOptions", StringComparison.OrdinalIgnoreCase) ? value is int o && (o == 1 || o == 2) : Set(value);
            return key.Equals(Wu, StringComparison.OrdinalIgnoreCase) && WuValues.Contains(name, StringComparer.OrdinalIgnoreCase) && Set(value);
        }

        /// <summary>« hide:about;windowsupdate » : rend la valeur sans la page Windows Update, "" s'il ne reste rien, ou null si elle n'y est pas.</summary>
        public static string ShowPage(string value)
        {
            if (value == null || !value.StartsWith("hide:", StringComparison.OrdinalIgnoreCase)) return null;
            var pages = value.Substring(5).Split(';');
            var kept = pages.Where(p => !p.Trim().StartsWith("windowsupdate", StringComparison.OrdinalIgnoreCase)).ToArray();
            return kept.Length == pages.Length ? null : kept.Any(p => p.Trim().Length > 0) ? "hide:" + string.Join(";", kept) : "";
        }

        /// <summary>Retire les interdictions d'un descripteur de sécurité, ou rend null s'il n'y en a pas.</summary>
        public static string StripDeny(string sddl)
        {
            if (sddl == null) return null;
            var clean = Regex.Replace(sddl, @"\(D;[^()]*\)", "");
            return clean == sddl ? null : clean;
        }

        /// <summary>Ajoute des interdictions en tête des droits, là où Windows les attend.</summary>
        public static string AddDeny(string sddl, string aces) => new Regex(@"D:([A-Z]*)(?=\()").Replace(sddl, "D:$1" + aces, 1);

        /// <summary>Met en commentaire les lignes qui détournent les serveurs de Windows Update.</summary>
        public static string CleanHosts(string text, out int count)
        {
            int n = 0;
            var clean = Regex.Replace(text, @"^(?=[ \t]*[0-9a-fA-F:.]+[ \t]+[^#\r\n]*\b(windowsupdate\.com|update\.microsoft\.com|(mp|do\.dsp\.mp)\.microsoft\.com|wustat\.windows\.com|ntservicepack\.microsoft\.com|download\.microsoft\.com)\b)",
                m => { n++; return "# DesertEagle : "; }, RegexOptions.Multiline | RegexOptions.IgnoreCase);
            count = n;
            return clean;
        }

        /// <summary>Registry.pol, où l'éditeur de stratégie de groupe garde ses réglages et d'où Windows les remet. Rend le fichier sans les réglages bloquants, ou null s'il est illisible.</summary>
        public static byte[] PolicyFileFilter(byte[] file, Func<string, string, object, bool> blocking, out int removed)
        {
            removed = 0;
            if (file.Length < 8 || Encoding.ASCII.GetString(file, 0, 4) != "PReg") return null;
            var output = new MemoryStream();
            output.Write(file, 0, 8);
            int p = 8;
            // [clé;valeur;type;taille;données] en UTF-16, type et taille sur 4 octets.
            Func<char, bool> skip = c => { bool ok = p + 2 <= file.Length && BitConverter.ToChar(file, p) == c; p += 2; return ok; };
            Func<string> text = () =>
            {
                var sb = new StringBuilder();
                while (p + 2 <= file.Length && BitConverter.ToChar(file, p) != '\0') { sb.Append(BitConverter.ToChar(file, p)); p += 2; }
                p += 2;
                return sb.ToString();
            };
            while (p < file.Length)
            {
                int start = p;
                if (!skip('[')) return null;
                var key = text(); if (!skip(';')) return null;
                var name = text(); if (!skip(';') || p + 4 > file.Length) return null;
                int type = BitConverter.ToInt32(file, p); p += 4; if (!skip(';') || p + 4 > file.Length) return null;
                int size = BitConverter.ToInt32(file, p); p += 4; if (!skip(';') || size < 0 || size > file.Length - p) return null;
                object value = type == 4 && size == 4 ? BitConverter.ToInt32(file, p) : type == 1 || type == 2 ? (object)Encoding.Unicode.GetString(file, p, size).TrimEnd('\0') : null;
                p += size; if (!skip(']')) return null;
                if (blocking(key, name, value)) removed++;
                else output.Write(file, start, p - start);
            }
            return output.ToArray();
        }

        // ---------- Changements ----------

        /// <summary>Codes de sortie : un redémarrage finira le travail ; ou des éléments ont résisté.</summary>
        public const int RebootCode = 10, IncompleteCode = 11;
        static bool _reboot;

        /// <summary>
        /// Rétablit ou bloque les éléments donnés, ou tous si <paramref name="ids"/> est null. À appeler en administrateur.
        /// Rend 0, <see cref="RebootCode"/> ou <see cref="IncompleteCode"/>.
        /// </summary>
        public static int Apply(bool enable, string[] ids)
        {
            Log.Write(L.T(enable ? "log.wu.restore" : "log.wu.block", ids == null ? L.T("log.wu.all") : string.Join(", ", ids)));
            long before = File.Exists(Log.SystemFilePath) ? new FileInfo(Log.SystemFilePath).Length : 0;
            int code = RunAsSystem("--windows-update-system " + (enable ? "on" : "off") + Options(ids));
            CopySystemLog(before);
            if (code != 0 && code != RebootCode && code != IncompleteCode) throw new InvalidOperationException(L.T("wu.failed", code));
            return code;
        }

        /// <summary>Options communes à l'appli relancée avec d'autres droits : elle garde la langue et l'utilisateur d'origine.</summary>
        public static string Options(string[] ids) =>
            " --lang " + (L.Current == Language.French ? "fr" : "en") + " --user " + UserSid + (ids == null ? "" : " --only " + string.Join(",", ids));

        /// <summary>Lance cette appli en administrateur et attend sa fin. Rend son code de sortie, ou null si l'utilisateur refuse.</summary>
        public static int? RunElevated(string arguments, bool wait)
        {
            try
            {
                using (var p = Process.Start(new ProcessStartInfo(AppInfo.CurrentExe, arguments + Options(null)) { UseShellExecute = true, Verb = "runas" }))
                {
                    if (!wait || p == null) return 0;
                    p.WaitForExit();
                    return p.ExitCode;
                }
            }
            catch (Win32Exception ex) when (ex.NativeErrorCode == 1223) { return null; } // question de Windows refusée
        }

        /// <summary>La partie lancée par le compte SYSTEM.</summary>
        public static int RunSystemPart(bool enable, string[] ids)
        {
            using (var id = WindowsIdentity.GetCurrent()) if (!id.IsSystem) return 5;
            Log.UseSystemFile();
            foreach (var p in new[] { "SeTakeOwnershipPrivilege", "SeRestorePrivilege", "SeBackupPrivilege" }) Native.EnablePrivilege(p);
            Func<string, bool> wanted = id => ids == null || ids.Contains(id, StringComparer.OrdinalIgnoreCase);
            if (enable) Enable(wanted); else Disable(wanted);
            // Relire plutôt que croire : une étape peut échouer, ou un autre programme défaire le travail aussitôt.
            var wrong = Snapshot().Where(c => wanted(c.Id) && (enable ? c.Restorable : c.Blockable && c.Health != Health.Blocked)).ToList();
            foreach (Component c in wrong) Log.Write(L.T("log.wu.resisted", c.Title, c.Detail));
            return wrong.Count > 0 ? IncompleteCode : _reboot ? RebootCode : 0;
        }

        static void CopySystemLog(long from)
        {
            try
            {
                using (var f = new FileStream(Log.SystemFilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    if (from <= f.Length) f.Position = from; // sinon le fichier vient d'être recommencé
                    using (var r = new StreamReader(f, Encoding.UTF8))
                        for (string line; (line = r.ReadLine()) != null;) if (line.Length > 21) Log.Write("  " + line.Substring(21));
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { Log.Write(L.T("log.error", ex.Message)); }
        }

        static void Step(string what, Action a)
        {
            try { a(); }
            catch (Exception ex) { Log.Write(L.T("log.wu.stepFailed", what, ex.Message)); }
        }

        static void Enable(Func<string, bool> wanted)
        {
            Action<string, Action> step = (id, a) => { if (wanted(id)) Step(id, a); };
            foreach (var s in Services.Where(s => s.Dll != null)) step(s.Name, () => RestoreFile(s.Dll));
            step("policies", () =>
            {
                using (var k = Registry.LocalMachine.OpenSubKey(Wu, true)) foreach (var v in WuValues) Delete(k, v);
                using (var k = Registry.LocalMachine.OpenSubKey(Au, true)) foreach (var v in AuValues) if (IsBlockingPolicy(Au, v, k?.GetValue(v))) Delete(k, v);
                ClearCommon(Registry.LocalMachine, null);
                using (var user = Registry.Users.OpenSubKey(UserSid)) if (user != null) ClearCommon(user, UserWu);
            });
            step("grouppolicy", () =>
            {
                if (!File.Exists(PolicyFile)) return;
                var clean = PolicyFileFilter(File.ReadAllBytes(PolicyFile), IsBlockingPolicy, out int n);
                if (clean == null || n == 0) return;
                string copy = Path.Combine(Path.GetDirectoryName(Log.SystemFilePath), "Registry.pol.bak");
                File.Copy(PolicyFile, copy, true);
                File.WriteAllBytes(PolicyFile, clean);
                Log.Write(L.T("log.wu.policyFile", n, copy));
            });
            step("pause", () => { using (var k = Registry.LocalMachine.OpenSubKey(Ux, true)) foreach (var v in PauseValues) Delete(k, v); });
            step("programs", () => { foreach (var p in Programs) using (var k = Registry.LocalMachine.OpenSubKey(Ifeo + p, true)) Delete(k, "Debugger"); });
            step("folder", RestoreFolder);
            step("hosts", () =>
            {
                if (!File.Exists(Hosts)) return;
                var clean = CleanHosts(ReadRaw(Hosts), out int n);
                if (n == 0) return;
                var attributes = File.GetAttributes(Hosts);
                File.SetAttributes(Hosts, attributes & ~(FileAttributes.ReadOnly | FileAttributes.Hidden | FileAttributes.System));
                File.WriteAllText(Hosts, clean, Encoding.GetEncoding(28591));
                File.SetAttributes(Hosts, attributes);
                Log.Write(L.T("log.wu.hosts", n));
            });
            step("firewall", () => { foreach (var r in FirewallRules()) { Log.Write(L.T("log.wu.firewall", (string)r.Name)); r.Enabled = false; } });
            foreach (var s in Services) step(s.Name, () =>
            {
                try { EnableService(s); }
                catch (Exception ex) when (ex is SecurityException || ex is UnauthorizedAccessException)
                {
                    // Droits retirés sans interdiction visible : on les reprend, puis on recommence.
                    UnlockKey(s.Key);
                    if (s.Dll != null && KeyExists(s.Key + @"\Parameters")) UnlockKey(s.Key + @"\Parameters");
                    EnableService(s);
                }
            });
            foreach (var t in Tasks.Concat(new[] { MedicTask })) step("tasks", () => EnableTask(t, true));
            foreach (var name in new[] { "wuauserv", "UsoSvc" }) step(name, () => StartService(name));
        }

        static void Disable(Func<string, bool> wanted)
        {
            Action<string, Action> step = (id, a) => { if (wanted(id)) Step(id, a); };
            step("policies", () =>
            {
                using (var k = Registry.LocalMachine.CreateSubKey(Wu)) Write(k, "DisableWindowsUpdateAccess", 1, RegistryValueKind.DWord);
                using (var k = Registry.LocalMachine.CreateSubKey(Au)) Write(k, "NoAutoUpdate", 1, RegistryValueKind.DWord);
            });
            foreach (var t in Tasks.Concat(new[] { MedicTask })) step("tasks", () => EnableTask(t, false));
            // Le réparateur d'abord : c'est lui qui remet les autres en route.
            foreach (var s in Services.Where(s => s.Ours).OrderBy(s => s.Name == "WaaSMedicSvc" ? 0 : 1))
                step(s.Name, () => { if (KeyExists(s.Key)) { SetStart(s, "disabled"); StopService(s.Name); if (s.Dll != null) LockService(s.Name); } });
        }

        /// <summary>Certains outils remplacent le dossier des téléchargements par un fichier, ou l'interdisent à Windows.</summary>
        static void RestoreFolder()
        {
            if (File.Exists(Download))
            {
                File.SetAttributes(Download, FileAttributes.Normal);
                File.Move(Download, Download + ".blocked-" + DateTime.Now.ToString("yyyyMMddHHmmss"));
                Directory.CreateDirectory(Download);
                Log.Write(L.T("log.wu.folder", Download));
            }
            if (!Directory.Exists(Download)) return;
            var sec = Directory.GetAccessControl(Download, AccessControlSections.Access);
            var deny = sec.GetAccessRules(true, false, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>().Where(r => r.AccessControlType == AccessControlType.Deny).ToList();
            if (deny.Count == 0) return;
            foreach (var r in deny) sec.RemoveAccessRuleSpecific(r);
            Directory.SetAccessControl(Download, sec);
            Log.Write(L.T("log.wu.unlocked", Download));
        }

        static void EnableService(Service s)
        {
            if (KeyLocked(s.Key) != false) UnlockKey(s.Key);
            if (!KeyExists(s.Key)) return;
            if (s.Dll != null)
            {
                var sddl = StripDeny(ServiceSddl(s.Name));
                if (sddl != null) Sc("sdset " + s.Name + " " + sddl);
                using (var k = Registry.LocalMachine.OpenSubKey(s.Key, true))
                {
                    var image = k.GetValue("ImagePath") as string ?? "";
                    if (ChangedCommand(image, s)) { Write(k, "ImagePath", @"%systemroot%\system32\svchost.exe -k " + s.Group + " -p", RegistryValueKind.ExpandString); _reboot = true; }
                    if (ChangedAccount(k.GetValue("ObjectName")) && Sc("config " + s.Name + " obj= LocalSystem") != 0) { Write(k, "ObjectName", "LocalSystem", RegistryValueKind.String); _reboot = true; }
                    using (var p = k.CreateSubKey("Parameters"))
                        if (ChangedDll(p.GetValue("ServiceDll"), s)) Write(p, "ServiceDll", @"%systemroot%\system32\" + s.Dll, RegistryValueKind.ExpandString);
                }
            }
            if (Dword(s.Key, "Start") == 4) SetStart(s, s.Start);
        }

        /// <summary>Par Windows d'abord, qui en tient compte tout de suite. Le réparateur refuse : le registre alors, lu au prochain démarrage.</summary>
        static void SetStart(Service s, string start)
        {
            int want = start == "disabled" ? 4 : start == "demand" ? 3 : 2;
            if (Dword(s.Key, "Start") == want) return;
            if (Sc("config " + s.Name + " start= " + start) == 0 && Dword(s.Key, "Start") == want) return;
            if (KeyLocked(s.Key) != false) UnlockKey(s.Key);
            using (var k = Registry.LocalMachine.OpenSubKey(s.Key, true))
            {
                Write(k, "Start", want, RegistryValueKind.DWord);
                if (start == "delayed-auto") Write(k, "DelayedAutostart", 1, RegistryValueKind.DWord);
            }
            _reboot = true;
        }

        /// <summary>
        /// Interdit de démarrer le service et de changer son démarrage. Sans ce verrou, un simple programme administrateur
        /// qui interroge Windows Update remet le service en route : Windows change lui-même son démarrage.
        /// </summary>
        static void LockService(string name)
        {
            var sddl = ServiceSddl(name);
            if (sddl == null || StripDeny(sddl) != null) return;
            // DC : changer la configuration ; RP : démarrer. Changer les droits reste permis, donc réactiver aussi.
            if (Sc("sdset " + name + " " + AddDeny(sddl, "(D;;DCRP;;;BA)(D;;DCRP;;;SY)")) != 0) Log.Write(L.T("log.wu.lockRefused", name));
        }

        static void StartService(string name)
        {
            if (!KeyExists(Services.First(s => s.Name == name).Key)) return;
            using (var c = new ServiceController(name))
            {
                if (c.Status == ServiceControllerStatus.Running) return;
                try { c.Start(); c.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(30)); Log.Write(L.T("log.wu.started", name)); }
                catch (InvalidOperationException) { _reboot = true; throw; }
            }
        }

        static void StopService(string name)
        {
            using (var c = new ServiceController(name))
            {
                if (c.Status == ServiceControllerStatus.Stopped) return;
                try { c.Stop(); c.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(40)); Log.Write(L.T("log.wu.stopped", name)); }
                catch (Exception ex) when (ex is InvalidOperationException || ex is System.ServiceProcess.TimeoutException) { _reboot = true; Log.Write(L.T("log.wu.stopLater", name, ex.Message)); }
            }
        }

        static void ClearCommon(RegistryKey root, string wu)
        {
            using (var k = root.OpenSubKey(Explorer, true))
            {
                Delete(k, "NoWindowsUpdate");
                var page = ShowPage(k?.GetValue("SettingsPageVisibility") as string);
                if (page == "") Delete(k, "SettingsPageVisibility"); else if (page != null) Write(k, "SettingsPageVisibility", page, RegistryValueKind.String);
            }
            if (wu != null) using (var k = root.OpenSubKey(wu, true)) Delete(k, "DisableWindowsUpdateAccess");
        }

        // Chaque ancienne valeur va au journal, pour pouvoir la remettre à la main.
        static void Delete(RegistryKey k, string name)
        {
            var old = k?.GetValue(name);
            if (old == null) return;
            k.DeleteValue(name);
            Log.Write(L.T("log.wu.removed", k.Name + @"\" + name, old));
        }

        static void Write(RegistryKey k, string name, object value, RegistryValueKind kind)
        {
            Log.Write(L.T("log.wu.changed", k.Name + @"\" + name, k.GetValue(name) ?? "-", value));
            k.SetValue(name, value, kind);
        }

        // ---------- Fichiers renommés ----------

        /// <summary>« wuaueng_BAK.dll », « wuaueng.dll.old »...</summary>
        static string FindBackup(string dll)
        {
            var stem = Path.GetFileNameWithoutExtension(dll);
            return Directory.GetFiles(Sys32, stem + "*").FirstOrDefault(f => Regex.IsMatch(Path.GetFileName(f), "^" + Regex.Escape(stem) + @"([._-]?(bak|old|backup|disabled)\d*\.dll|(\.dll)?(\.\w+)?\.(bak|old|backup|disabled))$", RegexOptions.IgnoreCase));
        }

        static void RestoreFile(string dll)
        {
            var target = Path.Combine(Sys32, dll);
            var backup = File.Exists(target) ? null : FindBackup(dll);
            if (backup == null) return;
            var admins = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
            var system = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
            var sec = new FileSecurity(); sec.SetOwner(admins); File.SetAccessControl(backup, sec);
            sec = File.GetAccessControl(backup, AccessControlSections.Access);
            foreach (FileSystemAccessRule r in sec.GetAccessRules(true, false, typeof(SecurityIdentifier))) if (r.AccessControlType == AccessControlType.Deny) sec.RemoveAccessRuleSpecific(r);
            var full = new FileSystemAccessRule(system, FileSystemRights.FullControl, AccessControlType.Allow);
            sec.AddAccessRule(full);
            File.SetAccessControl(backup, sec);
            File.Move(backup, target);
            Log.Write(L.T("log.wu.file", backup, target));
            // Comme les autres fichiers de Windows : lecture seule, propriété de TrustedInstaller.
            var ti = new SecurityIdentifier("S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464");
            sec = new FileSecurity();
            sec.SetAccessRuleProtection(true, false);
            sec.AddAccessRule(new FileSystemAccessRule(ti, FileSystemRights.FullControl, AccessControlType.Allow));
            foreach (var sid in new[] { admins, system, new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null), new SecurityIdentifier("S-1-15-2-1") })
                sec.AddAccessRule(new FileSystemAccessRule(sid, FileSystemRights.ReadAndExecute, AccessControlType.Allow));
            sec.SetOwner(ti);
            File.SetAccessControl(target, sec);
            _reboot = true;
        }

        // ---------- Clés verrouillées ----------

        static bool KeyExists(string path)
        {
            try { using (var k = Registry.LocalMachine.OpenSubKey(path)) return k != null; }
            catch (SecurityException) { return true; }
        }

        /// <summary>Vrai si la clé porte une interdiction, ou n'est même plus lisible. Null si seuls les administrateurs peuvent le savoir.</summary>
        static bool? KeyLocked(string path)
        {
            try
            {
                using (var k = Registry.LocalMachine.OpenSubKey(path, RegistryKeyPermissionCheck.ReadSubTree, RegistryRights.ReadPermissions | RegistryRights.ReadKey))
                    return k != null && k.GetAccessControl(AccessControlSections.Access).GetAccessRules(true, true, typeof(SecurityIdentifier)).Cast<RegistryAccessRule>().Any(r => r.AccessControlType == AccessControlType.Deny);
            }
            catch (Exception ex) when (ex is SecurityException || ex is UnauthorizedAccessException) { return IsAdmin ? true : (bool?)null; }
        }

        static void UnlockKey(string path)
        {
            var admins = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
            using (var k = Registry.LocalMachine.OpenSubKey(path, RegistryKeyPermissionCheck.ReadWriteSubTree, RegistryRights.TakeOwnership))
            {
                if (k == null) return;
                var s = new RegistrySecurity(); s.SetOwner(admins); k.SetAccessControl(s);
            }
            // Le propriétaire peut toujours changer les droits, même quand une interdiction le vise.
            using (var k = Registry.LocalMachine.OpenSubKey(path, RegistryKeyPermissionCheck.ReadWriteSubTree, RegistryRights.ChangePermissions | RegistryRights.ReadPermissions))
            {
                var s = k.GetAccessControl(AccessControlSections.Access);
                Log.Write(L.T("log.wu.unlocked", path + " " + s.GetSecurityDescriptorSddlForm(AccessControlSections.Access)));
                foreach (RegistryAccessRule r in s.GetAccessRules(true, false, typeof(SecurityIdentifier))) if (r.AccessControlType == AccessControlType.Deny) s.RemoveAccessRuleSpecific(r);
                foreach (var sid in new[] { admins, new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null) })
                    s.AddAccessRule(new RegistryAccessRule(sid, RegistryRights.FullControl, InheritanceFlags.ContainerInherit, PropagationFlags.None, AccessControlType.Allow));
                s.AddAccessRule(new RegistryAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null), RegistryRights.ReadKey, InheritanceFlags.ContainerInherit, PropagationFlags.None, AccessControlType.Allow));
                k.SetAccessControl(s);
            }
        }

        // ---------- Tâches planifiées ----------

        static dynamic Scheduler() { dynamic s = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service", true)); s.Connect(); return s; }

        static dynamic FindTask(string path)
        {
            int cut = path.LastIndexOf('\\');
            try { return Scheduler().GetFolder(path.Substring(0, cut)).GetTask(path.Substring(cut + 1)); }
            catch (Exception ex) when (ex is FileNotFoundException || ex is DirectoryNotFoundException || (ex is COMException c && (c.ErrorCode == unchecked((int)0x80070002) || c.ErrorCode == unchecked((int)0x80070003)))) { return null; }
        }

        /// <summary>Null si la tâche n'existe pas sur ce Windows.</summary>
        static bool? TaskEnabled(string path) { var t = FindTask(path); return t == null ? (bool?)null : (bool)t.Enabled; }

        static void EnableTask(string path, bool on)
        {
            var t = FindTask(path);
            if (t == null || (bool)t.Enabled == on) return;
            t.Enabled = on;
            Log.Write(L.T(on ? "log.wu.taskOn" : "log.wu.taskOff", path));
        }

        static int RunAsSystem(string args)
        {
            const string name = "DesertEagle - Windows Update";
            var folder = Scheduler().GetFolder("\\");
            string xml = "<?xml version=\"1.0\" encoding=\"UTF-16\"?>\r\n<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\"><Triggers/>" +
                "<Principals><Principal id=\"Author\"><UserId>S-1-5-18</UserId><RunLevel>HighestAvailable</RunLevel></Principal></Principals>" +
                "<Settings><DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries><StopIfGoingOnBatteries>false</StopIfGoingOnBatteries><ExecutionTimeLimit>PT10M</ExecutionTimeLimit><Priority>5</Priority></Settings>" +
                "<Actions Context=\"Author\"><Exec><Command>" + SecurityElement.Escape(AppInfo.CurrentExe) + "</Command><Arguments>" + SecurityElement.Escape(args) + "</Arguments></Exec></Actions></Task>";
            // 6 : créer ou remplacer ; 5 : compte de service.
            dynamic task = folder.RegisterTask(name, xml, 6, "SYSTEM", null, 5, null);
            try
            {
                dynamic running = task.Run(null);
                for (int t = 0; t < 600; t++)
                {
                    Thread.Sleep(500);
                    // 0x41303 : pas encore lancée ; 0x41301 : en cours.
                    int state = (int)task.State, result = (int)task.LastTaskResult;
                    if (state != 4 && state != 2 && result != 0x41303 && result != 0x41301) return result;
                }
                throw new System.TimeoutException(L.T("wu.timeout"));
            }
            finally { folder.DeleteTask(name, 0); }
        }

        // ---------- Petits outils ----------

        static object Value(string path, string name)
        {
            try { using (var k = Registry.LocalMachine.OpenSubKey(path)) return k?.GetValue(name); }
            catch (SecurityException) { return null; }
        }
        static int Dword(string path, string name) => Value(path, name) is int i ? i : -1;
        static string ReadRaw(string file) => File.ReadAllText(file, Encoding.GetEncoding(28591));

        static int Sc(string args) { Sc(args, out int code); return code; }
        static string ServiceSddl(string name) { var text = Sc("sdshow " + name, out int code); return code == 0 ? text.Trim() : null; }
        static string Sc(string args, out int code)
        {
            var info = new ProcessStartInfo(Path.Combine(Sys32, "sc.exe"), args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
            using (var p = Process.Start(info)) { var text = p.StandardOutput.ReadToEnd(); p.WaitForExit(); code = p.ExitCode; return text; }
        }

        /// <summary>Règles actives qui interdisent la sortie à un service de mise à jour.</summary>
        static List<dynamic> FirewallRules()
        {
            var list = new List<dynamic>();
            dynamic policy = Activator.CreateInstance(Type.GetTypeFromProgID("HNetCfg.FwPolicy2", true));
            foreach (dynamic r in policy.Rules)
                if ((int)r.Action == 0 && (int)r.Direction == 2 && (bool)r.Enabled && Services.Any(s => s.Dll != null && string.Equals((string)r.ServiceName, s.Name, StringComparison.OrdinalIgnoreCase))) list.Add(r);
            return list;
        }
    }
}
