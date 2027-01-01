# Blocks Windows Update in the ways found on real PCs, then lets DesertEagle repair everything.
# For throwaway machines only: it needs administrator rights and really changes Windows. ASCII only.
param([Parameter(Mandatory)][string]$Exe)
$ErrorActionPreference = 'Stop'
$log = "$env:SystemRoot\Logs\DesertEagle\windows-update.log"
$services = 'HKLM:\SYSTEM\CurrentControlSet\Services'
$wu = 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate'
$hosts = "$env:SystemRoot\System32\drivers\etc\hosts"
$ifeo = 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Image File Execution Options\UsoClient.exe'
$medic = "$env:SystemRoot\System32\WaaSMedicSvc.dll"

function Assert($Condition, [string]$Text) { if (-not $Condition) { throw "FAILED: $Text" }; Write-Host "ok: $Text" }
function Invoke-App([string]$Arguments, [int[]]$Allowed = @(0)) {
    $info = New-Object Diagnostics.ProcessStartInfo $Exe, "$Arguments --lang en"
    $info.UseShellExecute = $false; $info.RedirectStandardOutput = $true
    $p = [Diagnostics.Process]::Start($info)
    $out = $p.StandardOutput.ReadToEnd(); $p.WaitForExit()
    if ($p.ExitCode -notin $Allowed) { Get-Content $log -Tail 40 -ErrorAction SilentlyContinue; Get-Content "$env:APPDATA\DesertEagle\log.txt" -Tail 20; throw "'$Arguments' returned $($p.ExitCode)" }
    $out
}
# id -> health
function Get-State {
    $out = Invoke-App '--windows-update-status' (0..50)
    Write-Host $out
    $state = @{}
    foreach ($line in $out -split "`r?`n") { if ($line -match '^(\w+)\s+(\w+)') { $state[$Matches[2]] = $Matches[1] } }
    $state
}
function Get-Blocked($State) { @($State.Keys | Where-Object { $State[$_] -eq 'Blocked' } | Sort-Object) }
function Set-WindowsUpdate([string]$State, [string]$Only) {
    $before = if (Test-Path $log) { @(Get-Content $log).Count } else { 0 }
    Invoke-App ("--windows-update-$State" + $(if ($Only) { " --only $Only" })) 0, 10 | Out-Null
    Get-Content $log -Encoding UTF8 | Select-Object -Skip $before | ForEach-Object { Write-Host "  | $_" }
}
function Test-Search {
    try { $r = (New-Object -ComObject Microsoft.Update.Session).CreateUpdateSearcher().Search("IsInstalled=0 and Type='Software'"); Write-Host "search: code $($r.ResultCode), $($r.Updates.Count) updates"; $r.ResultCode -in 2, 3 }
    catch { Write-Host "search: $($_.Exception.Message)"; $false }
}
function Get-Start([string]$Name) { (Get-ItemProperty "$services\$Name").Start }
# Draws the real window in French, and prints it in the job log.
function Show-Window([string]$Name) {
    $app = [Reflection.Assembly]::LoadFrom($Exe)
    $app.GetType('DesertEagle.L').GetMethod('Apply').Invoke($null, @('fr'))
    $type = $app.GetType('DesertEagle.WindowsUpdateWindow')
    $form = [Activator]::CreateInstance($type, $true)
    $flags = [Reflection.BindingFlags]'Instance, NonPublic'
    $form.Show()
    $limit = (Get-Date).AddSeconds(90)
    do { [Windows.Forms.Application]::DoEvents(); Start-Sleep -Milliseconds 50 } while ($type.GetField('busy', $flags).GetValue($form) -and (Get-Date) -lt $limit)
    $bitmap = New-Object Drawing.Bitmap $form.Width, $form.Height
    $form.DrawToBitmap($bitmap, (New-Object Drawing.Rectangle 0, 0, $form.Width, $form.Height))
    $stream = New-Object IO.MemoryStream
    $bitmap.Save($stream, [Drawing.Imaging.ImageFormat]::Png)
    Write-Host "PICTURE $Name $([Convert]::ToBase64String($stream.ToArray()))"
    $form.Close()
}
Add-Type -AssemblyName System.Windows.Forms, System.Drawing

Write-Host '--- as delivered'
Get-State | Out-Null
Set-WindowsUpdate on
Assert ((Get-Blocked (Get-State)).Count -eq 0) 'nothing reported on a healthy Windows'
Assert (Test-Search) 'Windows Update answers'

Write-Host '--- without administrator rights'
$password = 'Aa1!' + [Guid]::NewGuid().ToString('N')
$secure = ConvertTo-SecureString $password -AsPlainText -Force
New-LocalUser wutest -Password $secure | Out-Null
$public = "$env:PUBLIC\DesertEagle.exe"; $out = "$env:PUBLIC\state.txt"
Copy-Item $Exe $public
Start-Process $public '--windows-update-status --lang en' -Credential (New-Object Management.Automation.PSCredential 'wutest', $secure) -WorkingDirectory $env:PUBLIC -RedirectStandardOutput $out -Wait
$text = Get-Content $out -Raw; Write-Host $text
Assert ($text -match 'wuauserv') 'the state is readable by a plain user'
Assert ($text -notmatch '(?m)^Blocked') 'no false block for a plain user'

Write-Host '--- blocked by other tools'
Stop-Service UsoSvc, wuauserv -Force -ErrorAction SilentlyContinue
foreach ($n in 'wuauserv', 'UsoSvc', 'BITS') { sc.exe config $n start= disabled | Out-Null }
if (Test-Path "$services\WaaSMedicSvc") { Set-ItemProperty "$services\WaaSMedicSvc" Start 4 }
New-Item "$wu\AU" -Force | Out-Null
Set-ItemProperty "$wu\AU" NoAutoUpdate 1; Set-ItemProperty "$wu\AU" UseWUServer 1; Set-ItemProperty $wu WUServer 'http://localhost:8080'
$userPolicy = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Policies\Explorer'
New-Item $userPolicy -Force | Out-Null; Set-ItemProperty $userPolicy NoWindowsUpdate 1
New-Item $ifeo -Force | Out-Null; Set-ItemProperty $ifeo Debugger 'nothing.exe'
Add-Content $hosts "`r`n0.0.0.0 slscr.update.microsoft.com`r`n0.0.0.0 download.windowsupdate.com"
New-NetFirewallRule -DisplayName 'Block updates' -Direction Outbound -Action Block -Service wuauserv | Out-Null
Set-ItemProperty 'HKLM:\SOFTWARE\Microsoft\WindowsUpdate\UX\Settings' PauseUpdatesExpiryTime '2050-01-01T00:00:00Z'
Disable-ScheduledTask -TaskPath '\Microsoft\Windows\WindowsUpdate\' -TaskName 'Scheduled Start' | Out-Null
$folder = "$env:SystemRoot\SoftwareDistribution"
Stop-Service DoSvc, BITS -Force -ErrorAction SilentlyContinue
try { Rename-Item $folder SoftwareDistribution.test; Set-Content $folder 'x'; $fileInPlace = $true } catch { Write-Host "folder in use: $_"; $fileInPlace = $false }
$renamed = Test-Path $medic
if ($renamed) {
    takeown.exe /f $medic | Out-Null; icacls.exe $medic /grant '*S-1-5-32-544:F' | Out-Null
    Rename-Item $medic WaaSMedicSvc_BAK.dll
}
# As Windows Update Blocker does: SYSTEM may no longer touch the service.
$key = [Microsoft.Win32.Registry]::LocalMachine.OpenSubKey('SYSTEM\CurrentControlSet\Services\wuauserv', 'ReadWriteSubTree', 'ChangePermissions, ReadPermissions')
$acl = $key.GetAccessControl()
$acl.AddAccessRule((New-Object Security.AccessControl.RegistryAccessRule ((New-Object Security.Principal.SecurityIdentifier 'S-1-5-18'), 'FullControl', 'ContainerInherit', 'None', 'Deny')))
$key.SetAccessControl($acl); $key.Close()
# 'server' is not expected: Windows still resolved this address right after the hosts entry was added.
# As found on a real PC (1.3.0 failed there): nobody may write to the service keys any more, with no explicit denial.
Set-ItemProperty "$services\UsoSvc" ImagePath '%systemroot%\system32\svchost.exe -k nothing -p' -Type ExpandString
foreach ($n in 'UsoSvc', 'WaaSMedicSvc', 'DoSvc') {
    if (-not (Test-Path "$services\$n")) { continue }
    Set-ItemProperty "$services\$n" Start 4
    $key = [Microsoft.Win32.Registry]::LocalMachine.OpenSubKey("SYSTEM\CurrentControlSet\Services\$n", 'ReadWriteSubTree', 'ChangePermissions, ReadPermissions')
    $acl = New-Object Security.AccessControl.RegistrySecurity
    $acl.SetAccessRuleProtection($true, $false)
    foreach ($sid in 'S-1-5-18', 'S-1-5-32-544', 'S-1-5-32-545') { $acl.AddAccessRule((New-Object Security.AccessControl.RegistryAccessRule ((New-Object Security.Principal.SecurityIdentifier $sid), 'ReadKey', 'ContainerInherit', 'None', 'Allow'))) }
    $key.SetAccessControl($acl); $key.Close()
}
$blocked = Get-Blocked (Get-State)
$expected = @('BITS', 'firewall', 'hosts', 'pause', 'policies', 'programs', 'tasks', 'UsoSvc', 'wuauserv', 'DoSvc') + $(if ($renamed) { 'WaaSMedicSvc' }) + $(if ($fileInPlace) { 'folder' })
foreach ($id in $expected) { Assert ($id -in $blocked) "found: $id" }
Assert (-not (Test-Search)) 'Windows Update no longer answers'
Show-Window 'partial'

Set-WindowsUpdate on
Assert ((Get-Blocked (Get-State)).Count -eq 0) 'no block left'
Assert ((Get-Start wuauserv) -eq 3 -and (Get-Start UsoSvc) -eq 2 -and (Get-Start BITS) -eq 3) 'services back to their usual start'
Assert (-not (Get-ItemProperty "$wu\AU").NoAutoUpdate -and -not (Get-ItemProperty $wu).WUServer -and -not (Get-ItemProperty $userPolicy).NoWindowsUpdate) 'policies removed'
Assert (-not (Get-Content $hosts | Where-Object { $_ -match '^0\.0\.0\.0 .*(update|windowsupdate)' })) 'hosts file cleaned'
Assert ((Get-NetFirewallRule -DisplayName 'Block updates').Enabled -eq 'False') 'firewall rule off'
if ($fileInPlace) { Assert (Test-Path $folder -PathType Container) 'download folder back' }
if ($renamed) { Assert ((Test-Path $medic) -and (Get-Acl $medic).Owner -match 'TrustedInstaller') 'renamed file back, with its owner' }
Assert (Test-Search) 'Windows Update answers again'

Write-Host '--- one item only'
Set-WindowsUpdate off 'tasks'
Assert ((Get-Blocked (Get-State)) -join ',' -eq 'tasks') 'only the tasks are blocked'
Set-WindowsUpdate on 'tasks'
Assert ((Get-Blocked (Get-State)).Count -eq 0) 'and restored alone'

Write-Host '--- blocked by DesertEagle'
Set-WindowsUpdate off
$state = Get-State
foreach ($id in 'wuauserv', 'UsoSvc', 'policies', 'tasks') { Assert ($state[$id] -eq 'Blocked') "blocked: $id" }
foreach ($id in 'BITS', 'CryptSvc', 'TrustedInstaller', 'msiserver') { Assert ($state[$id] -eq 'Good') "left alone: $id" }
Assert ((Get-Service wuauserv).Status -eq 'Stopped') 'service stopped'
Assert (-not (Test-Search)) 'Windows Update no longer answers'
# Asking Windows Update as an administrator turns a merely disabled service on again.
Assert ((Get-Start wuauserv) -eq 4 -and (Get-Service wuauserv).Status -eq 'Stopped') 'still disabled after a program asked for updates'
Show-Window 'blocked'
Set-WindowsUpdate on
Assert ((Get-Blocked (Get-State)).Count -eq 0) 'no block left'
Assert (Test-Search) 'Windows Update answers again'
Assert (-not (Get-ScheduledTask 'DesertEagle - Windows Update' -ErrorAction SilentlyContinue)) 'temporary task removed'
Show-Window 'good'

Write-Host '--- update while the old exe is still running and cannot be closed'
$installed = "$env:LOCALAPPDATA\DesertEagle\DesertEagle.exe"
Start-Process $Exe '--silent' -Wait:$false; Start-Sleep 8
Get-Process DesertEagle | Stop-Process -Force; Start-Sleep 1
Add-Content $installed 'old' -Encoding ascii          # a different file, still valid
$other = Join-Path (Split-Path $installed) 'other.exe'
New-Item -ItemType HardLink -Path $other -Target $installed | Out-Null
$held = Start-Process $other '--portable' -PassThru; Start-Sleep 3
Start-Process $Exe '--silent'; Start-Sleep 12
Assert (-not $held.HasExited) 'the old exe is still running'
Assert ((Get-FileHash $installed).Hash -eq (Get-FileHash $Exe).Hash) 'the new version is installed anyway'
Get-Process DesertEagle, other -ErrorAction SilentlyContinue | Stop-Process -Force
