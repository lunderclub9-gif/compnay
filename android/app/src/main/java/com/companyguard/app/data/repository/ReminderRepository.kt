package com.companyguard.app.data.repository

import com.companyguard.app.data.api.ApiService
import com.companyguard.app.data.api.ReminderCreateRequest
import com.companyguard.app.data.local.ReminderDao
import com.companyguard.app.data.local.ReminderEntity
import kotlinx.coroutines.flow.Flow

class ReminderRepository(
    private val context: android.content.Context,
    private val api: ApiService,
    private val dao: ReminderDao,
    private val auth: AuthRepository
) {

    fun reminders(): Flow<List<ReminderEntity>> = dao.getAll()

    suspend fun refresh(): Result<Unit> {
        val header = auth.authHeader() ?: return Result.failure(Exception("Not authenticated"))
        return try {
            val response = api.reminders(header)
            if (response.isSuccessful) {
                val items = response.body().orEmpty().map {
                    ReminderEntity(
                        id = it.id,
                        title = it.title,
                        description = it.description,
                        dueAtUtc = it.dueAtUtc,
                        priority = it.priority,
                        completed = it.completedAtUtc != null
                    )
                }
                dao.insertAll(items)
                Result.success(Unit)
            } else Result.failure(Exception("Refresh failed: ${response.code()}"))
        } catch (e: Exception) {
            Result.failure(e)
        }
    }

    suspend fun create(title: String, dueAtUtc: String): Result<Unit> {
        val header = auth.authHeader() ?: return Result.failure(Exception("Not authenticated"))
        return try {
            val response = api.createReminder(header, ReminderCreateRequest(title, null, null, 0, dueAtUtc, null, null))
            if (response.isSuccessful) {
                response.body()?.let {
                    dao.insert(ReminderEntity(it.id, it.title, it.description, it.dueAtUtc, it.priority, it.completedAtUtc != null))
                }
                Result.success(Unit)
            } else Result.failure(Exception("Create failed: ${response.code()}"))
        } catch (e: Exception) {
            Result.failure(e)
        }
    }
}
