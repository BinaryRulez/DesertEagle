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

        /// <summary>Nom complet du paquet MSIX d'un processus, ou null s'il n'est pas empaqueté.</summary>
        public static string PackageOf(int pid)
        {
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
                return rc == 0 ? sb.ToString() : null;
            }
            finally { CloseHandle(h); }
        }
    }
}
