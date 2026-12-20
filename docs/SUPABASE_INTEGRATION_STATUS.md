# COMPANY GUARD — Supabase Integration Status

Date: 2026-12-19
Repository: lunderclub9-gif/compnay
Inspected branch state: sandbox local tip `b551801`, with remote `feature/company-guard-v1-final-release` tip `280835e` reviewed for the actual application code.

## 1. What I looked for

I searched the full repository for Supabase identifiers and related runtime dependencies, including:
- project/ref identifiers such as `supabase`, `SUPABASE`, `project_id`, `apiKey`, `anonKey`, `service_role`, `service-role`, `siteUrl`, `EXTERNAL_URL`, `repo_url`
- Realtime and Storage references such as `realtime`, `Realtime`, `STORAGE`, `bucket`
- configuration files such as `supabase.json`, `.env` files mentioning Supabase, `appsettings.Development`, user secrets, and any environment-based Supabase settings
- client SDK references in the .NET and Android code

## 2. What exists in the repository

There is **no Supabase configuration and no Supabase client integration** in the inspected source tree.

What does exist instead:

- A Windows service that hosts an ASP.NET Core TLS API on loopback and the local LAN interface, default port `7443`.
- A private CA and server certificate issued and stored by the service, with certificate pinning on Android.
- Android settings stored in Keystore-backed encrypted shared preferences under keys `server_base_url` and `server_certificate_pin`.
- The Android API client is built from a saved server endpoint and an optional SHA-256 certificate pin.
- First-run and login paths in the desktop app are written around a **local** service address, defaulting to `https://localhost:7443/`.
- The repo documentation (for example `IMPLEMENTATION_PLAN.md`, `SYNC_PROTOCOL.md`, `REQUIREMENTS_TRACEABILITY.md`, `M1_STATUS.md`, `FINAL_V1_AUDIT.md`) describes the Windows host as the company server and the API endpoint as loopback/LAN, not as a Supabase project.

So the repository contains a self-hosted service architecture, not a Supabase-integrated one.

## 3. Current Supabase status

Status: **NOT CONFIGURED IN THE REPOSITORY.**

I found no:
- Supabase project reference
- Supabase anon/service-role keys
- Supabase URL
- Supabase Realtime or Storage configuration
- Supabase client initialization in Android or .NET
- Supabase-related environment entries readable in the repo

This means Supabase is **not** currently the authentication, pairing, device registration, rendezvous, or synchronization backend. The existing identity, pairing, device, session, notification, sync, and backup flows all run through the Windows service.

## 4. What would be missing to use Supabase for the approved roles

If Supabase is to be reused for authentication, pairing authorization, device registration, rendezvous, or synchronization coordination, the repository currently lacks:

- A non-secret project identifier and base URL in a form the application can consume
- The chosen Supabase capabilities to be enabled and documented, for example:
  - authentication provider and session model, if used for auth
  - a table or RT channel for pairing authorization, if used for that
  - a table or RT channel for device registration, if used for that
  - Realtime channels or a database feed for rendezvous/coordination, if used for that
- A clear statement of which Supabase products are approved, because auth, Realtime, and Storage have different implications
- A defined data path showing exactly which party acts as the client of Supabase and which Supabase features each client uses
- A definition of what Supabase does **not** do, because the requirement is that Windows remains the authority for company business operations

## 5. What I need from you, without secrets

To proceed without guessing, I need the non-secret Supabase project configuration and the intended role split, for example:

- whether Supabase is only a rendezvous/status channel, or also used for authentication, or also for device registration/pairing authorization
- the public project URL pattern you want the app to use, without any key
- whether Realtime is intended, and if so for which flows
- whether the app should talk to Supabase directly, or only through the Windows service

I do **not** need, and will not request, anon keys, service-role keys, JWT secrets, or other secrets in this chat or in source.

## 6. How this affects the remote connectivity claim

This matters because the current application does not contain a Supabase rendezvous path.

As written today:
- Android reaches the Windows host through `https://<saved server address>` with certificate pinning.
- The saved server address is entered by the user in the current Android login screen.
- There is no code path in the inspected sources that lets a phone discover or contact the Windows host through Supabase Realtime, Supabase Storage, or any other Supabase channel.

Therefore, as it stands, the repository does **not** yet implement the requested “pairing key only, no manual address” remote-connectivity experience via Supabase. The pairing key exists, but there is no Supabase-backed discovery or transport path for the phone to reach the Windows PC across networks.

## 7. Proof obligation for remote connectivity

Before anyone claims remote connectivity works, the actual data path must be proven.

A real proof would need to show, with a real Windows host and a real Android device on different networks:
1. The phone receives only the temporary pairing key at first run.
2. From that key, the phone obtains whatever it needs to reach the company backend without manual address entry.
3. The traffic flows over an encrypted channel.
4. Device revocation prevents further access.
5. Reconnection works after network loss and after the Windows host’s public address changes, if that is part of the design.

If Supabase does not provide that path, or if the path needs another component, that component must be identified, justified against free and secure alternatives, and approved before introduction.

## 8. Bottom line

- The repository does not currently integrate Supabase.
- Supabase may still be approved for specific coordination roles, but that role is not implemented yet.
- The remote-connectivity requirement you stated cannot be claimed as implemented in the current code until either:
  - Supabase (or another approved component) provides a proven rendezvous/coordination path, **and**
  - the Android first-run path is changed so the phone needs only the pairing key.

I will not assume Supabase is already integrated. I will not invent a Supabase project. I will not add secrets to source or logs.
