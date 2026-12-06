# DesertEagle - installation / mise a jour / desinstallation en une commande.
#
#   Installer ou mettre a jour :
#     irm https://raw.githubusercontent.com/BinaryRulez/DesertEagle/main/install.ps1 | iex
#
#   Desinstaller :
#     & ([scriptblock]::Create((irm https://raw.githubusercontent.com/BinaryRulez/DesertEagle/main/install.ps1))) -Uninstall
#
# Le script telecharge DesertEagle.exe depuis la derniere Release GitHub et le lance :
# l'exe s'installe lui-meme dans %LOCALAPPDATA%\DesertEagle (aucun droit administrateur).
# (Fichier volontairement en ASCII pur pour Windows PowerShell 5.1.)

[CmdletBinding()]
param(
    [switch]$Uninstall
)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'   # accelere fortement Invoke-WebRequest sous PowerShell 5.1

$Repo    = 'BinaryRulez/DesertEagle'
$AppName = 'DesertEagle'
$Exe     = Join-Path $env:LOCALAPPDATA "$AppName\$AppName.exe"

try {
    if ($Uninstall) {
        if (-not (Test-Path $Exe)) { Write-Host "$AppName n'est pas installe."; return }
        # -Wait attendrait aussi les processus enfants : on attend seulement l'exe lui-meme
        $p = Start-Process -FilePath $Exe -ArgumentList '--uninstall', '--silent' -PassThru
        $p.WaitForExit()
        if ($p.ExitCode -ne 0) { throw "La desinstallation a echoue (code $($p.ExitCode))." }
        Write-Host "$AppName a ete desinstalle." -ForegroundColor Green
        return
    }

    [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12

    $url = "https://github.com/$Repo/releases/latest/download/$AppName.exe"
    $tmp = Join-Path ([IO.Path]::GetTempPath()) "$AppName-setup.exe"

    Write-Host "Telechargement de la derniere version de $AppName..."
    Invoke-WebRequest -Uri $url -OutFile $tmp -UseBasicParsing

    Write-Host "Installation..."
    # Surtout pas -Wait : il attendrait aussi DesertEagle relance dans la zone de notification (qui ne se termine jamais)
    $p = Start-Process -FilePath $tmp -PassThru
    $p.WaitForExit()
    if ($p.ExitCode -ne 0) { throw "L'installation a echoue (code $($p.ExitCode)). Voir %APPDATA%\$AppName\log.txt" }
    Remove-Item $tmp -Force -ErrorAction SilentlyContinue

    $version = (Get-Item $Exe).VersionInfo.ProductVersion
    Write-Host "$AppName $version est installe et lance : l'icone est dans la zone de notification." -ForegroundColor Green
}
catch {
    Write-Host "ERREUR : $($_.Exception.Message)" -ForegroundColor Red
}
