# Performance — Low-End Windows 11 Target

Target hardware: Windows 11, Intel N100, 4 GB RAM, 4 cores, 125 GB SSD.

## What is already lightweight

- The service is a single Kestrel process on loopback (port 7443). No IIS, no separate DB server.
- SQLite + SQLCipher is an in-process database. No background DB process.
- The notifier blocks on a named-pipe read. It uses no CPU while idle.
- The desktop sync timer runs every 2 minutes, not continuously.
- The notifier reconnect uses exponential backoff (2s to 30s) while the service is absent.
- No hosted background services or polling loops exist in the service (verified by code search).

## Measurement procedure (run on the target hardware)

1. Install COMPANY GUARD.
2. Reboot. Wait 5 minutes for startup to settle.
3. Open Task Manager. Record idle RAM and CPU for:
   - CompanyGuard.Service.exe
   - CompanyGuard.Desktop.exe
   - CompanyGuard.Notifier.exe
4. Launch the desktop app. Measure time from shortcut click to usable window.
5. Create 1,000 reminders and 500 documents. Measure sync time and DB file size.
6. Leave idle for 10 minutes. Confirm no sustained CPU above 2% and no disk writes except log rotation.

## Targets

| Metric | Target |
|---|---|
| Service idle RAM | < 120 MB |
| Desktop idle RAM | < 150 MB |
| Notifier idle RAM | < 30 MB |
| Service idle CPU | < 1% sustained |
| Desktop launch to usable window | < 5 s |
| Health endpoint response | < 50 ms |
| 1,000-record sync | < 10 s |

## Known limitations

- .NET self-contained runtime adds ~60 MB to each process. This is expected and unavoidable for offline operation.
- Windows App SDK notifications require the notifier process, adding one more process.
- Real measurements on Intel N100 hardware have NOT been taken. Record them here when available.

## Optimization rules followed

- Do not add polling. Use event-driven or timer-based drains with a minimum 2-minute interval.
- Do not add background workers without a measurable need.
- Keep the SQLite connection pool small.
- Avoid loading all records into memory; use paged queries.