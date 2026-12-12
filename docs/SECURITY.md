# Security

- Argon2id password hashing. Refresh-token rotation with reuse detection.
- DEK 256-bit, DPAPI machine scope. Blobs AES-256-GCM chunked, HKDF per generation, durable nonce ledger.
- Named pipe SID-only policy; fail closed without COMPANYGUARD_NOTIFIER_USER_SID.
- Service runs as NT SERVICE\CompanyGuardService with explicit ACLs.
- TLS private CA, pinned cert.
- No arbitrary server-side file writes (recovery kit travels as base64).
