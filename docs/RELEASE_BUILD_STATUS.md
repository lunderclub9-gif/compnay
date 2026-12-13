# COMPANY GUARD — Release Build Validation

The integrated V1.0 code is present on `main`.

This branch is created only to run the repository CI workflow against the integrated main tree because the workflow currently triggers on `feature/**` pushes and pull requests, not direct `main` pushes.

It must not be merged back into main unless it contains an independently required fix.

The build must produce:
- Windows MSI installer.
- Android debug APK.

These are development/unsigned artifacts until physical acceptance and owner-controlled production signing are completed.

A successful build does not establish production readiness.
