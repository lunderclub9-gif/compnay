# Android Build

VERIFICATION STATUS: Gradle et le wrapper sont présents dans le dépôt, mais le sandbox
de vérification ne contient pas l’Android SDK. La commande `./gradlew test` s’arrête
donc avec `SDK location not found`; aucun APK ni test Android n’est déclaré réussi
dans cet environnement.

Le code présent utilise Kotlin, Jetpack Compose, Room/SQLCipher, Retrofit, WorkManager,
un outbox persistant, la synchronisation hors ligne et des marqueurs persistants pour
éviter les notifications en double.

## Reproducible build (when toolchain is available)

1. Install JDK 17, Android SDK (platform 34), and Gradle 8.7.
2. Set ANDROID_HOME and JAVA_HOME.
3. From the `android/` directory:
   - `gradle wrapper --gradle-version 8.7`
   - `./gradlew :app:assembleDebug`
4. The APK is produced at `android/app/build/outputs/apk/debug/app-debug.apk`.
5. For release: `./gradlew :app:assembleRelease` then sign with `apksigner` v2/v3 using the owner's keystore.

## Source layout
- `android/app/src/main/java/com/companyguard/app/` — sources Kotlin, écrans de connexion,
  tableau de bord et rappels, ViewModels, Room/SQLCipher, API Retrofit, outbox, sync,
  diagnostics de connexion et workers WorkManager.
- Minimum SDK 26 (Android 8.0). Target SDK 34.
- Compose uses the Kotlin 2.0 Compose compiler plugin (`org.jetbrains.kotlin.plugin.compose`), not `kotlinCompilerExtensionVersion`.
