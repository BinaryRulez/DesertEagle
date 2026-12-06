# DesertEagle - install / update / uninstall in one command.
#
#   Install or update:
#     irm https://raw.githubusercontent.com/BinaryRulez/DesertEagle/main/install.ps1 | iex
#
#   Uninstall:
#     & ([scriptblock]::Create((irm https://raw.githubusercontent.com/BinaryRulez/DesertEagle/main/install.ps1))) -Uninstall
#
# The script downloads DesertEagle.exe from the latest GitHub release and runs it:
# the exe installs itself into %LOCALAPPDATA%\DesertEagle (no administrator rights needed).
# (This file is deliberately pure ASCII for Windows PowerShell 5.1.)

[CmdletBinding()]
param(
    [switch]$Uninstall
)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'   # accelere fortement Invoke-WebRequest sous PowerShell 5.1

$Repo    = 'BinaryRulez/DesertEagle'
$AppName = 'DesertEagle'
$Exe     = Join-Path $env:LOCALAPPDATA "$AppName\$AppName.exe"

# Messages in the Windows display language (English or French)
$IsFrench = (Get-UICulture).TwoLetterISOLanguageName -eq 'fr'
function Msg([string]$en, [string]$fr) { if ($IsFrench) { $fr } else { $en } }

try {
    if ($Uninstall) {
        if (-not (Test-Path $Exe)) { Write-Host (Msg "$AppName is not installed." "$AppName n'est pas installe."); return }
        # -Wait attendrait aussi les processus enfants : on attend seulement l'exe lui-meme
        $p = Start-Process -FilePath $Exe -ArgumentList '--uninstall', '--silent' -PassThru
        $p.WaitForExit()
        if ($p.ExitCode -ne 0) { throw (Msg "Uninstall failed (code $($p.ExitCode))." "La desinstallation a echoue (code $($p.ExitCode)).") }
        Write-Host (Msg "$AppName has been uninstalled." "$AppName a ete desinstalle.") -ForegroundColor Green
        return
    }

    [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12

    $url = "https://github.com/$Repo/releases/latest/download/$AppName.exe"
    $tmp = Join-Path ([IO.Path]::GetTempPath()) "$AppName-setup.exe"

    Write-Host (Msg "Downloading the latest version of $AppName..." "Telechargement de la derniere version de $AppName...")
    Invoke-WebRequest -Uri $url -OutFile $tmp -UseBasicParsing

    Write-Host (Msg "Installing..." "Installation...")
    # Surtout pas -Wait : il attendrait aussi DesertEagle relance dans la zone de notification (qui ne se termine jamais)
    $p = Start-Process -FilePath $tmp -PassThru
    $p.WaitForExit()
    if ($p.ExitCode -ne 0) { throw (Msg "Install failed (code $($p.ExitCode)). See %APPDATA%\$AppName\log.txt" "L'installation a echoue (code $($p.ExitCode)). Voir %APPDATA%\$AppName\log.txt") }
    Remove-Item $tmp -Force -ErrorAction SilentlyContinue

    $version = (Get-Item $Exe).VersionInfo.ProductVersion
    Write-Host (Msg "$AppName $version is installed and running: look for its icon in the notification area." "$AppName $version est installe et lance : l'icone est dans la zone de notification.") -ForegroundColor Green
}
catch {
    Write-Host ((Msg "ERROR: " "ERREUR : ") + $_.Exception.Message) -ForegroundColor Red
}
