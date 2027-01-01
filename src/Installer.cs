using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32;

namespace DesertEagle
{
    /// <summary>
    /// L'exe s'installe lui-même : lancé depuis n'importe où (Téléchargements, %TEMP%...),
    /// il se copie dans %LOCALAPPDATA%\DesertEagle, crée le raccourci et l'entrée
    /// « Applications installées », puis relance la copie installée.
    /// Aucun droit administrateur n'est nécessaire.
    /// </summary>
    static class Installer
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string StartupApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
        const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\" + AppInfo.Name;
        const string LegacyName = "DeagleGuard"; // nom des toutes premières versions

        static string ShortcutPath =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), AppInfo.Name + ".lnk");

        /// <summary>Installe (ou met à jour) la copie courante puis lance la version installée.</summary>
        public static void InstallAndLaunch(bool silent)
        {
            StopOtherInstances();
            RemoveLegacyVersion();

            Directory.CreateDirectory(AppInfo.InstallDir);
            CopyWithRetry(AppInfo.CurrentExe, AppInfo.InstalledExe);

            // Restes de l'installateur .cmd des premières versions
            TryDelete(Path.Combine(AppInfo.InstallDir, AppInfo.Name + ".ico"));
            TryDelete(Path.Combine(AppInfo.InstallDir, AppInfo.Name + ".cs"));

            CreateShortcut();
            RegisterUninstallEntry();
            Log.Write(L.T("log.installed", AppInfo.VersionText, AppInfo.CurrentExe));

            Process.Start(new ProcessStartInfo(AppInfo.InstalledExe, "--installed" + (silent ? " --silent" : ""))
            {
                UseShellExecute = false,
                WorkingDirectory = AppInfo.InstallDir,
            });
        }

        /// <summary>Supprime tout : démarrage auto, raccourci, entrée de désinstallation, réglages, fichiers.</summary>
        public static void Uninstall()
        {
            StopOtherInstances();
            SetAutostart(false);
            TryDelete(ShortcutPath);
            try { Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, false); } catch { }
            try { Directory.Delete(Settings.Folder, true); } catch { }

            if (AppInfo.IsInstalledCopy)
            {
                // On ne peut pas supprimer l'exe en cours d'exécution : un cmd caché s'en charge juste après.
                Process.Start(new ProcessStartInfo("cmd.exe",
                    $"/c ping -n 3 127.0.0.1 >nul & rd /s /q \"{AppInfo.InstallDir}\"")
                {
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    WindowStyle = ProcessWindowStyle.Hidden,
                    WorkingDirectory = Path.GetTempPath(),
                });
            }
            else
            {
                try { Directory.Delete(AppInfo.InstallDir, true); } catch { }
            }
        }

        /// <summary>Active ou retire le lancement à l'ouverture de session.</summary>
        public static void SetAutostart(bool enabled)
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (enabled) k.SetValue(AppInfo.Name, "\"" + AppInfo.CurrentExe + "\"");
                    else k.DeleteValue(AppInfo.Name, false);
                }
                if (enabled)
                {
                    // Si le démarrage avait été désactivé dans le Gestionnaire des tâches, on le réactive.
                    using (RegistryKey k = Registry.CurrentUser.OpenSubKey(StartupApprovedKey, true))
                        k?.DeleteValue(AppInfo.Name, false);
                }
            }
            catch (Exception ex) { Log.Write(L.T("log.autostart", ex.Message)); }
        }

        static void StopOtherInstances()
        {
            int me = Process.GetCurrentProcess().Id;
            foreach (Process p in Process.GetProcessesByName(AppInfo.Name))
            {
                using (p)
                {
                    if (p.Id == me) continue;
                    try { p.Kill(); p.WaitForExit(5000); } catch { }
                }
            }
        }

        static void RemoveLegacyVersion()
        {
            foreach (Process p in Process.GetProcessesByName(LegacyName))
                using (p) { try { p.Kill(); p.WaitForExit(3000); } catch { } }
            try { using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey, true)) k?.DeleteValue(LegacyName, false); } catch { }
            TryDelete(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), LegacyName + ".lnk"));
            try { Directory.Delete(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), LegacyName), true); } catch { }
            try { Directory.Delete(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), LegacyName), true); } catch { }
        }

        static void CopyWithRetry(string from, string to)
        {
            for (int attempt = 1; ; attempt++)
            {
                try { File.Copy(from, to, true); return; }
                catch (Exception ex) when (attempt < 10 && (ex is IOException || ex is UnauthorizedAccessException))
                {
                    Thread.Sleep(500);
                    // La fenêtre Windows Update des versions 1.3 tourne en administrateur : on ne peut pas la fermer d'ici.
                    // Windows interdit d'écraser son exe, mais permet de le renommer.
                    if (attempt == 4) try { File.Move(to, Path.Combine(AppInfo.InstallDir, "old-" + Guid.NewGuid().ToString("N") + ReplacedSuffix)); } catch { }
                }
            }
        }

        const string ReplacedSuffix = ".replaced";

        /// <summary>Efface l'ancien exe mis de côté pendant une mise à jour, s'il ne tourne plus.</summary>
        public static void RemoveReplacedCopy()
        {
            try { foreach (string f in Directory.GetFiles(AppInfo.InstallDir, "*" + ReplacedSuffix)) TryDelete(f); } catch { }
        }

        static void TryDelete(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); } catch { }
        }

        static void CreateShortcut()
        {
            object shell = null, link = null;
            try
            {
                Type shellType = Type.GetTypeFromProgID("WScript.Shell");
                shell = Activator.CreateInstance(shellType);
                link = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { ShortcutPath });
                Type t = link.GetType();
                t.InvokeMember("TargetPath", BindingFlags.SetProperty, null, link, new object[] { AppInfo.InstalledExe });
                t.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, link, new object[] { AppInfo.InstallDir });
                t.InvokeMember("IconLocation", BindingFlags.SetProperty, null, link, new object[] { AppInfo.InstalledExe + ",0" });
                t.InvokeMember("Description", BindingFlags.SetProperty, null, link, new object[] { L.T("shortcut.description") });
                t.InvokeMember("Save", BindingFlags.InvokeMethod, null, link, null);
            }
            catch (Exception ex) { Log.Write(L.T("log.shortcut", ex.Message)); }
            finally
            {
                if (link != null) Marshal.FinalReleaseComObject(link);
                if (shell != null) Marshal.FinalReleaseComObject(shell);
            }
        }

        static void RegisterUninstallEntry()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(UninstallKey))
                {
                    string exe = "\"" + AppInfo.InstalledExe + "\"";
                    k.SetValue("DisplayName", AppInfo.Name);
                    k.SetValue("DisplayVersion", AppInfo.VersionText);
                    k.SetValue("Publisher", "DesertEagle contributors");
                    k.SetValue("DisplayIcon", AppInfo.InstalledExe + ",0");
                    k.SetValue("InstallLocation", AppInfo.InstallDir);
                    k.SetValue("UninstallString", exe + " --uninstall");
                    k.SetValue("QuietUninstallString", exe + " --uninstall --silent");
                    k.SetValue("NoModify", 1, RegistryValueKind.DWord);
                    k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                    k.SetValue("EstimatedSize", (int)Math.Max(1, new FileInfo(AppInfo.InstalledExe).Length / 1024), RegistryValueKind.DWord);
                    if (AppInfo.UpdatesConfigured) k.SetValue("URLInfoAbout", AppInfo.RepositoryUrl);
                }
            }
            catch (Exception ex) { Log.Write(L.T("log.uninstallEntry", ex.Message)); }
        }
    }
}
