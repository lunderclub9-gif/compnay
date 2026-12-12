# COMPANY GUARD — Traceability Matrix

| Item | Value |
| --- | --- |
| Specification | COMPANY GUARD — Final Master Specification V1.2 |
| Date | 12 December 2026 |
| Status | Skeleton. No test executed. No measurement recorded |
| Rule | A test is never marked passed on an assumption |

## 1. How to use this matrix

1. Every acceptance test, every notification test and every performance budget has one row.
2. `Result` stays `NOT RUN` until a real run on real hardware produces evidence.
3. Every completed row records: machine model, Windows build, dataset version, date, observer.
4. A budget without a recorded run is unverified.
5. A regression above 15 % against the previous milestone blocks the gate until explained in writing.

## 2. Acceptance tests (V1.2 §19, 30 tests)

The milestone column follows V1.2 §19. V1.2 §18 gives shorter lists: its M4 list omits T24 and its M5 list omits T30. The plan keeps the §19 assignment and records the difference in `IMPLEMENTATION_PLAN.md` §37, finding S1. No test is dropped.

| # | Test | Pass criterion | Milestone | Requirement | Endpoint or component | Screen | Result | Evidence |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| T01 | Clean install on Windows 11 with no .NET | Under 10 minutes without a terminal | M1 | §13 | Installer | First-run wizard | NOT RUN | — |
| T02 | Service survival | Automatic start after reboot and after a crash | M1 | §6.4, §13 | Service host, recovery settings | — | NOT RUN | — |
| T03 | Persistent login | No password after closing the app and restarting Windows | M2 | §8.1 | `/auth/refresh`, DPAPI store | Sign-in | NOT RUN | — |
| T04 | Sign out and revoke | Next launch asks for a password; session gone from the server list | M2 | §8.1, §8.4 | `/auth/logout`, `/devices` | Devices | NOT RUN | — |
| T05 | Pairing | Phone paired under two minutes to the correct account | M2 | §8.2 | `/pairing/keys`, `/pairing/redeem` | Pairing (Figure 5) | NOT RUN | — |
| T06 | Expired code | Rejected with a French message and a regenerate option | M2 | §8.2 | `/pairing/redeem` | Pairing | NOT RUN | — |
| T07 | Wrong attempts | Key invalidated after five attempts | M2 | §8.2 | `/pairing/redeem` | Pairing | NOT RUN | — |
| T08 | Administrator override | Only if D1 approved; audit entry with both identities | M2 | §8.3 (D1 PENDING) | `/pairing/keys` | Pairing | NOT RUN — blocked by D1 | — |
| T09 | Revoked device | Blocked within 15 minutes; clear phone message | M5 | §8.4 | `/devices/{id}`, sync | Android alerts | NOT RUN | — |
| T10 | Toast with window closed | Notification appears from the notifier | M2 | §6.2, §6.6 | Notifier, pipe | Windows toast | NOT RUN | — |
| T11 | Notification while logged off | Exactly one summary at next logon | M2 | §6.4 | Scheduler, queue | Notification centre | NOT RUN | — |
| T12 | Duplicate prevention | Two timer fires produce one toast | M2 | §6.5 | Unique constraint | — | NOT RUN | — |
| T13 | Recurrence across restarts | Exactly one notification per occurrence | M3 | §10.2 | Recurrence engine | Reminders | NOT RUN | — |
| T14 | DST transition | No missing or doubled occurrence | M3 | §10.2 | Recurrence engine | Reminders | NOT RUN | — |
| T15 | Server sleeps 8 hours | Overdue notifications fire exactly once on wake | M5 | §14.3 | Scheduler | Notification centre | NOT RUN | — |
| T16 | Offline phone | Reads cache, fires alarms, queues writes | M5 | §11.3 | Room cache, outbox | Android home | NOT RUN | — |
| T17 | Reconnect after a week | Pull, push, conflict screen where needed | M5 | §11.6 | `/sync/pull`, `/sync/push` | Conflict screen | NOT RUN | — |
| T18 | Concurrent edit on two phones | Second push receives 409 and shows the conflict screen | M5 | §11.6 | `/sync/push` | Conflict screen | NOT RUN | — |
| T19 | Delete versus edit | Deletion wins; the edit is preserved as a conflict note | M5 | §11.6 | Tombstone handling | Conflict screen | NOT RUN | — |
| T20 | Document versioning | Previous version and checksum retained | M4 | §10.6 | `/documents/{id}/versions` | Documents | NOT RUN | — |
| T21 | Large upload | 200 MB raises service memory by under 8 MB | M4 | §7.5, §10.6 | Blob writer | Documents | NOT RUN | — |
| T22 | Restore on different hardware | All data readable after restore plus recovery kit | M5 | §9.2 | Backup engine, restore | Restore screen | NOT RUN | — |
| T23 | Restore drill failure | Backup state shows red, not green | M5 | §12 | Restore drill | Dashboard status | NOT RUN | — |
| T24 | Audit tampering | Verification endpoint reports it | M4 | §17 | `/audit/verify` | Paramètres | NOT RUN | — |
| T25 | Disk at 95 % | Service stays up, uploads blocked, French warning | M5 | §7.2, §10.6 | Upload guard | Documents | NOT RUN | — |
| T26 | Unicode round trip | French accents, Arabic text and emoji survive storage, sync and search | M4 | §15 | Storage, `/search` | Search panel | NOT RUN | — |
| T27 | Performance dataset | Dashboard under 800 ms with 10 000 reminders and 2 000 documents | M3 | §7.2, §7.4 | Dashboard query | Dashboard (Figure 2) | NOT RUN | — |
| T28 | Idle observation | Under 90 MB RAM, under 0.5 % CPU, zero disk writes over 24 h | M1 | §7.2 | Service | — | NOT RUN | — |
| T29 | Android battery | Under 2 % per 24 h over 48 h | M5 | §7.2 | Android alarms, sync | Android settings | NOT RUN | — |
| T30 | Failed migration | Previous binaries start, backup intact, clear message | M5 | §13, §17 | Updater, migrations | Update message | NOT RUN | — |

## 3. Notification tests (V1.2 §6.6, seven scenarios)

| # | Scenario | Pass criterion | Milestone | Component | Result | Evidence |
| --- | --- | --- | --- | --- | --- | --- |
| N1 | Window closed | A due reminder still produces a toast from the notifier | M2 | Notifier, pipe | NOT RUN | — |
| N2 | Logged off | Exactly one summary at next logon, no duplicates | M2 | Scheduler, queue | NOT RUN | — |
| N3 | Service killed during a due window | Exactly one delivery after restart | M2 | Recovery, unique constraint | NOT RUN | — |
| N4 | Notifier killed | The service logs the absence and delivery resumes when it restarts | M2 | Pipe server, logging | NOT RUN | — |
| N5 | Two forced timer fires | One toast, one queue row | M2 | Unique constraint | NOT RUN | — |
| N6 | Toast click | Opens the desktop application on the correct record | M2 | Click router, AUMID | NOT RUN | — |
| N7 | Focus Assist enabled | The in-application centre still shows the item | M2 | Notification centre | NOT RUN | — |

## 4. Performance budgets (V1.2 §7.2)

| Metric | Target | Milestone | Result | Machine | Build | Dataset | Date |
| --- | --- | --- | --- | --- | --- | --- | --- |
| Service idle RAM | under 90 MB private working set, 24 h after start, no client | M1 | NOT MEASURED | — | — | — | — |
| Service RAM after startup | under 70 MB, 60 s after start | M1 | NOT MEASURED | — | — | — | — |
| Service RAM under load | under 150 MB, 10 000 reminders, 2 000 documents, 20 devices, one hour | M5 | NOT MEASURED | — | — | — | — |
| Idle CPU | under 0.5 % average over 24 h | M1 | NOT MEASURED | — | — | — | — |
| CPU during sync | under 12 % average, 1 000 changes | M5 | NOT MEASURED | — | — | — | — |
| Idle disk writes | 0 bytes/hour excluding the 5-minute heartbeat | M1 | NOT MEASURED | — | — | — | — |
| Dashboard load | under 800 ms, cold cache | M3 | NOT MEASURED | — | — | — | — |
| Desktop startup | under 1 s to first window, under 4 s to interactive, median of 10 | M2 | NOT MEASURED | — | — | — | — |
| Service startup | under 3 s to first health response after reboot | M1 | NOT MEASURED | — | — | — | — |
| Notification reliability | 99.9 % within 60 s, zero duplicates, 500 occurrences over 48 h | M3 | NOT MEASURED | — | — | — | — |
| Occurrence generation | 10 000 reminders under 50 ms | M3 | NOT MEASURED | — | — | — | — |
| Search | under 300 ms over 2 000 documents | M4 | NOT MEASURED | — | — | — | — |
| Upload memory growth | 200 MB upload raises service memory under 8 MB | M4 | NOT MEASURED | — | — | — | — |
| Initial Android sync | under 90 s on LAN | M5 | NOT MEASURED | — | — | — | — |
| Android battery | under 2 % per 24 h over 48 h | M5 | NOT MEASURED | — | — | — | — |
| Android cold start | under 2 s | M5 | NOT MEASURED | — | — | — | — |
| Release 1.1 sync | 1 000 changes under 5 s | 1.1 | NOT MEASURED | — | — | — | — |

## 5. Mandatory dataset record (V1.2 §7.4)

Filled once per measurement campaign. A run without this record is not evidence.

| Item | Required value | Recorded |
| --- | --- | --- |
| Users | 3 | — |
| Devices | 4 | — |
| Reminders | 10 000 over three years | — |
| Documents | 2 000 averaging 400 KB | — |
| Contracts | 500 | — |
| Vehicles | 120 | — |
| Audit rows | 50 000 | — |
| Dataset version | Assigned by the harness | — |
| Machine model | N100-class, physical | — |
| RAM | 4 GB minimum | — |
| Disk | SSD | — |
| Windows build | Windows 11 | — |
| Run date | — | — |
| Observer | — | — |

## 6. Pending decisions in the test set

| Decision | Status | Test affected | Effect |
| --- | --- | --- | --- |
| D1 | PENDING | T08 | T08 cannot run until D1 is approved. If refused, T08 is retired and pairing binds to the signed-in account only |
| D2 | PENDING | T01 (first-run path) | With D2, the wizard cannot be skipped. Without D2, a skip path exists with a permanent red warning and must be tested instead |
| D3 | PENDING | T03 (lock behaviour) | With D3, an idle lock is tested. Without D3, only manual lock is tested |
| D4 | PENDING | T03–T12 | If refused, these move to release 1.1 and are removed from the release 1.0 gate |
| D5 | PENDING | T04 (related reset path) | With D5, the admin reset is tested. Without D5, the reset-code path is tested |
| D6 | PENDING | Visual review only | No acceptance test changes. Colour sign-off waits for D6 |
| D7 | PENDING | Release 1.1 rows | If refused, the release 1.1 promotion rows move into the release 1.0 gate |

## 7. Coverage against the specification

| Specification section | Covered by | Status |
| --- | --- | --- |
| §2 Scope boundaries | Owner review of the scope table in the plan | Planned |
| §4 Roles and permissions | Permission checks in every integration test; no dedicated acceptance test exists | Planned |
| §5 Architecture and process rules | T02, T28, notification tests | Planned |
| §6 Windows notifications | N1–N7, T10–T12 | Planned |
| §7 Performance | All rows of §4, T21, T27, T28, T29 | Planned |
| §8 Accounts, sessions, pairing | T03–T09 | Planned |
| §9 Encryption, keys, recovery | T20, T22, nonce tests | Planned |
| §10 Functional modules | T13, T14, T18, T20, T24, T26, T27 | Planned |
| §11 Android synchronisation | T09, T16–T19 | Planned |
| §12 Backup and disaster recovery | T22, T23 | Planned |
| §13 Installation and updates | T01, T30 | Planned |
| §14 Operational requirements | T15, T25 | Planned |
| §15 French interface and localisation | T06, T26, plus a native French review at M2 | Planned |
| §16 Visual identity | Visual review per screen, blocked for colour by D6 | Planned |
| §17 Data model | Migration tests, T20, T24, T30 | Planned |
| §18 Roadmap gates | Milestone mapping above | Planned |
| §19 Acceptance tests | Rows T01–T30 | Planned |

## 8. Change control

- This file is updated only with evidence or with an approved decision.
- A row moves from `NOT RUN` to `PASSED` only with machine, build, dataset version, date and observer recorded.
- A row may move to `FAILED` without evidence, because a failure needs no proof of success.
- Removing a row requires an owner decision and a new specification revision.

## M4/M5 Update (2026-12-12)
- M4 backend implemented and tested (RecordEndpointTests PASS).
- M5 backend sync/backup implemented; Android blocked (no SDK).
