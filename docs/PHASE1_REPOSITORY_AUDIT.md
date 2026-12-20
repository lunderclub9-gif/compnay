# COMPANY GUARD V1.0 — Phase 1 Repository Audit

Owner: COMPANY GUARD
Repository: https://github.com/lunderclub9-gif/compnay
Audit date: 2026-12-19
Agent branch: freebuff/ef83a3e42e350b244af666ff
Local tip SHA: b551801
Remote main SHA: b551801
Remote tag: v1 -> b551801
Integration branch created: release/company-guard-v1.0-integration

## 1. Remote state

- Default branch: main
- main is currently reachable at b551801 and already contains the integrated V1 tree.
- Remote tag v1 also points at b551801.
- There are 18 remote branches in total.
- No GitHub Actions visibility, no PR metadata and no release list were readable from this sandbox.

Remote branches
- feature/company-guard-m1
- feature/company-guard-m2
- feature/company-guard-m3
- feature/company-guard-m3-recovery
- feature/company-guard-m4
- feature/company-guard-m4-recovery
- feature/company-guard-m5
- feature/company-guard-offline-sync-hardening
- feature/company-guard-v1
- feature/company-guard-v1-complete
- feature/company-guard-v1-final-release
- feature/company-guard-v1-integration
- feature/release-build-validation
- feature/release-publish-v1-preview
- main
- release/company-guard-v1.0-integration
- release/v1-merge-validation
- temp/push-squashed

## 2. Branch ancestry map

Ancestry is expressed relative to the real final implementation branch `feature/company-guard-v1-complete` and the integration branch `feature/company-guard-v1-integration`.

- feature/company-guard-m1 -> M2 -> M3 -> M3-recovery -> M4 -> M4-recovery -> M5 -> v1-integration is the planned milestone chain.
- feature/company-guard-v1-complete is the first branch containing the full V1 application shell plus the real offline sync/Android integration layer.
- feature/company-guard-v1-final-release contains everything in v1-complete plus 47 further commits.
- feature/company-guard-v1-integration contains the same post-v1-complete content as final-release and is therefore redundant with final-release for code purposes.
- feature/release-publish-v1-preview is a CI-only branch that sits on top of `main` using the merged v1-merge-validation history. It is not a code branch for the application.
- temp/push-squashed is the squashed rewrite of the same WPF/Android form work already present in v1-complete. It is not needed as a source branch.
- release/v1-merge-validation is a short post-merge fix branch already inside main.

Useful branches to keep as source history
- feature/company-guard-m2
- feature/company-guard-m3
- feature/company-guard-m3-recovery
- feature/company-guard-m4
- feature/company-guard-m4-recovery
- feature/company-guard-m5
- feature/company-guard-offline-sync-hardening
- feature/company-guard-v1-complete
- feature/company-guard-v1-final-release

Branches that are not source branches
- feature/release-publish-v1-preview
- temp/push-squashed

## 3. What is already present before Phase 2 integration work

### Windows desktop application
- WPF shell exists.
- Screens exist for dashboard, reminders, tasks, contracts, documents, assets, search, trash, backup, settings.
- ViewModels exist and are wired to the API client and the durable offline outbox.
- Login flow exists in the desktop app.
- First-run wizard exists.
- Desktop uses the shared offline sync library and pending upload drain.

### Windows service and backend
- Service host exists.
- Identity endpoints exist: login, refresh, logout, me, pairing keys, pairing redeem, devices, device revoke.
- Reminder endpoints, calendar endpoints, occurrence endpoints exist.
- Record endpoints exist: contracts, tasks, documents, document versions, document blob upload/download, assets, maintenance, search, trash, purge.
- Sync endpoints exist: pull, push.
- Backup endpoints exist: run, list, verify, restore, prune.
- Blob store is implemented with AES-256-GCM chunked encryption and a nonce ledger.
- Audit and notification queue exist.

### Android application
- Compose app exists with login, dashboard, reminders, and V1 records screen.
- Room local database exists with reminders, outbox, sync state, conflicts, and V1 record projections.
- SQLCipher encryption exists for the local database.
- Keystore-backed encrypted shared preferences exist for auth and settings.
- Encrypted file store exists for pending uploads.
- Sync worker, notification worker, auth repository, sync repository exist.
- Offline creation and outbox replay exist for reminders, tasks, contracts, documents, assets.
- Conflict recording exists.

### Backend APIs
- The API surface covers auth, pairing, devices, reminders, calendar, contracts, tasks, documents, assets, maintenance, search, sync, backup, notifications and health.

### Database and migrations
- Migration history exists across M1-M5.
- Business tables exist for reminders, occurrences, contracts, documents, document versions, blobs, tasks, assets, maintenance records, identity tables, pairing keys, devices, sessions, notification queue, sync metadata and audit.

### Authentication, permissions and pairing
- Argon2 password hashing exists.
- Refresh token rotation and reuse detection exist.
- Pairing codes use CG-XXXX-XXXX Crockford Base32 with expiry and attempt limits.
- Device revocation exists.
- Authorization checks exist on record endpoints.

### Synchronization and offline storage
- Baseline sync with pull-before-push exists.
- Idempotency keys exist.
- Revision-based conflict detection exists.
- Tombstones exist.
- Windows durable outbox exists.
- Android outbox exists with dead-lettering for unsupported operations.
- Android encrypted storage exists.

### Notifications
- Notification queue exists.
- Notifier process and named pipe exist.
- Android local notifications exist with deduplication markers.

### Documents and attachments
- Document metadata, versions and blob upload/download exist.
- MIME and magic-byte validation exist.
- Trash and restore exist.
- Desktop upload/download and open exist.

### Backup and restore
- Encrypted backup creation, list, verify, restore and prune exist.
- Two backup destinations exist.
- SHA-256 manifest exists.

### Installer and packaging
- WiX installer project exists.
- CI workflow builds Android APK and Windows installer artifacts.
- SHA-256 checksum publishing exists.
- CI installer smoke test exists.
- Application icon work exists for Windows and Android.

## 4. Identified issues to fix later in the process

1. Inventory/stock management is not implemented at all. There are no stock tables, no stock movement API, no stock UI, and no supplier table.
2. Employee management is not implemented at all. There is no employee entity, no employee API, no employee WPF screen and no employee Android screen.
3. Vehicle-rich fields are thin in the current asset model. Registration, insurance expiry, technical inspection expiry, mileage and maintenance scheduling are not fully modeled yet.
4. Android screens cover only part of the V1 record set. Full Android coverage for tasks, calendar, contracts, documents, assets, conflicts and attachments is incomplete as user-facing screens.
5. Restore to a different Windows PC is documented as a manual procedure rather than a fully automated tested path.
6. Production signing for Android is blocked because no release keystore was provided.
7. .NET SDK is not available in this sandbox, so automated .NET test runs are not executed here.
8. Android SDK is not available in this sandbox, so Android builds and tests are not executed here.
9. Physical Windows and Android device testing is not possible from this sandbox.

## 5. Traceability summary

Legend:
- COMPLETE AND TESTED: backend, UI and tests implemented and verified in this repo
- IMPLEMENTED BUT NOT FULLY TESTED: code present, limited or no direct evidence in this sandbox
- PARTIALLY IMPLEMENTED: exists but incomplete
- UI ONLY: screen exists without full backend/operations
- BACKEND ONLY: API exists without full client UI/workflow
- MISSING: not present
- BLOCKED: cannot be finished without external resource, hardware or owner decision

| Feature | Backend | Windows UI | Android UI | Tests | Status |
| --- | --- | --- | --- | --- | --- |
| Installer/service packaging | IMPLEMENTED | IMPLEMENTED | N/A | CI smoke | IMPLEMENTED BUT NOT FULLY TESTED |
| First-run wizard | IMPLEMENTED | IMPLEMENTED | N/A | PARTIAL | IMPLEMENTED BUT NOT FULLY TESTED |
| Authentication and session | IMPLEMENTED | IMPLEMENTED | IMPLEMENTED | AUTOMATED | COMPLETE AND TESTED |
| Pairing | IMPLEMENTED | IMPLEMENTED | IMPLEMENTED | AUTOMATED | COMPLETE AND TESTED |
| Device management and revocation | IMPLEMENTED | IMPLEMENTED | IMPLEMENTED | AUTOMATED | COMPLETE AND TESTED |
| Reminders and recurrence | IMPLEMENTED | IMPLEMENTED | IMPLEMENTED | AUTOMATED | COMPLETE AND TESTED |
| Calendar/occurrences | IMPLEMENTED | PARTIAL | PARTIAL | AUTOMATED | PARTIALLY IMPLEMENTED |
| Tasks | IMPLEMENTED | IMPLEMENTED | IMPLEMENTED | AUTOMATED | COMPLETE AND TESTED |
| Contracts and renewal | IMPLEMENTED | IMPLEMENTED | IMPLEMENTED | AUTOMATED | COMPLETE AND TESTED |
| Documents, versions, upload/download | IMPLEMENTED | IMPLEMENTED | PARTIAL | AUTOMATED | COMPLETE AND TESTED |
| Document trash/restore | IMPLEMENTED | IMPLEMENTED | PARTIAL | AUTOMATED | COMPLETE AND TESTED |
| Assets/vehicles/equipment | IMPLEMENTED | IMPLEMENTED | IMPLEMENTED | AUTOMATED | COMPLETE AND TESTED |
| Asset maintenance records | IMPLEMENTED | PARTIAL | PARTIAL | PARTIAL | PARTIALLY IMPLEMENTED |
| Search | IMPLEMENTED | IMPLEMENTED | PARTIAL | LIMITED | PARTIALLY IMPLEMENTED |
| Notifications | IMPLEMENTED | IMPLEMENTED | IMPLEMENTED | AUTOMATED | COMPLETE AND TESTED |
| Offline outbox and sync | IMPLEMENTED | IMPLEMENTED | IMPLEMENTED | AUTOMATED | COMPLETE AND TESTED |
| Conflict recording | IMPLEMENTED | PARTIAL | PARTIAL | AUTOMATED | PARTIALLY IMPLEMENTED |
| Backup/restore | IMPLEMENTED | IMPLEMENTED | N/A | AUTOMATED | COMPLETE AND TESTED |
| Audit events | IMPLEMENTED | N/A | N/A | PARTIAL | IMPLEMENTED BUT NOT FULLY TESTED |
| Employees | MISSING | MISSING | MISSING | MISSING | MISSING |
| Inventory/stock | MISSING | MISSING | MISSING | MISSING | MISSING |
| Suppliers | MISSING | MISSING | MISSING | MISSING | MISSING |
| Rich vehicle fields | PARTIAL | PARTIAL | PARTIAL | LIMITED | PARTIALLY IMPLEMENTED |
| Restore on different PC | DOCUMENTED | DOCUMENTED | N/A | NOT TESTED | BLOCKED |
| Android release signing | N/A | N/A | N/A | N/A | BLOCKED |
| Physical Windows acceptance | N/A | N/A | N/A | NOT TESTED | BLOCKED |
| Physical Android acceptance | N/A | N/A | N/A | NOT TESTED | BLOCKED |
| Performance measurements | N/A | N/A | N/A | NOT MEASURED | BLOCKED |

## 6. Duplicate and conflicting branch analysis

- feature/company-guard-v1-complete and feature/company-guard-v1-final-release do not conflict; final-release is a strict extension of complete.
- feature/company-guard-v1-integration is not a separate source of application code; it duplicates the same post-complete set.
- temp/push-squashed duplicates the WPF/Android form work already present in v1-complete; it is not needed as an integration source.
- feature/release-publish-v1-preview is CI-only and does not carry application code to integrate.
- release/v1-merge-validation is already in main.

No duplicate business feature appeared as a separate, conflicting implementation. The main integration risk is incomplete coverage of Android screens and missing business modules, not conflicting code.

## 7. Phase 2 integration target

Create and use: release/company-guard-v1.0-integration

Integration source order:
1. Start from the existing integrated main tree at b551801.
2. Bring in the full application base from feature/company-guard-v1-complete.
3. Bring in the valid incremental fixes from feature/company-guard-v1-final-release that are not already present.
4. Keep the CI packaging work from release/v1-merge-validation, which is already in main.
5. Skip temp/push-squashed as a source branch because it duplicates the same form work already in complete.
6. Skip feature/release-publish-v1-preview because it is CI-only.

This branch already exists and was pushed from this sandbox.

## 8. Missing items requiring implementation after integration

- Employee management module
- Inventory/stock management module or explicit deferral
- Supplier management module or explicit deferral
- Richer vehicle fields and maintenance scheduling
- Complete Android screens for remaining V1 workflows
- Restore-to-different-PC automation/verification
- Android release signing procedure
- Windows and Android physical acceptance
- Performance measurements

## 9. Immediate conclusion

The repository already contains a real V1 base. The main missing work is not consolidation of duplicate branches but completion of the remaining modules and the remaining acceptance evidence. Phase 2 integration should combine the existing validated branches into one clean integration branch and then proceed to Phase 3 implementation and testing.

The integration branch `release/company-guard-v1.0-integration` was created from the current sandbox tip and pushed.
