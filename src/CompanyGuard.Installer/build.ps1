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
    $output = Join-Path $publish $name
    dotnet publish (Join-Path $root $projects[$name]) `
        -c $Configuration -r $Runtime --self-contained true -o $output
    if ($LASTEXITCODE -ne 0) { throw "Publication échouée : $name" }
}

Write-Host '2/4 Vérification des tests'
dotnet test (Join-Path $root 'tests/CompanyGuard.Data.Tests') -c $Configuration --nologo
if ($LASTEXITCODE -ne 0) { throw 'Les tests de migration ont échoué.' }
dotnet test (Join-Path $root 'tests/CompanyGuard.Service.Tests') -c $Configuration --nologo
if ($LASTEXITCODE -ne 0) { throw 'Les tests du service ont échoué.' }

if ($SkipInstaller) {
    Write-Host '3/4 Installation ignorée (-SkipInstaller)'
    exit 0
}

Write-Host '3/4 Génération du paquet WiX (MSI)'
wix extension add --global WixToolset.Firewall.wixext/5.0.1
if ($LASTEXITCODE -ne 0) { throw "WiX Firewall extension installation failed." }
wix extension add --global WixToolset.BootstrapperApplications.wixext/5.0.1
if ($LASTEXITCODE -ne 0) { throw "WiX BootstrapperApplications extension installation failed." }
Push-Location $PSScriptRoot
try {
    wix build -ext WixToolset.Firewall.wixext/5.0.1 -arch x64 -o (Join-Path $PSScriptRoot 'COMPANY-GUARD-Setup.msi') Package.wxs
    if ($LASTEXITCODE -ne 0) { throw 'La génération WiX MSI a échoué.' }

    Write-Host '3b/4 Génération de l''installateur unique (EXE Burn)'
    wix build -ext WixToolset.BootstrapperApplications.wixext/5.0.1 -arch x64 -o (Join-Path $PSScriptRoot 'COMPANY-GUARD-Setup.exe') Bundle.wxs
    if ($LASTEXITCODE -ne 0) { throw 'La génération du bundle Burn a échoué.' }
}
finally {
    Pop-Location
}

if (-not (Test-Path (Join-Path $PSScriptRoot 'COMPANY-GUARD-Setup.msi'))) { throw 'MSI manquant.' }
if (-not (Test-Path (Join-Path $PSScriptRoot 'COMPANY-GUARD-Setup.exe'))) { throw 'EXE manquant.' }

Write-Host '4/4 Terminé. Le paquet n''est PAS signé.'
Write-Host 'La signature avec la clé hors ligne du propriétaire reste une étape manuelle.'
