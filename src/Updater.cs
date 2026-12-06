using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace DesertEagle
{
    sealed class UpdateInfo
    {
        public Version Version;
        public string Tag;
        public string DownloadUrl;
        public string PageUrl;
    }

    /// <summary>Mises à jour via la dernière Release GitHub (asset « DesertEagle.exe »).</summary>
    static class Updater
    {
        static Updater()
        {
            // .NET Framework : s'assurer que TLS 1.2 est autorisé pour api.github.com
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
        }

        static WebClient NewClient()
        {
            var wc = new WebClient();
            wc.Headers[HttpRequestHeader.UserAgent] = AppInfo.Name + "/" + AppInfo.VersionText;
            wc.Headers[HttpRequestHeader.Accept] = "application/vnd.github+json";
            return wc;
        }

        /// <summary>Renvoie la mise à jour disponible, ou null si on est à jour.</summary>
        public static async Task<UpdateInfo> CheckAsync()
        {
            if (!AppInfo.UpdatesConfigured) return null;
            string json;
            using (WebClient wc = NewClient())
                json = await wc.DownloadStringTaskAsync($"https://api.github.com/repos/{AppInfo.Repository}/releases/latest");

            Match tag = Regex.Match(json, "\"tag_name\"\\s*:\\s*\"v?([^\"]+)\"");
            Match asset = Regex.Match(json, "\"browser_download_url\"\\s*:\\s*\"([^\"]*/" + AppInfo.Name + "\\.exe)\"", RegexOptions.IgnoreCase);
            Match page = Regex.Match(json, "\"html_url\"\\s*:\\s*\"([^\"]*/releases/tag/[^\"]+)\"");
            if (!tag.Success || !asset.Success) return null;

            string numeric = Regex.Match(tag.Groups[1].Value, @"^\d+(\.\d+){1,3}").Value;
            if (!Version.TryParse(numeric, out Version remote)) return null;

            var current = new Version(AppInfo.Version.Major, AppInfo.Version.Minor, Math.Max(0, AppInfo.Version.Build));
            var latest = new Version(remote.Major, remote.Minor, Math.Max(0, remote.Build));
            if (latest <= current) return null;

            return new UpdateInfo
            {
                Version = latest,
                Tag = "v" + tag.Groups[1].Value,
                DownloadUrl = asset.Groups[1].Value,
                PageUrl = page.Success ? page.Groups[1].Value : AppInfo.RepositoryUrl + "/releases/latest",
            };
        }

        /// <summary>
        /// Télécharge la nouvelle version et la lance : comme tout exe DesertEagle lancé hors du dossier
        /// d'installation, elle s'installe par-dessus l'actuelle puis redémarre. L'appelant doit quitter ensuite.
        /// </summary>
        public static async Task DownloadAndStartAsync(UpdateInfo update)
        {
            string target = Path.Combine(Path.GetTempPath(), $"{AppInfo.Name}-{update.Version}.exe");
            using (WebClient wc = NewClient())
            {
                wc.Headers[HttpRequestHeader.Accept] = "application/octet-stream";
                await wc.DownloadFileTaskAsync(update.DownloadUrl, target);
            }
            if (new FileInfo(target).Length < 4096) throw new InvalidDataException("Fichier téléchargé invalide.");
            Log.Write($"Mise à jour vers v{update.Version} téléchargée, installation...");
            Process.Start(new ProcessStartInfo(target) { UseShellExecute = false, WorkingDirectory = Path.GetTempPath() });
        }
    }
}
