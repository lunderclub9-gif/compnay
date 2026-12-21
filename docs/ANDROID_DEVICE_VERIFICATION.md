# Android — Physical Device Verification Checklist

Status: NOT PHYSICALLY VERIFIED. This checklist must be executed on a real Android device
and the results recorded in `docs/TEST_REPORT.md`. Emulator-only results do not count.

## Prerequisites

- Android device with API 26+ (recommended API 34).
- The debug APK `app-debug.apk` (or a signed release APK once the owner's key is available).
- A Windows 11 host running COMPANY GUARD with the service up on port 7443 and a pairing code generated.

## Checks

1. APK installation
   - Install the APK. Confirm no install error.
   - Launch the app. Confirm no crash on first open.

2. Authentication and session persistence
   - Log in with a valid account.
   - Close and reopen the app. Confirm the session is restored without re-entering credentials.
   - Revoke the device from the Windows host. Confirm the app is forced to re-authenticate.

3. Temporary pairing code workflow
   - Enter a valid, unexpired pairing code.
   - Confirm pairing succeeds and a device record appears on the Windows host.
   - Enter an expired or invalid code. Confirm a clear error message and no partial state.

4. Secure device registration and revocation
   - Confirm the device is listed under Devices on the host.
   - Revoke the device. Confirm sync stops and local data is cleared or locked.

5. Bidirectional synchronization
   - Create a reminder on Android while online. Confirm it appears on Windows.
   - Create a reminder on Windows. Confirm it appears on Android after sync.
   - Edit and delete on both sides. Confirm convergence.

6. Notifications and background synchronization
   - Trigger a reminder due. Confirm a notification is shown on Android.
   - Put the app in the background. Confirm sync continues per the configured interval.
   - Confirm no excessive battery drain (see performance notes).

7. Offline behavior and subsequent synchronization
   - Disable network. Create and edit records on Android. Confirm they are queued.
   - Re-enable network. Confirm the queue drains and the host receives all changes.
   - Confirm no data loss and no duplicate records.

8. Conflict handling
   - Edit the same record on both devices while offline.
   - Reconnect. Confirm the conflict is detected and reported, not silently overwritten.

## Evidence to capture

- Screenshots of each step.
- Logcat export during pairing and sync.
- Device model, Android version, APK SHA-256 used.

## Result

Record pass/fail per check in `docs/TEST_REPORT.md` under "Android (physical device)".