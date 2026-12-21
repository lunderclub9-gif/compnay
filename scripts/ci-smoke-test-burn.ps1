$ErrorActionPreference = 'Stop'

$repoRoot = $env:GITHUB_WORKSPACE
if ([string]::IsNullOrWhiteSpace($repoRoot)) { $repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path }
$bundle = Join-Path $repoRoot 'src/CompanyGuard.Installer/COMPANY-GUARD-Setup.exe'
if (-not (Test-Path $bundle)) { throw "Burn bundle introuvable: $bundle" }

$logInstall = Join-Path $env:RUNNER_TEMP 'company-guard-burn-install.log'
$logUpgrade = Join-Path $env:RUNNER_TEMP 'company-guard-burn-upgrade.log'
$logRemove = Join-Path $env:RUNNER_TEMP 'company-guard-burn-uninstall.log'
$dataRoot = Join-Path $env:ProgramData 'CompanyGuard'
$marker = Join-Path $dataRoot 'burn-smoke-test-preserved.txt'

function Invoke-Burn {
    param([string[]]$Arguments, [string]$LogPath, [string]$Operation)
    $cliArgs = @($Arguments + @('/norestart', '/log', $LogPath))
    $p = Start-Process -FilePath $bundle -ArgumentList $cliArgs -Wait -PassThru
    if ($p.ExitCode -notin @(0, 3010)) {
        Get-Content $LogPath -Tail 100 -ErrorAction SilentlyContinue
        throw "Burn $Operation failed with exit code $($p.ExitCode)."
    }
    Write-Host "Burn $Operation completed (exit $($p.ExitCode))."
}

try {
    Invoke-Burn -Arguments @('/install','/quiet') -LogPath $logInstall -Operation 'install'
    $service = Get-Service -Name 'CompanyGuardService' -ErrorAction Stop
    if ($service.Status -ne 'Running') {
        Start-Service -Name 'CompanyGuardService' -ErrorAction Stop
    }
    $service.WaitForStatus('Running', [TimeSpan]::FromSeconds(30))

    $rootAcl = Get-Acl -LiteralPath $dataRoot
    if (-not $rootAcl.AreAccessRulesProtected) { throw 'Data root ACL must stay protected by the installer.' }

    $programFiles = [Environment]::GetFolderPath('ProgramFiles')
    $desktopExe = Join-Path $programFiles 'COMPANY GUARD/Desktop/CompanyGuard.Desktop.exe'
    if (-not (Test-Path $desktopExe)) { throw "Installed desktop executable missing: $desktopExe" }

    $health = Invoke-RestMethod -Uri 'https://localhost:7443/api/v1/health' -SkipCertificateCheck -TimeoutSec 15
    if ($health.Status -ne 'ok') { throw 'Service health endpoint did not return ok.' }

    if (-not (Test-Path $dataRoot)) { throw "Persistent data directory missing: $dataRoot" }
    Set-Content -Path $marker -Value 'preserve across Burn uninstall' -Encoding ascii

    # A second install invocation validates Burn maintenance/upgrade handling without changing user data.
    Invoke-Burn -Arguments @('/install','/quiet') -LogPath $logUpgrade -Operation 'maintenance'
    $service.Refresh()
    if ($service.Status -ne 'Running') {
        $service.WaitForStatus('Running', [TimeSpan]::FromSeconds(30))
    }
    $healthAfterUpgrade = Invoke-RestMethod -Uri 'https://localhost:7443/api/v1/health' -SkipCertificateCheck -TimeoutSec 15
    if ($healthAfterUpgrade.Status -ne 'ok') { throw 'Service health endpoint did not return ok after maintenance install.' }
    if (-not (Test-Path $marker)) { throw 'Persistent CompanyGuard data was removed during maintenance install.' }

    Invoke-Burn -Arguments @('/uninstall','/quiet') -LogPath $logRemove -Operation 'uninstall'
}
finally {
    Get-Process -Name 'CompanyGuard.Desktop' -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
}

if (Get-Service -Name 'CompanyGuardService' -ErrorAction SilentlyContinue) {
    throw 'CompanyGuardService remains after Burn uninstall.'
}
if (-not (Test-Path $marker)) {
    throw 'Persistent CompanyGuard data was removed during Burn uninstall.'
}
Write-Host 'Burn install, second install/maintenance, service health, and uninstall/data-preservation checks passed.'
