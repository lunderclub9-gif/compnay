# Test Report

## Environment

- Build host: Ubuntu 24.04 (Linux), .NET SDK 10.0.100.
- Android SDK: NOT AVAILABLE.
- WiX toolset: NOT AVAILABLE.
- Windows host: NOT AVAILABLE.

## Build results

| Solution | Result |
|---|---|
| `CompanyGuard.CrossPlatform.slnx` | BUILD SUCCEEDED (0 errors, 0 warnings) |
| `CompanyGuard.slnx` (full) | BUILD FAILED — Notifier project requires `MakePri.exe` (Windows-only tool). All other projects built successfully. |

## Unit and integration tests

| Test project | Passed | Failed | Skipped | Total |
|---|---|---|---|---|
| CompanyGuard.Contracts.Tests | 5 | 0 | 0 | 5 |
| CompanyGuard.Domain.Tests | 7 | 0 | 0 | 7 |
| CompanyGuard.Data.Tests | 8 | 0 | 0 | 8 |
| CompanyGuard.OfflineSync.Tests | 12 | 0 | 0 | 12 |
| CompanyGuard.Updater.Tests | 5 | 0 | 0 | 5 |
| CompanyGuard.Service.Tests | 100 | 0 | 6 | 106 |

Skipped tests (6) are Windows-only: DPAPI machine-scope protection and named-pipe SID policy. These require a Windows host.

**Total: 137 passed, 0 failed, 6 skipped.**

## Android

| Item | Status |
|---|---|
| Gradle build | NOT RUN (no Android SDK) |
| Unit tests | NOT RUN |
| Instrumented tests | NOT RUN |
| APK produced | NOT RUN |

## Windows installer

| Item | Status |
|---|---|
| MSI build (WiX) | NOT RUN (no WiX toolset) |
| Installer smoke test | NOT RUN (no Windows host) |
| Service installation test | NOT RUN |
| Service startup test | NOT RUN |
| Service restart test | NOT RUN |
| Desktop launch test | NOT RUN |
| Desktop-to-server connection test | NOT RUN |
| Database persistence test | NOT RUN |
| Upgrade test | NOT RUN |
| Uninstall and data preservation test | NOT RUN |
| Security and permission tests | NOT RUN (Windows ACL tests skipped) |

## Windows installer (updated 2026-12-20)

The installer is now a single self-contained executable, `COMPANY-GUARD-Setup.exe`, built with a WiX 5 Burn bundle that embeds the WiX MSI (`COMPANY-GUARD-Setup.msi`). The MSI keeps the virtual service account `NT SERVICE\CompanyGuardService`, the ACLs, the firewall rule and the permanent data directory. The previous Inno Setup path that installed the service as `LocalSystem` is no longer used.

Build and smoke tests run on the `windows-latest` GitHub Actions runner (`ci.yml` job `windows-installer` and `company-guard-setup-exe.yml`). This Linux host still cannot build or run them.

| Item | Status |
|---|---|
| Burn bundle EXE build | NOT RUN on this host; runs in CI |
| MSI build (WiX) | NOT RUN on this host; runs in CI |
| Installer smoke test (MSI) | NOT RUN on this host; runs in CI |
| Service installation under virtual account | NOT RUN on this host; runs in CI |
| Service startup / restart / reboot | NOT RUN (requires Windows host) |
| Desktop launch and connection | NOT RUN (requires Windows host) |
| Database persistence / upgrade / uninstall | NOT RUN (requires Windows host) |

## Android (updated 2026-12-20)

The Android job in `ci.yml` builds the debug APK (`assembleDebug`) and runs unit plus instrumented tests on an API 34 emulator. This Linux host still has no Android SDK, so results come from CI.

## Summary

- Cross-platform code builds and all non-Windows tests pass (137 passed, 0 failed, 6 skipped).
- Windows-specific code (service, notifier, installer) cannot be built or tested on this Linux host; CI is configured to build `COMPANY-GUARD-Setup.exe` and run the MSI smoke test.
- Android cannot be built or tested on this host; CI is configured to build the APK and run tests.
- No test results are fabricated. All untested items are marked NOT RUN.