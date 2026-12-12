# COMPANY GUARD — M1 implementation status

| Item | Value |
| --- | --- |
| Branch | `feature/company-guard-m1` |
| Base | `feature/company-guard-v1` at `4772b07` (PR #1 unchanged, not merged) |
| Specification | COMPANY GUARD — Final Master Specification V1.2 |
| Date | 12 December 2026 |
| Verification host | Linux x64, .NET SDK 10.0.405 |
| Owner decisions | D1 to D7 remain **PENDING** |

This file reports what was built and what was **not** verified. A build or a test that did not run
is written as NOT RUN. No performance target is reported as passed.

## 1. What is implemented

### Solution structure

| Project | Target | State |
| --- | --- | --- |
| `CompanyGuard.Domain` | `net10.0` | Entities, permission catalog, four roles, owner-decision register, D2 policy isolation |
| `CompanyGuard.Contracts` | `net10.0` | Health, error, notification and setup DTOs; pipe framing and codec |
| `CompanyGuard.Data` | `net10.0` | `Microsoft.Data.Sqlite`, forward-only migration runner, `0001_core`, catalog seeder |
| `CompanyGuard.Service` | `net10.0-windows` | ASP.NET Core host, fail-closed startup, DEK, private CA, recovery kit, named-pipe server, setup API |
| `CompanyGuard.Desktop` | `net10.0-windows` + WPF | French first-run wizard, design tokens, pinned HTTPS client, BitLocker check |
| `CompanyGuard.Notifier` | `net10.0-windows10.0.19041.0` | Toast spike: pipe client, AUMID, toast XML |
| `CompanyGuard.Updater` | `net10.0` | Manifest hash validation, staged swap with rollback |
| `CompanyGuard.Installer` | WiX 5 | Service install, firewall rule, shortcuts, data preservation |

Build entry points: `CompanyGuard.slnx` (everything, needs Windows) and
`CompanyGuard.CrossPlatform.slnx` (service, data, contracts, updater and their tests).

### Database

- `0001_core` creates `schema_migrations`, `role`, `permission`, `role_permission`, `app_user`,
  `recovery_code`, `app_setting`, `audit_event`, `auth_event`, `backup_record`.
- `STRICT` tables, foreign keys declared, indexes on the columns the service reads.
- `audit_event` has triggers that refuse `UPDATE` and `DELETE`, so the log is append-only.
- Runner: one transaction per migration, `PRAGMA user_version`, WAL, `foreign_keys`,
  `busy_timeout`, `VACUUM INTO` backup before the first upgrade, checksum check of applied
  migrations, refusal to open a schema newer than the build.

### Security foundation

- DEK: 32 random bytes, stored only in protected form, atomic write, never overwritten.
- Protectors: DPAPI machine scope for production, a file protector that is refused unless
  `COMPANYGUARD_ALLOW_FILE_KEY_PROTECTOR=1` and `COMPANYGUARD_ENVIRONMENT=Development`.
- Recovery kit: Argon2id (32 MiB, t=3, p=2) wrapping the DEK in AES-256-GCM, authenticated
  metadata, export verified by reading the file back. The service never returns the DEK.
- Private CA: ECDSA P-256 root, 10 years; leaf for `localhost`, the machine name and loopback IP,
  397 days, re-issued on name change or 30 days before expiry. Both stored DPAPI-protected.
  The public root is exported to `config/local-ca.cer` for desktop pinning.
- Fail-closed startup: directories, database, data key, CA, then the HTTP listener. Any failure
  exits with a non-zero code and no port is bound.
- Logging: daily file under `logs/`, 10 MB rotation, 7 files kept, framework categories at Warning.

### Setup API (M1)

`GET /api/v1/setup/status`, `POST /api/v1/setup/recovery-kit`,
`POST /api/v1/setup/recovery-kit/verify`. All except `status` require the one-time
`X-First-Run-Token` read from `config/first-run.token.json`. The token is invalidated after a
successful verification, and a replay receives 403.

### Corrected nonce design (ADR-005)

The reviewed plan carried a 32-bit random prefix plus a 64-bit counter under one long-lived key.
That does not guarantee uniqueness across blobs, so it is **not implemented**.
`BlobKeyDerivation` derives a fresh 32-byte key per blob generation with HKDF-SHA-256 from the
DEK, a random 16-byte salt, the blob id and the key version. `GcmNonceAllocator` then uses a
96-bit monotonic counter that starts at zero for that key and fails closed instead of wrapping.
A test allocates one million nonces without a repeat. Blob storage itself belongs to M4.

## 2. Test results (run on the verification host)

Command: `dotnet test <project> --nologo`.

| Project | Passed | Failed | Skipped | Total |
| --- | --- | --- | --- | --- |
| `CompanyGuard.Contracts.Tests` | 5 | 0 | 0 | 5 |
| `CompanyGuard.Data.Tests` | 8 | 0 | 0 | 8 |
| `CompanyGuard.Service.Tests` | 38 | 0 | 1 | 39 |
| `CompanyGuard.Updater.Tests` | 5 | 0 | 0 | 5 |
| **Total** | **56** | **0** | **1** | **57** |

Covered behaviour, with real execution:

- Migration: empty database, idempotent re-run, backup before upgrade, rollback of a failing
  migration, refusal of a newer schema, foreign-key enforcement, append-only audit log.
- Catalog: 29 permissions, 4 roles, idempotent seeding.
- Contracts: frame round trip, 100 frames in order, oversized frame, truncated frame, negative length.
- Service: Kestrel over HTTPS with a real pinned certificate, `GET /api/v1/health` returns 200 and
  `status: ok`, an unpinned client fails the handshake, restart reuses the certificate and the
  data key, startup refuses a newer schema, startup fails closed on an unusable data directory.
- Recovery kit: export and verify round trip, wrong passphrase, tampered ciphertext, foreign file,
  missing file, short passphrase, kit file contains no clear key.
- Setup API: token required, export and verify over HTTPS, replay refused, key never in the body,
  missing destination folder, published root certificate has no private key.
- CA: valid chain, SAN coverage, stable reload, re-issue on a new name with the same root,
  foreign certificate does not chain.
- Argon2id: verify, wrong secret, distinct salts.
- Nonce and key derivation: 500 distinct keys, new salt gives a new key, one million unique
  nonces, counter overflow fails closed, real AES-GCM round trip.
- Named pipe: notification and acknowledgement, failed delivery reported, invalid frame closes one
  connection only, per-user pipe name.

The one skipped test is `DpapiProtectsAndOpensOnTheSameMachine`: DPAPI is Windows-only.

## 3. NOT RUN — do not treat as passed

| Item | Why | Where it must run |
| --- | --- | --- |
| Desktop and notifier **build** | WPF and WinRT projections need Windows | Windows 11 build machine or CI |
| First-run wizard on screen | Same reason | Windows 11 VM, 4 GB RAM |
| Toast rendering, AUMID, notifier memory | Needs an interactive Windows session | Windows 11 VM |
| Installer build and install | Needs Windows and the WiX 5 CLI | Clean Windows 11 VM |
| DPAPI protector | Windows-only | Windows 11 VM |
| Service installed and started by the SCM | Needs Windows | Windows 11 VM |
| Service survives a reboot | Needs Windows | Windows 11 VM |
| Memory and CPU budgets (90 / 180 / 25 MB, 0.5 % CPU) | No measurement was made | Windows 11, N100-class, 4 GB |
| T01, T02, T28 acceptance tests | They need the installed product | Windows 11 VM |
| Upgrade and uninstall keeping data | Needs the installer | Windows 11 VM |

The Linux verification host proves the logic, the migrations and the HTTPS/pipe behaviour. It does
not prove the Windows packaging, the WPF interface or any performance number.

## 4. Decisions D1 to D7 — still PENDING

| ID | Status | What the code does meanwhile |
| --- | --- | --- |
| D1 | PENDING | No pairing endpoint exists in M1 |
| D2 | PENDING | `RecoveryKitPolicy` returns `PendingOwnerDecision`; the wizard shows a neutral notice and offers no skip, and does not block on a rule the owner has not chosen |
| D3 | PENDING | No idle watcher |
| D4 | PENDING | No phone work started |
| D5 | PENDING | No password reset endpoint |
| D6 | PENDING | Tokens carry provisional values marked `PENDING D6`; structure and names are fixed |
| D7 | PENDING | No advanced synchronisation |

## 5. Known gaps and follow-ups

1. The desktop and notifier were written but not compiled on this host. The first Windows build may
   need small fixes; that build is the next task.
2. The service still runs as `LocalSystem` in the installer prototype. A dedicated service account
   is required before release; `AclHardener` already narrows the directories to the running account.
3. The notifier pipe has no Windows ACL yet. It relies on a per-user pipe name and the connected
   account check. Applying a pipe security descriptor is a follow-up before M2.
4. No user can sign in: authentication belongs to M2. The wizard therefore creates no account and
   says so on screen.
5. Backup archives, blob storage, the scheduler and the LAN listener are M3 and M4 work.
6. The installer is unsigned by design. Signing stays with the owner's offline key.
