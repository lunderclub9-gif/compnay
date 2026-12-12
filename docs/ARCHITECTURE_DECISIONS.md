# COMPANY GUARD — Architecture Decisions

**Source of truth:** COMPANY GUARD — Final Master Specification V1.2  
**Repository:** lunderclub9-gif/compnay  
**Branch:** feature/company-guard-v1  
**Status:** Proposed implementation decisions; no product decision is approved by this file.

## 1. Decision governance

An ADR records a technical choice, alternatives, constraints, consequences and revisit conditions. A technical recommendation does not approve a pending owner decision. No ADR may silently change product scope, release boundaries, data-protection rules or user experience requirements from V1.2.

The following five ADRs are proposals to be reviewed before implementation. ADR-004 is especially security-sensitive and must pass nonce-uniqueness, tamper, interruption and restore tests before the blob store is used for real data.

## ADR-001 — SQLite access and migrations

**Status:** Proposed  
**Decision:** Use Microsoft.Data.Sqlite with hand-written, numbered, forward-only SQL migrations and PRAGMA user_version. Do not introduce EF Core in the initial persistence layer.

### Context
The minimum baseline is Windows 11 on a physical N100-class machine with 4 GB RAM. The service must remain below the specified idle memory and CPU budgets and have predictable startup.

### Alternatives
1. Microsoft.Data.Sqlite + explicit SQL/repositories.
2. EF Core with SQLite provider.
3. A different database engine.

### Rationale
The proposed direct SQLite access path keeps the runtime/dependency surface small and makes migration SQL, transaction boundaries and query plans explicit. This is a performance and control hypothesis, not a measured result.

### Consequences
- Repositories own parameterised SQL; no string-concatenated SQL.
- Migration scripts are numbered, immutable after release and applied transactionally.
- PRAGMA user_version is checked at service startup.
- A pre-migration backup is mandatory.
- A database newer than the binaries causes fail-closed startup with a French recovery message.
- Integration tests cover every migration from an empty database and from each prior supported schema.
- FTS5 is not a hard dependency in the initial search design; use measured indexed queries.

### Revisit conditions
Revisit only if measured query complexity, maintainability or performance show a concrete need. Any engine/provider change requires a new ADR, migration plan and restore compatibility tests.

## ADR-002 — WPF MVVM toolkit

**Status:** Proposed  
**Decision:** Use CommunityToolkit.Mvvm for WPF view models, observable properties and commands.

### Context
The WPF desktop client is a native UI over the service API. The UI must stay responsive on 4 GB systems and keep business logic out of views.

### Alternatives
1. CommunityToolkit.Mvvm.
2. Hand-written MVVM base/command framework.
3. A heavier dependency-injection or MVVM framework.

### Rationale
Source generators reduce repetitive code without requiring a large runtime framework. Keep view models testable and independent from SQLite.

### Consequences
- XAML views bind to view models and typed command interfaces.
- API contracts/services are injected behind interfaces.
- No view or view model opens the database.
- Avoid runtime reflection in frequently used paths.
- Test validation, command availability, loading/error/empty states and accessibility.

### Revisit conditions
Revisit only if a concrete WPF requirement cannot be met cleanly or measured startup/working-set impact is unacceptable.

## ADR-003 — Service-to-Notifier IPC

**Status:** Proposed  
**Decision:** Use a Windows named pipe per interactive user SID, with explicit message framing, delivery acknowledgement and server-side SID validation.

### Context
A Windows service runs in Session 0 and cannot display a toast in a user's interactive session. The Notifier runs per logged-in user, must remain idle without polling and receives due notifications from the Service.

### Alternatives
1. Named pipes with per-SID ACLs.
2. Localhost HTTP/WebSocket.
3. Keep the entire Desktop process permanently running.

### Rationale
Named pipes are local IPC suited to a service/user-session boundary. They avoid a permanent local network listener for notification delivery and support blocking reads.

### Consequences
- Pipe ACL grants access only to the intended user SID and service identity.
- Notifier announces its SID on connection; Service verifies it before sending user-specific events.
- Messages include protocol version, message ID, queue item ID and payload; acknowledgements are idempotent.
- Disconnect/crash leaves notifications queued; reconnect replays pending work without duplicates.
- No user notification is rendered by Session 0.
- Pipe names are not treated as a secret or an authorization mechanism; the OS ACL and server-side identity check enforce access.

### Revisit conditions
Revisit if Windows session behaviour or notification-host integration cannot pass N01–N07 and T10–T12 on supported Windows 11 systems.

## ADR-004 — Chunked AES-256-GCM blob encryption and nonce uniqueness

**Status:** Proposed; security review required before implementation  
**V1.2 requirement:** Encrypted content-addressed blobs using AES-256-GCM with a unique nonce; 64 KB streaming chunks and <8 MB service memory growth for a 200 MB upload.

### Security invariant
A nonce must never repeat under the same AES-GCM key. Every chunk is authenticated, and a chunk cannot be moved between blobs, versions or positions.

### Candidate considered and rejected as insufficient
A 32-bit random prefix plus a 64-bit chunk counter is not, by itself, a deterministic uniqueness guarantee across many independently encrypted blobs if all blobs use the same key. The 32-bit prefix can collide. It must not be adopted with a claim of guaranteed uniqueness.

### Proposed implementation direction
1. Retain the root DEK protected and backed up according to V1.2.
2. For each blob generation, derive a separate 256-bit blob-version key using HKDF-SHA-256 from the root DEK and a unique, immutable blob-generation identifier as context. Persist the generation identifier and key-version metadata with the authenticated blob header.
3. Use a monotonically increasing 96-bit counter as the GCM nonce for each chunk under that blob-version key, starting at zero. Encode it unambiguously and authenticate the chunk index, blob ID, document/version ID, format version and expected chunk length as associated data.
4. Never reuse a blob-generation identifier/key. Re-encryption, restore rewrite or key rotation receives a new generation identifier and therefore a new derived key.
5. Counter exhaustion, malformed header, duplicate chunk index or unexpected chunk order fails closed. The implementation must refuse to continue rather than wrap the counter.
6. A final authenticated manifest binds chunk count, total plaintext length, content checksum, blob/version identity and key version.
7. Content-addressed deduplication may reuse an already verified encrypted object only when the object identity and key metadata remain valid. Do not re-encrypt identical content under the same blob-generation key.

The exact KDF input encoding, generation-ID entropy/uniqueness policy, header format, AAD encoding and backup/restore semantics are implementation details to be specified and reviewed before code. They must not be guessed ad hoc during feature work.

### Tests required
- Encrypt a 200 MB file in 64 KB chunks; verify service memory growth <8 MB.
- Assert distinct 96-bit nonce values for every chunk under each derived key.
- Encrypt multiple blobs and versions; verify generation keys differ and nonce spaces are independently scoped.
- Tamper with a byte, reorder chunks, truncate a chunk, duplicate an index and move a chunk between blobs; every case must fail authentication.
- Interrupt upload and retry; verify no nonce/key-generation reuse.
- Restore on another physical PC with the Recovery Kit; verify old content decrypts and new writes use new generation IDs/keys as required.
- Test key rotation and old-version read access.
- Verify no plaintext document content is written to cache, logs or temporary files beyond the explicitly approved preview pipeline.

### Consequences and open points
- Additional authenticated metadata is required in the blob header/manifest.
- The key derivation and generation metadata must be covered by backup and restore.
- This design is a proposed implementation mechanism for the existing V1.2 requirement; it does not weaken AES-GCM or the unique-nonce rule.
- Do not ship real document storage until a security review has checked the KDF inputs, counter encoding, nonce uniqueness, failure handling and restore flow.

### Revisit conditions
Any change to cipher mode, chunk format, KDF, key hierarchy, nonce construction, content-addressing or restore semantics requires a new ADR and full cryptographic test rerun.

## ADR-005 — Windows installer choice

**Status:** Open comparison; no tool selected  
**Decision to make:** Choose between WiX Burn and Inno Setup after an M1 installer spike. Do not select solely from familiarity.

### Requirements
- Install/uninstall the Windows Service safely.
- Install Desktop and Notifier.
- Register per-user Notifier logon task and AUMID/notification registration.
- Create/remove the one configured LAN firewall rule.
- Support upgrade, staged binary swap, backup, migration, health check and rollback.
- Preserve C:\ProgramData\CompanyGuard data on uninstall unless the owner explicitly selects data deletion.
- Produce a signed EXE installer; MSIX is not used for service lifecycle in Release 1.0.
- Document license, build reproducibility, signing and offline-key custody.

### Evaluation criteria
1. Service installation and recovery actions.
2. Per-user logon task and AUMID registration.
3. Upgrade/rollback and interrupted-install recovery.
4. Uninstall safety and data preservation.
5. Signing, reproducibility, licensing and maintenance.
6. Installer size, runtime requirements and performance on 4 GB hardware.

### Consequences
M1 creates a small prototype of the actual install/uninstall/upgrade lifecycle before selecting the final packaging tool. The choice and test evidence are recorded in a follow-up ADR before installer productionisation.

## 2. Seven owner decisions — all PENDING

These decisions are not approved by this document. The recommendation column is advisory only. No pending implementation path may be merged as an approved default.

| ID | Decision | Recommendation | Gate | If not approved |
|---|---|---|---|---|
| D1 | Administrator may bind pairing key to another user | Approve with explicit confirmation and audit event naming both identities | M2 pairing slice | Pairing key binds only to currently signed-in account |
| D2 | Recovery Kit export is mandatory with no skip | Approve | M1 first-run wizard | Skip option exists with a permanent red warning |
| D3 | Automatic lock after 10 minutes idle | Approve | M2 session slice | Lock remains manual |
| D4 | Include authentication and pairing in Release 1.0 (+2 weeks) | Approve | Must resolve before M2 starts | Move auth/pairing to Release 1.1; Release 1.0 ships without phones |
| D5 | Administrator may reset an employee password without old password | Approve with audit | M2 admin slice | Reset requires employee's own reset code |
| D6 | Bleu Gardien is the official visual identity | Approve | Before a selected theme file is written | Alternative palette adopted; build tokens palette-agnostic |
| D7 | Defer advanced synchronisation to Release 1.1 | Approve | Must resolve before M5 scope and Release 1.0 schedule are fixed | Release 1.0 extends by four weeks |

### D1 — Target account for pairing
If approved, administrator selects a different target account, confirms the target in Windows, Service records audit event with initiating and target identities, and phone displays target account before confirmation. Otherwise, pairing stays bound to signed-in account.

### D2 — Recovery Kit skip
If approved, first-run cannot finish without export and verification. Otherwise, skip is available but the dashboard carries a permanent red warning until a verified kit exists.

### D3 — Automatic idle lock
If approved, lock after 10 minutes idle. Otherwise, only manual lock is provided. Lock, sign out and revoke remain distinct actions either way.

### D4 — Authentication and pairing in Release 1.0
If approved, include M2 and the phone pairing scope in Release 1.0; schedule includes the stated additional two weeks. If not approved, move auth/pairing to Release 1.1 and explicitly ship Release 1.0 without phones. Resolve before M2 starts.

### D5 — Administrator password reset
If approved, an authorised administrator can reset an employee password without the old password; audit the action and invalidate sessions as specified. Otherwise, employee's own reset code is required.

### D6 — Official palette
Bleu Gardien remains recommended but not approved. Design tokens and resource keys may be created without final colour values. Do not write the final theme file before decision. If rejected, owner must select the alternative palette; do not silently guess which alternative.

### D7 — Advanced synchronisation release boundary
If approved, advanced sync remains Release 1.1 after all M5 and Release 1.0 gates pass. If rejected, revise Release 1.0 schedule by four weeks before M5 scope is fixed.

## 3. Environment questions for the owner/runbook

These are environment facts from V1.2 §24. They do not change D1–D7 status:
1. Server PC powered during working hours; UPS available?
2. Number of users and Android devices in year one?
3. Is remote access required; is company-operated WireGuard/Tailscale acceptable?
4. Will BitLocker be enabled?
5. Maximum document size and expected first-year storage?
6. Who physically holds the Recovery Kit, and where?
7. Who holds the update signing key and which offline medium?
8. Is Arabic interface required within twelve months?
9. Existing paper/Excel process to import?
10. Which authority declaration applies to employee personal data under Law 18-07 and who will file it?

The owner is responsible for confirming legal obligations with a qualified adviser. Product documentation is not legal advice.

## 4. Decision log

No D1–D7 decision is approved by this file. Record each owner response with decision ID, date, exact approved branch and any scope/schedule consequence. Update this document and the implementation plan in a separate reviewed commit; never infer approval from silence or from approval of the documentation PR.