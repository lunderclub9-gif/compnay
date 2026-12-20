# COMPANY GUARD — Supabase Confirmation Requested

Date: 2026-12-19
Status: blocked until you confirm the approved Supabase role and provide the non-secret project configuration.

## Why I am asking

The repository does not contain Supabase integration. I searched for:
- Supabase project identifiers
- anon/service-role keys or other secrets
- Supabase Realtime and Storage configuration
- Supabase client SDK usage in .NET or Android

I did not find an active Supabase integration in the application code.

That matters because your requirement is:
- Android first run uses only the temporary pairing key
- no manual IP/URL/port/hostname/VPN entry
- cross-network reachability
- secure encrypted communication
- device revocation prevents further access

With the current code, Android reaches a saved Windows host address through HTTPS with certificate pinning. There is no Supabase rendezvous path, and there is no automatic cross-network reach path to the Windows host.

So I cannot implement or prove the requested remote-connectivity experience until I know exactly what Supabase is supposed to do.

## What I need from you

Please confirm the approved role of Supabase in plain terms. For example, which of these are approved, if any:

1. **Authentication only** — Supabase auth is used for sign-in, while the Windows service still owns company business data and authorization.
2. **Pairing/discovery coordination only** — Supabase helps the phone find the Windows host or exchange pairing-related state, without carrying the main application API traffic.
3. **Device registration/authorization only** — Supabase holds device registration or pairing authorization state.
4. **Rendezvous and coordination** — Supabase is used as a coordination channel across networks.
5. **Application traffic** — Supabase also hosts some application API traffic directly.
6. **Not used** — Supabase is available but not part of this work.

If more than one role is approved, say which roles apply to which flows:
- sign-in
- pairing
- device registration
- rendezvous
- synchronization coordination
- application data access

Please also provide the non-secret project configuration you want the app to use, for example:
- the public Supabase project URL pattern
- whether Realtime is intended, and for which flows
- whether Storage is intended, and for which flows
- whether the app should talk to Supabase directly or only through the Windows service

## What I will not ask for, and will not put anywhere

I will not ask for:
- anon keys
- service-role keys
- JWT secrets
- database passwords
- other secrets

I will not put secrets in:
- source code
- logs
- this chat
- any file I create

If the project is not reachable for the non-secret configuration, I will report exactly what is missing and ask only for the non-secret information needed to proceed.

## What changes after you confirm

Once you confirm the approved role, I will:
1. Update the architecture and connectivity assessment to reflect the real data path.
2. Implement only the approved Supabase capabilities.
3. Implement pairing-key-only Android first run, so the phone does not need a manually entered server address.
4. Define the smallest safe remote-connectivity proof and test it where possible.
5. Clearly separate automated checks from physical-device tests.

Until then, remote connectivity is **not proven**, and Supabase is **not integrated** in the current source.
