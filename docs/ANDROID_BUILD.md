# Android Build

BLOCKED: No JDK, Gradle or Android SDK in the verification environment. Cannot build APK.
When available: Kotlin, Jetpack Compose, Room, Android Keystore. Build with Gradle, sign v2/v3.

## Reproducible build (when toolchain is available)

1. Install JDK 17, Android SDK (platform 34), and Gradle 8.7.
2. Set ANDROID_HOME and JAVA_HOME.
3. From the `android/` directory:
   - `gradle wrapper --gradle-version 8.7`
   - `./gradlew :app:assembleDebug`
4. The APK is produced at `android/app/build/outputs/apk/debug/app-debug.apk`.
5. For release: `./gradlew :app:assembleRelease` then sign with `apksigner` v2/v3 using the owner's keystore.

## Source layout
- `android/app/src/main/java/com/companyguard/app/` — Kotlin sources. Current state is a minimal Compose skeleton (login/dashboard placeholders). ViewModels, Room data, Retrofit API, WorkManager sync and notifications are not yet implemented.
- Minimum SDK 26 (Android 8.0). Target SDK 34.
- Compose uses the Kotlin 2.0 Compose compiler plugin (`org.jetbrains.kotlin.plugin.compose`), not `kotlinCompilerExtensionVersion`.
