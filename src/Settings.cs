using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace DesertEagle
{
    /// <summary>Réglages stockés dans %APPDATA%\DesertEagle\settings.ini (format clé=valeur).</summary>
    sealed class Settings
    {
        public readonly Dictionary<string, bool> RuleEnabled = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        public int SignInWatchSeconds = 180;
        public bool AutoUpdateCheck = true;
        /// <summary>"auto" = langue du système, sinon "en" / "fr".</summary>
        public string Language = "auto";

        public static string Folder =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), AppInfo.Name);

        static string FilePath => Path.Combine(Folder, "settings.ini");

        // Clés des premières versions, encore lues pour ne pas perdre les réglages
        static readonly Dictionary<string, string> LegacyKeys = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "CloseMsaSignIn", "msa" }, { "CloseCopilot", "copilot" }, { "CloseXbox", "xbox" },
        };

        public bool IsEnabled(Rule r) => RuleEnabled.TryGetValue(r.Id, out bool on) ? on : r.DefaultEnabled;

        public static Settings Load()
        {
            var s = new Settings();
            try
            {
                if (!File.Exists(FilePath)) return s;
                foreach (string raw in File.ReadAllLines(FilePath))
                {
                    int i = raw.IndexOf('=');
                    if (i <= 0) continue;
                    string key = raw.Substring(0, i).Trim();
                    string val = raw.Substring(i + 1).Trim();
                    bool b = val == "1" || val.Equals("true", StringComparison.OrdinalIgnoreCase);

                    if (key.StartsWith("rule.", StringComparison.OrdinalIgnoreCase)) s.RuleEnabled[key.Substring(5)] = b;
                    else if (LegacyKeys.TryGetValue(key, out string id)) { if (!s.RuleEnabled.ContainsKey(id)) s.RuleEnabled[id] = b; }
                    else if (key.Equals("SignInWatchSeconds", StringComparison.OrdinalIgnoreCase) && int.TryParse(val, out int n) && n > 0) s.SignInWatchSeconds = n;
                    else if (key.Equals("AutoUpdateCheck", StringComparison.OrdinalIgnoreCase)) s.AutoUpdateCheck = b;
                    else if (key.Equals("Language", StringComparison.OrdinalIgnoreCase)) s.Language = val;
                }
            }
            catch (Exception ex) { Log.Write(L.T("log.settingsRead", ex.Message)); }
            return s;
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Folder);
                var sb = new StringBuilder();
                foreach (Rule r in Rules.All) sb.Append("rule.").Append(r.Id).Append('=').Append(IsEnabled(r) ? 1 : 0).Append("\r\n");
                sb.Append("SignInWatchSeconds=").Append(SignInWatchSeconds).Append("\r\n");
                sb.Append("AutoUpdateCheck=").Append(AutoUpdateCheck ? 1 : 0).Append("\r\n");
                sb.Append("Language=").Append(Language).Append("\r\n");
                File.WriteAllText(FilePath, sb.ToString(), Encoding.UTF8);
            }
            catch (Exception ex) { Log.Write(L.T("log.settingsWrite", ex.Message)); }
        }
    }

    static class Log
    {
        public static string FilePath { get; private set; } = Path.Combine(Settings.Folder, "log.txt");

        /// <summary>Journal du compte SYSTEM (voir WindowsUpdate.cs) : un dossier où seuls les administrateurs écrivent.</summary>
        public static readonly string SystemFilePath =
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Logs", AppInfo.Name, "windows-update.log");

        public static void UseSystemFile() => FilePath = SystemFilePath;

        public static void Write(string message)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                if (File.Exists(FilePath) && new FileInfo(FilePath).Length > 256 * 1024) File.Delete(FilePath);
                File.AppendAllText(FilePath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + message + "\r\n", Encoding.UTF8);
            }
            catch { /* le journal ne doit jamais faire planter l'appli */ }
        }
    }
}
