$ErrorActionPreference = 'Stop'

$serviceSid = 'S-1-5-80-2885596171-112276044-3251639568-3277530701-2095853045'
$forbiddenSids = @('S-1-1-0', 'S-1-5-11', 'S-1-5-32-545')

function Get-AclSids {
    param([string]$Path)
    $acl = Get-Acl -LiteralPath $Path
    $sids = @($acl.Access | ForEach-Object {
        try { $_.IdentityReference.Translate([System.Security.Principal.SecurityIdentifier]).Value }
        catch { $_.IdentityReference.Value }
    })
    return [pscustomobject]@{ Acl = $acl; Sids = $sids }
}

$repoRoot = $env:GITHUB_WORKSPACE
if ([string]::IsNullOrWhiteSpace($repoRoot)) { $repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path }
$msi = Join-Path $repoRoot 'src/CompanyGuard.Installer/COMPANY-GUARD-Setup.msi'
if (-not (Test-Path $msi)) { throw "MSI introuvable: $msi" }

$installLog = Join-Path $env:RUNNER_TEMP 'company-guard-install.log'
$uninstallLog = Join-Path $env:RUNNER_TEMP 'company-guard-uninstall.log'
$quotedMsi = '"' + $msi + '"'
$desktopRoots = @(
    [Environment]::GetFolderPath('DesktopDirectory'),
    [Environment]::GetFolderPath('CommonDesktopDirectory')
) | Where-Object { -not [string]::IsNullOrWhiteSpace($_) } | Select-Object -Unique
$startMenuRoots = @(
    [Environment]::GetFolderPath('StartMenu'),
    [Environment]::GetFolderPath('CommonStartMenu')
) | Where-Object { -not [string]::IsNullOrWhiteSpace($_) } | Select-Object -Unique
$desktopShortcutCandidates = @($desktopRoots | ForEach-Object { Join-Path $_ 'COMPANY GUARD.lnk' })
$startMenuShortcutCandidates = @($startMenuRoots | ForEach-Object { Join-Path $_ 'Programs/COMPANY GUARD/COMPANY GUARD.lnk' })
$desktopProcessIdsBeforeLaunch = @(Get-Process -Name 'CompanyGuard.Desktop' -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Id)
$preservationMarker = Join-Path (Join-Path $env:ProgramData 'CompanyGuard') 'installer-smoke-test-preserved.txt'
$installArgs = @('/i', $quotedMsi, '/qn', '/norestart', '/l*v', ('"' + $installLog + '"'))
$install = Start-Process -FilePath 'msiexec.exe' -ArgumentList $installArgs -Wait -PassThru
if ($install.ExitCode -notin @(0, 3010)) {
    Select-String -Path $installLog -Pattern "Action start|Action ended|Error|Return value 3|1602|cancel|ServiceInstall|StartServices|InstallServices|Access is denied|CustomAction" -Context 1,2 -ErrorAction SilentlyContinue
    Get-Content $installLog -Tail 40 -ErrorAction SilentlyContinue
    throw "Installation MSI échouée (code $($install.ExitCode))."
}

try {
    $service = Get-Service -Name 'CompanyGuardService' -ErrorAction Stop
    $serviceConfiguration = Get-CimInstance Win32_Service -Filter "Name='CompanyGuardService'"
    if (-not $serviceConfiguration -or $serviceConfiguration.StartMode -ne 'Auto') {
        throw 'CompanyGuardService n''est pas configure pour demarrer automatiquement avec Windows.'
    }

    if ($serviceConfiguration.StartName -ne 'NT SERVICE\CompanyGuardService') {
        throw "Service must run as its virtual service account; actual account: $($serviceConfiguration.StartName)"
    }

    if ($service.Status -ne 'Running') {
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
    $health = Invoke-RestMethod -Uri 'https://localhost:7443/api/v1/health' -SkipCertificateCheck -TimeoutSec 10
    if ($health.Status -ne 'ok') { throw 'Le service local ne répond pas avec un état sain.' }

    # The installer owns and protects the data root; the service must leave that ACL unchanged.
    $checkedDataRoot = Join-Path $env:ProgramData 'CompanyGuard'
    $rootAcl = Get-AclSids $checkedDataRoot
    if (-not $rootAcl.Acl.AreAccessRulesProtected) { throw 'Data root ACL must stay protected.' }
    if ($rootAcl.Sids -notcontains $serviceSid) { throw 'Data root ACL must grant the virtual service SID.' }
    if ($rootAcl.Sids -notcontains 'S-1-5-18' -or $rootAcl.Sids -notcontains 'S-1-5-32-544') { throw 'Data root ACL must keep SYSTEM and Administrators access.' }
    foreach ($forbidden in $forbiddenSids) {
        if ($rootAcl.Sids -contains $forbidden) { throw "Data root ACL must not grant $forbidden." }
    }

    # Service-created subdirectories are hardened with stable SIDs and no broad-user access.
    foreach ($sub in @('db', 'config', 'logs', 'blobs', 'backups', 'backups-secondary', 'secrets', 'pki')) {
        $subPath = Join-Path $checkedDataRoot $sub
        if (-not (Test-Path -LiteralPath $subPath)) { throw "Service data directory missing: $subPath" }
        $entry = Get-AclSids $subPath
        if (-not $entry.Acl.AreAccessRulesProtected) { throw "ACL is not protected on $subPath." }
        if ($entry.Sids -notcontains $serviceSid) { throw "Service SID missing from ACL on $subPath." }
        if ($entry.Sids -notcontains 'S-1-5-18' -or $entry.Sids -notcontains 'S-1-5-32-544') { throw "SYSTEM/Administrators recovery access missing on $subPath." }
        foreach ($forbidden in $forbiddenSids) {
            if ($entry.Sids -contains $forbidden) { throw "Unauthorized SID $forbidden present on $subPath." }
        }
    }
    Write-Host 'Verified protected data root ACL and least-privilege service subdirectory ACLs.'

    # Recovery check: a stopped service must start again within the SCM timeout.
    Restart-Service -Name 'CompanyGuardService' -Force
    $service.WaitForStatus('Running', [TimeSpan]::FromSeconds(30))
    Write-Host 'Verified service restart within the 30 second SCM timeout.'

    $firewallRule = Get-NetFirewallRule -DisplayName 'COMPANY GUARD API (LAN)' -ErrorAction Stop
    $portFilter = $firewallRule | Get-NetFirewallPortFilter
    $addressFilter = $firewallRule | Get-NetFirewallAddressFilter
    if ($portFilter.Protocol -ne 'TCP' -or @($portFilter.LocalPort) -notcontains '7443') {
        throw 'Firewall rule does not allow TCP 7443.'
    }
    if (@($addressFilter.RemoteAddress) -notcontains 'LocalSubnet') {
        throw 'Firewall rule must be restricted to the local subnet.'
    }
    Write-Host 'Verified service identity and local-subnet firewall scope for TCP 7443.'

    $arpEntry = Get-ItemProperty 'HKLM:\Software\Microsoft\Windows\CurrentVersion\Uninstall\*' -ErrorAction SilentlyContinue |
        Where-Object { $_.DisplayName -eq 'COMPANY GUARD' } |
        Select-Object -First 1
    if (-not $arpEntry) { throw 'COMPANY GUARD n''est pas enregistre dans les applications installees de Windows.' }

    $desktopShortcutPath = $desktopShortcutCandidates | Where-Object { Test-Path $_ } | Select-Object -First 1
    if (-not $desktopShortcutPath) { throw 'Raccourci COMPANY GUARD absent du Bureau.' }
    $startMenuShortcutPath = $startMenuShortcutCandidates | Where-Object { Test-Path $_ } | Select-Object -First 1
    if (-not $startMenuShortcutPath) { throw 'Raccourci COMPANY GUARD absent du menu Démarrer.' }

    $shell = New-Object -ComObject WScript.Shell
    foreach ($shortcutPath in @($desktopShortcutPath, $startMenuShortcutPath)) {
        $shortcut = $shell.CreateShortcut($shortcutPath)
        if ([IO.Path]::GetFullPath($shortcut.TargetPath) -ne [IO.Path]::GetFullPath($desktopExe)) {
            throw "Le raccourci ne cible pas l’application WPF installée: $shortcutPath"
        }
        if ([string]::IsNullOrWhiteSpace($shortcut.IconLocation)) {
            throw "L’icône officielle n’est pas configurée sur le raccourci: $shortcutPath"
        }
    }

    $dataRoot = Join-Path $env:ProgramData 'CompanyGuard'
    if (-not (Test-Path $dataRoot)) { throw "Dossier de données absent: $dataRoot" }
    Set-Content -Path $preservationMarker -Value 'preserve across uninstall' -Encoding ascii

    Write-Host 'Launching the installed WPF application through its desktop shortcut.'
    Start-Process -FilePath $desktopShortcutPath -ErrorAction Stop | Out-Null
    $launchDeadline = (Get-Date).AddSeconds(30)
    $desktopProcess = $null
    do {
        $desktopProcess = Get-Process -Name 'CompanyGuard.Desktop' -ErrorAction SilentlyContinue |
            Where-Object { $_.Id -notin $desktopProcessIdsBeforeLaunch } |
            Select-Object -First 1
        if ($desktopProcess) { $desktopProcess.Refresh() }
        if (-not $desktopProcess -or $desktopProcess.MainWindowHandle -eq 0 -or
            $desktopProcess.MainWindowTitle -ne 'COMPANY GUARD') {
            Start-Sleep -Seconds 1
        }
    } while ((-not $desktopProcess -or $desktopProcess.MainWindowHandle -eq 0 -or
        $desktopProcess.MainWindowTitle -ne 'COMPANY GUARD') -and (Get-Date) -lt $launchDeadline)

    if (-not $desktopProcess -or $desktopProcess.MainWindowHandle -eq 0 -or
        $desktopProcess.MainWindowTitle -ne 'COMPANY GUARD') {
        throw 'L''interface WPF ne s''est pas ouverte via le raccourci du Bureau.'
    }
    Write-Host "Verified WPF window '$($desktopProcess.MainWindowTitle)' launched from $desktopShortcutPath."
}
finally {
    Get-Process -Name 'CompanyGuard.Desktop' -ErrorAction SilentlyContinue |
        Where-Object { $_.Id -notin $desktopProcessIdsBeforeLaunch } |
        Stop-Process -Force -ErrorAction SilentlyContinue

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
if (Get-ItemProperty 'HKLM:\Software\Microsoft\Windows\CurrentVersion\Uninstall\*' -ErrorAction SilentlyContinue |
    Where-Object { $_.DisplayName -eq 'COMPANY GUARD' }) {
    throw 'COMPANY GUARD est toujours enregistrée dans les applications installées après désinstallation.'
}
if (-not (Test-Path $preservationMarker)) {
    throw 'Les données persistantes ont été supprimées pendant la désinstallation.'
}
if (($desktopShortcutCandidates + $startMenuShortcutCandidates | Where-Object { Test-Path $_ }).Count -gt 0) {
    throw 'Un raccourci COMPANY GUARD subsiste après désinstallation.'
}

Write-Host 'MSI install/uninstall smoke test passed; automatic service startup, desktop and Start Menu shortcuts, direct WPF launch, and company data preservation verified.'
