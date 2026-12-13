package com.companyguard.app

import android.content.Context
import androidx.room.Room
import com.companyguard.app.data.api.ApiService
import com.companyguard.app.data.local.AppDatabase
import com.companyguard.app.data.repository.AuthRepository
import com.companyguard.app.data.repository.ConnectionDiagnostics
import com.companyguard.app.data.repository.ReminderRepository
import com.companyguard.app.data.repository.SyncRepository
import com.companyguard.app.data.security.SecureSettingsStore

/**
 * Manual dependency wiring. The API client is built from the saved server endpoint, so a real
 * phone can reach the Windows host on its LAN. There is no fixed emulator URL.
 */
object ServiceLocator {
    private lateinit var appContext: Context

    val settings: SecureSettingsStore by lazy { SecureSettingsStore(appContext) }

    private val database: AppDatabase by lazy {
        Room.databaseBuilder(appContext, AppDatabase::class.java, "companyguard.db")
            .addMigrations(AppDatabase.MIGRATION_1_2, AppDatabase.MIGRATION_2_3)
            .build()
    }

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

    val syncRepository: SyncRepository by lazy {
        SyncRepository(database, authRepository, ::apiService)
    }

    val connectionDiagnostics: ConnectionDiagnostics by lazy {
        ConnectionDiagnostics(settings, ::apiService)
    }

    fun init(context: Context) {
        appContext = context.applicationContext
    }
}
