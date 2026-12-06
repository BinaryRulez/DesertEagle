# DesertEagle

Petit utilitaire Windows qui vit dans la zone de notification et ferme automatiquement :

- la fenêtre **« Terminons la configuration de votre appareil » / connexion au compte Microsoft** qui s'ouvre au démarrage de Windows ou d'une session ;
- **Copilot** (l'appli Copilot de Windows et Microsoft 365 Copilot) ;
- l'**application Xbox**.

Chaque comportement s'active ou se désactive par un clic droit sur l'icône. L'outil se relance à chaque ouverture de session, jusqu'à ce que vous choisissiez **Quitter**.

Aucun droit administrateur n'est nécessaire : tout s'installe dans votre profil utilisateur.

## Installation

**Le plus simple :** téléchargez `DesertEagle.exe` depuis la [dernière Release](https://github.com/BinaryRulez/DesertEagle/releases/latest) et double-cliquez dessus. Il s'installe tout seul, puis l'icône apparaît près de l'horloge.

> L'exe n'est pas signé : Windows SmartScreen peut afficher « Windows a protégé votre ordinateur ». Cliquez sur **Informations complémentaires**, puis **Exécuter quand même**.

**En une commande** (PowerShell). La même commande sert aussi à mettre à jour :

```powershell
irm https://raw.githubusercontent.com/BinaryRulez/DesertEagle/main/install.ps1 | iex
```

## Utilisation

Clic droit (ou clic gauche) sur l'icône :

| Entrée | Effet |
|---|---|
| Fermer la fenêtre de connexion Microsoft au démarrage | Agit pendant les 3 minutes qui suivent l'ouverture d'une session, pour ne jamais bloquer une connexion que vous lancez vous-même plus tard. |
| Fermer Copilot | Ferme Copilot et Microsoft 365 Copilot dès qu'ils s'ouvrent. |
| Fermer l'application Xbox | Ferme l'appli Xbox (les services de jeu ne sont pas touchés). |
| Mises à jour | Recherche manuelle ou automatique (une fois par jour) d'une nouvelle version. |
| Ouvrir le journal | Liste de tout ce qui a été fermé. |
| Désinstaller… | Supprime complètement l'outil. |
| Quitter | Ferme l'outil **et** retire son lancement automatique. Pour le relancer : menu Démarrer → DesertEagle. |

Les réglages sont enregistrés dans `%APPDATA%\DesertEagle\settings.ini`. On peut y changer la durée de surveillance après connexion (`SignInWatchSeconds`, 180 par défaut).

## Désinstallation

Au choix :

- clic droit sur l'icône → **Désinstaller…** ;
- Paramètres → Applications → Applications installées → DesertEagle ;
- en PowerShell :

  ```powershell
  & ([scriptblock]::Create((irm https://raw.githubusercontent.com/BinaryRulez/DesertEagle/main/install.ps1))) -Uninstall
  ```

## Comment ça marche

Toutes les 1,5 seconde, l'outil parcourt les processus de votre session. Il ferme ceux dont le **paquet Microsoft Store** (ou le nom de processus) correspond à une règle active. Les règles sont définies dans [`src/Rules.cs`](src/Rules.cs). Identifier les applis par leur paquet évite de fermer par erreur un programme qui porterait le même nom, comme l'outil en ligne de commande GitHub Copilot.

L'exe s'installe lui-même : lancé hors de `%LOCALAPPDATA%\DesertEagle`, il s'y copie, crée le raccourci du menu Démarrer et l'entrée « Applications installées », puis relance la copie installée. Les mises à jour reposent sur le même mécanisme : la nouvelle version est téléchargée depuis la Release GitHub, puis lancée.

Options de ligne de commande : `--silent` (aucune fenêtre ni notification), `--uninstall`, `--portable` (lancer sans installer, pour le développement).

## Développement

Prérequis : le [SDK .NET](https://dotnet.microsoft.com/download) (8 ou plus récent). Le projet cible .NET Framework 4.8, déjà présent sur tous les Windows 10 et 11, ce qui donne un exe de quelques dizaines de Ko.

```powershell
dotnet build src/DesertEagle.csproj -c Release -o out
.\out\DesertEagle.exe --portable
```

| Fichier | Rôle |
|---|---|
| `src/Rules.cs` | **Ce qui est fermé.** Pour ajouter une appli, c'est ici. |
| `src/Scanner.cs` | Parcours des processus et fermeture |
| `src/TrayContext.cs` | Icône, menu, minuteries |
| `src/Installer.cs` | Auto-installation, démarrage automatique, désinstallation |
| `src/Updater.cs` | Mises à jour via les Releases GitHub |
| `src/Settings.cs` | Réglages et journal |
| `assets/make_icon.py` | Régénère `assets/DesertEagle.ico` (`python make_icon.py DesertEagle.ico apercu.png`, nécessite Pillow) |

### Trouver le paquet d'une appli à fermer

Ouvrez l'appli, puis lancez dans PowerShell :

```powershell
Get-Process | ? Path -like '*\WindowsApps\*' | select Name, @{n='Package';e={$_.Path.Split('\')[3]}} | sort Package -Unique
```

Ajoutez ensuite le début du nom du paquet (jusqu'au `_` inclus, par exemple `Microsoft.Copilot_`) à une règle de `src/Rules.cs`.

### Publier une version

Onglet **Actions** → **Release** → **Run workflow**, puis saisissez la version (par exemple `1.2.0`). Vous pouvez aussi pousser un tag :

```powershell
git tag v1.2.0
git push origin v1.2.0
```

GitHub Actions compile l'exe, l'estampille en version 1.2.0 et crée la Release (avec son tag) contenant `DesertEagle.exe`, `install.ps1` et `SHA256SUMS.txt`. Les installations existantes proposent la mise à jour dans les 24 heures. Pour une publication sur winget, voir [`winget/README.md`](winget/README.md).

## Licence

[MIT](LICENSE)
