# COMPANY GUARD — M1 status

Branch: `feature/company-guard-m1` · Pull request: #2 (open, **not merged**) · Base: `feature/company-guard-v1`

This report states what was built, what was executed, and what was not executed. A check is only
marked PASS when it ran on a machine and its result was read. Everything else is `NOT RUN`,
`BLOCKED`, or an explicit risk.

## 1. What M1 contains

| Area | Content |
|---|---|
| Solution | .NET 10, `CompanyGuard.slnx` (Windows: service, desktop WPF, notifier, updater) and `CompanyGuard.CrossPlatform.slnx` (service, data, contracts, tests) |
| Domain | Entities, 29 permission codes, 4 roles, owner-decision register (D1–D7 all PENDING), `RecoveryKitPolicy` gate |
| Data | `0001_core` migration, forward-only, one transaction, `PRAGMA user_version`, WAL, foreign keys, `VACUUM INTO` backup before upgrade, checksum guard, newer-schema refusal, append-only audit triggers |
| Service | ASP.NET Core host, fail-closed start-up order, JSON health endpoint on pinned loopback HTTPS, daily file logging, exit codes 1–5 |
| Security | DEK store (DPAPI machine scope in production), Argon2id, private ECDSA CA, recovery kit in AES-256-GCM with authenticated metadata, HKDF per-generation blob keys, durable nonce ledger |
| Setup API | One-time first-run token, in-memory kit build, verification by content, token consumed only after a successful verification |
| IPC | Per-user notification pipe with an explicit DACL and a connected-identity check |
| Desktop | French first-run wizard, pinned HTTPS client, real BitLocker read, D2 pending state visible |
| Notifier | Windows App SDK `AppNotificationManager` registration, activation handling, blocking pipe loop with acknowledgement |
| Updater | Manifest hash validation, path-traversal refusal, staged swap with rollback |
| Installer | WiX 5 source, `NT SERVICE\CompanyGuardService` virtual account, explicit ACLs, data preserved on uninstall |

## 2. Security corrections made in this milestone

1. **Nonce design replaced.** The reviewed plan (32-bit random prefix + 64-bit counter under one
   key) is rejected and not implemented. `BlobKeyDerivation` derives a key per blob generation
   with HKDF-SHA-256 from the DEK, a random 16-byte salt, the generation id and the key version.
   `BlobNonceLedger` reserves counter blocks on disk before use, refuses reuse of a generation id
   with a different salt, refuses a damaged ledger, and fails closed at exhaustion. Every chunk
   authenticates generation, key version, salt and counter as AES-GCM associated data. ADR-005 and
   the plan now describe this construction.
2. **No arbitrary server-side file write.** The setup API used to accept a destination path and
   wrote the kit there. It now builds the kit in memory, returns the bytes over the pinned channel,
   and lets the desktop save it through a Windows file-save dialog.
3. **Least privilege for the service.** The installer no longer uses `LocalSystem`. The service runs
   as `NT SERVICE\CompanyGuardService`, with no password, no interactive logon and no network logon
   right, and with ACLs limited to program files (read) and the data root (write).
4. **Notification pipe hardened.** Explicit DACL: service account full control, the intended
   interactive user read and write, administrators inspection rights, and Deny rules for Network and
   Anonymous. The connected account is verified after the connection; a client that will not let
   the service read its account is refused. Windows refuses to start the pipe without a configured
   user SID instead of running unprotected.
5. **Windows TLS key store fixed.** The server certificate was loaded with an ephemeral key, which
   SChannel cannot use: every HTTPS handshake was aborted. Windows now imports the key into the
   machine key store; other hosts keep the ephemeral key.
6. **Kit parsing hardened.** Size limit before parsing, required JSON members so a foreign file
   cannot be read as a kit through property defaults, and buffer zeroing after use.

## 3. D2 — owner decision

D2 is still PENDING. `RecoveryKitPolicy` answers with a three-state gate: pending,
verify-before-continuing, skippable-with-warning. Only an explicit owner approval produces the
first, only an explicit refusal produces the second. While pending, the wizard does not continue
past the kit step and offers no skip; it says in French that the decision is missing. No default
is assumed anywhere.

## 4. Tests — executed

Linux x64 (verification host, .NET SDK 10.0.405), `dotnet test` per project, Release:

| Project | Passed | Failed | Skipped |
|---|---:|---:|---:|
| Contracts | 5 | 0 | 0 |
| Data | 8 | 0 | 0 |
| Domain | 7 | 0 | 0 |
| Service | 62 | 0 | 6 |
| Updater | 5 | 0 | 0 |
| **Total** | **87** | **0** | **6** |

The six skips are Windows-only checks: DPAPI machine scope, and five named-pipe security checks
(DACL contents, authorised client, refused identity, unidentified client, SID read-back). They are
skipped by a Windows-only attribute, so they can never be counted as passed on Linux. They execute
on the Windows CI job.

Covered on Linux: migrations, backup-before-upgrade, rollback, newer-schema refusal, foreign keys,
append-only audit, Kestrel HTTPS with pinning, health, restart reuses certificate and key, recovery
kit round trip, wrong passphrase, tampered ciphertext, tampered metadata, invalid JSON, empty and
oversized content, no data key in any response, no write for a client-supplied path, token replay,
CA chain and re-issue, Argon2id, blob key separation, 200 000 unique nonces, counter persistence
across a restart, refused rewind, generation reuse, damaged ledger, exhaustion, AAD mismatch, pipe
framing and acknowledgement.

## 5. Tests — NOT RUN

| Check | Why | Exact procedure |
|---|---|---|
| Desktop and notifier build in a Windows CI job | Added; result recorded in section 6 | Runs on `windows-latest` in `.github/workflows/ci.yml` |
| First-run wizard on screen | Needs a Windows desktop session | Run `CompanyGuard.Desktop.exe` on a clean Windows 11 VM, complete all three steps, read every message in French |
| Notification delivery and activation | Needs an interactive session and the Windows App Runtime | Install Windows App Runtime 2.7, start the notifier, send a `NotificationMessage`, confirm the toast, click it, confirm the event-log entry from `NotificationInvoked` |
| Installer build, install, upgrade, uninstall | Needs Windows + WiX 5 CLI | `dotnet build src/CompanyGuard.Installer -c Release`, then install, check `sc qc CompanyGuardService` for `NT SERVICE\CompanyGuardService`, upgrade over it, uninstall, confirm `C:\ProgramData\CompanyGuard` is kept |
| Service under the SCM, reboot survival | Needs a Windows host | `sc start CompanyGuardService`, `sc qc`, reboot, check the service is running and the health endpoint answers on the pinned certificate |
| DPAPI machine scope in production | Windows only | Covered by the Windows CI test; production run still to do on the target machine |
| Memory budgets (90 / 180 / 25 MB) and idle CPU (< 0.5 %) | No N100 hardware here | Measure with `Get-Process` / Performance Monitor on the target machine, each process alone and together |
| T01, T02, T28 | Need the installed system and real hardware | Follow the acceptance procedures; no result is claimed |
| Production signing | Needs the owner's offline key | Sign `Package.wxs` output with the offline key on the owner's signing host |

## 6. CI

Workflow `.github/workflows/ci.yml`:

- **Windows — full solution**: restore, `dotnet build CompanyGuard.slnx -c Release`, `dotnet test`
  on the same solution, including the desktop and notifier projects and the Windows-only checks. On
  failure, the workflow writes the TRX and raises one annotation per failed test with its message
  and stack.
- **Linux — service, data and contracts**: restore, build and test `CompanyGuard.CrossPlatform.slnx`.

Results read from the runs of this branch:

| Job | Commit | Result | Tests |
|---|---|---|---|
| Windows — full solution | `25c50ff` | success | 93 passed, 0 failed, 0 skipped |
| Linux — service, data and contracts | `25c50ff` | success | 87 passed, 0 failed, 6 skipped (Windows-only) |

The Windows job builds the desktop and the notifier, and it runs the six Windows-only checks that
the Linux job skips. The only commit after `25c50ff` is this report, which changes Markdown only.

## 7. Remaining work before M1 can be reviewed as complete

1. Windows CI must be green for both jobs on the head commit.
2. The Windows-only items of section 5 must be run on a clean Windows 11 VM (4 GB, N100-class SSD).
3. The notification spike needs the Windows App Runtime 2.7 installed; the notifier is not
   self-contained, so the runtime is a deployment prerequisite. This must be measured against the
   25 MB notifier budget, which the Windows App SDK may exceed. That measurement is NOT RUN.
4. The installer needs the WiX 5 CLI on Windows; the package is currently unsigned and must stay
   unsigned until the owner signs it with the offline key.
5. D1–D7 stay PENDING. M2 must not start before the owner approves M1 and settles D4.

## 8. Owner decisions

| Id | Decision | Status |
|---|---|---|
| D1 | Administrator may pair another user's phone | PENDING |
| D2 | Recovery-kit export is mandatory and cannot be skipped | PENDING |
| D3 | Automatic lock after inactivity | PENDING |
| D4 | Mobile platform (before M2) | PENDING |
| D5 | Administrator may reset an employee password | PENDING |
| D6 | Bleu Gardien becomes the official palette | PENDING (tokens provisional) |
| D7 | Advanced synchronisation in 1.0 (before M5) | PENDING |
