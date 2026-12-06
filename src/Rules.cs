namespace DesertEagle
{
    /// <summary>
    /// Une règle = un interrupteur dans le menu + la liste de ce qu'il ferme.
    /// Pour fermer une nouvelle appli, ajoutez une règle ici (ou complétez une liste existante).
    /// </summary>
    sealed class Rule
    {
        /// <summary>Identifiant stable, utilisé dans settings.ini (ne pas renommer).</summary>
        public string Id;
        /// <summary>Libellé du menu : clé « rule.&lt;Id&gt; » dans Strings.cs.</summary>
        public string Label => L.T("rule." + Id);
        /// <summary>Débuts de noms de paquets (applis Store / MSIX), ex. "Microsoft.Copilot_".</summary>
        public string[] Packages = new string[0];
        /// <summary>Noms exacts de processus (sans .exe) pour les programmes non empaquetés.</summary>
        public string[] ProcessNames = new string[0];
        /// <summary>Si vrai, la règle n'agit que juste après l'ouverture de session.</summary>
        public bool OnlyAfterSignIn;
        /// <summary>Valeur par défaut de l'interrupteur.</summary>
        public bool DefaultEnabled = true;
    }

    static class Rules
    {
        public static readonly Rule[] All =
        {
            new Rule
            {
                Id = "msa",
                OnlyAfterSignIn = true,
                // « Terminons la configuration de votre appareil » + fenêtre de connexion au compte Microsoft
                Packages = new[] { "Microsoft.Windows.CloudExperienceHost_", "Microsoft.AccountsControl_" },
                ProcessNames = new[] { "UserOOBEBroker" },
            },
            new Rule
            {
                Id = "copilot",
                Packages = new[]
                {
                    "Microsoft.Copilot_",                      // appli Copilot de Windows
                    "Microsoft.Windows.Ai.Copilot.Provider_",  // ancien volet Copilot de Windows 11
                    "Microsoft.MicrosoftOfficeHub_",           // Microsoft 365 Copilot (ex-appli « Office »)
                },
            },
            new Rule
            {
                Id = "xbox",
                Packages = new[] { "Microsoft.GamingApp_", "Microsoft.XboxApp_" },
            },
        };
    }
}
