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

    # Do not post-process the Burn bundle with mt.exe after WiX links it.
    # Burn appends its package container to the PE image; rewriting resources after linking
    # can discard the appended container and leave only the small bootstrapper stub.
    # The bundle is validated by extracting its embedded MSI in the CI workflow.

}
finally {
    Pop-Location
}

if (-not (Test-Path (Join-Path $PSScriptRoot 'COMPANY-GUARD-Setup.msi'))) { throw 'MSI manquant.' }
if (-not (Test-Path (Join-Path $PSScriptRoot 'COMPANY-GUARD-Setup.exe'))) { throw 'EXE manquant.' }

Write-Host '4/4 Terminé. Le paquet n''est PAS signé.'
Write-Host 'La signature avec la clé hors ligne du propriétaire reste une étape manuelle.'
