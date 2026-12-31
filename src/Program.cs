using System;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace DesertEagle
{
    /// <summary>
    /// Options de ligne de commande :
    ///   (aucune)       lancé hors du dossier d'installation -> s'installe/se met à jour puis se relance
    ///   --uninstall    désinstalle complètement
    ///   --silent       aucune fenêtre ni notification (pour winget / scripts)
    ///   --portable     lance l'appli sans l'installer (développement)
    ///   --windows-update          ouvre la fenêtre Windows Update
    ///   --windows-update-status   écrit l'état sur la sortie standard, rend le nombre de blocages
    ///   --windows-update-on       rétablit Windows Update (administrateur ; 0 = fait, 10 = redémarrage nécessaire)
    ///   --windows-update-off      bloque Windows Update (idem)
    ///   --only a,b                avec -on ou -off : ces éléments seulement (identifiants donnés par -status)
    /// </summary>
    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            Func<string, bool> Has = flag => args.Any(a => string.Equals(a, flag, StringComparison.OrdinalIgnoreCase));
            bool silent = Has("--silent");

            Func<string, string> ValueOf = flag =>
            {
                int i = Array.FindIndex(args, a => string.Equals(a, flag, StringComparison.OrdinalIgnoreCase));
                return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
            };

            L.Apply(ValueOf("--lang") ?? Settings.Load().Language);

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            try
            {
                string wu = args.FirstOrDefault(a => a.StartsWith("--windows-update", StringComparison.OrdinalIgnoreCase));
                if (wu != null)
                {
                    string sid = ValueOf("--user");
                    if (sid != null && Regex.IsMatch(sid, @"^S-1(-\d+)+$")) WindowsUpdate.UserSid = sid;
                    return RunWindowsUpdate(wu.ToLowerInvariant(), ValueOf(wu), ValueOf("--only")?.Split(','));
                }

                if (Has("--uninstall"))
                {
                    if (!silent && !WindowsUpdateWindow.OfferRestore()) return 1;
                    Installer.Uninstall();
                    if (!silent)
                        MessageBox.Show(L.T("msg.uninstalled", AppInfo.Name), AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return 0;
                }

                if (!AppInfo.IsInstalledCopy && !Has("--portable"))
                {
                    Installer.InstallAndLaunch(silent);
                    return 0;
                }
            }
            catch (Exception ex)
            {
                Log.Write(L.T("log.error", ex));
                if (!silent && !args.Any(a => a.StartsWith("--windows-update-", StringComparison.OrdinalIgnoreCase)))
                    MessageBox.Show(ex.Message, L.T("msg.errorTitle", AppInfo.Name), MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }

            using (var mutex = new Mutex(true, @"Local\DesertEagle_SingleInstance", out bool first))
            {
                if (!first) return 0;
                Application.Run(new TrayContext(justInstalled: Has("--installed") && !silent));
            }
            return 0;
        }

        static int RunWindowsUpdate(string command, string value, string[] only)
        {
            switch (command)
            {
                case "--windows-update":
                    Application.Run(new WindowsUpdateWindow());
                    return 0;
                case "--windows-update-status":
                    var state = WindowsUpdate.Snapshot();
                    foreach (Component c in state) Console.WriteLine($"{c.Health,-8} {c.Id,-17} {c.Detail}");
                    return state.Count(c => c.Health == Health.Blocked);
                case "--windows-update-on":
                case "--windows-update-off":
                    return WindowsUpdate.Apply(command.EndsWith("-on"), only) ? WindowsUpdate.RebootCode : 0;
                case "--windows-update-system":
                    return WindowsUpdate.RunSystemPart(value == "on", only);
                default:
                    return 1;
            }
        }
    }
}
