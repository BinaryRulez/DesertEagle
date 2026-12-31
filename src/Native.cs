using System;
using System.ComponentModel;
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

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr FindWindow(string className, string title);

        [DllImport("user32.dll")]
        public static extern bool SetForegroundWindow(IntPtr window);

        [DllImport("user32.dll")]
        public static extern bool ShowWindowAsync(IntPtr window, int command);

        public const int SW_RESTORE = 9;

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
        static extern int SetWindowTheme(IntPtr window, string app, string ids);

        /// <summary>Barre de titre sombre (sans effet sur les vieux Windows 10).</summary>
        public static void DarkTitleBar(IntPtr window) { int on = 1; DwmSetWindowAttribute(window, 20, ref on, sizeof(int)); }

        /// <summary>Barre de défilement sombre.</summary>
        public static void DarkScrollBar(IntPtr control) => SetWindowTheme(control, "DarkMode_Explorer", null);

        [StructLayout(LayoutKind.Sequential, Pack = 4)]
        struct Privilege { public uint Count; public long Luid; public uint Attributes; }

        [DllImport("advapi32.dll", SetLastError = true)]
        static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool LookupPrivilegeValue(string system, string name, out long luid);

        [DllImport("advapi32.dll", SetLastError = true)]
        static extern bool AdjustTokenPrivileges(IntPtr token, bool disableAll, ref Privilege state, int length, IntPtr previous, IntPtr needed);

        [DllImport("kernel32.dll")]
        static extern IntPtr GetCurrentProcess();

        /// <summary>Active un droit que le compte possède déjà, comme changer le propriétaire d'un fichier.</summary>
        public static void EnablePrivilege(string name)
        {
            if (!OpenProcessToken(GetCurrentProcess(), 0x28, out IntPtr token)) throw new Win32Exception();
            try
            {
                var p = new Privilege { Count = 1, Attributes = 2 };
                if (!LookupPrivilegeValue(null, name, out p.Luid) || !AdjustTokenPrivileges(token, false, ref p, 0, IntPtr.Zero, IntPtr.Zero)) throw new Win32Exception();
            }
            finally { CloseHandle(token); }
        }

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
