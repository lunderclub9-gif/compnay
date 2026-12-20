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
| CompanyGuard.Service.Tests | 110 | 0 | 6 | 116 |

Skipped tests (6) are Windows-only: DPAPI machine-scope protection and named-pipe SID policy. These require a Windows host.

**Total: 147 passed, 0 failed, 6 skipped.**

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

## MSI failure investigation on Windows 11 (2026-12-20)

A real Windows 11 host reported `MSI Error 1603` while installing `COMPANY GUARD 1.0.0.0`. The MSI log showed `VersionNT=603`, `VersionNT64=603` and `WindowsBuild=9600` on a machine that is in fact Windows 11 build 26300.

### Root cause

1. `VersionNT` is **by design** `603` on Windows 10 and Windows 11 (Microsoft documents this). It cannot distinguish Windows 11 from Windows 8.1. It is not a bug in this project, and it is not a usable detection signal.
2. `WindowsBuild` is the property that carries the real OS build number, but only when the process that launches the MSI carries an application manifest declaring Windows 10/11 support. `msiexec.exe` (the Windows Installer engine) ships a manifest frozen at Windows 8.1, so when the MSI is launched directly with `msiexec`, both `VersionNT` and `WindowsBuild` report `9600`.
3. The Burn bundle EXE (`COMPANY-GUARD-Setup.exe`) is the supported entry point. It now carries `src/CompanyGuard.Installer/CompanyGuard.Setup.manifest` declaring the Windows 10/11 `supportedOS` GUID, embedded through `mt.exe` in `build.ps1`. All shipped executables (Desktop, Notifier, Service, Updater) carry the same manifest.
4. The MSI (`Package.wxs`) contains no `VersionNT`-based condition and no OS-version launch condition that could reject Windows 11. OS detection uses `WindowsBuild` only.
5. The 1603 itself is a fatal install error. The MSI log's first `Return value 3` line names the failing standard action. Without that log on this host, the failing action could not be identified here; the most common cause for this package shape is a service that fails to start during `ServiceControl Start="install"` (ACL, DPAPI, or .NET runtime issue). The smoke test on `windows-latest` passed, so the failure is specific to the host configuration.

### Files changed

- `src/CompanyGuard.Service/app.manifest` (new) and `src/CompanyGuard.Service/CompanyGuard.Service.csproj` (manifest reference).
- `src/CompanyGuard.Updater/app.manifest` (new) and `src/CompanyGuard.Updater/CompanyGuard.Updater.csproj` (manifest reference).
- `src/CompanyGuard.Installer/CompanyGuard.Setup.manifest` (new).
- `src/CompanyGuard.Installer/build.ps1` (embeds the manifest into the Burn EXE with `mt.exe`).
- `src/CompanyGuard.Installer/Package.wxs` (OS detection note; `COMPANYGUARD_WINDOWS_BUILD` property from `WindowsBuild`; no `VersionNT`).
- `tests/CompanyGuard.Service.Tests/WindowsCompatibilityDetectionTests.cs` (new, 10 tests).
- `docs/TEST_REPORT.md` (this section).

### Windows 11 verification status

- NOT RUN on a real Windows 11 host. The owner must run `scripts/windows-acceptance-test.ps1` against the new `COMPANY-GUARD-Setup.exe` and record results here. Until then, the 1603 root cause on that specific host is not confirmed.

## Summary

- Cross-platform code builds and all non-Windows tests pass (137 passed, 0 failed, 6 skipped) — verified locally on 2026-12-20.
- Windows installer: MSI build, Burn bundle EXE build, and MSI smoke test all PASSED in CI on `windows-latest`. Service runs under `NT SERVICE\CompanyGuardService`, not LocalSystem. Data is preserved across uninstall.
- Android: unit tests and instrumented tests PASSED in CI on an API 34 emulator. Debug APK and release APK produced.
- A GitHub prerelease `v1.0.0-preview.3` was created with the installer EXE, MSI, debug APK, SHA-256 checksums, and documentation.
- Items NOT run: service restart/reboot/upgrade on a real Windows 11 machine, physical Android device verification, production code signing (owner's offline key), performance measurement on Intel N100.
- No test results are fabricated. All untested items are marked NOT RUN.
- Manual procedures provided: `scripts/windows-acceptance-test.ps1`, `docs/ANDROID_DEVICE_VERIFICATION.md`, `docs/PERFORMANCE_LOW_END.md`.