package com.companyguard.app

import android.content.Context
import com.companyguard.app.data.api.ApiService
import com.companyguard.app.data.local.AppDatabase
import com.companyguard.app.data.repository.AuthRepository
import com.companyguard.app.data.repository.ReminderRepository
import okhttp3.OkHttpClient
import retrofit2.Retrofit
import retrofit2.converter.gson.GsonConverterFactory

object ServiceLocator {
    private lateinit var appContext: Context
    private val database by lazy { androidx.room.Room.databaseBuilder(appContext, AppDatabase::class.java, "companyguard.db").build() }
    private val api by lazy {
        Retrofit.Builder()
            .baseUrl("https://10.0.2.2:7443/")
            .client(OkHttpClient.Builder().build())
            .addConverterFactory(GsonConverterFactory.create())
            .build()
            .create(ApiService::class.java)
    }
    val authRepository by lazy { AuthRepository(appContext, api) }
    val reminderRepository by lazy { ReminderRepository(appContext, api, database.reminderDao(), authRepository) }

    fun init(context: Context) {
        appContext = context.applicationContext
    }
}