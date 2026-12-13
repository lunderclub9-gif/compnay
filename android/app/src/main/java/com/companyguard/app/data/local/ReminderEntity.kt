package com.companyguard.app.data.local

import androidx.room.Entity
import androidx.room.PrimaryKey

@Entity(tableName = "reminders")
data class ReminderEntity(
    @PrimaryKey val id: String,
    val title: String,
    val description: String?,
    val dueAtUtc: String,
    val priority: Int,
    val completed: Boolean,
    val revision: Long = 0
)
