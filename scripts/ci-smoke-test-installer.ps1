$ErrorActionPreference = 'Stop'

$repoRoot = $env:GITHUB_WORKSPACE
if ([string]::IsNullOrWhiteSpace($repoRoot)) { $repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path }
$msi = Join-Path $repoRoot 'src/CompanyGuard.Installer/COMPANY-GUARD-Setup.msi'
if (-not (Test-Path $msi)) { throw "MSI introuvable: $msi" }

$installLog = Join-Path $env:RUNNER_TEMP 'company-guard-install.log'
$uninstallLog = Join-Path $env:RUNNER_TEMP 'company-guard-uninstall.log'
$quotedMsi = '"' + $msi + '"'
$installArgs = @('/i', $quotedMsi, '/qn', '/norestart', '/l*v', ('"' + $installLog + '"'))
$install = Start-Process -FilePath 'msiexec.exe' -ArgumentList $installArgs -Wait -PassThru
if ($install.ExitCode -notin @(0, 3010)) {
    Select-String -Path $installLog -Pattern "Action start|Action ended|Error|Return value 3|1602|cancel|ServiceInstall|StartServices|InstallServices|Access is denied|CustomAction" -Context 1,2 -ErrorAction SilentlyContinue
    Get-Content $installLog -Tail 40 -ErrorAction SilentlyContinue
    throw "Installation MSI échouée (code $($install.ExitCode))."
}

try {
    $service = Get-Service -Name 'CompanyGuardService' -ErrorAction Stop
    try {
        Start-Service -Name 'CompanyGuardService' -ErrorAction Stop
    }
    catch {
        sc.exe queryex CompanyGuardService
        sc.exe qsidtype CompanyGuardService
        sc.exe showsid CompanyGuardService
        $startupLog = Join-Path $env:ProgramData 'CompanyGuard/logs/service-startup.log'
        if (Test-Path $startupLog) { Get-Content $startupLog -Tail 100 }
        $dataRoot = Join-Path $env:ProgramData 'CompanyGuard'
        if (Test-Path $dataRoot) { icacls $dataRoot }
        Get-WinEvent -FilterHashtable @{ LogName = 'System'; ProviderName = 'Service Control Manager'; StartTime = (Get-Date).AddMinutes(-5) } -MaxEvents 20 -ErrorAction SilentlyContinue |
            Select-Object TimeCreated, Id, LevelDisplayName, Message | Format-List
        Get-WinEvent -FilterHashtable @{ LogName = 'Application'; StartTime = (Get-Date).AddMinutes(-5) } -MaxEvents 20 -ErrorAction SilentlyContinue |
            Where-Object { $_.ProviderName -match 'CompanyGuard|\.NET Runtime|Application Error' } |
            Select-Object TimeCreated, ProviderName, Id, Message | Format-List
        throw
    }
    $deadline = (Get-Date).AddSeconds(30)
    while ($service.Status -ne 'Running' -and (Get-Date) -lt $deadline) {
        Start-Sleep -Seconds 1
        $service.Refresh()
    }
    if ($service.Status -ne 'Running') {
        throw "Le service CompanyGuardService ne démarre pas (état: $($service.Status))."
    }

    $programFiles = [Environment]::GetFolderPath('ProgramFiles')
    $desktopExe = Join-Path $programFiles 'COMPANY GUARD/Desktop/CompanyGuard.Desktop.exe'
    $serviceExe = Join-Path $programFiles 'COMPANY GUARD/Service/CompanyGuard.Service.exe'
    if (-not (Test-Path $desktopExe)) { throw "Application desktop absente: $desktopExe" }
    if (-not (Test-Path $serviceExe)) { throw "Exécutable service absent: $serviceExe" }

    $dataRoot = Join-Path $env:ProgramData 'CompanyGuard'
    if (-not (Test-Path $dataRoot)) { throw "Dossier de données absent: $dataRoot" }
}
finally {
    $uninstallArgs = @('/x', $quotedMsi, '/qn', '/norestart', '/l*v', ('"' + $uninstallLog + '"'))
    $uninstall = Start-Process -FilePath 'msiexec.exe' -ArgumentList $uninstallArgs -Wait -PassThru
    if ($uninstall.ExitCode -notin @(0, 3010)) {
        Get-Content $uninstallLog -Tail 100 -ErrorAction SilentlyContinue
        throw "Désinstallation MSI échouée (code $($uninstall.ExitCode))."
    }
}

if (Get-Service -Name 'CompanyGuardService' -ErrorAction SilentlyContinue) {
    throw 'Le service CompanyGuardService existe encore après désinstallation.'
}
if (-not (Test-Path (Join-Path $env:ProgramData 'CompanyGuard'))) {
    throw 'Les données persistantes ont été supprimées pendant la désinstallation.'
}

Write-Host 'MSI install/uninstall smoke test passed; service lifecycle verified and ProgramData preserved.'
