# Publier DesertEagle sur winget

Une fois le paquet accepté dans le dépôt officiel, tout le monde peut faire :

```powershell
winget install BinaryRulez.DesertEagle
winget upgrade BinaryRulez.DesertEagle
winget uninstall BinaryRulez.DesertEagle
```

## Première publication (une seule fois, à la main)

1. Publiez une première Release (Actions → Release → Run workflow, version `1.0.0`).
2. Installez l'outil officiel de Microsoft : `winget install Microsoft.WingetCreate`.
3. Lancez l'assistant, qui lit l'exe, calcule le SHA256 et pose les questions :

   ```powershell
   wingetcreate new https://github.com/BinaryRulez/DesertEagle/releases/download/v1.0.0/DesertEagle.exe
   ```

   Les fichiers de ce dossier servent de référence pour les réponses : type `exe`,
   portée `user`, option silencieuse `--silent`, `ProductCode` = `DesertEagle`.
4. Acceptez la soumission : `wingetcreate` ouvre une pull request sur
   [microsoft/winget-pkgs](https://github.com/microsoft/winget-pkgs). Des contrôles
   automatiques (dont une analyse antivirus) puis un relecteur la valident, en général en quelques jours.

## Versions suivantes (automatique)

Le job `winget` de `.github/workflows/release.yml` soumet chaque nouvelle Release à winget,
**à condition** d'ajouter un secret `WINGET_TOKEN` au dépôt
(Settings → Secrets and variables → Actions) : un jeton GitHub « classic » avec la
portée `public_repo`. Sans ce secret, le workflow ne fait rien.

## Remarque

L'exe n'étant pas signé, la validation winget peut être plus lente, et SmartScreen
continuera d'afficher un avertissement au premier lancement tant que l'exe n'a pas
acquis de « réputation ».
