# COMPANY GUARD — installer (M1 prototype)

## State

| Item | State |
| --- | --- |
| WiX source | Written. Not built: this repository was verified on a Linux host without the WiX toolset. |
| Build script | `build.ps1`. Needs Windows, .NET 10 SDK and the WiX 5 CLI. |
| Signature | **None.** The owner's offline key is not in the repository, and a development certificate is not a production identity. |
| Uninstall | Removes the service, the shortcuts and the AUMID registration. Keeps `C:\ProgramData\CompanyGuard` unless the administrator deletes it. |

## What the package does

1. Publishes the four executables into `C:\Program Files\COMPANY GUARD\`.
2. Grants `SYSTEM` and `Administrators` full control on `C:\ProgramData\CompanyGuard`, then the
   service narrows the subdirectories to its own account at first start (`AclHardener`).
3. Installs `CompanyGuardService` with automatic start and restart on failure.
4. Opens TCP 7443 on the local subnet only, for paired phones. Removed on uninstall.
5. Creates the Start menu shortcuts. The notifier shortcut carries the AUMID
   `CompanyGuard.Notifier`, which Windows needs before it will show an unpackaged toast.

## Checks that are still NOT RUN

1. Install on a clean Windows 11 VM with 4 GB RAM.
2. Service survives a reboot without manual action.
3. Desktop starts and reaches `/api/v1/setup/status`.
4. First-run wizard exports and verifies the recovery kit.
5. Uninstall keeps the data directory and removes the service.
6. Upgrade over the previous version keeps the data and the recovery kit valid.
