# Windows installation

1. Run `COMPANY-GUARD-Setup.exe` (or the MSI `COMPANY-GUARD-Setup.msi`) once to install COMPANY GUARD.
2. Launch the WPF desktop application from the COMPANY GUARD desktop or Start menu shortcut. Both
   use the official application icon; no terminal or manual command is needed for daily use.
3. The installer configures and starts `CompanyGuardService` automatically. It is set to start
   with Windows, and the desktop application connects to the local service at
   `https://localhost:7443/`.
4. To remove the application, use **Installed apps** in Windows Settings or **Programs and
   Features**. The uninstaller removes the service and shortcuts, but retains
   `C:\ProgramData\CompanyGuard` so company data survives removal and updates.

The MSI must be built on Windows using the documented installer build script. The installer
smoke test validates installation, both shortcuts, direct launch through the desktop shortcut,
service setup, and data retention during uninstall. See
[`src/CompanyGuard.Installer/README.md`](../src/CompanyGuard.Installer/README.md).
