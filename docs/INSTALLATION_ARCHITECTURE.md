# Installation Architecture Decision

## 1. Chosen approach

COMPANY GUARD uses a **WiX 5 MSI package** with a **virtual service account** (`NT SERVICE\CompanyGuardService`) for the background service. This is the chosen approach over alternatives because:

- The service identity is a virtual service account: it exists only while the service is installed, has no password, cannot log on interactively, and holds no privilege beyond the ACLs granted.
- The MSI handles install, upgrade, and uninstall with proper component reference counting.
- The data directory (`C:\ProgramData\CompanyGuard`) is marked `Permanent="yes"` so uninstall keeps company data.
- The installer grants `SYSTEM`, `Administrators` and the virtual service SID full control on the data root with a protected ACL. The service must not rewrite this root ACL. At first start, `AclHardener` narrows only the service-created subdirectories, using stable SIDs (`S-1-5-18`, `S-1-5-32-544`, `S-1-5-80-2885596171-112276044-3251639568-3277530701-2095853045`) so the result is the same on every Windows display language.
- The WiX `ServiceInstall` element registers the service with `Start="auto"` (automatic start) and `ErrorControl="normal"`.
- The `ServiceControl` element starts the service on install and stops it on uninstall/upgrade.
- A firewall rule opens TCP 7443 on the local subnet only (for paired phones); it is removed on uninstall.

## 2. Alternatives considered

| Approach | Verdict |
|---|---|
| Windows Service as LocalSystem | Rejected. LocalSystem has excessive privileges and can read every file on the machine. The virtual service account limits blast radius. |
| Background process supervised by the desktop app | Rejected for production. It would stop when the desktop closes, violating requirement 8 (server stays available). |
| WiX Burn bootstrapper (EXE wrapper) | Implemented. `src/CompanyGuard.Installer/Bundle.wxs` wraps the MSI into a single `COMPANY-GUARD-Setup.exe` using `WixStandardBootstrapperApplication` (hyperlink license theme). `build.ps1` builds both the MSI and the bundle. |
| Docker / Supabase Local | Evaluated. Supabase Local requires Docker Desktop, which is heavy and not suitable for a single-installer Windows product. See section 4. |

## 3. Service identity and security

- Service account: `NT SERVICE\CompanyGuardService` (virtual service account, not LocalSystem).
- `AclHardener.CurrentAccountName()` returns the current process identity. When the service runs as the virtual account, this returns `NT SERVICE\CompanyGuardService`. Grants never depend on this localized name: `icacls` receives stable `*SID` arguments.
- DPAPI is used for key protection (machine scope). On non-Windows (development), a file-based protector is available only with `COMPANYGUARD_ENVIRONMENT=Development` and `COMPANYGUARD_ALLOW_FILE_KEY_PROTECTOR=1`.
- Named pipe for notifications uses SID-only policy; fails closed without `COMPANYGUARD_NOTIFIER_USER_SID`.
- TLS: private CA generated at first start, certificate pinned by the desktop and Android clients.
- Firewall: TCP 7443, local subnet scope only. Not exposed to the public internet.

## 4. Database: SQLite (not Supabase Local)

The current implementation uses **SQLite** with SQLCipher encryption, not Supabase Local. Supabase Local requires Docker Desktop, which is:
- A heavy dependency (~2-4 GB RAM, significant CPU when idle).
- Not suitable for inclusion in a single installer without user consent.
- A potential source of version conflicts on the host.

**Decision:** Keep SQLite + SQLCipher as the local data store. It is self-contained, has no external runtime dependency, and works offline. Supabase Local is documented as an optional future integration requiring explicit user consent and a separate guided setup.

**Migration strategy:** No data loss. Existing SQLite databases are preserved during upgrade. The service runs migrations at startup (`MigrationRunner`). Migrations are forward-only and idempotent.

## 5. Data directory layout

```
C:\ProgramData\CompanyGuard\
  db\        — SQLite database (SQLCipher encrypted)
  config\    — configuration and recovery kit
  logs\      — service logs
  blobs\     — encrypted attachments
  backups\   — backup archives
  secrets\   — DEK and CA private key (full control for service only)
  pki\       — TLS certificate and CA (full control for service only)
```

The data root ACL is created and protected by the MSI. The service keeps it unchanged when it is compliant. If a legacy installation left `BUILTIN\Users` access on the root, the service repairs the root to the same protected policy (SYSTEM, Administrators and the service SID, full control). The repair never deletes, resets or overwrites company data. At runtime the service hardens only the subdirectories it creates. Every subdirectory keeps SYSTEM and Administrators full control, and grants the service account only the rights it needs (full control for `secrets` and `pki`, modify for the others). Users, Everyone and Authenticated Users receive no access.

All grants use stable Windows SIDs (`*S-1-5-18`, `*S-1-5-32-544`, `*S-1-5-80-2885596171-112276044-3251639568-3277530701-2095853045`). Localized names such as `BUILTIN\Administrators` fail with error 1332 on French Windows, so they are never passed to `icacls`.

Each `icacls` invocation captures the exact command line, directory, exit code, standard output, standard error and timeout state. A timeout kills the child process. Startup diagnostics log these fields without any secret.

## 6. Startup and recovery

- Service starts automatically with Windows (`Start="auto"`).
- Service recovery: restart on failure (configured via WiX `ServiceControl`).
- Single-instance guard: a global mutex prevents duplicate service processes.
- Fail-closed startup: any failure during path creation, ACL hardening, or host building stops the process with a non-zero exit code and a French error message.

## 7. Android connectivity

- Android pairs via `POST /api/v1/pairing/redeem` with a pairing code, device name, platform, and public key.
- Communication over HTTPS (TLS with pinned certificate).
- Offline sync via an outbox pattern: changes are queued locally and pushed when connectivity returns.
- Android build and tests are NOT RUN in this Linux environment (no Android SDK). See `docs/ANDROID_BUILD.md`.

## 8. Known limitations

- The installer is delivered as a single EXE (`COMPANY-GUARD-Setup.exe`) built with a WiX 5 Burn bundle that embeds the MSI. The MSI remains available as `COMPANY-GUARD-Setup.msi`.
- Supabase Local is not implemented; SQLite is used.
- Android build and tests are NOT RUN (no SDK in this environment).
- Windows installer build and smoke tests are NOT RUN (no WiX toolset in this environment).
- Service recovery behavior is configured in WiX but not tested on a real Windows host.
- No code signing is applied (owner's offline key required).