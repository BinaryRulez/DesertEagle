# DesertEagle

A small Windows utility that lives in the system tray and automatically closes:

- the **"Let's finish setting up your device" / Microsoft account sign-in** window that pops up when Windows starts or a session opens;
- **Copilot** (the Windows Copilot app and Microsoft 365 Copilot);
- the **Xbox app**.

Looking for the Windows Update window of versions 1.3? It moved to [MAJ 3 Clics](https://github.com/BinaryRulez/MAJ-3-Clics) 3.5.0, which also undoes any block set by DesertEagle.

Each behavior can be switched on or off by right-clicking the tray icon. DesertEagle starts again with every Windows session until you choose **Quit**.

No administrator rights needed: everything is installed in your user profile.

The interface is available in **English** and **French**. It follows the Windows display language by default, and you can change it from the tray menu (**Language**).

## Install

**Easiest:** download `DesertEagle.exe` from the [latest release](https://github.com/BinaryRulez/DesertEagle/releases/latest) and double-click it. It installs itself, and the icon shows up next to the clock.

> The executable is not code-signed, so Windows SmartScreen may show "Windows protected your PC". Click **More info**, then **Run anyway**.

**One command** (PowerShell). The same command also updates an existing install:

```powershell
irm https://raw.githubusercontent.com/BinaryRulez/DesertEagle/main/install.ps1 | iex
```

## Usage

Right-click (or left-click) the tray icon:

| Menu entry | What it does |
|---|---|
| Close the Microsoft sign-in window at startup | Active during the first 3 minutes after a session opens, so a sign-in you start yourself later is never blocked. |
| Close Copilot | Closes Copilot and Microsoft 365 Copilot as soon as they open. |
| Close the Xbox app | Closes the Xbox app (gaming services are left alone). |
| Updates | Check for a new version manually or automatically (once a day). Click the notification to install it, or later *Install update x.y.z* in the menu. |
| Language | Follow the system language, or force English or French. |
| Open log | Shows everything that was closed. |
| Uninstall… | Removes DesertEagle completely. |
| Quit | Exits **and** removes DesertEagle from startup. To start it again: Start menu → DesertEagle. |

Settings are stored in `%APPDATA%\DesertEagle\settings.ini`. You can change how long the sign-in window is watched after logon there (`SignInWatchSeconds`, 180 by default).

## Uninstall

Any of these:

- right-click the tray icon → **Uninstall…**;
- Settings → Apps → Installed apps → DesertEagle;
- in PowerShell:

  ```powershell
  & ([scriptblock]::Create((irm https://raw.githubusercontent.com/BinaryRulez/DesertEagle/main/install.ps1))) -Uninstall
  ```

## How it works

Every 1.5 seconds, DesertEagle scans the processes in your session. It closes those whose **Microsoft Store package** (or process name) matches an enabled rule. Rules are defined in [`src/Rules.cs`](src/Rules.cs). Matching apps by package avoids closing an unrelated program that happens to share a name, such as the GitHub Copilot command-line tool.

The executable installs itself: when run from anywhere other than `%LOCALAPPDATA%\DesertEagle`, it copies itself there, creates the Start menu shortcut and the "Installed apps" entry, then starts the installed copy. Updates use the same mechanism: the new version is downloaded from the GitHub release and launched.

Command-line options: `--silent` (no windows or notifications), `--uninstall`, `--portable` (run without installing, for development).

## Development

Requires the [.NET SDK](https://dotnet.microsoft.com/download) (8 or later). The project targets .NET Framework 4.8, which ships with every Windows 10 and 11 install, so the executable is only a few dozen KB.

```powershell
dotnet build src/DesertEagle.csproj -c Release -o out
.\out\DesertEagle.exe --portable
```

| File | Purpose |
|---|---|
| `src/Rules.cs` | **What gets closed.** Add new apps here. |
| `src/Scanner.cs` | Process scan and termination |
| `src/TrayContext.cs` | Tray icon, menu, timers |
| `src/Installer.cs` | Self-install, startup registration, uninstall |
| `src/Updater.cs` | Updates from GitHub releases |
| `src/Settings.cs` | Settings and log |
| `src/Strings.cs` | Interface text in each language. To add a language, add a dictionary here. |
| `assets/make_icon.py` | Regenerates `assets/DesertEagle.ico` (`python make_icon.py DesertEagle.ico preview.png`, requires Pillow) |

### Finding the package of an app to close

Open the app, then run in PowerShell:

```powershell
Get-Process | ? Path -like '*\WindowsApps\*' | select Name, @{n='Package';e={$_.Path.Split('\')[3]}} | sort Package -Unique
```

Then add the beginning of the package name (up to and including the `_`, e.g. `Microsoft.Copilot_`) to a rule in `src/Rules.cs`.

### Publishing a release

Go to **Actions** → **Release** → **Run workflow** and enter the version (e.g. `1.2.0`). Pushing a tag works too:

```powershell
git tag v1.2.0
git push origin v1.2.0
```

GitHub Actions builds the executable, stamps it with version 1.2.0 and creates the release (and its tag) with `DesertEagle.exe`, `install.ps1` and `SHA256SUMS.txt`. Existing installs offer the update within 24 hours. To publish on winget, see [`winget/README.md`](winget/README.md).

## License

[MIT](LICENSE)
