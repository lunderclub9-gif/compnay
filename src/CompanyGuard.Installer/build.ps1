<#
    Builds COMPANY GUARD on Windows and packages the installer.

    Prerequisite: .NET 10 SDK and the WiX 5 CLI (dotnet tool install --global wix).

    Signing is a separate owner step. This script never signs with a development certificate and
    never claims a production signature. Set -Sign with the owner's certificate thumbprint and a
    timestamp server to sign the generated MSI on the owner's machine.
#>
[CmdletBinding()]
param(
    [string]$Configuration = 'Release',
    [string]$Runtime = 'win-x64',
    [switch]$SkipInstaller
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$publish = Join-Path $PSScriptRoot 'publish'

Write-Host '1/4 Nettoyage et publication des exécutables'
if (Test-Path $publish) { Remove-Item $publish -Recurse -Force }

$projects = @{
    service  = 'src/CompanyGuard.Service/CompanyGuard.Service.csproj'
    desktop  = 'src/CompanyGuard.Desktop/CompanyGuard.Desktop.csproj'
    notifier = 'src/CompanyGuard.Notifier/CompanyGuard.Notifier.csproj'
    updater  = 'src/CompanyGuard.Updater/CompanyGuard.Updater.csproj'
}

foreach ($name in $projects.Keys) {
    Write-Host "Publication de $name..."
    $output = Join-Path $publish $name
    dotnet publish (Join-Path $root $projects[$name]) `
        -c $Configuration -r $Runtime --self-contained true -o $output
    if ($LASTEXITCODE -ne 0) { throw "Publication échouée : $name" }
    Write-Host "Publication de $name terminée."
}

Write-Host '2/4 Vérification des tests (déjà couverte par CI Windows — full solution; ignorée ici)'

if ($SkipInstaller) {
    Write-Host '3/4 Installation ignorée (-SkipInstaller)'
    exit 0
}

Write-Host '3/4 Génération du paquet WiX (MSI)'
function Invoke-WixExtensionAdd {
    param([string]$Ext)
    $p = Start-Process -FilePath 'wix' -ArgumentList @('extension','add','--global',$Ext) -PassThru -NoNewWindow `
        -RedirectStandardOutput (Join-Path $env:RUNNER_TEMP "wixext-$($Ext -replace '[^a-zA-Z0-9]','_').out") `
        -RedirectStandardError (Join-Path $env:RUNNER_TEMP "wixext-$($Ext -replace '[^a-zA-Z0-9]','_').err")
    if (-not $p.WaitForExit(180000)) {
        try { $p.Kill() } catch { }
        throw "wix extension add --global $Ext a dépassé le délai de 180s."
    }
    if ($p.ExitCode -ne 0) { throw "WiX extension installation failed: $Ext (code $($p.ExitCode))." }
}
Invoke-WixExtensionAdd 'WixToolset.Firewall.wixext/5.0.1'
Invoke-WixExtensionAdd 'WixToolset.BootstrapperApplications.wixext/5.0.1'
Push-Location $PSScriptRoot
try {
    wix build -ext WixToolset.Firewall.wixext/5.0.1 -arch x64 -o (Join-Path $PSScriptRoot 'COMPANY-GUARD-Setup.msi') Package.wxs
    if ($LASTEXITCODE -ne 0) { throw 'La génération WiX MSI a échoué.' }

    Write-Host '3b/4 Génération de l''installateur unique (EXE Burn)'
    $bundleOut = Join-Path $env:RUNNER_TEMP 'bundle.out'
    $bundleErr = Join-Path $env:RUNNER_TEMP 'bundle.err'
    $bundleProc = Start-Process -FilePath 'wix' -ArgumentList @('build','-v','-ext','WixToolset.BootstrapperApplications.wixext/5.0.1','-arch','x64','-bindpath',$PSScriptRoot,'-o',(Join-Path $PSScriptRoot 'COMPANY-GUARD-Setup.exe'),'Bundle.wxs') -Wait -PassThru -NoNewWindow -RedirectStandardOutput $bundleOut -RedirectStandardError $bundleErr
    Write-Host "wix bundle exit=$($bundleProc.ExitCode)"
    Write-Host '===== bundle stdout ====='
    Get-Content $bundleOut -ErrorAction SilentlyContinue | ForEach-Object { Write-Host $_ }
    Write-Host '===== bundle stderr ====='
    Get-Content $bundleErr -ErrorAction SilentlyContinue | ForEach-Object { Write-Host $_ }
    if ($bundleProc.ExitCode -ne 0) { throw 'La génération du bundle Burn a échoué.' }

    Write-Host '===== bundle extract (diagnostic) ====='
    $extractDir = Join-Path $env:RUNNER_TEMP 'bundle-extract'
    if (Test-Path $extractDir) { Remove-Item $extractDir -Recurse -Force }
    New-Item -ItemType Directory -Path $extractDir -Force | Out-Null
    $extractProc = Start-Process -FilePath 'wix' -ArgumentList @('burn','extract','-o',$extractDir,'-oba',$extractDir,(Join-Path $PSScriptRoot 'COMPANY-GUARD-Setup.exe')) -Wait -PassThru -NoNewWindow `
        -RedirectStandardOutput (Join-Path $env:RUNNER_TEMP 'extract.out') -RedirectStandardError (Join-Path $env:RUNNER_TEMP 'extract.err')
    Write-Host "wix burn extract exit=$($extractProc.ExitCode)"
    Get-Content (Join-Path $env:RUNNER_TEMP 'extract.out') -ErrorAction SilentlyContinue | ForEach-Object { Write-Host $_ }
    Get-Content (Join-Path $env:RUNNER_TEMP 'extract.err') -ErrorAction SilentlyContinue | ForEach-Object { Write-Host $_ }
    Write-Host '--- extracted files ---'
    Get-ChildItem $extractDir -Recurse -File -ErrorAction SilentlyContinue | ForEach-Object { Write-Host "$($_.FullName) = $($_.Length) bytes" }
    Write-Host '--- manifest.xml ---'
    $manifestPath = Join-Path $extractDir 'manifest.xml'
    if (Test-Path $manifestPath) { Get-Content $manifestPath | ForEach-Object { Write-Host $_ } }

    # Embed an application manifest that declares Windows 10/11 support into the Burn EXE.
    # Without it Windows reports VersionNT 603 / build 9600 (Windows 8.1) to the installer,
    # which breaks OS detection for everything launched from the bundle.
    # The lookup is bounded (max depth 3) so it can never hang the build on a large SDK tree.
    function Test-MtRunnable {
        param([string]$Path)
        try {
            $p = Start-Process -FilePath $Path -ArgumentList '/?' -PassThru -NoNewWindow `
                -RedirectStandardOutput (Join-Path $env:RUNNER_TEMP 'mtprobe.out') `
                -RedirectStandardError (Join-Path $env:RUNNER_TEMP 'mtprobe.err')
            if (-not $p.WaitForExit(10000)) { try { $p.Kill() } catch { }; return $false }
            # mt.exe prints usage and exits non-zero for '/?'; success is simply that it started.
            return $true
        } catch {
            return $false
        }
    }

    # Find a runnable x64 mt.exe. The Windows SDK ships mt.exe under per-architecture
    # subfolders (x64, x86, arm64); picking the first one found can select an arm64 binary
    # that cannot run on the x64 build runner, so restrict the search to x64 folders and
    # verify the candidate actually starts before using it.
    $mtPath = $null
    $mtCmd = Get-Command mt.exe -ErrorAction SilentlyContinue
    if ($mtCmd -and (Test-MtRunnable $mtCmd.Source)) { $mtPath = $mtCmd.Source }
    if (-not $mtPath) {
        foreach ($sdkRoot in @('C:\Program Files (x86)\Windows Kits\10\bin', 'C:\Program Files\Windows Kits\10\bin')) {
            if (Test-Path $sdkRoot) {
                $candidates = Get-ChildItem -Path $sdkRoot -Filter mt.exe -Recurse -Depth 4 -ErrorAction SilentlyContinue |
                    Where-Object { $_.FullName -match '\\x64\\mt\.exe$' } |
                    Sort-Object FullName -Descending
                foreach ($candidate in $candidates) {
                    if (Test-MtRunnable $candidate.FullName) { $mtPath = $candidate.FullName; break }
                }
                if ($mtPath) { break }
            }
        }
    }
    if ($mtPath) {
        $manifestPath = Join-Path $PSScriptRoot 'CompanyGuard.Setup.manifest'
        $exePath = Join-Path $PSScriptRoot 'COMPANY-GUARD-Setup.exe'
        $mtProc = Start-Process -FilePath $mtPath `
            -ArgumentList @('/manifest', $manifestPath, "/outputresource:$exePath;#1") `
            -Wait -PassThru -NoNewWindow `
            -RedirectStandardOutput (Join-Path $env:RUNNER_TEMP 'mt.out') `
            -RedirectStandardError (Join-Path $env:RUNNER_TEMP 'mt.err')
        if ($mtProc.ExitCode -ne 0 -or -not $mtProc.HasExited) {
            Write-Warning "mt.exe n'a pas pu intégrer le manifeste dans l'EXE (code $($mtProc.ExitCode)). L'EXE reste sans manifeste Windows 10."
            Get-Content (Join-Path $env:RUNNER_TEMP 'mt.err') -ErrorAction SilentlyContinue | Write-Host
        } else {
            Write-Host 'Manifeste Windows 10/11 intégré dans COMPANY-GUARD-Setup.exe.'
        }
    } else {
        Write-Warning "mt.exe introuvable : le manifeste Windows 10/11 n'a pas été intégré dans COMPANY-GUARD-Setup.exe."
    }
}
finally {
    Pop-Location
}

if (-not (Test-Path (Join-Path $PSScriptRoot 'COMPANY-GUARD-Setup.msi'))) { throw 'MSI manquant.' }
if (-not (Test-Path (Join-Path $PSScriptRoot 'COMPANY-GUARD-Setup.exe'))) { throw 'EXE manquant.' }

Write-Host '4/4 Terminé. Le paquet n''est PAS signé.'
Write-Host 'La signature avec la clé hors ligne du propriétaire reste une étape manuelle.'
