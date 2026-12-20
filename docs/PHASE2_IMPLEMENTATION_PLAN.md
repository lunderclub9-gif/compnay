# COMPANY GUARD — PHASE 2 IMPLEMENTATION PLAN

Purpose: convert the audit in `docs/COMPLETE_GAP_AUDIT.md` into ordered work.

## Priority order

1. **Critical — Android pairing-key-only first run**
   - Replace manual server address entry at first login with a flow where the phone receives the server
     endpoint and TLS state through the temporary pairing key exchange.
   - Keep TLS enforcement and certificate pinning optional but well-defined.
   - This unlocks the cleanest version of the remote-connectivity and offline-onboarding story.

2. **High — Administration and permissions UX**
   - Add a minimal Windows administration view for users and devices, reusing the existing backend
     permission checks.
   - Make device pairing, listing, and revocation usable from the application.
   - Document password reset/recovery as completed or explicitly deferred for V1.1.

3. **High — Audit trail completeness**
   - Add audit writes to the major write paths through a small non-blocking helper.
   - Add an administrator audit viewer.
   - Keep the append-only trigger protection already in the database.

4. **High — Approved V1 business modules**
   - Employee management.
   - Richer vehicle/asset fields.
   - Maintenance improvements where they are approved.
   - Each module gets database, API, desktop, Android, validation, and tests.
   - Inventory/supplier management stays deferred until approved.

5. **Medium — Contract lifecycle**
   - Document and/or implement a small, clear contract status and expiration behavior.
   - Do not invent figures; keep status logic deterministic.

6. **Medium — Notification and offline tests**
   - Add automated scenarios for restart, reconnect, duplicate suppression, and long offline gaps.

7. **Medium — Backup/restore operator clarity**
   - Document the prepare-then-replace restore steps and a verification step.
   - Document retention and the meaning of the secondary destination in a local company context.

8. **Medium — Installer and release**
   - Complete signing with the owner’s key.
   - Verify install/startup/shortcut/uninstall data-preservation behavior.

9. **Low/Medium — UI completeness and search/reporting cleanup**
   - Verify every visible button against real behavior.
   - Normalize search/filter/export to the extent useful for V1 without inventing financial data.

10. **Blocked — Supabase role and remote-connectivity finalization**
    - Wait for the owner’s decision before finalizing any remote-connectivity design that depends on
      Supabase products or another approved mechanism.
    - A pairing key is not a network transport; this limitation is acknowledged in the audit.

## Constraints

- Windows service + SQLite backend remains the company host.
- Android first run uses only the temporary pairing key.
- No new paid services, VPNs, relays, databases, or cloud servers unless a documented limitation forces
  it and the owner approves.
- No secrets, keystores, or signing keys in the repository.
- No force-push, no direct main changes, no destructive migrations without approval.
- Preserve database compatibility and existing user data.
- Keep the system lightweight for N100/4 GB RAM.
- Do not claim a test passed unless executed.

## Delivery rule

Each fix gets:
- the files changed,
- the behavior verified,
- the test required,
- and a status of PASS, PARTIAL, NOT TESTED, or BLOCKED.

This plan is updated as work progresses.
