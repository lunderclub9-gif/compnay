# COMPANY GUARD V1.0 — Completion status

Date: 19 December 2026

## Executed work

- The implementation branch `feature/company-guard-v1-complete` was updated from the latest
  `main` branch history without modifying `main`.
- The Windows desktop shortcut/MSI smoke-test work was applied to this branch.
- .NET 10 SDK 10.0.116 was installed and the cross-platform solution was tested.
- Java 17 was installed for Android Gradle validation.

## Automated test result

| Project | Passed | Failed | Skipped |
| --- | ---: | ---: | ---: |
| Contracts | 5 | 0 | 0 |
| Data | 8 | 0 | 0 |
| Domain | 7 | 0 | 0 |
| Offline sync | 12 | 0 | 0 |
| Service | 91 | 0 | 6 |
| Updater | 5 | 0 | 0 |
| **Total** | **128** | **0** | **6** |

The six skipped service tests are Windows-only DPAPI and named-pipe security tests.

## Build validation

- Cross-platform .NET solution: passed.
- Android unit test and APK build: blocked before Kotlin compilation because this environment
  cannot resolve `dl.google.com` for the Android Gradle Plugin. Maven Central was reachable,
  but Google Maven was not.
- Windows MSI build and direct desktop-shortcut launch: not executed locally because this
  environment is Linux and has no Windows 11 desktop/SCM.
- The Windows CI job and its install/uninstall smoke script are available for a Windows runner;
  the package must be signed and accepted by the owner before production use.

## Implemented delivery surfaces

- WPF desktop application and first-run wizard.
- Windows service host and automatic-start installer configuration.
- Desktop and Start Menu shortcuts using the official icon.
- Windows installed-app registration and permanent `C:\ProgramData\CompanyGuard` data root.
- Desktop-to-local-service HTTPS integration.
- SQLite migrations, authentication, pairing, backup, sync, offline outbox and Android source
  modules present in the integrated branch.

## Not claimed complete

The following acceptance items remain hardware-, signature-, or owner-decision-dependent:

- Windows 11 clean install and reboot acceptance.
- Windows service 1053, recovery, memory and idle disk measurements.
- Direct desktop launch through a real Windows desktop shortcut.
- Android APK build, signed release APK, pairing and device acceptance.
- Real Android offline/reconnect/conflict/notification tests.
- Restore to another Windows computer.
- N100 / 4 GB performance dataset.
- Production signing key and signed installer/APK.
- Pending owner decisions, especially D2 and D6.
