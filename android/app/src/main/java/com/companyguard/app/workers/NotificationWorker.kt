package com.companyguard.app.workers

import android.app.NotificationChannel
import android.app.NotificationManager
import android.content.Context
import android.os.Build
import androidx.core.app.NotificationCompat
import androidx.work.Worker
import androidx.work.WorkerParameters
import com.companyguard.app.ServiceLocator
import com.companyguard.app.data.local.ReminderEntity
import kotlinx.coroutines.flow.first
import kotlinx.coroutines.runBlocking

class NotificationWorker(context: Context, params: WorkerParameters) : Worker(context, params) {
    override fun doWork(): Result {
        ServiceLocator.init(applicationContext)
        val manager = applicationContext.getSystemService(Context.NOTIFICATION_SERVICE) as NotificationManager
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) {
            val channel = NotificationChannel("reminders", "Rappels", NotificationManager.IMPORTANCE_DEFAULT)
            manager.createNotificationChannel(channel)
        }

        val reminders: List<ReminderEntity> = try {
            runBlocking { ServiceLocator.reminderRepository.reminders().first() }
        } catch (e: Exception) {
            emptyList()
        }

        val now = System.currentTimeMillis()
        val due = reminders.filter { !it.completed && parseMillis(it.dueAtUtc) <= now }
        if (due.isNotEmpty()) {
            due.forEach { r ->
                // The due timestamp is part of the key: editing a reminder to a new due date
                // intentionally creates a new delivery opportunity, while retries and reboots
                // do not duplicate the same alert.
                val marker = "${r.id}:${r.dueAtUtc}"
                runBlocking {
                    if (!ServiceLocator.wasNotificationDelivered(marker)) {
                        val notification = NotificationCompat.Builder(applicationContext, "reminders")
                            .setSmallIcon(android.R.drawable.ic_dialog_info)
                            .setContentTitle(r.title)
                            .setContentText(r.description ?: "")
                            .setAutoCancel(true)
                            .build()
                        manager.notify(r.id.hashCode(), notification)
                        ServiceLocator.markNotificationDelivered(marker)
                    }
                }
            }
        }
        return Result.success()
    }

    private fun parseMillis(value: String): Long =
        try { java.time.Instant.parse(value).toEpochMilli() } catch (e: Exception) { Long.MAX_VALUE }
}
