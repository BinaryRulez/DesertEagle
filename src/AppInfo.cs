using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

namespace DesertEagle
{
    static class AppInfo
    {
        public const string Name = "DesertEagle";

        public static readonly Version Version = Assembly.GetExecutingAssembly().GetName().Version;
        public static string VersionText => $"{Version.Major}.{Version.Minor}.{Version.Build}";

        /// <summary>« propriétaire/dépôt » GitHub, injecté à la compilation (voir DesertEagle.csproj).</summary>
        public static readonly string Repository =
            Assembly.GetExecutingAssembly().GetCustomAttributes<AssemblyMetadataAttribute>()
                .Where(a => a.Key == "Repository").Select(a => a.Value).FirstOrDefault() ?? "";

        public static bool UpdatesConfigured =>
            Repository.Contains("/");

        public static string RepositoryUrl => "https://github.com/" + Repository;

        public static string InstallDir =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Name);

        public static string InstalledExe => Path.Combine(InstallDir, Name + ".exe");

        public static string CurrentExe => Path.GetFullPath(Application.ExecutablePath);

        public static bool IsInstalledCopy =>
            string.Equals(CurrentExe, Path.GetFullPath(InstalledExe), StringComparison.OrdinalIgnoreCase);
    }
}
