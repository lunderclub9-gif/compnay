# COMPANY GUARD — Architecture Decisions

| Item | Value |
| --- | --- |
| Specification | COMPANY GUARD — Final Master Specification V1.2 |
| Date | 12 December 2026 |
| Status | Proposed. Awaiting owner review |
| Scope | Implementation choices only |

## 1. Rules for this document

1. The specification decides the product. This document decides only how the product is built.
2. No decision here changes a requirement, a budget, or a scope item. Where a choice could look like a product change, the specification wording is quoted first.
3. A technology change away from the preferred stack (C# / .NET 10 LTS / WPF, ASP.NET Core, Kotlin / Compose, SQLite) needs an ADR with six parts: necessity, performance impact, memory consumption, security implications, licensing, maintenance and deployment consequences.
4. The seven pending owner decisions (D1–D7) are **not** ADRs. They are listed in §3 and stay PENDING.

## 2. Decisions taken

### ADR-001 — SQLite access through `Microsoft.Data.Sqlite` with hand-written SQL migrations

- **Status:** Proposed
- **Context:** The service must stay under 90 MB idle and 70 MB after startup on a 4 GB N100 machine (V1.2 §7.2). A full object-relational mapper loads metadata, caches models and builds query trees at startup.
- **Decision:** Use `Microsoft.Data.Sqlite` directly. Keep SQL in one place per repository class. Migrations are numbered forward-only SQL files applied in a transaction, with `PRAGMA user_version` as the schema version. Enable WAL, `foreign_keys`, and a busy timeout.
- **Alternatives rejected:** EF Core (higher startup cost, larger working set, migration tooling heavier than the schema needs); Dapper (fine, but adds a dependency for little gain over explicit commands).
- **Performance impact:** Lower startup cost and lower memory. Measured at M1 against the 70 MB and 90 MB targets.
- **Memory:** Estimated saving of tens of megabytes against a full mapper. A target, not a result, until measured.
- **Security:** No ORM means no implicit query generation, so every statement is reviewable. All parameters are bound; no string concatenation of user values.
- **Licensing:** MIT (Microsoft.Data.Sqlite, SQLite itself public domain).
- **Maintenance:** Migrations are plain SQL and readable without tooling. Risk: more hand-written code. Mitigation: repository tests per statement group, plus T30 for a failed migration.
- **Deployment:** No extra runtime component. SQLite is a native library shipped with the app.

### ADR-002 — WPF with `CommunityToolkit.Mvvm` and compiled bindings

- **Status:** Proposed
- **Context:** Desktop budget is under 180 MB working set and under 1 s to first window, under 4 s to interactive (V1.2 §7.2). Lists must virtualise; 10 000 rows must create about 30 visual elements (§7.5).
- **Decision:** WPF on .NET 10 LTS. MVVM through `CommunityToolkit.Mvvm` with source generators. Compiled bindings. `VirtualizingStackPanel` recycling on every list and table. No third-party UI suite.
- **Alternatives rejected:** A commercial control suite (licence cost, larger binaries, heavier templates); WinUI 3 (packaging and servicing constraints for a desktop client that must not own the database).
- **Performance impact:** Source-generated properties avoid runtime reflection. Compiled bindings fail at build time instead of costing time at runtime.
- **Memory:** No extra framework. Target unchanged at 180 MB.
- **Security:** No scripting surface, no embedded browser, no WebView (§7.5 forbids it).
- **Licensing:** MIT (toolkit), .NET MIT.
- **Maintenance:** Widely documented stack. No vendor dependency.
- **Deployment:** Two native dependencies only, both shipped by the .NET runtime.

### ADR-003 — Named pipe between service and notifier, one pipe per user SID

- **Status:** Proposed
- **Context:** A Windows service in Session 0 cannot show a toast (V1.2 §6.1). The notifier must render in the user's session, must have no window, no tray icon and no timer except a blocking read on a named pipe (§5.2, §6.2).
- **Decision:** The service hosts a pipe server. The notifier connects, announces its user SID, then blocks. Messages are length-prefixed frames with a message id. The notifier acknowledges delivery, and the acknowledgement updates `NotificationQueue`. Access to each pipe instance is limited by ACL to the target user SID and the service account.
- **Alternatives rejected:** Local HTTP (extra listener, extra surface); shared memory with polling (polling is forbidden); Windows message broadcast (cannot cross session isolation).
- **Performance impact:** Zero CPU while idle, which satisfies the under 0.5 % idle CPU target.
- **Memory:** Under 25 MB for the notifier, as specified.
- **Security:** Pipe ACL per user prevents one user from reading another user's notifications. No network listener is added.
- **Licensing:** Windows API, part of the OS.
- **Maintenance:** Small surface, one contract file shared by both processes, contract tests.
- **Deployment:** Nothing extra to install beyond the logon task.

### ADR-004 — Chunked AES-256-GCM streaming format for blobs

- **Status:** Proposed
- **Context:** V1.2 §5.3 requires “AES-256-GCM, unique nonce” for blobs. §7.5 requires streaming in 64 KB chunks and a 200 MB upload that raises service memory by less than 8 MB. T21 measures this.
- **Decision:** A blob is a header plus a sequence of independent authenticated chunks of 64 KB. The header carries a format version, a key version, the immutable blob generation identifier, its random 16-byte salt and the plaintext length. Each chunk stores its ciphertext and its 16-byte authentication tag. The chunk index and the blob id are authenticated as associated data.
- **Alternatives rejected:** Single-shot encryption of the whole file (fails the memory budget at 200 MB); one key per file without a key version (no rotation path); unauthenticated chunk metadata (allows reordering).
- **Performance impact:** Streaming keeps memory flat. Throughput is bounded by disk, not by the cipher.
- **Memory:** Well under the 8 MB growth limit; the buffer is 64 KB.
- **Security:** Every chunk is authenticated. Reordering, truncation and chunk substitution fail closed.
- **Licensing:** .NET cryptography, MIT runtime.
- **Maintenance:** The format is versioned from day one, so a future change is a new version, not a silent break.
- **Deployment:** No dependency.

### ADR-005 — Nonce lifecycle: one derived key per blob generation, one durable counter

- **Status:** Proposed (corrected; supersedes the earlier random-prefix design)
- **Context:** V1.2 mandates a unique nonce but does not fix the mechanism. A nonce reused with the same key breaks GCM completely. The dataset is 2 000 documents averaging 400 KB plus a 200 MB maximum file, so a single key will encrypt hundreds of thousands of chunks.
- **Decision (the earlier design is rejected and must never be used):** The earlier construction took a 32-bit random prefix plus a 64-bit counter under one long-lived key. A 32-bit prefix over many blobs collides by birthday bound, and a collision reuses both the key and a counter range. It is not implemented.

  The corrected lifecycle has five parts:
  1. **Generation identifier.** Every blob generation has an immutable identifier (a version-7 GUID minted once). It is stored in the blob header and in the nonce ledger. A generation identifier is never reused: reusing one with a different salt is refused.
  2. **Per-generation key.** HKDF-SHA-256 derives a 32-byte key from the DEK, a fresh random 16-byte salt, the generation identifier and the key version. A new generation means a new salt, and therefore a new key, so one key never encrypts more than one generation.
  3. **Nonce.** 96-bit value: four zero bytes and a 64-bit big-endian counter that starts at zero for each derived key. Because the pair (key, nonce) is unique by construction, reuse is impossible, whatever the blob count, file size or restore history.
  4. **Durable counter.** Before a nonce is handed out, the ledger reserves a block of counters on disk (one small file per generation, replaced atomically). A crash or a power cut can skip counters; it can never repeat one. A restart resumes at the reserved value, and a damaged ledger file refuses the write instead of starting again from zero.
  5. **Authenticated metadata.** Every chunk authenticates the format, key version, generation identifier, salt and counter as AES-GCM associated data. A chunk moved to another blob, another key version or another counter position fails authentication instead of decrypting.

  Exhaustion and failure rules: reaching 2^64 - 1 counters throws and refuses the write (the write fails closed and asks for a new generation). Backup restoration restores blob files, header salts and ledger files together; a blob restored without its ledger refuses to continue rather than restart at zero. Key rotation increments the key version, which produces a different derived key and a fresh ledger entry. M1 implements and tests the lifecycle; M4 implements the chunked blob writer that uses it.
- **Alternatives rejected:** The earlier 32-bit prefix plus counter design (collision across blobs); one long-lived key for every blob (any counter collision becomes a catastrophic nonce reuse); fully random 96-bit nonce per chunk (birthday risk over hundreds of thousands of chunks, and no way to prove uniqueness); deterministic nonce from the content hash (identical content would reuse a nonce after rotation); random salt without a durable counter (a restart can replay counters).
- **Performance impact:** None measurable. One random salt per generation, one small ledger write per 1 024 nonces.
- **Memory:** One ledger record per generation.
- **Security:** Uniqueness is structural, not statistical. Key separation holds across generations and key versions.
- **Licensing:** None.
- **Maintenance:** Tests cover key separation, nonce uniqueness over 200 000 values, counter persistence across a restart, refused rewind, refused generation reuse, damaged-ledger refusal, exhaustion, and associated-data mismatch.
- **Deployment:** None. The ledger lives under the data directory.

### ADR-006 — Installer: WiX Burn, pending a packaging spike

- **Status:** Proposed
- **Context:** V1.2 §13 requires a signed EXE installer installing both service and desktop, and states MSIX cannot manage a service lifecycle reliably. It names WiX Burn or Inno Setup.
- **Decision:** Start with WiX Burn for the service, logon task, AUMID registration and uninstall order. Re-evaluate only if the M1 spike shows a blocker. The decision is recorded finally at the M1 gate.
- **Alternatives rejected:** MSIX (excluded by the specification); Inno Setup (viable, weaker Windows Installer integration).
- **Performance impact:** None at runtime.
- **Memory:** None.
- **Security:** Signed packages, elevated install, service account created with least privilege.
- **Licensing:** WiX Toolset is MS-RL; the installer binary is redistributable. Inno Setup is a permissive licence if the fallback is needed.
- **Maintenance:** The installer must remove the service, the logon task and the AUMID on uninstall and must leave the data directory unless explicitly deleted.
- **Deployment:** One signed EXE, versioned, with French screens.

## 3. Product decisions — PENDING, not ADRs

These are owner decisions from V1.2 §22.2. **None is approved.** No code path for any of them is written or merged until an explicit written approval names the decision number.

| ID | Status | Blocks | Gate point | If not approved |
| --- | --- | --- | --- | --- |
| D1 | PENDING | Pairing-key target selection, audit event with both identities, T08 | M2, pairing slice | Pairing binds only to the signed-in account |
| D2 | PENDING | First-run kit export step, kit verification, permanent red warning | M1, first-run wizard | Skip option exists with a permanent red warning |
| D3 | PENDING | Idle watcher, lock screen, session policy | M2, session slice | Lock stays manual |
| D4 | PENDING | All of M2; the Release 1.0 schedule | **Before M2 starts** | Authentication and pairing move to release 1.1; 1.0 ships without phones |
| D5 | PENDING | Administrator password reset endpoint and audit entry | M2, user administration slice | Reset requires the employee's own reset code |
| D6 | PENDING | Palette selection only. The token **structure** is not blocked | Before any theme file is written | Alternative palette adopted |
| D7 | PENDING | M5 scope; the Release 1.0 end date | **Before M5 scope is fixed** | Release 1.0 delivery extends by four weeks |

### D6 in detail — what stays blocked and what does not

- Not blocked: the token file format, the token names, the semantic roles (`brand.500`, `state.danger`, `surface.card`), light and dark token sets, contrast tests, and the mapping from token to WPF resource and Compose theme.
- Blocked: the final hex values that fix the official identity. The tokens ship with the recommended Bleu Gardien values as a **provisional default**, marked in code and in the token file as `PENDING D6`. Until approval, no screen is signed off on colour.

### D4 and D7 — schedule consequences

Two dates are conditional:

- The M2 start date depends on D4. If D4 is refused, M2 becomes session-only and the phone work disappears from release 1.0.
- The Release 1.0 end date depends on D7. If D7 is refused, four weeks of advanced synchronisation are added to release 1.0.

The plan shows both branches and does not pick one.

## 4. Decisions not taken here

- SignalR is **not** adopted. It is justified only by release 1.1 real-time push, which V1.2 §21 defers.
- No WebView, no Electron, no embedded browser anywhere (§7.5).
- No third-party push service, no cloud dependency, no subscription (§2.4).
- No full-text index over encrypted blob content in release 1.0 (§10.8).
- No usage-based maintenance until release 1.1 (§10.7, §21).
