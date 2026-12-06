using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace DesertEagle
{
    /// <summary>Parcourt les processus de la session et ferme ceux visés par les règles actives.</summary>
    static class Scanner
    {
        static readonly int MySession = Process.GetCurrentProcess().SessionId;

        public static void Run(IList<Rule> activeRules)
        {
            if (activeRules.Count == 0) return;

            Process[] processes;
            try { processes = Process.GetProcesses(); }
            catch { return; }

            foreach (Process p in processes)
            {
                try
                {
                    if (p.SessionId != MySession) continue;
                    Rule hit = Match(p, activeRules);
                    if (hit == null) continue;
                    string name = p.ProcessName;
                    p.Kill();
                    Log.Write($"Fermé {name} (règle « {hit.Id} »)");
                }
                catch { /* accès refusé, processus déjà terminé... */ }
                finally { p.Dispose(); }
            }
        }

        static Rule Match(Process p, IList<Rule> rules)
        {
            string name = p.ProcessName;
            foreach (Rule r in rules)
                foreach (string n in r.ProcessNames)
                    if (string.Equals(name, n, StringComparison.OrdinalIgnoreCase)) return r;

            string package = Native.PackageOf(p.Id);
            if (package == null) return null;
            foreach (Rule r in rules)
                foreach (string prefix in r.Packages)
                    if (package.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return r;
            return null;
        }
    }
}
