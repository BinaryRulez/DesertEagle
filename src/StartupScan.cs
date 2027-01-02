using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.Win32;

namespace DesertEagle
{
    enum StartupKind { Program, Store, Task, Service }

    /// <summary>Normal : se coupe librement. Sensible : composant de Windows, avec avertissement. Verrouillé : ne se coupe pas.</summary>
    enum Sensitivity { Normal, Sensitive, Locked }

    sealed class StartupItem
    {
        public string Id, Name, Description = "", Publisher = "", Command = "", FilePath, Location = "", When = "", LockReason;
        public StartupKind Kind;
        public Sensitivity Sensitivity;
        public bool Enabled = true;
        /// <summary>Se lance tout seul avec Windows ou la session (et non à la demande ou à une heure donnée).</summary>
        public bool WithWindows;
        public bool FileMissing, IsNew, CameBack;
        /// <summary>Coupé par l'utilisateur, ici ou avec un autre outil (et non livré ainsi) : à surveiller.</summary>
        public bool CutByUser;
        /// <summary>Type de démarrage d'un service, à retrouver quand on le remet.</summary>
        public int ServiceStart;

        public bool IsMicrosoft => Publisher.StartsWith("Microsoft", StringComparison.OrdinalIgnoreCase);
        public bool UnknownPublisher => Publisher.Length == 0;
    }

    /// <summary>Dresse la liste de ce qui peut se lancer tout seul. Ne change rien.</summary>
    sealed class StartupScan
    {
        /// <summary>Windows ne démarre plus, n'ouvre plus de session ou perd sa protection sans ces services.</summary>
        static readonly HashSet<string> VitalServices = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "RpcSs", "RpcEptMapper", "DcomLaunch", "LSM", "SamSs", "PlugPlay", "Power", "ProfSvc", "UserManager", "gpsvc", "EventLog",
            "EventSystem", "SENS", "BFE", "mpssvc", "CryptSvc", "Schedule", "SystemEventsBroker", "BrokerInfrastructure", "CoreMessagingRegistrar",
            "StateRepository", "AppXSvc", "ClipSVC", "TrustedInstaller", "msiserver", "Winmgmt", "nsi", "Dhcp", "Dnscache", "NlaSvc", "netprofm",
            "Netman", "WlanSvc", "Wcmsvc", "LanmanWorkstation", "KeyIso", "VaultSvc", "TextInputManagementService", "TabletInputService", "DeviceInstall",
            "DsmSvc", "AudioEndpointBuilder", "Audiosrv", "WinDefend", "wscsvc", "SecurityHealthService", "sppsvc", "TimeBrokerSvc", "camsvc",
            "AppIDSvc", "Appinfo", "StorSvc", "seclogon", "vds", "VSS", "swprv", "NgcSvc", "NgcCtnrSvc", "WinHttpAutoProxySvc", "DispBrokerDesktopSvc",
        };

        /// <summary>Programmes qui en lancent d'autres : leur éditeur ne dit rien de ce qui démarre vraiment.</summary>
        static readonly HashSet<string> Hosts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "cmd.exe", "powershell.exe", "pwsh.exe", "wscript.exe", "cscript.exe", "mshta.exe", "rundll32.exe", "regsvr32.exe", "conhost.exe",
        };

        static readonly string Windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);

        readonly StartupMemory memory;
        readonly Dictionary<string, string[]> files = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
        public readonly List<StartupItem> Items = new List<StartupItem>();
        /// <summary>Ce qui n'a pas pu être lu. Vide : la liste est complète.</summary>
        public readonly List<string> Errors = new List<string>();

        StartupScan(StartupMemory memory) { this.memory = memory; }

        /// <summary>À appeler sur un thread STA (raccourcis et tâches passent par COM).</summary>
        public static StartupScan Run(StartupMemory memory)
        {
            var scan = new StartupScan(memory);
            scan.Try("startup.kind.Program", scan.Programs);
            scan.Try("startup.kind.Store", scan.StoreApps);
            scan.Try("startup.kind.Task", scan.Tasks);
            scan.Try("startup.kind.Service", scan.Services);
            foreach (StartupItem i in scan.Items) scan.Compare(i);
            return scan;
        }

        void Try(string what, Action read)
        {
            try { read(); }
            catch (Exception ex)
            {
                Errors.Add(L.T(what));
                Log.Write(L.T("log.error", L.T(what) + ": " + ex));
            }
        }

        /// <summary>Nouveau ou réactivé depuis la dernière visite ?</summary>
        void Compare(StartupItem i)
        {
            i.CameBack = memory.CameBack(i.Id, i.Enabled);
            if (memory.Known.Count == 0 || memory.Known.ContainsKey(i.Id)) return; // première visite : tout serait nouveau
            i.IsNew = i.Kind != StartupKind.Task || memory.SeenAll; // sans droits administrateur, beaucoup de tâches étaient invisibles
        }

        // ------------------------------------------------- programmes

        void Programs()
        {
            foreach (string scope in new[] { "user", "machine", "machine32" })
            {
                string root = scope == "user" ? "HKCU\\" : "HKLM\\";
                string bits = scope == "machine32" ? " (32 bits)" : "";
                ReadRun(scope, StartupSwitch.RunPath, root + StartupSwitch.RunPath + bits, null);
                ReadRun(scope, StartupSwitch.RunPath + "Once", root + StartupSwitch.RunPath + "Once" + bits, "startup.lock.once");
                if (scope != "machine32")
                {
                    const string policies = @"Software\Microsoft\Windows\CurrentVersion\Policies\Explorer\Run";
                    ReadRun(scope, policies, root + policies, "startup.lock.policy");
                }

                if (scope == "machine32") continue;
                string folder = StartupSwitch.Folder(scope == "user" ? "user" : "common");
                if (folder == null || !Directory.Exists(folder)) continue;
                foreach (string file in Directory.GetFiles(folder))
                {
                    string name = Path.GetFileName(file);
                    if (name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                    string folderScope = scope == "user" ? "user" : "common";
                    AddProgram($"folder:{folderScope}:{name}", Path.GetFileNameWithoutExtension(name), ShortcutTarget(file), file,
                        StartupSwitch.IsApproved("folder", folderScope, name), null);
                }
            }

            // Active Setup : lancé une fois par compte à l'ouverture de session, puis à chaque nouvelle version (Edge, Chrome...)
            const string setup = @"Software\Microsoft\Active Setup\Installed Components";
            foreach (string scope in new[] { "machine", "machine32" })
                using (RegistryKey all = StartupSwitch.OpenRun(scope, setup))
                    foreach (string component in all?.GetSubKeyNames() ?? new string[0])
                        using (RegistryKey k = all.OpenSubKey(component))
                        {
                            if (!(k?.GetValue("StubPath") is string stub) || stub.Trim().Length == 0 || k.GetValue("IsInstalled") is int installed && installed == 0) continue;
                            string title = Resource(k.GetValue("LocalizedName") as string) ?? k.GetValue(null) as string;
                            AddProgram($"activesetup:{scope}:{component}", string.IsNullOrEmpty(title) ? component : title, stub,
                                "HKLM\\" + setup + "\\" + component + (scope == "machine32" ? " (32 bits)" : ""), true, "startup.lock.account");
                        }

            const string winlogon = @"Software\Microsoft\Windows NT\CurrentVersion\Winlogon";
            using (RegistryKey k = StartupSwitch.Machine(winlogon))
                foreach (string name in new[] { "Shell", "Userinit" })
                    if (k?.GetValue(name) is string command)
                        AddProgram("winlogon:machine:" + name, name + " (Winlogon)", command.Trim().TrimEnd(','), "HKLM\\" + winlogon, true, "startup.lock.vital");
            using (RegistryKey k = StartupUser.Open(winlogon))
                if (k?.GetValue("Shell") is string command)
                    AddProgram("winlogon:user:Shell", "Shell (Winlogon)", command, "HKCU\\" + winlogon, true, "startup.lock.vital");
        }

        void ReadRun(string scope, string path, string location, string lockReason)
        {
            using (RegistryKey k = StartupSwitch.OpenRun(scope, path))
            {
                if (k == null) return;
                foreach (string name in k.GetValueNames())
                {
                    string command = Convert.ToString(k.GetValue(name));
                    if (command.Length == 0) continue;
                    // Les entrées verrouillées portent un identifiant à part : il ne correspond à aucun interrupteur
                    string id = lockReason == null ? $"run:{scope}:{name}" : $"{lockReason}:{scope}:{name}";
                    AddProgram(id, name, command, location, lockReason != null || StartupSwitch.IsApproved("run", scope, name), lockReason);
                }
            }
        }

        void AddProgram(string id, string name, string command, string location, bool enabled, string lockReason)
        {
            var i = new StartupItem
            {
                Id = id, Name = name, Kind = StartupKind.Program, Command = command, Location = location, Enabled = enabled,
                When = L.T("startup.when.logon"), WithWindows = true, CutByUser = !enabled,
            };
            Identify(i);
            Classify(i, lockReason);
            Items.Add(i);
        }

        static string ShortcutTarget(string file)
        {
            if (!file.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) return file;
            try
            {
                dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
                dynamic link = shell.CreateShortcut(file);
                string target = link.TargetPath, arguments = link.Arguments;
                if (!string.IsNullOrEmpty(target)) return ("\"" + target + "\" " + arguments).Trim();
            }
            catch { }
            return file;
        }

        // ------------------------------------------------- applis du Store

        void StoreApps()
        {
            const string packages = @"Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages";
            using (RegistryKey all = StartupUser.OpenClasses(packages))
            {
                if (all == null) return;
                foreach (string package in all.GetSubKeyNames())
                    try
                    {
                        using (RegistryKey k = all.OpenSubKey(package))
                            if (k?.GetValue("PackageRootFolder") is string root)
                                ReadPackage(package, root, Resource(k.GetValue("DisplayName") as string));
                    }
                    catch { /* paquet en cours de mise à jour ou illisible */ }
            }
        }

        void ReadPackage(string package, string root, string displayName)
        {
            string manifest = Path.Combine(root, "AppxManifest.xml");
            if (!File.Exists(manifest)) return;
            string text = File.ReadAllText(manifest);
            if (text.IndexOf("startupTask", StringComparison.OrdinalIgnoreCase) < 0) return; // la grande majorité

            XDocument xml = XDocument.Parse(text);
            string[] parts = package.Split('_');
            string family = parts[0] + "_" + parts[parts.Length - 1];
            string publisher = xml.Descendants().FirstOrDefault(e => e.Name.LocalName == "PublisherDisplayName")?.Value ?? "";
            string signer = (string)xml.Descendants().FirstOrDefault(e => e.Name.LocalName == "Identity")?.Attribute("Publisher") ?? "";
            if (signer.StartsWith("CN=Microsoft ", StringComparison.OrdinalIgnoreCase)) publisher = "Microsoft Corporation";
            else if (publisher.StartsWith("ms-resource", StringComparison.OrdinalIgnoreCase))
                publisher = Regex.Match(signer, "^CN=\"?([^,\"]+)").Groups[1].Value;

            List<XElement> tasks = xml.Descendants().Where(e => e.Name.LocalName == "StartupTask" && e.Attribute("TaskId") != null).ToList();
            foreach (XElement task in tasks)
            {
                string taskId = (string)task.Attribute("TaskId");
                string id = $"store:{family}!{taskId}";
                if (Items.Any(x => x.Id == id)) continue;

                // Sans état enregistré, l'appli n'a jamais été ouverte : Windows ne la lance pas encore, quoi que dise son manifeste
                int state;
                using (RegistryKey k = StartupUser.OpenClasses(StartupSwitch.StorePath + family + "\\" + taskId))
                    state = k?.GetValue("State") is int s ? s : 0;

                string exe = (string)task.Parent?.Attribute("Executable")
                    ?? (string)task.Ancestors().FirstOrDefault(e => e.Name.LocalName == "Application")?.Attribute("Executable") ?? "";
                string shownName = PackageText((string)task.Attribute("DisplayName"), package, parts[0]); // celui du Gestionnaire des tâches
                string name = !string.IsNullOrEmpty(displayName) ? displayName : shownName.Length > 0 ? shownName : parts[0];
                var i = new StartupItem
                {
                    Id = id, Name = tasks.Count > 1 ? name + " – " + taskId : name, Kind = StartupKind.Store, Publisher = publisher,
                    Description = shownName,
                    FilePath = exe.Length > 0 ? Path.Combine(root, exe) : null, Command = family + "!" + taskId, Location = root,
                    Enabled = state == StartupSwitch.StoreEnabled || state == StartupSwitch.StoreEnabledByPolicy,
                    When = L.T("startup.when.logon"), WithWindows = true, CutByUser = state == StartupSwitch.StoreDisabledByUser,
                };
                if (root.StartsWith(Windows + "\\", StringComparison.OrdinalIgnoreCase)) i.Sensitivity = Sensitivity.Sensitive;
                if (state == StartupSwitch.StoreDisabledByPolicy || state == StartupSwitch.StoreEnabledByPolicy) Lock(i, "startup.lock.policy");
                Items.Add(i);
            }
        }

        /// <summary>Un texte du manifeste, écrit tel quel ou rangé dans les ressources du paquet.</summary>
        static string PackageText(string text, string package, string identity)
        {
            const string prefix = "ms-resource:";
            if (text == null || !text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return text ?? "";
            string key = text.Substring(prefix.Length);
            if (!key.StartsWith("//"))
            {
                key = key.TrimStart('/');
                key = "//" + identity + "/" + (key.Contains("/") ? key : "Resources/" + key);
            }
            return Resource("@{" + package + "?" + prefix + key + "}") ?? "";
        }

        // ------------------------------------------------- tâches planifiées

        void Tasks()
        {
            ReadTasks(StartupSwitch.TaskService().GetFolder("\\"));
        }

        void ReadTasks(dynamic folder)
        {
            foreach (dynamic task in folder.GetTasks(1)) // 1 : avec les tâches masquées
            {
                try { AddTask((string)task.Path, (string)task.Name, (bool)task.Enabled, XDocument.Parse((string)task.Xml)); }
                catch { /* supprimée entre-temps, ou définition illisible */ }
            }
            foreach (dynamic sub in folder.GetFolders(0))
            {
                try { ReadTasks(sub); }
                catch (UnauthorizedAccessException) { }
                catch (COMException) { }
            }
        }

        void AddTask(string path, string name, bool enabled, XDocument xml)
        {
            Func<XElement, string, string> Value = (e, child) => e?.Elements().FirstOrDefault(x => x.Name.LocalName == child)?.Value ?? "";
            Func<string, XElement> Section = section => xml.Root.Elements().FirstOrDefault(e => e.Name.LocalName == section);

            var triggers = new HashSet<string>((Section("Triggers")?.Elements() ?? Enumerable.Empty<XElement>())
                .Where(t => Value(t, "Enabled") != "false").Select(t => t.Name.LocalName));
            string when = triggers.Contains("BootTrigger") ? "boot" : triggers.Contains("LogonTrigger") ? "logon"
                : triggers.Contains("SessionStateChangeTrigger") ? "session" : triggers.Count == 0 ? "demand" : "planned";

            XElement action = Section("Actions")?.Elements().FirstOrDefault();
            string command = Value(action, "Command");
            if (command.Contains(" ") && !command.StartsWith("\"")) command = "\"" + command + "\"";
            command = (command + " " + Value(action, "Arguments")).Trim();
            if (action?.Name.LocalName == "ComHandler")
            {
                string classId = Value(action, "ClassId");
                using (RegistryKey k = StartupSwitch.Machine(@"Software\Classes\CLSID\" + classId + @"\InprocServer32"))
                    command = k?.GetValue(null) is string dll && dll.Length > 0 ? "\"" + dll.Trim('"') + "\"" : classId;
            }

            var i = new StartupItem
            {
                Id = "task:" + path, Name = name, Kind = StartupKind.Task, Command = command, Location = path, Enabled = enabled,
                When = L.T("startup.when." + when), WithWindows = when == "boot" || when == "logon" || when == "session", CutByUser = !enabled,
            };
            Identify(i);
            if (path.StartsWith(@"\Microsoft\Windows\", StringComparison.OrdinalIgnoreCase) && (i.IsMicrosoft || i.FilePath == null)) i.Sensitivity = Sensitivity.Sensitive;
            else Classify(i, null);
            Items.Add(i);
        }

        // ------------------------------------------------- services

        void Services()
        {
            using (RegistryKey all = StartupSwitch.Machine(StartupSwitch.ServicesPath.TrimEnd('\\')))
                foreach (string name in all.GetSubKeyNames())
                    try
                    {
                        using (RegistryKey k = all.OpenSubKey(name)) AddService(name, k);
                    }
                    catch { /* clé protégée */ }
        }

        void AddService(string name, RegistryKey k)
        {
            // 0x10 et 0x20 : services (le reste : pilotes). 0x80 : copie d'un service « par utilisateur », qui suit son modèle.
            if (!(k.GetValue("Type") is int type) || (type & 0x30) == 0 || (type & 0x80) != 0) return;
            if (!(k.GetValue("Start") is int start)) return;

            string command = k.GetValue("ImagePath") as string ?? "";
            string dll = null;
            if (command.IndexOf("svchost.exe", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                try { using (RegistryKey p = k.OpenSubKey("Parameters")) dll = p?.GetValue("ServiceDll") as string; } catch { }
                dll = dll ?? k.GetValue("ServiceDll") as string;
            }

            int original = start;
            if (start == StartupSwitch.ServiceDisabled) original = memory.Cuts.TryGetValue("svc:" + name, out StartupMemory.Cut cut) ? cut.ServiceStart : 0;
            bool delayed = k.GetValue("DelayedAutostart") is int d && d != 0;

            var i = new StartupItem
            {
                Id = "svc:" + name, Name = Resource(k.GetValue("DisplayName") as string) ?? name, Kind = StartupKind.Service,
                Command = command, Location = name, Enabled = start != StartupSwitch.ServiceDisabled, WithWindows = original == StartupSwitch.ServiceAuto,
                When = L.T("startup.when." + (original == StartupSwitch.ServiceAuto ? delayed ? "delayed" : "boot" : original == StartupSwitch.ServiceManual ? "demand" : "never")),
            };
            Identify(i, dll);
            Classify(i, VitalServices.Contains(name) || k.GetValue("LaunchProtected") is int p2 && p2 != 0 ? "startup.lock.vital" : null);
            // Jamais coupé par DesertEagle : un composant de Windows repasse « à la demande », un programme « automatique »
            i.ServiceStart = original != 0 ? original : i.Sensitivity == Sensitivity.Normal ? StartupSwitch.ServiceAuto : StartupSwitch.ServiceManual;
            Items.Add(i);
        }

        // ------------------------------------------------- fichier, éditeur, sensibilité

        /// <summary>Trouve le fichier lancé et son éditeur.</summary>
        void Identify(StartupItem i, string dll = null)
        {
            i.FilePath = dll != null ? Expand(dll) : FileOf(i.Command);
            bool host = false;
            if (dll == null && i.FilePath != null && Hosts.Contains(Path.GetFileName(i.FilePath)))
            {
                host = true;
                Match m = Regex.Match(i.Command, "^(?:\"[^\"]*rundll32(?:\\.exe)?\"|\\S*rundll32(?:\\.exe)?)\\s+(?:\"([^\"]+)\"|([^,]+))", RegexOptions.IgnoreCase);
                string library = m.Success ? InSystem(Expand((m.Groups[1].Value + m.Groups[2].Value).Split(',')[0].Trim())) : null;
                if (library != null && Path.IsPathRooted(library)) { i.FilePath = library; host = false; }
            }
            if (i.FilePath == null || !Path.IsPathRooted(i.FilePath)) return;
            i.FileMissing = IsMissing(i.FilePath);
            if (host || i.FileMissing) return;
            string[] file = Describe(i.FilePath);
            i.Publisher = file[0];
            i.Description = file[1];
        }

        static void Classify(StartupItem i, string lockReason)
        {
            if (lockReason != null) { Lock(i, lockReason); return; }
            if (i.IsMicrosoft && i.FilePath != null && i.FilePath.StartsWith(Windows + "\\", StringComparison.OrdinalIgnoreCase)) i.Sensitivity = Sensitivity.Sensitive;
        }

        static void Lock(StartupItem i, string reason)
        {
            i.Sensitivity = Sensitivity.Locked;
            i.LockReason = L.T(reason);
        }

        /// <summary>Éditeur et description écrits dans le fichier.</summary>
        string[] Describe(string path)
        {
            if (files.TryGetValue(path, out string[] known)) return known;
            var found = new[] { "", "" };
            try
            {
                FileVersionInfo info = FileVersionInfo.GetVersionInfo(path);
                found = new[] { (info.CompanyName ?? "").Trim(), (info.FileDescription ?? "").Trim() };
            }
            catch { }
            return files[path] = found;
        }

        static bool IsMissing(string path)
        {
            try { File.GetAttributes(path); return false; }
            catch (FileNotFoundException) { return true; }
            catch (DirectoryNotFoundException) { return true; }
            catch { return false; } // accès refusé : il existe peut-être
        }

        static string Expand(string path)
        {
            path = Environment.ExpandEnvironmentVariables(path.Trim());
            if (path.StartsWith(@"\??\")) path = path.Substring(4);
            if (path.StartsWith(@"\SystemRoot\", StringComparison.OrdinalIgnoreCase)) path = Windows + path.Substring(11);
            if (path.StartsWith(@"system32\", StringComparison.OrdinalIgnoreCase)) path = Path.Combine(Windows, path);
            return path;
        }

        /// <summary>Un nom sans dossier est cherché là où Windows le cherche.</summary>
        static string InSystem(string file)
        {
            if (file.IndexOfAny(Path.GetInvalidPathChars()) >= 0) return null;
            if (Path.IsPathRooted(file)) return file;
            foreach (string folder in new[] { Path.Combine(Windows, "System32"), Windows })
                foreach (string extension in new[] { "", ".exe" })
                    if (File.Exists(Path.Combine(folder, file + extension))) return Path.Combine(folder, file + extension);
            return file;
        }

        /// <summary>Le programme d'une ligne de commande, même sans guillemets autour d'un chemin avec des espaces.</summary>
        internal static string FileOf(string command)
        {
            command = Expand(command);
            if (command.Length == 0) return null;
            if (command[0] == '"')
            {
                int end = command.IndexOf('"', 1);
                return InSystem(end > 0 ? Expand(command.Substring(1, end - 1)) : command.Trim('"'));
            }
            for (int space = command.IndexOf(' '); space > 0; space = command.IndexOf(' ', space + 1))
            {
                string start = InSystem(command.Substring(0, space));
                if (start == null || !Path.IsPathRooted(start)) continue;
                if (File.Exists(start)) return start;
                if (File.Exists(start + ".exe")) return start + ".exe";
            }
            if (File.Exists(command)) return command;
            Match exe = Regex.Match(command, @"^.+?\.(exe|com|bat|cmd|dll)(?=\s|$)", RegexOptions.IgnoreCase);
            return InSystem(exe.Success ? exe.Value : command.Split(' ')[0]);
        }

        /// <summary>Traduit un nom de la forme « @fichier.dll,-123 » ou « @{paquet?ms-resource:...} ». Null si c'est impossible.</summary>
        static string Resource(string text)
        {
            if (string.IsNullOrEmpty(text)) return null;
            if (text[0] != '@') return text.StartsWith("ms-resource", StringComparison.OrdinalIgnoreCase) ? null : text;
            var result = new StringBuilder(1024);
            return SHLoadIndirectString(text, result, result.Capacity, IntPtr.Zero) == 0 && result.Length > 0 ? result.ToString() : null;
        }

        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
        static extern int SHLoadIndirectString(string source, StringBuilder result, int size, IntPtr reserved);
    }
}
