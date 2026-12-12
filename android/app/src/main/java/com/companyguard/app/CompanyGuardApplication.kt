package com.companyguard.app

import android.app.Application
import androidx.work.BackoffPolicy
import androidx.work.Constraints
import androidx.work.ExistingPeriodicWorkPolicy
import androidx.work.NetworkType
import androidx.work.PeriodicWorkRequestBuilder
import androidx.work.WorkManager
import com.companyguard.app.workers.NotificationWorker
import com.companyguard.app.workers.SyncWorker
import java.util.concurrent.TimeUnit

class CompanyGuardApplication : Application() {
    override fun onCreate() {
        super.onCreate()
        ServiceLocator.init(this)

        val syncRequest = PeriodicWorkRequestBuilder<SyncWorker>(15, TimeUnit.MINUTES)
            .setConstraints(Constraints.Builder().setRequiredNetworkType(NetworkType.CONNECTED).build())
            .setBackoffCriteria(BackoffPolicy.EXPONENTIAL, 30, TimeUnit.SECONDS)
            .build()
        WorkManager.getInstance(this).enqueueUniquePeriodicWork(
            SyncWorker.UNIQUE_SYNC, ExistingPeriodicWorkPolicy.KEEP, syncRequest
        )

        val notifRequest = PeriodicWorkRequestBuilder<NotificationWorker>(1, TimeUnit.HOURS).build()
        WorkManager.getInstance(this).enqueueUniquePeriodicWork(
            "notifications", ExistingPeriodicWorkPolicy.KEEP, notifRequest
        )
    }
}
