using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Principal;
using Microsoft.Win32;

namespace DesertEagle
{
    /// <summary>
    /// L'utilisateur dont on lit le démarrage. La fenêtre tourne en administrateur : si Windows a demandé
    /// un autre compte, HKEY_CURRENT_USER serait celui de ce compte. On passe donc toujours par HKEY_USERS.
    /// </summary>
    static class StartupUser
    {
        public static string Sid { get; private set; } = CurrentSid;

        static string CurrentSid { get { using (var me = WindowsIdentity.GetCurrent()) return me.User.Value; } }

        public static bool IsAdmin
        {
            get { using (var me = WindowsIdentity.GetCurrent()) return new WindowsPrincipal(me).IsInRole(WindowsBuiltInRole.Administrator); }
        }

        public static void Use(string sid)
        {
            if (string.IsNullOrEmpty(sid) || sid == CurrentSid) return;
            new SecurityIdentifier(sid); // lève une exception si ce n'est pas un identifiant
            Sid = sid;
            Settings.Folder = Path.Combine(ShellFolder("AppData") ?? throw new InvalidOperationException(sid), AppInfo.Name);
        }

        public static RegistryKey Open(string path, bool write = false) => Under(Sid, path, write);
        public static RegistryKey OpenClasses(string path, bool write = false) => Under(Sid + "_Classes", path, write);

        static RegistryKey Under(string root, string path, bool write)
        {
            using (RegistryKey users = RegistryKey.OpenBaseKey(RegistryHive.Users, RegistryView.Registry64))
                return write ? users.CreateSubKey(root + "\\" + path) : users.OpenSubKey(root + "\\" + path);
        }

        public static string ShellFolder(string name)
        {
            using (RegistryKey k = Open(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Shell Folders"))
                return k?.GetValue(name) as string;
        }
    }

    /// <summary>
    /// Lit et change l'état d'un élément du démarrage à partir de son identifiant. Rien n'est jamais supprimé :
    /// ce sont les mêmes interrupteurs que ceux du Gestionnaire des tâches, du Planificateur et des services.
    ///   run:user:Nom, run:machine:Nom, run:machine32:Nom    clés « Run » du registre
    ///   folder:user:Fichier, folder:common:Fichier          dossiers Démarrage
    ///   store:Famille!Tâche                                 applis du Microsoft Store
    ///   task:\Chemin                                        tâches planifiées
    ///   svc:Nom                                             services
    /// </summary>
    static class StartupSwitch
    {
        public const string RunPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string ApprovedPath = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\";
        public const string StorePath = @"Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\SystemAppData\";
        public const string ServicesPath = @"SYSTEM\CurrentControlSet\Services\";

        public const int ServiceAuto = 2, ServiceManual = 3, ServiceDisabled = 4;
        /// <summary>États d'une appli du Store (Windows.ApplicationModel.StartupTaskState).</summary>
        public const int StoreDisabledByUser = 1, StoreEnabled = 2, StoreDisabledByPolicy = 3, StoreEnabledByPolicy = 4;

        public static RegistryKey Machine(string path, bool write = false, RegistryView view = RegistryView.Registry64)
        {
            using (RegistryKey root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view))
                return write ? root.CreateSubKey(path) : root.OpenSubKey(path);
        }

        /// <summary>Vrai si l'élément est actif, faux s'il est coupé, null s'il n'existe plus ou n'est pas lisible.</summary>
        public static bool? Read(string id)
        {
            try
            {
                Split(id, out string kind, out string rest);
                switch (kind)
                {
                    case "run":
                    case "folder":
                        Split(rest, out string scope, out string name);
                        return EntryExists(kind, scope, name) ? IsApproved(kind, scope, name) : (bool?)null;
                    case "store":
                        using (RegistryKey k = StartupUser.OpenClasses(StorePath + rest.Replace('!', '\\')))
                            return k?.GetValue("State") is int state ? state == StoreEnabled || state == StoreEnabledByPolicy : (bool?)null;
                    case "task":
                        return (bool)FindTask(rest).Enabled;
                    case "svc":
                        int start = ServiceStart(rest);
                        return start < 0 ? (bool?)null : start != ServiceDisabled;
                }
            }
            catch { /* disparu, ou accès refusé */ }
            return null;
        }

        /// <param name="serviceStart">Pour remettre un service : son type de démarrage d'origine.</param>
        public static void Write(string id, bool on, int serviceStart = ServiceAuto)
        {
            Split(id, out string kind, out string rest);
            switch (kind)
            {
                case "run":
                case "folder":
                    Split(rest, out string scope, out string name);
                    Approve(kind, scope, name, on);
                    break;
                case "store":
                    using (RegistryKey k = StartupUser.OpenClasses(StorePath + rest.Replace('!', '\\'), true))
                    {
                        if (on) k.SetValue("UserEnabledStartupOnce", 1, RegistryValueKind.DWord);
                        else k.SetValue("LastDisabledTime", (int)DateTimeOffset.UtcNow.ToUnixTimeSeconds(), RegistryValueKind.DWord);
                        k.SetValue("State", on ? StoreEnabled : StoreDisabledByUser, RegistryValueKind.DWord);
                    }
                    break;
                case "task":
                    FindTask(rest).Enabled = on;
                    break;
                case "svc":
                    SetServiceStart(rest, on ? serviceStart : ServiceDisabled);
                    break;
                default: throw new ArgumentException(id);
            }
            if (Read(id) != on) throw new InvalidOperationException(L.T("startup.notApplied"));
        }

        static void Split(string text, out string head, out string tail)
        {
            int i = text.IndexOf(':');
            if (i < 0) throw new ArgumentException(text);
            head = text.Substring(0, i);
            tail = text.Substring(i + 1);
        }

        // ------------------------------------------------- programmes (clés Run et dossiers Démarrage)

        static string ApprovedKey(string kind, string scope) =>
            ApprovedPath + (kind == "folder" ? "StartupFolder" : scope == "machine32" ? "Run32" : "Run");

        static RegistryKey OpenApproved(string kind, string scope, bool write) =>
            scope == "user" ? StartupUser.Open(ApprovedKey(kind, scope), write) : Machine(ApprovedKey(kind, scope), write);

        public static RegistryKey OpenRun(string scope, string path = RunPath) =>
            scope == "user" ? StartupUser.Open(path) : Machine(path, false, scope == "machine32" ? RegistryView.Registry32 : RegistryView.Registry64);

        public static string Folder(string scope)
        {
            if (scope == "user") return StartupUser.ShellFolder("Startup");
            using (RegistryKey k = Machine(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Shell Folders"))
                return k?.GetValue("Common Startup") as string;
        }

        static bool EntryExists(string kind, string scope, string name)
        {
            if (kind == "folder") return File.Exists(Path.Combine(Folder(scope), name));
            using (RegistryKey k = OpenRun(scope)) return k?.GetValue(name) != null;
        }

        public static bool IsApproved(string kind, string scope, string name)
        {
            // Premier octet pair (ou aucune valeur) : actif. Impair : coupé.
            using (RegistryKey k = OpenApproved(kind, scope, false))
                return !(k?.GetValue(name) is byte[] b) || b.Length == 0 || (b[0] & 1) == 0;
        }

        static void Approve(string kind, string scope, string name, bool on)
        {
            var value = new byte[12];
            value[0] = (byte)(on ? 2 : 3);
            if (!on) BitConverter.GetBytes(DateTime.UtcNow.ToFileTimeUtc()).CopyTo(value, 4);
            using (RegistryKey k = OpenApproved(kind, scope, true)) k.SetValue(name, value, RegistryValueKind.Binary);
        }

        // ------------------------------------------------- tâches planifiées

        public static dynamic TaskService()
        {
            dynamic service = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service"));
            service.Connect();
            return service;
        }

        static dynamic FindTask(string path)
        {
            int i = path.LastIndexOf('\\');
            return TaskService().GetFolder(i <= 0 ? "\\" : path.Substring(0, i)).GetTask(path.Substring(i + 1));
        }

        // ------------------------------------------------- services

        public static int ServiceStart(string name)
        {
            using (RegistryKey k = Machine(ServicesPath + name)) return k?.GetValue("Start") is int start ? start : -1;
        }

        static void SetServiceStart(string name, int start)
        {
            using (RegistryKey k = Machine(ServicesPath + name))
            {
                // Modèle d'un service « par utilisateur » : il se règle dans le registre, pas par le gestionnaire de services.
                if (k?.GetValue("Type") is int type && (type & 0x40) != 0)
                {
                    using (RegistryKey w = Machine(ServicesPath + name, true)) w.SetValue("Start", start, RegistryValueKind.DWord);
                    return;
                }
            }
            IntPtr manager = OpenSCManager(null, null, 1), service = IntPtr.Zero;
            try
            {
                if (manager == IntPtr.Zero) Fail();
                service = OpenService(manager, name, 2);
                if (service == IntPtr.Zero) Fail();
                const uint same = 0xFFFFFFFF;
                if (!ChangeServiceConfig(service, same, (uint)start, same, null, null, IntPtr.Zero, null, null, null, null)) Fail();
            }
            finally
            {
                if (service != IntPtr.Zero) CloseServiceHandle(service);
                if (manager != IntPtr.Zero) CloseServiceHandle(manager);
            }
        }

        static void Fail()
        {
            var error = new Win32Exception();
            if (error.NativeErrorCode == 5) throw new UnauthorizedAccessException(error.Message);
            throw error;
        }

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr OpenSCManager(string machine, string database, uint access);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr OpenService(IntPtr manager, string name, uint access);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool ChangeServiceConfig(IntPtr service, uint type, uint start, uint error, string path, string group, IntPtr tag, string dependencies, string account, string password, string displayName);
        [DllImport("advapi32.dll")]
        static extern bool CloseServiceHandle(IntPtr handle);
    }

    /// <summary>
    /// Ce que DesertEagle retient entre deux visites, dans startup.ini : les éléments déjà vus, ceux que
    /// l'utilisateur a coupés (avec de quoi les remettre) et les derniers filtres.
    /// </summary>
    sealed class StartupMemory
    {
        public sealed class Cut { public int ServiceStart; public string Name; }

        public readonly Dictionary<string, bool> Known = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<string, Cut> Cuts = new Dictionary<string, Cut>(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<string, string> Options = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        static string FilePath => Path.Combine(Settings.Folder, "startup.ini");

        /// <summary>Recouper sans demander ce qui s'est réactivé tout seul.</summary>
        public bool CutAgain { get => Get("cutAgain") == "1"; set => Options["cutAgain"] = value ? "1" : "0"; }
        /// <summary>La liste complète (en administrateur) a déjà été vue une fois.</summary>
        public bool SeenAll { get => Get("seenAll") == "1"; set => Options["seenAll"] = value ? "1" : "0"; }

        public string Get(string key) => Options.TryGetValue(key, out string v) ? v : null;

        /// <summary>Coupé par l'utilisateur, et revenu sans lui.</summary>
        public bool CameBack(string id, bool enabledNow) => enabledNow && Known.TryGetValue(id, out bool on) && !on;

        public static StartupMemory Load()
        {
            var m = new StartupMemory();
            if (!File.Exists(FilePath)) return m;
            foreach (string line in File.ReadAllLines(FilePath))
            {
                string[] p = line.Split('\t');
                if (p.Length < 3) continue;
                if (p[0] == "known") m.Known[p[1]] = p[2] == "1";
                else if (p[0] == "option") m.Options[p[1]] = p[2];
                else if (p[0] == "cut") m.Cuts[p[1]] = new Cut { ServiceStart = int.TryParse(p[2], out int n) ? n : 0, Name = p.Length > 3 ? p[3] : p[1] };
            }
            return m;
        }

        public void Save()
        {
            Directory.CreateDirectory(Settings.Folder);
            string temp = FilePath + ".new";
            File.WriteAllLines(temp, Options.Select(o => $"option\t{o.Key}\t{o.Value}")
                .Concat(Cuts.Select(c => $"cut\t{c.Key}\t{c.Value.ServiceStart}\t{c.Value.Name.Replace('\t', ' ')}"))
                .Concat(Known.Select(k => $"known\t{k.Key}\t{(k.Value ? 1 : 0)}")));
            if (File.Exists(FilePath)) File.Replace(temp, FilePath, null);
            else File.Move(temp, FilePath);
        }

        /// <summary>
        /// Après l'ouverture de session : cherche ce qui s'est réactivé parmi les seuls éléments coupés.
        /// Renvoie les noms de ceux qui restent actifs. Ne lit rien d'autre.
        /// </summary>
        public static List<string> CheckCuts()
        {
            var back = new List<string>();
            StartupMemory m = Load();
            foreach (var cut in m.Cuts)
            {
                if (!m.CameBack(cut.Key, StartupSwitch.Read(cut.Key) == true)) continue;
                if (m.CutAgain)
                {
                    try
                    {
                        StartupSwitch.Write(cut.Key, false);
                        Log.Write(L.T("log.startupCutAgain", cut.Value.Name));
                        continue;
                    }
                    catch (Exception ex) { Log.Write(L.T("log.error", cut.Value.Name + ": " + ex.Message)); } // droits insuffisants : la fenêtre s'en chargera
                }
                back.Add(cut.Value.Name);
            }
            return back;
        }
    }
}
