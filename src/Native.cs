using System;
using System.Runtime.InteropServices;
using System.Text;

namespace DesertEagle
{
    static class Native
    {
        const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
        const int ERROR_INSUFFICIENT_BUFFER = 122;

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern IntPtr OpenProcess(uint access, bool inherit, int pid);

        [DllImport("kernel32.dll")]
        static extern bool CloseHandle(IntPtr handle);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        static extern int GetPackageFullName(IntPtr process, ref uint length, StringBuilder name);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr GetModuleHandle(string name);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr LoadImage(IntPtr instance, IntPtr name, uint type, int cx, int cy, uint flags);

        [DllImport("user32.dll")]
        public static extern int GetSystemMetrics(int index);

        public const int SM_CXSMICON = 49;
        public const int SM_CYSMICON = 50;
        public const uint IMAGE_ICON = 1;

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        static extern bool QueryFullProcessImageName(IntPtr process, uint flags, StringBuilder path, ref int length);

        /// <summary>Nom d'un processus (sans .exe), et nom complet de son paquet MSIX ou null s'il n'est pas empaqueté. Null : illisible.</summary>
        public static string NameOf(int pid, out string package)
        {
            package = null;
            IntPtr h = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
            if (h == IntPtr.Zero) return null;
            try
            {
                uint len = 256;
                var sb = new StringBuilder((int)len);
                int rc = GetPackageFullName(h, ref len, sb);
                if (rc == ERROR_INSUFFICIENT_BUFFER)
                {
                    sb = new StringBuilder((int)len);
                    rc = GetPackageFullName(h, ref len, sb);
                }
                if (rc == 0) package = sb.ToString();
                var path = new StringBuilder(1024);
                int size = path.Capacity;
                return QueryFullProcessImageName(h, 0, path, ref size) ? System.IO.Path.GetFileNameWithoutExtension(path.ToString()) : null;
            }
            finally { CloseHandle(h); }
        }
    }
}
