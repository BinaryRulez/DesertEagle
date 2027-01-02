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

            ["menu.startup"] = "Windows startup…",
            ["balloon.cameBack"] = "Turned back on by itself",
            ["balloon.cameBackText"] = "{0}. You had turned it off. Click here to see it.",
            ["startup.title"] = "{0} – Windows startup",
            ["startup.view.Essential"] = "Essentials",
            ["startup.view.New"] = "What's new",
            ["startup.view.Off"] = "Turned off",
            ["startup.view.All"] = "Everything",
            ["startup.viewTip.Essential"] = "What starts by itself and is not part of Windows",
            ["startup.viewTip.New"] = "Added or turned back on since your last visit",
            ["startup.viewTip.Off"] = "What you turned off, to turn it back on",
            ["startup.viewTip.All"] = "The whole list, nothing hidden",
            ["startup.search"] = "Search",
            ["startup.show"] = "Show:",
            ["startup.kind.Program"] = "Programs",
            ["startup.kind.Store"] = "Store apps",
            ["startup.kind.Task"] = "Scheduled tasks",
            ["startup.kind.Service"] = "Services",
            ["startup.one.Program"] = "Program",
            ["startup.one.Store"] = "Store app",
            ["startup.one.Task"] = "Scheduled task",
            ["startup.one.Service"] = "Service",
            ["startup.level.Normal"] = "Normal",
            ["startup.level.Sensitive"] = "Sensitive",
            ["startup.level.Locked"] = "Locked",
            ["startup.level1.Normal"] = "Normal",
            ["startup.level1.Sensitive"] = "Sensitive",
            ["startup.level1.Locked"] = "Locked",
            ["startup.levelTip.Normal"] = "Can be turned off safely for Windows",
            ["startup.levelTip.Sensitive"] = "Windows components: turned off after a warning",
            ["startup.levelTip.Locked"] = "Visible, but cannot be turned off here",
            ["startup.withWindows"] = "Only what starts with Windows",
            ["startup.any"] = "All",
            ["startup.publisher"] = "Publisher:",
            ["startup.publisher.microsoft"] = "Microsoft",
            ["startup.publisher.others"] = "Others",
            ["startup.state"] = "State:",
            ["startup.state.on"] = "On",
            ["startup.state.off"] = "Off",
            ["startup.check"] = "To check:",
            ["startup.check.none"] = "No filter",
            ["startup.check.publisher"] = "Unknown publisher",
            ["startup.check.missing"] = "Missing file",
            ["startup.column.on"] = "On",
            ["startup.column.name"] = "Name",
            ["startup.column.kind"] = "Type",
            ["startup.column.publisher"] = "Publisher",
            ["startup.column.when"] = "Starts",
            ["startup.column.level"] = "Sensitivity",
            ["startup.column.mark"] = "Note",
            ["startup.on"] = "On",
            ["startup.off"] = "Off",
            ["startup.unknown"] = "Unknown",
            ["startup.mark.none"] = "",
            ["startup.mark.new"] = "New",
            ["startup.mark.back"] = "Turned back on",
            ["startup.mark.missing"] = "Missing file",
            ["startup.when.logon"] = "At sign-in",
            ["startup.when.session"] = "When you unlock or return",
            ["startup.when.boot"] = "With Windows",
            ["startup.when.delayed"] = "With Windows (delayed)",
            ["startup.when.demand"] = "On demand",
            ["startup.when.planned"] = "Scheduled",
            ["startup.when.never"] = "Never",
            ["startup.lock.vital"] = "Windows could stop working properly without it",
            ["startup.lock.policy"] = "Set by a policy of this computer",
            ["startup.lock.account"] = "Setup step that runs once per account, then after each new version",
            ["startup.lock.once"] = "Runs once at the next start, then goes away",
            ["startup.count"] = "{0} shown out of {1}",
            ["startup.reading"] = "Reading the list…",
            ["startup.notRead"] = "Could not be read: {0}. See the log.",
            ["startup.firstVisit"] = "First visit: from now on, what gets added will show up under What's new.",
            ["startup.command"] = "Command:",
            ["startup.location"] = "Location:",
            ["startup.refresh"] = "Refresh",
            ["startup.openFolder"] = "Open file location",
            ["startup.cutAgain"] = "Turn off again what comes back by itself",
            ["startup.cutAgainTip"] = "Done once after each sign-in. What needs administrator rights is done when this window opens.",
            ["startup.partial"] = "Partial list: without administrator rights, Windows hides some tasks and refuses some changes.",
            ["startup.allow"] = "Show everything",
            ["startup.locked"] = "{0} is locked. {1}.",
            ["startup.yes"] = "Turn off",
            ["startup.no"] = "Cancel",
            ["startup.sensitiveTitle"] = "Windows component",
            ["startup.sensitiveAsk"] = "{0} is part of Windows.\n\nA Windows feature may stop working. You can turn it back on here at any time.\n\nTurn it off?",
            ["startup.refused"] = "Windows refuses to change {0}, even for an administrator.",
            ["startup.needsAdmin"] = "{0}: administrator rights are needed. Click Show everything above.",
            ["startup.notApplied"] = "Windows did not keep the change.",
            ["startup.nowOn"] = "{0} is on. It will start with Windows next time.",
            ["startup.nowOff"] = "{0} is off. It will not start by itself next time.",
            ["log.startupOn"] = "Startup: turned on {0} ({1})",
            ["log.startupOff"] = "Startup: turned off {0} ({1})",
            ["log.startupCutAgain"] = "Startup: turned off again {0}",

            ["menu.autoCheck"] = "Check for updates automatically",
            ["menu.projectPage"] = "Project page",
            ["menu.language"] = "Language",
            ["menu.languageAuto"] = "System default ({0})",
            ["menu.openLog"] = "Open log",
            ["menu.uninstall"] = "Uninstall…",
            ["menu.quit"] = "Quit",

            ["balloon.installed"] = "Version {0} installed and running. Click the icon to see what starts with Windows, right-click it for settings.",

            ["msg.uninstallAsk"] = "Uninstall {0}?\n\nThe app, its settings and its startup entry will be removed. What you turned off in Windows startup stays off.",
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
        };

        static readonly Dictionary<string, string> French = new Dictionary<string, string>
        {
            ["rule.msa"] = "Fermer la fenêtre de connexion Microsoft au démarrage",
            ["rule.copilot"] = "Fermer Copilot",
            ["rule.xbox"] = "Fermer l'application Xbox",

            ["menu.startup"] = "Démarrage de Windows…",
            ["balloon.cameBack"] = "Réactivé tout seul",
            ["balloon.cameBackText"] = "{0}. Vous l'aviez désactivé. Cliquez ici pour le voir.",
            ["startup.title"] = "{0} – Démarrage de Windows",
            ["startup.view.Essential"] = "L'essentiel",
            ["startup.view.New"] = "Nouveautés",
            ["startup.view.Off"] = "Désactivés",
            ["startup.view.All"] = "Tout",
            ["startup.viewTip.Essential"] = "Ce qui démarre tout seul et n'est pas un composant de Windows",
            ["startup.viewTip.New"] = "Ajouté ou réactivé depuis votre dernière visite",
            ["startup.viewTip.Off"] = "Ce que vous avez coupé, pour le remettre",
            ["startup.viewTip.All"] = "La liste complète, sans rien de caché",
            ["startup.search"] = "Rechercher",
            ["startup.show"] = "Afficher :",
            ["startup.kind.Program"] = "Programmes",
            ["startup.kind.Store"] = "Applis du Store",
            ["startup.kind.Task"] = "Tâches planifiées",
            ["startup.kind.Service"] = "Services",
            ["startup.one.Program"] = "Programme",
            ["startup.one.Store"] = "Appli du Store",
            ["startup.one.Task"] = "Tâche planifiée",
            ["startup.one.Service"] = "Service",
            ["startup.level.Normal"] = "Normaux",
            ["startup.level.Sensitive"] = "Sensibles",
            ["startup.level.Locked"] = "Verrouillés",
            ["startup.level1.Normal"] = "Normal",
            ["startup.level1.Sensitive"] = "Sensible",
            ["startup.level1.Locked"] = "Verrouillé",
            ["startup.levelTip.Normal"] = "Peuvent être coupés sans risque pour Windows",
            ["startup.levelTip.Sensitive"] = "Composants de Windows : coupés après un avertissement",
            ["startup.levelTip.Locked"] = "Visibles, mais impossibles à couper ici",
            ["startup.withWindows"] = "Seulement ce qui se lance avec Windows",
            ["startup.any"] = "Tous",
            ["startup.publisher"] = "Éditeur :",
            ["startup.publisher.microsoft"] = "Microsoft",
            ["startup.publisher.others"] = "Autres",
            ["startup.state"] = "État :",
            ["startup.state.on"] = "Activés",
            ["startup.state.off"] = "Désactivés",
            ["startup.check"] = "À vérifier :",
            ["startup.check.none"] = "Pas de filtre",
            ["startup.check.publisher"] = "Éditeur inconnu",
            ["startup.check.missing"] = "Fichier introuvable",
            ["startup.column.on"] = "Actif",
            ["startup.column.name"] = "Nom",
            ["startup.column.kind"] = "Type",
            ["startup.column.publisher"] = "Éditeur",
            ["startup.column.when"] = "Se lance",
            ["startup.column.level"] = "Sensibilité",
            ["startup.column.mark"] = "Repère",
            ["startup.on"] = "Actif",
            ["startup.off"] = "Coupé",
            ["startup.unknown"] = "Inconnu",
            ["startup.mark.none"] = "",
            ["startup.mark.new"] = "Nouveau",
            ["startup.mark.back"] = "Réactivé",
            ["startup.mark.missing"] = "Fichier introuvable",
            ["startup.when.logon"] = "À l'ouverture de session",
            ["startup.when.session"] = "Au déverrouillage",
            ["startup.when.boot"] = "Au démarrage de Windows",
            ["startup.when.delayed"] = "Au démarrage (différé)",
            ["startup.when.demand"] = "À la demande",
            ["startup.when.planned"] = "À une heure ou un évènement",
            ["startup.when.never"] = "Jamais",
            ["startup.lock.vital"] = "Windows pourrait ne plus fonctionner sans lui",
            ["startup.lock.policy"] = "Imposé par une stratégie de cet ordinateur",
            ["startup.lock.account"] = "Étape d'installation lancée une fois par compte, puis à chaque nouvelle version",
            ["startup.lock.once"] = "Se lance une seule fois au prochain démarrage, puis disparaît",
            ["startup.count"] = "{0} affichés sur {1}",
            ["startup.reading"] = "Lecture de la liste…",
            ["startup.notRead"] = "Lecture impossible : {0}. Voir le journal.",
            ["startup.firstVisit"] = "Première visite : à partir de maintenant, ce qui s'ajoutera apparaîtra dans Nouveautés.",
            ["startup.command"] = "Commande :",
            ["startup.location"] = "Emplacement :",
            ["startup.refresh"] = "Actualiser",
            ["startup.openFolder"] = "Ouvrir l'emplacement du fichier",
            ["startup.cutAgain"] = "Recouper ce qui se réactive tout seul",
            ["startup.cutAgainTip"] = "Fait une fois après chaque ouverture de session. Ce qui demande les droits administrateur est fait à l'ouverture de cette fenêtre.",
            ["startup.partial"] = "Liste partielle : sans les droits administrateur, Windows cache des tâches et refuse certains changements.",
            ["startup.allow"] = "Tout afficher",
            ["startup.locked"] = "{0} est verrouillé. {1}.",
            ["startup.yes"] = "Désactiver",
            ["startup.no"] = "Annuler",
            ["startup.sensitiveTitle"] = "Composant de Windows",
            ["startup.sensitiveAsk"] = "{0} fait partie de Windows.\n\nUne fonction de Windows pourrait ne plus marcher. Vous pourrez le remettre ici à tout moment.\n\nLe désactiver ?",
            ["startup.refused"] = "Windows refuse de modifier {0}, même pour un administrateur.",
            ["startup.needsAdmin"] = "{0} : il faut les droits administrateur. Cliquez sur Tout afficher, en haut.",
            ["startup.notApplied"] = "Windows n'a pas gardé le changement.",
            ["startup.nowOn"] = "{0} est réactivé. Il se lancera de nouveau au prochain démarrage.",
            ["startup.nowOff"] = "{0} est désactivé. Il ne se lancera plus tout seul au prochain démarrage.",
            ["log.startupOn"] = "Démarrage : réactivé {0} ({1})",
            ["log.startupOff"] = "Démarrage : désactivé {0} ({1})",
            ["log.startupCutAgain"] = "Démarrage : recoupé {0}",

            ["menu.autoCheck"] = "Rechercher les mises à jour automatiquement",
            ["menu.projectPage"] = "Page du projet",
            ["menu.language"] = "Langue",
            ["menu.languageAuto"] = "Langue du système ({0})",
            ["menu.openLog"] = "Ouvrir le journal",
            ["menu.uninstall"] = "Désinstaller…",
            ["menu.quit"] = "Quitter",

            ["balloon.installed"] = "Version {0} installée et active. Clic sur l'icône : ce qui démarre avec Windows. Clic droit : réglages.",

            ["msg.uninstallAsk"] = "Désinstaller {0} ?\n\nL'outil, ses réglages et son lancement automatique seront supprimés. Ce que vous avez coupé au démarrage de Windows restera coupé.",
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
        };
    }
}
