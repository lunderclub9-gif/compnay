# COMPANY GUARD — Traceability Matrix

**Specification:** COMPANY GUARD — Final Master Specification V1.2  
**Repository:** lunderclub9-gif/compnay  
**Status:** Planned tests; no tests have been executed.  
**Rule:** No row is PASS until execution evidence is recorded. Performance targets and test pass criteria are not results.

## 1. Measurement record format

For every executed test record:
- Build/commit SHA.
- Physical machine/device model.
- OS version/build and relevant settings.
- Dataset version and record counts.
- Test date/time.
- Steps and test-data identifier.
- Actual result and measured value.
- Evidence link (log, screenshot, video, report or automated test artifact).
- Tester and status: NOT RUN / PASS / FAIL / BLOCKED.

The mandatory performance dataset is 3 users, 4 devices, 10,000 reminders over three years, 2,000 documents averaging 400 KB, 500 contracts, 120 vehicles and 50,000 audit rows.

## 2. Release 1.0 acceptance tests (V1.2 §19)

| ID | Test | Pass criterion | Milestone | Feature / API trace | UI / workflow trace | Planned test type | Status | Measurement / evidence |
|---|---|---|---|---|---|---|---|---|
| T01 | Clean install on Windows 11 with no .NET | Under 10 minutes without terminal | M1 | Installer, service registration | Installer + first-run wizard | Manual install test | NOT RUN | |
| T02 | Service survival | Automatic start after reboot and after crash | M1 | Windows Service lifecycle / GET /health | Background service recovery | Integration + reboot test | NOT RUN | |
| T03 | Persistent login | No password after closing app and restarting Windows | M2 | POST /auth/login, /auth/refresh, GET /auth/me | Login + persistent session | Auth integration test | NOT RUN | |
| T04 | Sign out and revoke | Next launch asks password; session removed from server list | M2 | POST /auth/logout; device/session revoke | Security/session settings | Integration test | NOT RUN | |
| T05 | Pairing | Phone paired under two minutes to correct account | M2 | POST /pairing/keys, POST /pairing/redeem | Pairing wizard on Windows and Android | Cross-device manual test | NOT RUN | |
| T06 | Expired code | Rejected with French message and regenerate option | M2 | POST /pairing/redeem | Pairing error/retry state | API + UI test | NOT RUN | |
| T07 | Wrong attempts | Key invalidated after five attempts | M2 | POST /pairing/redeem | Pairing lockout state | Security integration test | NOT RUN | |
| T08 | Administrator override | Only if D1 approved; audit entry with both identities | M2 | POST /pairing/keys; audit event | Admin target-user confirmation | Conditional security test [PENDING D1] | NOT RUN | |
| T09 | Revoked device | Blocked within 15 minutes; clear phone message | M5 | Device revoke, token refresh/API auth | Device status + Android revoked screen | Cross-device integration test | NOT RUN | |
| T10 | Toast with window closed | Notification appears from Notifier | M2 | NotificationQueue + named pipe | Windows toast with Desktop closed | Windows UI automation/manual | NOT RUN | |
| T11 | Notification while logged off | Exactly one summary at next logon | M2 | Queue persistence + notifier logon | Logoff/logon summary | Windows lifecycle test | NOT RUN | |
| T12 | Duplicate prevention | Two timer fires produce one toast | M2 | Unique queue constraint on occurrence/device/offset | Single toast | Scheduler integration test | NOT RUN | |
| T13 | Recurrence across restarts | Exactly one notification per occurrence | M3 | Reminder/occurrence scheduler | Recurring reminder workflow | Unit + restart integration | NOT RUN | |
| T14 | DST transition | No missing or doubled occurrence | M3 | Recurrence/time-zone engine | Calendar around DST change | Time-zone integration test | NOT RUN | |
| T15 | Server sleeps 8 hours | Overdue notifications fire exactly once on wake | M5 | Service recompute + Android local occurrence store | Wake/recovery state | Windows/Android integration | NOT RUN | |
| T16 | Offline phone | Reads cache, fires alarms, queues writes | M5 | Room cache, AlarmManager, outbox | Offline banner and pending item | Android instrumentation | NOT RUN | |
| T17 | Reconnect after a week | Pull, push and conflict screen where needed | M5 | /sync/pull, /sync/push | Sync status + conflict screen | Contract/cross-device test | NOT RUN | |
| T18 | Concurrent edit on two phones | Second push receives 409 and shows conflict screen | M5 | base_revision check, 409 response | Two-version conflict resolution | Sync integration test | NOT RUN | |
| T19 | Delete versus edit | Deletion wins; edit is preserved as conflict note | M5 | Tombstone handling in /sync/push | Deleted record/conflict note | Sync integration test | NOT RUN | |
| T20 | Document versioning | Previous version and checksum retained | M4 | /documents, /documents/{id}/versions | Document version history | Data integration test | NOT RUN | |
| T21 | Large upload | 200 MB raises service memory by under 8 MB | M4 | Streamed blob endpoint, 64 KB chunks | Upload progress | Performance/streaming test | NOT RUN | |
| T22 | Restore on different hardware | All data readable after restore plus Recovery Kit | M5 | /backup/restore, manifest and checksum validation | Restore wizard/report | Physical disaster-recovery drill | NOT RUN | |
| T23 | Restore drill failure | Backup state shows red, not green | M5 | BackupRecord verification result | Backup health dashboard | Integration/fault-injection test | NOT RUN | |
| T24 | Audit tampering | Verification endpoint reports tampering | M4 | GET /audit/verify | Audit integrity screen/report | Security integration test | NOT RUN | |
| T25 | Disk at 95% | Service stays up, uploads blocked, French warning | M5 | Blob upload guard / health | Storage warning state | Fault-injection integration | NOT RUN | |
| T26 | Unicode round trip | French accents, Arabic text and emoji survive storage, sync and search | M4 | Data repositories, sync payloads, search | Forms, document metadata, search | Unit + integration test | NOT RUN | |
| T27 | Performance dataset | Dashboard under 800 ms with 10,000 reminders and 2,000 documents | M3 | Dashboard queries/indexes | Dashboard cold-load | Performance harness; 3-run median | NOT RUN | |
| T28 | Idle observation | Under 90 MB RAM, under 0.5% CPU, zero idle disk writes over 24 h | M1 | Service process | No client connected | 24-hour process monitor | NOT RUN | |
| T29 | Android battery | Under 2% per 24 h over 48 h | M5 | AlarmManager + WorkManager | Screen off/background | dumpsys batterystats | NOT RUN | |
| T30 | Failed migration | Previous binaries start, backup intact, clear message | M5 | Migration runner / PRAGMA user_version | Recovery error message | Migration fault-injection test | NOT RUN | |

## 3. Windows notification tests (V1.2 §6.6)

These seven cases are tracked separately from the 30 acceptance test IDs. They are not silently treated as seven new rows in the V1.2 T01–T30 numbering.

| ID | V1.2 §6.6 case | Pass criterion | Milestone | Architecture trace | Planned test type | Status | Evidence |
|---|---|---|---|---|---|---|---|
| N01 | Window closed | Due reminder produces toast from Notifier | M2 | Service queue → SID pipe → Notifier → AppNotificationManager | Windows UI/lifecycle | NOT RUN | |
| N02 | Logged off | Due reminder creates exactly one summary at next logon | M2 | Persisted queue + per-user logon task | Logoff/logon test | NOT RUN | |
| N03 | Service killed during due window | Exactly one delivery after restart | M2 | Windows Service recovery + durable queue | Crash/restart integration | NOT RUN | |
| N04 | Notifier killed | Service logs absence; delivery resumes on Notifier restart | M2 | Pipe disconnect/reconnect/ack | Process fault injection | NOT RUN | |
| N05 | Two forced timer fires | One toast and one queue row | M2 | Unique occurrence/device/offset constraint | Scheduler concurrency | NOT RUN | |
| N06 | Toast click | Opens Desktop on the correct record | M2 | Notifier click router/deep link | Windows UI automation | NOT RUN | |
| N07 | Focus Assist enabled | In-app centre still shows the item | M2 | Persisted notification history | Windows settings/manual test | NOT RUN | |

## 4. Performance gates and protocol

### Mandatory dataset
3 users; 4 devices; 10,000 reminders over three years; 2,000 documents averaging 400 KB; 500 contracts; 120 vehicles; 50,000 audit rows.

### Targets to measure (not pass claims)

| Metric | V1.2 target | Evidence method | Gate |
|---|---|---|---|
| Service idle working set | <90 MB after 24 h | PerfMon/private working set every 5 min | M1 / T28 |
| Service working set after startup | <70 MB at 60 s | PerfMon | M1 |
| Service under load | <150 MB | PerfMon with specified dataset/activity | M1/M5 |
| Idle CPU | <0.5% average | PerfMon over 24 h | M1 / T28 |
| Sync CPU | <12% average | PerfMon during 1,000-change sync | M5 |
| Idle disk writes | 0 bytes/hour except 5-min heartbeat | Process/disk counters | M1 / T28 |
| Dashboard load | <800 ms | Cold cache, 3 runs, median | M3 / T27 |
| Desktop startup | <1 s first window; <4 s interactive | 10 runs, median | M1/M2 |
| Service startup | <3 s to health response | Reboot measurement | M1 / T02 |
| Notifications | 99.9% within 60 s; zero duplicates | 500 seeded occurrences over 48 h and queue reconciliation | M2/M3 |
| Android battery | <2% per 24 h | 48 h, screen off, 20 alarms, 4 sync cycles, no charger | M5 / T29 |
| Android cold start | <2 s | Physical Android device | M5 |
| Large upload | 200 MB adds <8 MB service memory | Working-set trace while streaming | M4 / T21 |
| Search | <300 ms over 2,000 docs | Timed representative queries | M4 |

### Protocol

1. Physical N100-class PC, 4 GB RAM and SSD; VM figures do not pass.
2. Record private working set every 5 minutes for 24 hours; a positive slope above 1 MB/hour blocks the gate.
3. Measure CPU using Performance Monitor for the service process.
4. Measure startup from process creation to first frame and separately to first data.
5. Dashboard with full dataset, cold cache, three runs and median.
6. Reconcile occurrence table with delivery queue and count duplicates.
7. Android battery over 48 hours with dumpsys batterystats, screen off and default settings.
8. Record machine model, Windows build, dataset version and date.
9. Any regression >15% from the previous milestone blocks the gate until explained in writing.

## 5. Security-specific verification

| Area | Required verification | Milestone |
|---|---|---|
| Password storage | Argon2id parameters and per-user salt | M1/M2 |
| Refresh tokens | Rotation; reuse revokes device family; no plaintext logs | M2 |
| Pairing | 40-bit code, 5 min, single use, 5 attempts, salted hash storage | M2 |
| Permissions | Server-side authorization for every endpoint | M2 onward |
| Blob crypto | Per-generation key separation, unique counter nonces, AAD binding, tamper/truncation/reorder rejection | M4 |
| Recovery | Kit restore on different physical PC; new CA and re-pair | M5 |
| Android cache | Keystore-protected database and no plaintext cache | M5 |
| Revocation | New data blocked within 15 minutes; disclose old cached data limitation | M5 |
| Audit | Hash-chain tamper detection | M4 |
| Disk pressure | Safe upload refusal and service remains healthy at 95% disk | M5 |
| Migration | Newer schema refuses older binary; backup intact on failed migration | M5 |

## 6. Environment and custody checklist

These are runbook questions, not assumed answers:
- Server uptime during working hours and UPS.
- Expected user and Android-device counts.
- Remote access and VPN acceptance.
- BitLocker status.
- Maximum document size and storage growth.
- Recovery Kit physical custodian and location.
- Offline signing-key custodian and medium.
- Arabic interface need within 12 months.
- Existing records to import.
- Applicable Algerian personal-data authority declaration and responsible filer.

## 7. Status summary

- Planned acceptance tests: 30.
- Additional notification architecture tests: 7.
- Executed tests: 0.
- Passed tests: 0.
- Performance measurements: none.
- Screenshots/logs/evidence: none.
- Any future PASS must include actual measurement and evidence; never infer a pass from code existence.