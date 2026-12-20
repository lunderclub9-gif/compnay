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

## Summary

- Cross-platform code builds and all non-Windows tests pass.
- Windows-specific code (service, notifier, installer) cannot be built or tested on this Linux host.
- Android cannot be built or tested on this host.
- No test results are fabricated. All untested items are marked NOT RUN.