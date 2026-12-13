# COMPANY GUARD — Final V1 Audit

Date: 13 December 2026  
Branch: `feature/company-guard-offline-sync-hardening`  
Base: `8a73cfe` (`feature/company-guard-v1-complete`) plus the offline sync hardening commits

## 1. Git topology

| Branch | Role |
| --- | --- |
| `main` | Untouched. Last commit reverts to initial state; do not merge. |
| `feature/company-guard-v1-complete` | Active completion branch. |

No force-push, branch deletion, history rewrite or merge into `main` was performed.

## 2. Automated test status

Latest local run (branch `feature/company-guard-offline-sync-hardening`):

| Project | Passed | Failed | Skipped | Total |
| --- | --- | --- | --- | --- |
| CompanyGuard.Contracts.Tests | 5 | 0 | 0 | 5 |
| CompanyGuard.Domain.Tests | 7 | 0 | 0 | 7 |
| CompanyGuard.Data.Tests | 8 | 0 | 0 | 8 |
| CompanyGuard.Updater.Tests | 5 | 0 | 0 | 5 |
| CompanyGuard.OfflineSync.Tests | 12 | 0 | 0 | 12 |
| CompanyGuard.Service.Tests | 87 | 0 | 6 | 93 |
| Total | 124 | 0 | 6 | 130 |

The six skipped tests are Windows-only tests. They were not run on Linux.

Desktop build with `EnableWindowsTargeting=true`: succeeded, 0 warnings, 0 errors.  
Android debug build (`assembleDebug`): succeeded; APK exists at `android/app/build/outputs/apk/debug/app-debug.apk`.

## 3. Implementation status

| Area | Status |
| --- | --- |
| Backend records, documents, tasks, assets | IMPLEMENTED; ownership checks added. |
| Document upload/download/restore | AUTOMATED TESTED (backend); streaming client added. |
| Desktop session lifecycle | PARTIAL | Refresh/logout methods added to API client; idle auto-lock NOT RUN. |
| Backup restore | IMPLEMENTED (staging + safety backup + audit) | Safety backup of current DB and audit_event added. |
| Backup engine | IMPLEMENTED; restore prepares staging. |
| Sync baseline | IMPLEMENTED: pull/push, permissions, per-entity revisions, tombstones, revocation. Android outbox with unsupported-op dead letters. Windows durable outbox for every UI record write, including reminder complete/snooze, task complete, contract renew, document trash/restore/delete; document uploads wait as local pending files. |
| WPF application | IMPLEMENTED screens; GUI acceptance NOT RUN. |
| Android application | PARTIAL; APK builds. Configurable server endpoint, hardened auth, offline outbox and conflict handling implemented. |
| Windows acceptance tests | NOT RUN. |
| Android device tests | NOT RUN. |
| Performance measurements | NOT MEASURED. |

## 4. Owner decisions

D1, D3, D4, D5, D6, D7 respected. D2 remains pending.

## 5. Blockers

1. No Windows 11 hardware or VM available.  
2. No Android device available.  
3. No N100 / 4 GB test machine.  
4. Production signing key unavailable.  
5. D2 pending owner approval.  
6. The Android database (reminders, outbox, conflicts) is encrypted at rest with SQLCipher, and local files use AES-256-GCM with an Android Keystore key. The on-device encryption test cannot run without a phone or an emulator. Document download/open and the global trash purge are online-only.  
7. The Notifier MSIX package cannot be built on Linux (no Windows SDK); the desktop app builds and its unit tests run.  

See `docs/SECURITY_REVIEW_OFFLINE_SYNC.md` for the verified findings and fixes.