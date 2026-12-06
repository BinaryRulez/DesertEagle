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

            ["menu.updates"] = "Updates",
            ["menu.checkUpdate"] = "Check for updates",
            ["menu.autoCheck"] = "Check automatically",
            ["menu.projectPage"] = "Project page",
            ["menu.updatesUnavailable"] = "Not available (repository not configured)",
            ["menu.language"] = "Language",
            ["menu.languageAuto"] = "System default ({0})",
            ["menu.openLog"] = "Open log",
            ["menu.uninstall"] = "Uninstall…",
            ["menu.quit"] = "Quit",

            ["balloon.installed"] = "Version {0} installed and running. Right-click the icon for settings.",
            ["balloon.updateAvailable"] = "Version {0} is available. Click here to install it.",

            ["msg.upToDate"] = "You have the latest version ({0}).",
            ["msg.updateAsk"] = "Version {0} is available (you have {1}).\n\nInstall it now?",
            ["msg.updateCheckFailed"] = "Could not check for updates:\n{0}",
            ["msg.updateFailed"] = "The update failed:\n{0}",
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
        };

        static readonly Dictionary<string, string> French = new Dictionary<string, string>
        {
            ["rule.msa"] = "Fermer la fenêtre de connexion Microsoft au démarrage",
            ["rule.copilot"] = "Fermer Copilot",
            ["rule.xbox"] = "Fermer l'application Xbox",

            ["menu.updates"] = "Mises à jour",
            ["menu.checkUpdate"] = "Rechercher une mise à jour",
            ["menu.autoCheck"] = "Vérifier automatiquement",
            ["menu.projectPage"] = "Page du projet",
            ["menu.updatesUnavailable"] = "Non disponibles (dépôt non configuré)",
            ["menu.language"] = "Langue",
            ["menu.languageAuto"] = "Langue du système ({0})",
            ["menu.openLog"] = "Ouvrir le journal",
            ["menu.uninstall"] = "Désinstaller…",
            ["menu.quit"] = "Quitter",

            ["balloon.installed"] = "Version {0} installée et active. Clic droit sur l'icône pour les réglages.",
            ["balloon.updateAvailable"] = "Version {0} disponible. Cliquez ici pour l'installer.",

            ["msg.upToDate"] = "Vous avez la dernière version ({0}).",
            ["msg.updateAsk"] = "La version {0} est disponible (vous avez {1}).\n\nL'installer maintenant ?",
            ["msg.updateCheckFailed"] = "Impossible de vérifier les mises à jour :\n{0}",
            ["msg.updateFailed"] = "La mise à jour a échoué :\n{0}",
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
        };
    }
}
