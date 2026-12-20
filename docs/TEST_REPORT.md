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

## Windows installer (verified 2026-12-20 in CI)

The installer is now a single self-contained executable, `COMPANY-GUARD-Setup.exe`, built with a WiX 5 Burn bundle that embeds the WiX MSI (`COMPANY-GUARD-Setup.msi`). The MSI keeps the virtual service account `NT SERVICE\CompanyGuardService`, the ACLs, the firewall rule and the permanent data directory. The previous Inno Setup path that installed the service as `LocalSystem` is no longer used.

Build and smoke tests ran on the `windows-latest` GitHub Actions runner (`ci.yml` job `windows-installer` and `company-guard-setup-exe.yml`), commit `0b94efa`. All passed.

| Item | Status |
|---|---|
| MSI build (WiX) | PASSED in CI |
| Burn bundle EXE build (`COMPANY-GUARD-Setup.exe`) | PASSED in CI (PE header verified, ~150 MB) |
| Installer smoke test (install/start/service/shortcuts/WPF launch/uninstall/data preserved) | PASSED in CI |
| Service installation under virtual account `NT SERVICE\CompanyGuardService` | PASSED in CI |
| Service automatic startup configuration | PASSED in CI |
| Desktop launch from shortcut | PASSED in CI |
| Desktop-to-server health check (HTTPS 7443) | PASSED in CI |
| Data preserved across uninstall | PASSED in CI |
| Service startup / restart / reboot on a real Windows 11 machine | NOT RUN (no physical Windows host) |
| Upgrade from a previous released MSI | NOT RUN |
| DPAPI / named-pipe SID security on a real host | NOT RUN beyond the 6 Windows-only tests (passed in CI) |

## Android (verified 2026-12-20 in CI)

The Android job in `ci.yml` builds the debug APK (`assembleDebug`) and runs unit plus instrumented tests on an API 34 emulator. This Linux host still has no Android SDK, so results come from CI. The instrumented run passed on commit `0b94efa`.

| Item | Status |
|---|---|
| Gradle unit tests (`testDebugUnitTest`) | PASSED in CI |
| Instrumented tests on API 34 emulator (`connectedDebugAndroidTest`) | PASSED in CI |
| `DatabaseEncryptionTest` (plaintext migration + wrong key) | PASSED in CI |
| `PairingScreenUiTest` (3 Compose smoke tests) | PASSED in CI |
| Debug APK (`app-debug.apk`) produced | PASSED in CI (~29 MB) |
| Release APK (`app-release-unsigned.apk`) produced | PASSED in CI |
| Login, pairing, sync, offline, notifications on a physical device | NOT RUN (requires physical Android device) |

## Verification levels used in this report

- **Automated (CI):** run by GitHub Actions on `windows-latest` / `ubuntu-latest` / emulator.
- **Local (this sandbox):** run with .NET 10.0.405 SDK installed on 2026-12-20.
- **Manual script:** a reproducible PowerShell procedure the owner runs on a real host (`scripts/windows-acceptance-test.ps1`). NOT yet executed.
- **Physical device:** requires real hardware. Marked NOT RUN until an owner provides results.

## Summary

- Cross-platform code builds and all non-Windows tests pass (137 passed, 0 failed, 6 skipped) — verified locally on 2026-12-20.
- Windows installer: MSI build, Burn bundle EXE build, and MSI smoke test all PASSED in CI on `windows-latest`. Service runs under `NT SERVICE\CompanyGuardService`, not LocalSystem. Data is preserved across uninstall.
- Android: unit tests and instrumented tests PASSED in CI on an API 34 emulator. Debug APK and release APK produced.
- A GitHub prerelease `v1.0.0-preview.3` was created with the installer EXE, MSI, debug APK, SHA-256 checksums, and documentation.
- Items NOT run: service restart/reboot/upgrade on a real Windows 11 machine, physical Android device verification, production code signing (owner's offline key), performance measurement on Intel N100.
- No test results are fabricated. All untested items are marked NOT RUN.
- Manual procedures provided: `scripts/windows-acceptance-test.ps1`, `docs/ANDROID_DEVICE_VERIFICATION.md`, `docs/PERFORMANCE_LOW_END.md`.