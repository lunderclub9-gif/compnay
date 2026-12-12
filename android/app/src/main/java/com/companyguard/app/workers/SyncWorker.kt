package com.companyguard.app.workers

import android.content.Context
import androidx.work.CoroutineWorker
import androidx.work.WorkerParameters
import com.companyguard.app.ServiceLocator

class SyncWorker(context: Context, params: WorkerParameters) : CoroutineWorker(context, params) {
    override suspend fun doWork(): Result {
        ServiceLocator.init(applicationContext)
        return try {
            ServiceLocator.reminderRepository.refresh()
            Result.success()
        } catch (e: Exception) {
            Result.retry()
        }
    }
}