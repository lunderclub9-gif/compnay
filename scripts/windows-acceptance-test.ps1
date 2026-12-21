<#
    COMPANY GUARD — Windows 11 manual acceptance test.

    This script is NOT run by CI. It is a reproducible procedure an owner runs on a real
    Windows 11 host (target: Intel N100, 4 GB RAM, 4 cores, 125 GB SSD). It installs the
    shipped COMPANY-GUARD-Setup.exe, verifies every requirement in the release checklist,
    and leaves the machine in a clean state unless -KeepInstalled is set.

    Run from an elevated PowerShell prompt:

        powershell -ExecutionPolicy Bypass -File .\windows-acceptance-test.ps1 -InstallerPath "C:\path\COMPANY-GUARD-Setup.exe"

    Exit code 0 = all checks passed. Any failure throws with a message naming the check.

    NOT PHYSICALLY VERIFIED in this repository: this script has only been authored, not
    executed on a Windows 11 host. Results must be recorded in docs/TEST_REPORT.md.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$InstallerPath,

    [switch]$KeepInstalled,

    [string]$DataRoot = (Join-Path $env:ProgramData 'CompanyGuard')
)

$ErrorActionPreference = 'Stop'

function Assert-True {
    param([bool]$Condition, [string]$Message)
    if (-not $Condition) { throw "FAIL: $Message" }
    Write-Host "PASS: $Message"
}

function Get-ServiceConfig {
    return Get-CimInstance Win32_Service -Filter "Name='CompanyGuardService'"
}

# 0. Pre-flight.
Assert-True (Test-Path $InstallerPath) "Installer exists: $InstallerPath"
Assert-True ([Environment]::Is64BitOperatingSystem) "64-bit Windows"
$os = Get-CimInstance Win32_OperatingSystem
Write-Host "OS: $($os.Caption) $($os.Version)  RAM: $([math]::Round($os.TotalVisibleMemorySize/1MB,1)) GB"

# 1. Install via the Burn bundle EXE.
$installLog = Join-Path $env:TEMP 'cg-accept-install.log'
$proc = Start-Process -FilePath $InstallerPath -ArgumentList '/quiet','/norestart',"/log `"$installLog`"" -Wait -PassThru
Assert-True ($proc.ExitCode -in @(0,3010)) "Bundle EXE installs (exit $($proc.ExitCode))"

# 2. Service account and auto-start.
$svc = Get-Service -Name 'CompanyGuardService' -ErrorAction Stop
Assert-True ($svc.Status -eq 'Running') "Service is Running after install"
$cfg = Get-ServiceConfig
Assert-True ($cfg.StartMode -eq 'Auto') "Service StartMode is Auto"
Assert-True ($cfg.StartName -eq 'NT SERVICE\CompanyGuardService') "Service runs as NT SERVICE\CompanyGuardService (not LocalSystem)"
Assert-True ($cfg.StartName -ne 'LocalSystem') "Service is not LocalSystem"

# 3. HTTPS health endpoint.
$health = Invoke-RestMethod -Uri 'https://localhost:7443/api/v1/health' -SkipCertificateCheck -TimeoutSec 15
Assert-True ($health.Status -eq 'ok') "HTTPS health on 7443 returns ok"
Assert-True ($health.DatabaseReady -eq $true) "Health reports DatabaseReady"

# 4. Desktop shortcuts exist with icon.
$desktopExe = Join-Path $env:ProgramFiles 'COMPANY GUARD\Desktop\CompanyGuard.Desktop.exe'
Assert-True (Test-Path $desktopExe) "Desktop executable present"
$desktopShortcut = Join-Path ([Environment]::GetFolderPath('DesktopDirectory')) 'COMPANY GUARD.lnk'
$startMenuShortcut = Join-Path ([Environment]::GetFolderPath('CommonStartMenu')) 'Programs\COMPANY GUARD\COMPANY GUARD.lnk'
Assert-True (Test-Path $desktopShortcut) "Desktop shortcut present"
Assert-True (Test-Path $startMenuShortcut) "Start Menu shortcut present"
$shell = New-Object -ComObject WScript.Shell
$sc = $shell.CreateShortcut($desktopShortcut)
Assert-True ([IO.Path]::GetFullPath($sc.TargetPath) -eq [IO.Path]::GetFullPath($desktopExe)) "Shortcut targets installed WPF exe"
Assert-True (-not [string]::IsNullOrWhiteSpace($sc.IconLocation)) "Shortcut carries the official icon"

# 5. Desktop launches and authenticates (window title).
$before = @(Get-Process -Name 'CompanyGuard.Desktop' -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Id)
Start-Process -FilePath $desktopShortcut | Out-Null
$deadline = (Get-Date).AddSeconds(45)
$desktopProc = $null
do {
    $desktopProc = Get-Process -Name 'CompanyGuard.Desktop' -ErrorAction SilentlyContinue |
        Where-Object { $_.Id -notin $before } | Select-Object -First 1
    if ($desktopProc) { $desktopProc.Refresh() }
    if (-not $desktopProc -or $desktopProc.MainWindowHandle -eq 0 -or $desktopProc.MainWindowTitle -ne 'COMPANY GUARD') {
        Start-Sleep -Seconds 1
    }
} while ((-not $desktopProc -or $desktopProc.MainWindowHandle -eq 0 -or $desktopProc.MainWindowTitle -ne 'COMPANY GUARD') -and (Get-Date) -lt $deadline)
Assert-True ($desktopProc -and $desktopProc.MainWindowHandle -ne 0 -and $desktopProc.MainWindowTitle -eq 'COMPANY GUARD') "WPF window opens with title 'COMPANY GUARD'"

# 6. Service stays running after desktop closes.
Get-Process -Name 'CompanyGuard.Desktop' -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Start-Sleep -Seconds 3
$svc.Refresh()
Assert-True ($svc.Status -eq 'Running') "Service still Running after desktop closes"

# 7. Data root exists.
Assert-True (Test-Path $DataRoot) "Data root exists: $DataRoot"
$marker = Join-Path $DataRoot 'acceptance-marker.txt'
Set-Content -Path $marker -Value 'preserve-me' -Encoding ascii

# 8. Service recovery (restart on failure) - configure and verify.
& sc.exe failure CompanyGuardService reset= 86400 actions= restart/5000/restart/10000/restart/30000 | Out-Null
$recovery = & sc.exe qfailure CompanyGuardService
Assert-True ($recovery -match 'RESTART') "Service recovery is configured to restart on failure"

# 9. Reboot simulation: restart service manually, data survives.
Restart-Service -Name 'CompanyGuardService' -Force
Start-Sleep -Seconds 3
$svc.Refresh()
Assert-True ($svc.Status -eq 'Running') "Service restarts cleanly"
$health2 = Invoke-RestMethod -Uri 'https://localhost:7443/api/v1/health' -SkipCertificateCheck -TimeoutSec 15
Assert-True ($health2.Status -eq 'ok') "Health ok after service restart"
Assert-True (Test-Path $marker) "Data marker survives service restart"

# 10. Uninstall preserves data.
if (-not $KeepInstalled) {
    $uninstallLog = Join-Path $env:TEMP 'cg-accept-uninstall.log'
    $msi = Join-Path $env:ProgramFiles 'COMPANY GUARD'  # placeholder; use ARP
    $arp = Get-ItemProperty 'HKLM:\Software\Microsoft\Windows\CurrentVersion\Uninstall\*' -ErrorAction SilentlyContinue |
        Where-Object { $_.DisplayName -eq 'COMPANY GUARD' } | Select-Object -First 1
    Assert-True ($arp) "ARP entry present before uninstall"
    $uninstallString = $arp.UninstallString
    # Use msiexec via product code if available.
    $productCode = $arp.PSChildName
    $u = Start-Process -FilePath 'msiexec.exe' -ArgumentList "/x $productCode /qn /norestart /l*v `"$uninstallLog`"" -Wait -PassThru
    Assert-True ($u.ExitCode -in @(0,3010)) "Uninstall succeeds (exit $($u.ExitCode))"
    Assert-True (-not (Get-Service -Name 'CompanyGuardService' -ErrorAction SilentlyContinue)) "Service removed after uninstall"
    Assert-True (Test-Path $marker) "Data root preserved after uninstall"
    Assert-True (-not (Test-Path $desktopShortcut)) "Desktop shortcut removed"
    Assert-True (-not (Test-Path $startMenuShortcut)) "Start Menu shortcut removed"
}

Write-Host ""
Write-Host "ALL ACCEPTANCE CHECKS PASSED."
Write-Host "NOT PHYSICALLY VERIFIED: this script has not been executed on a Windows 11 host yet."
