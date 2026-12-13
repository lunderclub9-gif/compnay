# COMPANY GUARD V1.0 — Completion Plan

## 1. Rule

No item is marked complete without code and, where possible, tests. Windows and Android hardware tests stay NOT RUN until they are executed.

## 2. Safe git workflow

1. Keep main untouched.
2. Work on feature/company-guard-v1-integration.
3. Create smaller milestone branches only when needed.
4. Never force-push.
5. Never delete existing branches, commits or pull requests.
6. Push with cloud_git after each safe commit.

## 3. Remaining work

### A. Desktop WPF application
- Add login, logout and session storage.
- Add dashboard.
- Add reminder and task screens.
- Add contract, document, vehicle, equipment and maintenance screens.
- Add search and filters.
- Add trash and recovery.
- Add settings, user and device management.
- Add backup and restore interface.
- Connect every screen to the real service.

### B. Document management
- Add MIME allowlist.
- Add magic-byte validation.
- Add encrypted upload and download.
- Add preview for PDF and safe Office opening.
- Add trash and 30-day purge.
- Add audit events.

### C. Backup and restore
- Add encrypted backup files.
- Add two backup destinations.
- Add 30 daily and 12 monthly retention.
- Add SHA-256 manifests.
- Add restore workflow.
- Add restore to another Windows computer.
- Add corruption detection and interrupted backup recovery.
- Test backup and restore.

### D. Sync
- Add initial and incremental sync.
- Add outbox.
- Add idempotency.
- Add tombstones.
- Add retry and backoff.
- Add conflict detection and 409 handling.
- Add pull-before-push.
- Add on-demand document downloads.
- Add conflict resolution UI.

### E. Android
- Create Kotlin and Jetpack Compose project.
- Add login and pairing.
- Add reminders, tasks and calendar.
- Add document access.
- Add offline Room database.
- Add Android Keystore protection.
- Add background sync and outbox.
- Build and verify APK when SDK is available.

### F. Tests and acceptance
- Run all available automated tests.
- Add missing API security tests.
- Add backup and restore tests.
- Add sync tests.
- Run Windows 11 installer and service tests when hardware is available.
- Run Android pairing and notification tests when hardware is available.
- Measure performance on N100 / 4 GB hardware.

## 4. Deferred by approved decision
- Advanced synchronization remains deferred to V1.1 (D7 refused).

## 5. Pending decision
- D2 remains pending. The wizard must not continue past the kit step while D2 is pending, and no skip option is offered.
