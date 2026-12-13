package com.companyguard.app.workers

import android.content.Context
import androidx.work.BackoffPolicy
import androidx.work.Constraints
import androidx.work.CoroutineWorker
import androidx.work.ExistingWorkPolicy
import androidx.work.NetworkType
import androidx.work.OneTimeWorkRequestBuilder
import androidx.work.WorkManager
import androidx.work.WorkerParameters
import com.companyguard.app.ServiceLocator
import com.companyguard.app.data.repository.SyncOutcome
import java.util.concurrent.TimeUnit

/**
 * Background synchronisation. It refuses to run without a session or a configured server,
 * retries transient failures with exponential backoff, and never reports success for a run
 * that did not finish.
 */
class SyncWorker(context: Context, params: WorkerParameters) : CoroutineWorker(context, params) {
    override suspend fun doWork(): Result {
        ServiceLocator.init(applicationContext)

        val auth = ServiceLocator.authRepository
        // Logout is local-first. Flush any encrypted revocation left by an offline logout before
        // checking the active session; a device can be fully logged out and still need this work.
        if (ServiceLocator.settings.serverBaseUrl != null) {
            auth.flushPendingRevocation()
        }
        if (!auth.isLoggedIn) return Result.success()
        if (ServiceLocator.settings.serverBaseUrl == null) return Result.success()

        return when (val outcome = ServiceLocator.syncRepository.sync()) {
            is SyncOutcome.Success -> Result.success()
            SyncOutcome.NoServer, SyncOutcome.NotAuthenticated -> Result.success()
            is SyncOutcome.Offline, is SyncOutcome.Failed ->
                if (runAttemptCount >= MAX_RETRIES) Result.failure() else Result.retry()
        }
    }

    companion object {
        private const val MAX_RETRIES = 5
        const val UNIQUE_SYNC = "sync"

        /** Runs a sync as soon as the device has network again. */
        fun requestSync(context: Context) {
            val request = OneTimeWorkRequestBuilder<SyncWorker>()
                .setConstraints(Constraints.Builder().setRequiredNetworkType(NetworkType.CONNECTED).build())
                .setBackoffCriteria(BackoffPolicy.EXPONENTIAL, 30, TimeUnit.SECONDS)
                .build()
            WorkManager.getInstance(context)
                .enqueueUniqueWork("$UNIQUE_SYNC-now", ExistingWorkPolicy.KEEP, request)
        }
    }
}
