package com.companyguard.app

import android.content.Context
import com.companyguard.app.data.api.ApiService
import com.companyguard.app.data.local.AppDatabase
import com.companyguard.app.data.local.AppDatabaseFactory
import com.companyguard.app.data.local.V1RecordDao
import com.companyguard.app.data.repository.AuthRepository
import com.companyguard.app.data.repository.ConnectionDiagnostics
import com.companyguard.app.data.repository.ReminderRepository
import com.companyguard.app.data.repository.EmployeeRepository
import com.companyguard.app.data.repository.PairingOnboardingRepository
import com.companyguard.app.data.repository.SyncRepository
import com.companyguard.app.data.repository.VehicleRepository
import com.companyguard.app.data.security.DatabaseKeyStore
import com.companyguard.app.data.security.EncryptedFileStore
import com.companyguard.app.data.security.SecureSettingsStore

/**
 * Manual dependency wiring. The API client is built from the saved server endpoint, so a real
 * phone can reach the Windows host on its LAN. There is no fixed emulator URL.
 */
object ServiceLocator {
    private lateinit var appContext: Context

    val settings: SecureSettingsStore by lazy { SecureSettingsStore(appContext) }

    /** Encrypted with SQLCipher; the passphrase lives in the Keystore-backed key store. */
    private val database: AppDatabase by lazy {
        AppDatabaseFactory.build(appContext, DatabaseKeyStore(appContext).passphrase())
    }

    /** Local files (pending uploads) encrypted with an Android Keystore key. */
    val pendingUploadStore: EncryptedFileStore by lazy { EncryptedFileStore(appContext) }

    @Volatile
    private var cachedApi: ApiService? = null

    @Volatile
    private var cachedApiKey: String? = null

    /** Returns null until the owner has saved a valid server endpoint. */
    fun apiService(): ApiService? {
        val baseUrl = settings.serverBaseUrl ?: return null
        val pin = settings.certificatePin
        val key = "$baseUrl|${pin ?: ""}"
        if (key == cachedApiKey && cachedApi != null) return cachedApi
        return synchronized(this) {
            if (key != cachedApiKey) {
                cachedApi = com.companyguard.app.data.api.ApiClientFactory.create(baseUrl, pin)
                cachedApiKey = key
            }
            cachedApi
        }
    }

    /** Rebuilds the client after the endpoint or certificate pin changes. */
    fun invalidateApiClient() {
        synchronized(this) {
            cachedApi = null
            cachedApiKey = null
        }
    }

    val authRepository: AuthRepository by lazy { AuthRepository(appContext, ::apiService) }

    val reminderRepository: ReminderRepository by lazy {
        ReminderRepository(database.reminderDao(), database.outboxDao())
    }

    val v1RecordsRepository: com.companyguard.app.data.repository.V1RecordsRepository by lazy {
        com.companyguard.app.data.repository.V1RecordsRepository(authRepository, ::apiService, database.v1RecordDao(), database.outboxDao())
    }

    val syncRepository: SyncRepository by lazy {
        SyncRepository(database, authRepository, ::apiService)
    }

    val employeeRepository: EmployeeRepository by lazy {
        EmployeeRepository(authRepository, ::apiService, database.outboxDao())
    }

    val vehicleRepository: VehicleRepository by lazy {
        VehicleRepository(authRepository, ::apiService, database.v1RecordDao(), database.outboxDao())
    }

    val connectionDiagnostics: ConnectionDiagnostics by lazy {
        ConnectionDiagnostics(settings, ::apiService)
    }

    /** Android first-run onboarding: the only user input is the pairing key. */
        val pairingOnboardingRepository: PairingOnboardingRepository by lazy {
        PairingOnboardingRepository(authRepository, ::apiService, appContext)
    }

    /** Persistent notification delivery markers prevent duplicate alerts after worker reruns. */
    suspend fun wasNotificationDelivered(key: String): Boolean =
        database.syncStateDao().get("notification:$key") == "delivered"

    suspend fun markNotificationDelivered(key: String) {
        database.syncStateDao().put(
            com.companyguard.app.data.local.SyncStateEntity("notification:$key", "delivered")
        )
    }

    fun init(context: Context) {
        appContext = context.applicationContext
    }
}
