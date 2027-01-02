using System;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace DesertEagle
{
    /// <summary>
    /// Options de ligne de commande :
    ///   (aucune)       lancé hors du dossier d'installation -> s'installe/se met à jour puis se relance
    ///   --uninstall    désinstalle complètement
    ///   --silent       aucune fenêtre ni notification (pour winget / scripts)
    ///   --startup      fenêtre « Démarrage de Windows » (--parent et --user : ajoutés par l'icône)
    ///   --startup-list fichier, --startup-on id, --startup-off id    la même chose sans fenêtre
    ///   --portable     lance l'appli sans l'installer (développement)
    /// </summary>
    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            Func<string, bool> Has = flag => args.Any(a => string.Equals(a, flag, StringComparison.OrdinalIgnoreCase));
            bool silent = Has("--silent") || args.Any(a => a.StartsWith("--startup-", StringComparison.OrdinalIgnoreCase));

            L.Apply(Settings.Load().Language);

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            try
            {
                if (args.Any(a => a.StartsWith("--startup", StringComparison.OrdinalIgnoreCase))) return StartupWindow.Run(args);

                if (Has("--uninstall"))
                {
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
                if (!silent)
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
    }
}
