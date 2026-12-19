# COMPANY GUARD — Windows installer

## State

| Item | State |
| --- | --- |
| WiX source | `Package.wxs` builds the per-machine MSI, application shortcuts, Windows service, and uninstall registration. |
| Build script | `build.ps1`. Requires Windows, .NET 10 SDK and the WiX 5 CLI. |
| Signature | **None.** The owner's offline key is not in the repository, and a development certificate is not a production identity. |
| Uninstall | Removes the service, the shortcuts and the AUMID registration. Keeps `C:\ProgramData\CompanyGuard` unless the administrator deletes it. |

## What the package does

1. Installs the four self-contained applications into `C:\Program Files\COMPANY GUARD\`.
2. Adds desktop and Start menu shortcuts to the WPF desktop application, using the official
   `Resources/companyguard.ico` icon. The MSI also registers its product icon in Windows installed
   applications.
3. Grants `SYSTEM` and `Administrators` full control on `C:\ProgramData\CompanyGuard`, then the
   service narrows the subdirectories to its own account at first start (`AclHardener`).
4. Installs and starts `CompanyGuardService`, configured to start automatically with Windows.
   The desktop connects to its local HTTPS endpoint automatically.
5. Opens TCP 7443 on the local subnet only, for paired phones. Removed on uninstall.
6. Creates a notifier shortcut that carries the AUMID
   `CompanyGuard.Notifier`, which Windows needs before it will show an unpackaged toast.

## Windows validation

`scripts/ci-smoke-test-installer.ps1` installs the MSI, verifies the service's automatic startup
configuration and Windows app registration, checks both shortcuts and their icon configuration,
launches the installed WPF window through the desktop shortcut, then uninstalls and verifies the
service and shortcuts are removed while a data marker remains in `C:\ProgramData\CompanyGuard`.
The check runs in the Windows installer CI job. It is not a substitute for verifying a reboot or
an upgrade from a previous released MSI.

The MSI is generated at `src/CompanyGuard.Installer/COMPANY-GUARD-Setup.msi` on a Windows build
host. This package has not been built or launched on this Linux development host.
