using System.Collections.Generic;
using System.Globalization;

namespace DesertEagle
{
    enum Language { English, French }

    sealed class LanguageOption
    {
        public readonly Language Lang;
        public readonly string Code;
        public readonly string NativeName;
        public LanguageOption(Language lang, string code, string nativeName) { Lang = lang; Code = code; NativeName = nativeName; }
    }

    /// <summary>
    /// Interface strings. To add a language: add a value to <see cref="Language"/>,
    /// a dictionary below, and an entry in <see cref="L.Available"/>.
    /// Missing keys fall back to English.
    /// </summary>
    static class L
    {
        /// <summary>Language currently used by the interface.</summary>
        public static Language Current { get; private set; } = SystemLanguage;

        /// <summary>Languages offered in the menu, with their native name and settings code.</summary>
        public static readonly LanguageOption[] Available =
        {
            new LanguageOption(Language.English, "en", "English"),
            new LanguageOption(Language.French, "fr", "Français"),
        };

        /// <summary>Language matching the Windows display language (English if not supported).</summary>
        public static Language SystemLanguage =>
            CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "fr" ? Language.French : Language.English;

        /// <summary>Applies a setting value: "auto" (or empty) = system language, otherwise a code from <see cref="Available"/>.</summary>
        public static void Apply(string setting)
        {
            Current = SystemLanguage;
            foreach (var a in Available)
                if (string.Equals(a.Code, setting, System.StringComparison.OrdinalIgnoreCase)) Current = a.Lang;
        }

        public static string NativeName(Language lang)
        {
            foreach (var a in Available) if (a.Lang == lang) return a.NativeName;
            return lang.ToString();
        }

        /// <summary>Translated string for <paramref name="key"/>, formatted with <paramref name="args"/>.</summary>
        public static string T(string key, params object[] args)
        {
            Dictionary<string, string> table = Current == Language.French ? French : English;
            if (!table.TryGetValue(key, out string text) && !English.TryGetValue(key, out text)) text = key;
            return args.Length == 0 ? text : string.Format(text, args);
        }

        static readonly Dictionary<string, string> English = new Dictionary<string, string>
        {
            ["rule.msa"] = "Close the Microsoft sign-in window at startup",
            ["rule.copilot"] = "Close Copilot",
            ["rule.xbox"] = "Close the Xbox app",

            ["menu.autoCheck"] = "Check for updates automatically",
            ["menu.projectPage"] = "Project page",
            ["menu.language"] = "Language",
            ["menu.languageAuto"] = "System default ({0})",
            ["menu.openLog"] = "Open log",
            ["menu.uninstall"] = "Uninstall…",
            ["menu.quit"] = "Quit",

            ["balloon.installed"] = "Version {0} installed and running. Right-click the icon for settings.",

            ["msg.uninstallAsk"] = "Uninstall {0}?\n\nThe app, its settings and its startup entry will be removed.",
            ["msg.uninstalled"] = "{0} has been uninstalled.",
            ["msg.errorTitle"] = "{0} — error",

            ["shortcut.description"] = "Closes Copilot, the Xbox app and the Microsoft sign-in window",

            ["log.installed"] = "Installed v{0} from {1}",
            ["log.autostart"] = "Startup registration: {0}",
            ["log.shortcut"] = "Shortcut: {0}",
            ["log.uninstallEntry"] = "Uninstall entry: {0}",
            ["log.error"] = "Error: {0}",
            ["log.closed"] = "Closed {0} (rule \"{1}\")",
            ["log.updateDownloaded"] = "Update to v{0} downloaded, installing...",
            ["log.started"] = "Started v{0}",
            ["log.language"] = "Language: {0}",
            ["log.updateCheck"] = "Update check: {0}",
            ["log.update"] = "Update: {0}",
            ["log.quit"] = "Quit (removed from startup)",
            ["log.settingsRead"] = "Could not read settings: {0}",
            ["log.settingsWrite"] = "Could not save settings: {0}",

            ["menu.wu"] = "Windows Update…",
            ["menu.wuBlocked"] = "Windows Update (blocked)…",

            ["wu.window"] = "DesertEagle: Windows Update",
            ["wu.checking"] = "Checking…",
            ["wu.checkingDetail"] = "Services, settings, tasks, files, network.",
            ["wu.head.good"] = "Windows can update",
            ["wu.head.blocked"] = "Windows updates are blocked",
            ["wu.head.partial"] = "Windows Update is hampered",
            ["wu.head.failed"] = "Change not possible",
            ["wu.head.incomplete"] = "Change incomplete",
            ["wu.sub.incomplete"] = "Items that resisted: {0}. Details are in the log.",
            ["wu.sub.good"] = "Nothing is in the way.",
            ["wu.sub.warning"] = "Nothing blocks it, points to check: {0}.",
            ["wu.sub.unknown"] = "No block found, but {0} items need administrator rights.",
            ["wu.sub.blocked"] = "No more updates, security included.",
            ["wu.sub.partial"] = "Blocked items: {0}.",
            ["wu.sub.reboot"] = "Restart the PC to finish.",
            ["wu.restoreAll"] = "Restore all",
            ["wu.blockAll"] = "Block all",
            ["wu.restore"] = "Restore",
            ["wu.block"] = "Block",
            ["wu.elevate"] = "Continue as administrator",
            ["wu.refresh"] = "Check again",
            ["wu.log"] = "Open log",
            ["wu.working.on"] = "Restoring…",
            ["wu.working.off"] = "Blocking…",
            ["wu.workingDetail"] = "This can take up to two minutes.",
            ["wu.askBlock"] = "Windows will no longer receive any update, not even security fixes.\n\nThe Microsoft Store and apps that go through Windows Update will no longer be able to install or update anything.\n\nEverything can be restored here. Block updates?",
            ["wu.askUninstall"] = "Windows Update is blocked, and will stay blocked once {0} is gone.\n\nRestore it first?",
            ["wu.restoreFailed"] = "Windows Update could not be restored, so {0} was not uninstalled. Details are in the log.",
            ["wu.failed"] = "The change was interrupted (code {0}). Details are in the log.",
            ["wu.timeout"] = "Still running after 5 minutes.",

            ["wu.section.services"] = "Update services",
            ["wu.section.settings"] = "Settings and tasks",
            ["wu.section.access"] = "Files and network",
            ["wu.section.shared"] = "Services shared with the rest of Windows (never blocked here)",
            ["wu.section.conditions"] = "Conditions",

            ["wu.svc.wuauserv"] = "Windows Update",
            ["wu.svc.UsoSvc"] = "Update Orchestrator",
            ["wu.svc.WaaSMedicSvc"] = "Windows Update Medic",
            ["wu.svc.uhssvc"] = "Microsoft Update Health",
            ["wu.svc.BITS"] = "Background transfer (BITS)",
            ["wu.svc.DoSvc"] = "Delivery Optimization",
            ["wu.svc.CryptSvc"] = "Cryptographic Services",
            ["wu.svc.TrustedInstaller"] = "Windows Modules Installer",
            ["wu.svc.msiserver"] = "Windows Installer",
            ["wu.service.running"] = "Running",
            ["wu.service.demand"] = "Ready, starts when needed",
            ["wu.service.auto"] = "Ready, starts with Windows",
            ["wu.service.disabled"] = "Disabled",
            ["wu.service.command"] = "Startup command altered: {0}",
            ["wu.service.dll"] = "Service file altered: {0}",
            ["wu.service.account"] = "Startup account altered: {0}",
            ["wu.service.missing"] = "Missing from Windows, needs a Windows repair",
            ["wu.file.renamed"] = "File {0} renamed",
            ["wu.file.missing"] = "File {0} missing, repair with sfc /scannow",
            ["wu.locked"] = "Locked",
            ["wu.unknown"] = "Could not be checked, see the log",
            ["wu.needAdmin"] = "Visible to administrators only",

            ["wu.policies"] = "Windows policies",
            ["wu.policies.ok"] = "No blocking setting",
            ["wu.grouppolicy"] = "Group Policy Editor",
            ["wu.grouppolicy.ok"] = "No blocking setting",
            ["wu.n.settings"] = "Blocking settings: {0}",
            ["wu.pause"] = "Paused updates",
            ["wu.pause.ok"] = "Not paused",
            ["wu.until"] = "Paused until {0}",
            ["wu.tasks"] = "Scheduled tasks",
            ["wu.tasks.ok"] = "Enabled",
            ["wu.n.disabled"] = "Disabled: {0}",
            ["wu.folder"] = "Download folder",
            ["wu.folder.ok"] = "Available",
            ["wu.folder.file"] = "Replaced by a file",
            ["wu.programs"] = "Update programs",
            ["wu.programs.ok"] = "Allowed to start",
            ["wu.programs.stopped"] = "Prevented from starting: {0}",
            ["wu.hosts"] = "Hosts file",
            ["wu.hosts.ok"] = "No Microsoft address blocked",
            ["wu.n.hosts"] = "Microsoft addresses blocked: {0}",
            ["wu.firewall"] = "Windows Firewall",
            ["wu.firewall.ok"] = "No blocking rule",
            ["wu.server"] = "Microsoft update server",
            ["wu.server.ok"] = "Answers",
            ["wu.server.silent"] = "Does not answer, check the Internet connection",
            ["wu.server.diverted"] = "Address diverted by the hosts file or a filtering DNS",
            ["wu.disk"] = "Free disk space",
            ["wu.disk.free"] = "{0} GB",
            ["wu.disk.low"] = "{0} GB, large updates need at least {1}",
            ["wu.reboot"] = "Pending restart",
            ["wu.reboot.ok"] = "None",
            ["wu.reboot.needed"] = "Restart the PC before the next updates",

            ["log.wu.restore"] = "Windows Update, restoring: {0}",
            ["log.wu.block"] = "Windows Update, blocking: {0}",
            ["log.wu.all"] = "everything",
            ["log.wu.stepFailed"] = "Failed, {0}: {1}",
            ["log.wu.policyFile"] = "Group Policy: {0} settings removed, copy in {1}",
            ["log.wu.hosts"] = "Hosts file: {0} lines commented out",
            ["log.wu.resisted"] = "Still not as requested, {0}: {1}",
            ["log.wu.firewall"] = "Firewall rule disabled: {0}",
            ["log.wu.folder"] = "Folder recreated: {0}",
            ["log.wu.unlocked"] = "Lock removed: {0}",
            ["log.wu.lockRefused"] = "Lock refused by Windows: {0}",
            ["log.wu.started"] = "Service started: {0}",
            ["log.wu.stopped"] = "Service stopped: {0}",
            ["log.wu.stopLater"] = "{0} will stop at the next restart: {1}",
            ["log.wu.removed"] = "Removed: {0}, was {1}",
            ["log.wu.changed"] = "Changed: {0}, {1} -> {2}",
            ["log.wu.file"] = "File put back: {0} -> {1}",
            ["log.wu.taskOn"] = "Task enabled: {0}",
            ["log.wu.taskOff"] = "Task disabled: {0}",
        };

        static readonly Dictionary<string, string> French = new Dictionary<string, string>
        {
            ["rule.msa"] = "Fermer la fenêtre de connexion Microsoft au démarrage",
            ["rule.copilot"] = "Fermer Copilot",
            ["rule.xbox"] = "Fermer l'application Xbox",

            ["menu.autoCheck"] = "Rechercher les mises à jour automatiquement",
            ["menu.projectPage"] = "Page du projet",
            ["menu.language"] = "Langue",
            ["menu.languageAuto"] = "Langue du système ({0})",
            ["menu.openLog"] = "Ouvrir le journal",
            ["menu.uninstall"] = "Désinstaller…",
            ["menu.quit"] = "Quitter",

            ["balloon.installed"] = "Version {0} installée et active. Clic droit sur l'icône pour les réglages.",

            ["msg.uninstallAsk"] = "Désinstaller {0} ?\n\nL'outil, ses réglages et son lancement automatique seront supprimés.",
            ["msg.uninstalled"] = "{0} a été désinstallé.",
            ["msg.errorTitle"] = "{0} — erreur",

            ["shortcut.description"] = "Ferme Copilot, l'application Xbox et la fenêtre de connexion Microsoft",

            ["log.installed"] = "Installé v{0} depuis {1}",
            ["log.autostart"] = "Démarrage automatique : {0}",
            ["log.shortcut"] = "Raccourci : {0}",
            ["log.uninstallEntry"] = "Entrée de désinstallation : {0}",
            ["log.error"] = "Erreur : {0}",
            ["log.closed"] = "Fermé {0} (règle « {1} »)",
            ["log.updateDownloaded"] = "Mise à jour vers v{0} téléchargée, installation...",
            ["log.started"] = "Démarrage v{0}",
            ["log.language"] = "Langue : {0}",
            ["log.updateCheck"] = "Recherche de mise à jour : {0}",
            ["log.update"] = "Mise à jour : {0}",
            ["log.quit"] = "Quitter (démarrage automatique retiré)",
            ["log.settingsRead"] = "Lecture des réglages impossible : {0}",
            ["log.settingsWrite"] = "Enregistrement des réglages impossible : {0}",

            ["menu.wu"] = "Windows Update…",
            ["menu.wuBlocked"] = "Windows Update (bloqué)…",

            ["wu.window"] = "DesertEagle : Windows Update",
            ["wu.checking"] = "Vérification…",
            ["wu.checkingDetail"] = "Services, réglages, tâches, fichiers, réseau.",
            ["wu.head.good"] = "Windows peut se mettre à jour",
            ["wu.head.blocked"] = "Les mises à jour sont bloquées",
            ["wu.head.partial"] = "Windows Update est entravé",
            ["wu.head.failed"] = "Changement impossible",
            ["wu.head.incomplete"] = "Changement incomplet",
            ["wu.sub.incomplete"] = "Éléments qui ont résisté : {0}. Le détail est dans le journal.",
            ["wu.sub.good"] = "Rien ne s'y oppose.",
            ["wu.sub.warning"] = "Rien ne bloque, points à vérifier : {0}.",
            ["wu.sub.unknown"] = "Aucun blocage trouvé, mais {0} éléments demandent les droits administrateur.",
            ["wu.sub.blocked"] = "Plus aucune mise à jour, sécurité comprise.",
            ["wu.sub.partial"] = "Éléments bloqués : {0}.",
            ["wu.sub.reboot"] = "Redémarrer le PC pour terminer.",
            ["wu.restoreAll"] = "Tout rétablir",
            ["wu.blockAll"] = "Tout bloquer",
            ["wu.restore"] = "Rétablir",
            ["wu.block"] = "Bloquer",
            ["wu.elevate"] = "Continuer en administrateur",
            ["wu.refresh"] = "Vérifier à nouveau",
            ["wu.log"] = "Ouvrir le journal",
            ["wu.working.on"] = "Rétablissement…",
            ["wu.working.off"] = "Blocage…",
            ["wu.workingDetail"] = "Jusqu'à deux minutes.",
            ["wu.askBlock"] = "Windows ne recevra plus aucune mise à jour, même de sécurité.\n\nLe Microsoft Store et les applis qui passent par Windows Update ne pourront plus rien installer ni mettre à jour.\n\nTout peut être rétabli ici. Bloquer les mises à jour ?",
            ["wu.askUninstall"] = "Windows Update est bloqué, et le restera une fois {0} supprimé.\n\nLe rétablir d'abord ?",
            ["wu.restoreFailed"] = "Windows Update n'a pas pu être rétabli, {0} n'a donc pas été désinstallé. Le détail est dans le journal.",
            ["wu.failed"] = "Le changement a été interrompu (code {0}). Le détail est dans le journal.",
            ["wu.timeout"] = "Toujours en cours après 5 minutes.",

            ["wu.section.services"] = "Services de mise à jour",
            ["wu.section.settings"] = "Réglages et tâches",
            ["wu.section.access"] = "Fichiers et réseau",
            ["wu.section.shared"] = "Services partagés avec le reste de Windows (jamais bloqués ici)",
            ["wu.section.conditions"] = "Conditions",

            ["wu.svc.wuauserv"] = "Windows Update",
            ["wu.svc.UsoSvc"] = "Orchestrateur des mises à jour",
            ["wu.svc.WaaSMedicSvc"] = "Réparateur de Windows Update",
            ["wu.svc.uhssvc"] = "Microsoft Update Health",
            ["wu.svc.BITS"] = "Transfert en arrière-plan (BITS)",
            ["wu.svc.DoSvc"] = "Optimisation de la distribution",
            ["wu.svc.CryptSvc"] = "Services de chiffrement",
            ["wu.svc.TrustedInstaller"] = "Programme d'installation des modules Windows",
            ["wu.svc.msiserver"] = "Windows Installer",
            ["wu.service.running"] = "En marche",
            ["wu.service.demand"] = "Prêt, démarre à la demande",
            ["wu.service.auto"] = "Prêt, démarre avec Windows",
            ["wu.service.disabled"] = "Désactivé",
            ["wu.service.command"] = "Commande de démarrage modifiée : {0}",
            ["wu.service.dll"] = "Fichier du service modifié : {0}",
            ["wu.service.account"] = "Compte de démarrage modifié : {0}",
            ["wu.service.missing"] = "Absent de Windows, réparation de Windows nécessaire",
            ["wu.file.renamed"] = "Fichier {0} renommé",
            ["wu.file.missing"] = "Fichier {0} absent, à réparer avec sfc /scannow",
            ["wu.locked"] = "Verrouillé",
            ["wu.unknown"] = "Vérification impossible, voir le journal",
            ["wu.needAdmin"] = "Visible seulement en administrateur",

            ["wu.policies"] = "Stratégies de Windows",
            ["wu.policies.ok"] = "Aucun réglage bloquant",
            ["wu.grouppolicy"] = "Éditeur de stratégie de groupe",
            ["wu.grouppolicy.ok"] = "Aucun réglage bloquant",
            ["wu.n.settings"] = "Réglages bloquants : {0}",
            ["wu.pause"] = "Mise en pause",
            ["wu.pause.ok"] = "Pas de pause",
            ["wu.until"] = "En pause jusqu'au {0}",
            ["wu.tasks"] = "Tâches planifiées",
            ["wu.tasks.ok"] = "Actives",
            ["wu.n.disabled"] = "Désactivées : {0}",
            ["wu.folder"] = "Dossier des téléchargements",
            ["wu.folder.ok"] = "Accessible",
            ["wu.folder.file"] = "Remplacé par un fichier",
            ["wu.programs"] = "Programmes de mise à jour",
            ["wu.programs.ok"] = "Autorisés à démarrer",
            ["wu.programs.stopped"] = "Empêchés de démarrer : {0}",
            ["wu.hosts"] = "Fichier hosts",
            ["wu.hosts.ok"] = "Aucune adresse de Microsoft bloquée",
            ["wu.n.hosts"] = "Adresses de Microsoft bloquées : {0}",
            ["wu.firewall"] = "Pare-feu Windows",
            ["wu.firewall.ok"] = "Aucune règle bloquante",
            ["wu.server"] = "Serveur de mise à jour de Microsoft",
            ["wu.server.ok"] = "Répond",
            ["wu.server.silent"] = "Ne répond pas, vérifier la connexion Internet",
            ["wu.server.diverted"] = "Adresse détournée par le fichier hosts ou un DNS filtrant",
            ["wu.disk"] = "Espace disque libre",
            ["wu.disk.free"] = "{0} Go",
            ["wu.disk.low"] = "{0} Go, les grosses mises à jour en demandent au moins {1}",
            ["wu.reboot"] = "Redémarrage en attente",
            ["wu.reboot.ok"] = "Aucun",
            ["wu.reboot.needed"] = "Redémarrer le PC avant les prochaines mises à jour",

            ["log.wu.restore"] = "Windows Update, rétablissement : {0}",
            ["log.wu.block"] = "Windows Update, blocage : {0}",
            ["log.wu.all"] = "tout",
            ["log.wu.stepFailed"] = "Échec, {0} : {1}",
            ["log.wu.policyFile"] = "Stratégie de groupe : {0} réglages retirés, copie dans {1}",
            ["log.wu.hosts"] = "Fichier hosts : {0} lignes mises en commentaire",
            ["log.wu.resisted"] = "A résisté, {0} : {1}",
            ["log.wu.firewall"] = "Règle de pare-feu désactivée : {0}",
            ["log.wu.folder"] = "Dossier recréé : {0}",
            ["log.wu.unlocked"] = "Verrou retiré : {0}",
            ["log.wu.lockRefused"] = "Verrou refusé par Windows : {0}",
            ["log.wu.started"] = "Service démarré : {0}",
            ["log.wu.stopped"] = "Service arrêté : {0}",
            ["log.wu.stopLater"] = "{0} s'arrêtera au redémarrage : {1}",
            ["log.wu.removed"] = "Retiré : {0}, valait {1}",
            ["log.wu.changed"] = "Modifié : {0}, {1} -> {2}",
            ["log.wu.file"] = "Fichier remis : {0} -> {1}",
            ["log.wu.taskOn"] = "Tâche activée : {0}",
            ["log.wu.taskOff"] = "Tâche désactivée : {0}",
        };
    }
}
