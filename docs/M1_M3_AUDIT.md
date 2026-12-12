# COMPANY GUARD — M1–M3 Audit

Date: 2026-12-12. Branch audited: feature/company-guard-m3 (head 7680d63).
Verification host: Linux x64, .NET SDK 10.0.405, EnableWindowsTargeting=true.
Baseline tests on this branch: Service 63 passed / 0 failed / 6 skipped (Windows-only); Domain/Data pass.

## 1. Scope

This document compares the actual M1, M2 and M3 implementation against the
COMPANY GUARD — Final Master Specification V1.2 and the implementation plan.

## 2. M1 — Foundation

| Requirement | Status | Evidence |
|---|---|---|
| Repository builds on Linux with EnableWindowsTargeting | PASS | dotnet build green |
| SQLite migrations forward-only numbered | PASS | 0001_core.sql |
| Argon2id password hashing | PASS | Argon2PasswordHasher |
| DPAPI key storage | PASS (Windows-only) | DataEncryptionKeyStore; test skipped on Linux |
| Private CA and TLS | PASS | PrivateCertificateAuthority |
| Recovery kit export/verify | PASS | RecoveryKitService + tests |
| Nonce lifecycle durable ledger | PASS | NonceLedger + tests |
| Windows App SDK notifier (unpackaged) | PASS (code present) | Notifier project |
| Protected named pipe SID-only | PASS | NotificationPipeSecurity |
| Service runs as virtual account with ACLs | PASS (installer) | AclHardener |
| First-run wizard D2 gate (3 states) | PASS | RecoveryKitPolicy |
| Owner decisions register | PASS | OwnerDecisions.cs |
| Memory/CPU budgets on N100 | NOT TESTED | Needs real hardware |

## 3. M2 — Identity, sessions, pairing, notifications

| Requirement | Status | Evidence |
|---|---|---|
| Login with Argon2 | PASS | AuthEndpoints |
| Access token 15 min, refresh 30 days rotating | PASS | IdentityStore.RotateRefresh |
| Refresh reuse detection revokes family | PASS | AuthEndpointTests |
| Logout | PASS | |
| /me | PASS | |
| Device list and revoke | PARTIAL | DevicesForUser only lists own user; DeviceRead permission not honoured to list all (code has empty branch) |
| Pairing code format CG-XXXX-XXXX | FAIL | Current: 6-digit numeric, 10-min default. Spec: CG-XXXX-XXXX Crockford Base32, 40-bit entropy, 5-min, one-time, 5 attempts invalidation, rate limiting |
| Pairing expiry | FAIL | 10 min default instead of 5 min |
| One-time redemption | PASS | IsUsed check |
| 5 failed attempts invalidation | PARTIAL | AttemptCount checked >=5 but never invalidated/blocked beyond; no rate limiting |
| Rate limiting | FAIL | Not implemented |
| Admin pairing for another user (D1 approved) | PASS | TargetUserId + DevicePairOther |
| Admin password reset (D5 approved) | NOT IMPLEMENTED | No reset endpoint beyond reset-code flow |
| Windows Hello unlock | NOT IMPLEMENTED | Endpoint declared, no logic |
| Notification queue states | PASS | |
| Automatic lock after 10 min (D3 approved) | NOT IMPLEMENTED | No idle watcher |

## 4. M3 — Reminders, recurrence, calendar

| Requirement | Status | Evidence |
|---|---|---|
| Reminder CRUD | PASS | ReminderEndpoints |
| Occurrences | PASS | GenerateOccurrences |
| Daily recurrence | PASS | Expand daily |
| Weekly recurrence (chosen weekdays) | PASS | weekly: |
| Monthly day-of-month | PASS | monthly:day |
| Monthly nth-weekday | FAIL | Not implemented |
| Yearly recurrence | FAIL | Not implemented |
| Interval-based recurrence | DEFERRED (Release 1.1) | Per plan |
| Notification offsets (at time, 1/3/7/30 days, custom) | FAIL | No offset field on Reminder or occurrence; no offset planner |
| Priorities Normale/Importante/Critique | PASS | ReminderPriority enum matches |
| Snooze | PASS | |
| Completion | PASS | |
| Postpone | PARTIAL | Endpoint mapped, store has no Postpone method (not wired) |
| Calendar endpoints | PASS | /calendar |
| Occurrence duplicate prevention | PASS | UNIQUE(reminder_id,due_at_utc) |
| Time zones / DST | PARTIAL | Stored as UTC with fixed offset; no per-device TZ handling or DST test |
| Occurrence generation 60-day window | PASS | |
| Overdue task notification once per day | N/A (tasks not yet) | M4 |

## 5. Confirmed gaps to fix before M4

1. M2 pairing code must become CG-XXXX-XXXX (Crockford Base32, 40-bit entropy), 5-min expiry, one-time, 5-attempt invalidation, rate limiting.
2. M2 admin password reset endpoint (D5 approved).
3. M3 monthly nth-weekday and yearly recurrence.
4. M3 notification offsets (schema + planner) — required by spec; defer only if documented. Decision: implement offset column in 0003? Migration already applied; add in 0004 or new. For M4 scope, add reminder_notification_offset support in records migration? Actually belongs to schedule. Since 0003 is shipped, add a small 0003b? Plan says forward-only numbered; add 0004_records can include notification offset table for reminders. Simpler: add columns to reminder via 0004? Cross-module. We'll add notification_offset_minutes to reminder in a new migration 0004? Plan assigns 0004 to records. Acceptable to add reminder offset column there as hardening. Alternatively keep in scope M3 fix branch. Decision: fix M3 on current branch before M4: add monthly nth-weekday + yearly to Expand (no schema change needed, rule string encodes). Offsets require schema; defer to M4 migration with a reminder_offset column, noted as PARTIAL until then.

## 6. Items requiring physical hardware (NOT RUN)

- Windows 11 VM wizard, toast delivery/activation, installer lifecycle, SCM reboot, memory/CPU budgets, T01/T02/T28.
- DPAPI round trip (skipped on Linux).
- Named pipe DACL tests (skipped on Linux).

## 7. Exit criteria for M3

M3 is PARTIAL: core CRUD/recurrence/calendar pass; yearly, nth-weekday, offsets, DST tests remain.
