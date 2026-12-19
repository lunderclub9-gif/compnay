# COMPANY GUARD — Current Architecture and Remote Connectivity Assessment

Date: 2026-12-19
State: current integrated V1 tree on `main` + tag `v1` at `b551801`; application code reviewed against remote `feature/company-guard-v1-final-release` tip `280835e`.

## 1. Actual current architecture diagram

### Trusted company host
```
Windows PC (company host)
├─ CompanyGuard.Service.exe
│   ├─ SQLite database (WAL, foreign_keys, migrations 0001–0008)
│   ├─ Identity: users, roles, permissions, devices, sessions, pairing keys, device revocation
│   ├─ Reminders, occurrences, calendar
│   ├─ Records: contracts, tasks, documents, versions, blobs, assets, maintenance
│   ├─ Sync: /api/v1/sync/pull, /api/v1/sync/push
│   ├─ Backup: run, list, verify, restore, prune
│   ├─ Notifications: queue + named pipe to notifier
│   ├─ Setup: first-run token + admin account creation
│   └─ Security: Argon2, DPAPI DEK, TLS private CA, blob AES-256-GCM chunked
├─ CompanyGuard.Desktop.exe
│   ├─ WPF shell, login, dashboards, record screens, trash, backup, settings
│   ├─ Calls the Windows service over HTTPS
│   └─ Durable offline outbox for reminders/tasks/contracts/documents/assets
└─ CompanyGuard.Notifier.exe
    └─ One instance per interactive user session
    └─ Receives notifications over a SID-guarded named pipe
```

### Mobile companion
```
Android phone
├─ Keystore-backed token and settings storage
├─ SQLCipher Room database: reminders, outbox, sync state, conflicts, V1 record projections
├─ Encrypted file store for pending uploads
├─ Compose UI: login, dashboard, reminders, V1 records
├─ Sync worker: pull then push, outbox drain, retry/backoff
└─ Notification worker: local reminder/alarm delivery with dedup markers
```

### Current data paths
```
Desktop app ──HTTPS (pinned TLS)──> Windows service (loopback/LAN)
Android phone ──HTTPS (pinned TLS)──> Windows service (saved server address)
Windows service ──named pipe──> Notifier process
```

There is **no** Supabase client in the inspected sources. There is **no** Realtime channel, **no** Supabase Storage path, and **no** Supabase authentication flow in the code.

## 2. Actual Supabase integration status

Status: **NOT PRESENT IN THE REPOSITORY.**

I searched for Supabase identifiers, configuration files, environment entries, and SDK usage. None were found in a way that indicates active integration.

What exists is a self-hosted Windows service architecture. Supabase is not currently used for:
- authentication
- pairing authorization
- device registration
- rendezvous
- synchronization coordination

See `docs/SUPABASE_INTEGRATION_STATUS.md` for the detailed inspection.

## 3. Exact Windows-to-Supabase communication path

There is **no** Windows-to-Supabase path in the inspected code.

If Supabase were added in the future, that path would have to be defined explicitly. For example:
- Does the Windows service call Supabase directly, or only the Android app?
- Which Supabase features are used, and for which flows?
- What data stays in the Windows SQLite database, and what, if anything, is mirrored to Supabase?

Until that is defined and approved, there is no Windows-to-Supabase communication path to document.

## 4. Exact Android-to-Supabase communication path

There is **no** Android-to-Supabase path in the inspected code.

Current Android backend path:
- `ServiceLocator.apiService()` builds a Retrofit client from `settings.serverBaseUrl` plus the optional `settings.certificatePin`.
- That client talks to the Windows host, not to Supabase.
- Auth tokens, refresh, logout, sync, and V1 record APIs all target the saved Windows host address.

If Supabase were used, the Android path would need:
- the non-secret Supabase project URL
- the selected Supabase features
- a clear rule for which requests go to Supabase and which go to the Windows host

There is no such path today.

## 5. How Android reaches the Windows host remotely today

Current reality: **it does not have a general remote reachability path by design.**

Today:
- The Windows service binds only loopback and the local LAN interface.
- The firewall rule opens LAN port `7443` on the local subnet only.
- Android saves the server address entered by the user.
- The saved address is usually a LAN address or a locally reachable address.

That means:
- If Windows and Android are on the same LAN, the saved LAN address can work.
- If Windows and Android are on different networks, the current code has no built-in mechanism to reach the Windows PC automatically.
- There is no dynamic public IP handling, no DNS update, no relay, and no Realtime rendezvous in the code.

## 6. Whether the current design supports NAT and changing public IP

**Not in the current code.**

The current design supports:
- loopback access for the desktop
- LAN access for paired phones on the same local network

The current design does **not** support:
- reaching the Windows host from a different network automatically
- changing public IPs
- inbound connectivity through NAT without an explicit external mechanism

This is a deliberate constraint in the existing plan documents, which state there is no UPnP, no automatic port forwarding, and no inbound internet dependency.

## 7. What is missing for secure remote connectivity

To meet the stated requirement, the following is missing today:

1. **Supabase integration is not present**, so there is no Supabase rendezvous or coordination path to use.
2. **Even with Supabase**, a pairing key and a database or Realtime channel do not by themselves create a secure TCP path from Android to a Windows service behind NAT. Supabase can carry messages and state, but it does not automatically make the Windows TLS API reachable from outside the LAN.
3. **Android first run is not pairing-key-only** in the current Android login flow. The phone still has a server address field.
4. **No automatic reconnection path** exists for cross-network reachability, because the phone only knows a saved address.
5. **No NAT traversal or public-IP coordination** exists in the code.

So the gap is not only Supabase wiring. It is also architectural: the app needs a defined way for the phone to find and reach the trusted Windows host without manual address entry.

## 8. Smallest safe implementation plan

### Step 1: Decide the true role of Supabase
- Confirm which Supabase products are approved and for what purpose.
- Keep the Windows SQLite database and Windows authorization as the authority.
- Do not move the company database to Supabase.
- Do not bypass Windows authorization.

### Step 2: Define the remote-connectivity data path
Choose one of these with owner approval:
- **Option A:** Supabase carries only rendezvous/status and maybe lightweight coordination, while the actual API traffic still goes to the Windows host through a reachable address. This still needs a way for the phone to get a reachable Windows address without manual entry.
- **Option B:** Supabase also carries the application traffic for the flows it can safely host, reducing direct cross-network Windows exposure. This changes the architecture and must be approved.
- **Option C:** Another approved free, secure rendezvous/relay mechanism is used instead of or alongside Supabase. This must be justified and approved.

I will not invent a path. I will prove whichever path is chosen.

### Step 3: Implement the approved rendezvous/coordination layer
- Add only the Supabase features that are approved.
- Store only non-secret configuration in the repo if needed.
- Never put service-role keys or other secrets in the Android APK or in source.

### Step 4: Implement pairing-key-only Android first run
- Replace the manual server address field with a flow where the phone gets what it needs from the approved coordination path during pairing.
- Keep:
  - one field: Clé de connexion
  - one button: Connecter mon téléphone
  - Keystore-backed credentials
  - persistent session
  - automatic reconnection
  - no repeated pairing key entry after success

### Step 5: Prove the data path
- Test across two different networks, not only on the same LAN.
- Test with the Windows host’s address changing where relevant.
- Test revocation and reconnection.
- Record what passed, what failed, and what still requires physical devices.

## 9. What can be tested automatically and what needs physical devices

### Can be tested here, without a phone or Windows hardware
- Repository inspection and code review
- Contract and workflow consistency checks
- Backend logic review against permissions, pairing, revocation, sync conflict, and backup safety
- Documenting missing configuration and missing data paths

### Need Windows hardware
- Service install, startup, reboot, notifications, installer lifecycle
- Real TLS listener behavior on the target machine
- Backup/restore acceptance
- Performance measurements on N100 / 4 GB

### Need a real Android device or emulator with network control
- Pairing-key-only first run
- Remote reachability across networks
- Offline reminders after restart and app update
- Device revocation and reconnection behavior
- Android APK build and signing

## 10. Honest conclusion

The current architecture is a Windows-hosted TLS service with a local-first desktop app and an Android companion that talks to a saved server address. Supabase is **not** integrated in the code.

That architecture is coherent for LAN and local-first use. It does **not** yet meet the cross-network, pairing-key-only, no-manual-address requirement, because there is no implemented path for the phone to discover or reach the Windows host across networks without manual entry.

Until the approved Supabase role is confirmed and a real rendezvous/reachability path is implemented and proven, remote connectivity should be reported as **not yet implemented**, not as working by assumption.
