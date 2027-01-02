using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace DesertEagle
{
    /// <summary>
    /// Ferme les processus visés par les règles actives, en coûtant le moins possible : il travaille sur son propre thread,
    /// n'examine que les processus apparus depuis le dernier passage, et se réveille quand une fenêtre passe au premier plan.
    /// Entre-temps, un simple relevé des numéros de processus, toutes les 5 secondes, attrape ceux qui n'ont pas de fenêtre.
    /// </summary>
    sealed class Scanner : IDisposable
    {
        const int SignInIntervalMs = 1500, IntervalMs = 5000, MaxAttempts = 5;

        static readonly int MySession = CurrentSession();

        readonly AutoResetEvent wake = new AutoResetEvent(false);
        readonly object gate = new object();
        readonly WinEventProc onForeground; // gardé ici : Windows l'appelle, le ramasse-miettes ne doit pas l'emporter
        readonly IntPtr hook;

        Rule[] rules = new Rule[0];
        DateTime signInEnd;
        bool forget, stopped;

        HashSet<int> seen = new HashSet<int>();
        readonly Dictionary<int, int> attempts = new Dictionary<int, int>();
        int[] pids = new int[1024];

        /// <summary>À créer sur le thread de l'interface : c'est lui qui reçoit les changements de premier plan.</summary>
        public Scanner()
        {
            onForeground = (h, e, window, o, c, thread, time) => wake.Set();
            hook = SetWinEventHook(3, 3, IntPtr.Zero, onForeground, 0, 0, 2); // EVENT_SYSTEM_FOREGROUND, hors contexte, sauf nous
            new Thread(Loop) { IsBackground = true, Name = "Scanner", Priority = ThreadPriority.BelowNormal }.Start();
        }

        /// <summary>Nouvelles règles, ou nouvelle ouverture de session : tout est à examiner de nouveau.</summary>
        public void Watch(IEnumerable<Rule> enabled, DateTime signInWindowEnd)
        {
            lock (gate)
            {
                rules = enabled.ToArray();
                signInEnd = signInWindowEnd;
                forget = true;
            }
            wake.Set();
        }

        void Loop()
        {
            while (true)
            {
                Rule[] active;
                bool signIn;
                lock (gate)
                {
                    if (stopped) return;
                    signIn = DateTime.Now < signInEnd && rules.Any(r => r.OnlyAfterSignIn);
                    active = rules.Where(r => signIn || !r.OnlyAfterSignIn).ToArray();
                    if (forget) { seen.Clear(); attempts.Clear(); forget = false; }
                }
                if (active.Length > 0)
                    try { Scan(active); } catch (Exception ex) { Log.Write(L.T("log.error", ex.Message)); }

                // Aucune règle : rien à faire avant le prochain changement de réglage
                if (wake.WaitOne(active.Length == 0 ? Timeout.Infinite : signIn ? SignInIntervalMs : IntervalMs))
                    Thread.Sleep(250); // plusieurs fenêtres d'affilée ne comptent que pour un passage
            }
        }

        void Scan(Rule[] active)
        {
            int bytes;
            while (true)
            {
                if (!K32EnumProcesses(pids, pids.Length * 4, out bytes)) return;
                if (bytes < pids.Length * 4) break;
                pids = new int[pids.Length * 2];
            }

            var now = new HashSet<int>();
            for (int i = 0; i < bytes / 4; i++)
            {
                int pid = pids[i];
                if (pid == 0 || seen.Contains(pid) || !IsTarget(pid, active) || Done(pid)) now.Add(pid);
            }
            seen = now; // ceux qui ont disparu sont oubliés
        }

        static bool IsTarget(int pid, Rule[] active) =>
            ProcessIdToSessionId(pid, out int session) && session == MySession && Match(pid, active) != null;

        /// <summary>Ferme le processus. Faux : à retenter au prochain passage.</summary>
        bool Done(int pid)
        {
            try
            {
                using (Process p = Process.GetProcessById(pid))
                {
                    string name = p.ProcessName;
                    p.Kill();
                    Log.Write(L.T("log.closed", name, Match(pid, rules)?.Id ?? ""));
                }
                attempts.Remove(pid);
                return true;
            }
            catch (ArgumentException) { return true; } // déjà terminé
            catch (Exception ex)
            {
                attempts.TryGetValue(pid, out int n);
                attempts[pid] = ++n;
                if (n < MaxAttempts) return false;
                Log.Write(L.T("log.error", pid + ": " + ex.Message));
                attempts.Remove(pid);
                return true;
            }
        }

        static Rule Match(int pid, Rule[] rules)
        {
            string name = Native.NameOf(pid, out string package);
            if (name == null) return null;
            return rules.FirstOrDefault(r => r.ProcessNames.Any(n => string.Equals(name, n, StringComparison.OrdinalIgnoreCase))
                || package != null && r.Packages.Any(prefix => package.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)));
        }

        static int CurrentSession()
        {
            using (Process me = Process.GetCurrentProcess()) return me.SessionId;
        }

        public void Dispose()
        {
            lock (gate) stopped = true;
            wake.Set();
            if (hook != IntPtr.Zero) UnhookWinEvent(hook);
        }

        delegate void WinEventProc(IntPtr hook, uint e, IntPtr window, int o, int child, uint thread, uint time);
        [DllImport("user32.dll")]
        static extern IntPtr SetWinEventHook(uint first, uint last, IntPtr module, WinEventProc proc, uint process, uint thread, uint flags);
        [DllImport("user32.dll")]
        static extern bool UnhookWinEvent(IntPtr hook);
        [DllImport("kernel32.dll")]
        static extern bool K32EnumProcesses([Out] int[] ids, int size, out int used);
        [DllImport("kernel32.dll")]
        static extern bool ProcessIdToSessionId(int pid, out int session);
    }
}
