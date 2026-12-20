package com.companyguard.app.data.local

import androidx.room.Database
import androidx.room.RoomDatabase
import androidx.room.migration.Migration
import androidx.sqlite.db.SupportSQLiteDatabase

@Database(
    entities = [ReminderEntity::class, OutboxEntity::class, SyncStateEntity::class, SyncConflictEntity::class, V1RecordEntity::class],
    version = 4,
    exportSchema = false
)
abstract class AppDatabase : RoomDatabase() {
    abstract fun reminderDao(): ReminderDao
    abstract fun outboxDao(): OutboxDao
    abstract fun syncStateDao(): SyncStateDao
    abstract fun syncConflictDao(): SyncConflictDao
    abstract fun v1RecordDao(): V1RecordDao

    companion object {
        /** Adds the revision column and the offline sync tables without losing local data. */
        val MIGRATION_1_2 = object : Migration(1, 2) {
            override fun migrate(db: SupportSQLiteDatabase) {
                db.execSQL("ALTER TABLE reminders ADD COLUMN revision INTEGER NOT NULL DEFAULT 0")
                db.execSQL(
                    "CREATE TABLE IF NOT EXISTS outbox (" +
                        "id TEXT NOT NULL PRIMARY KEY, entityType TEXT NOT NULL, entityId TEXT NOT NULL, " +
                        "operation TEXT NOT NULL, payloadJson TEXT, baseRevision INTEGER NOT NULL, " +
                        "idempotencyKey TEXT NOT NULL, createdAtUtc TEXT NOT NULL, " +
                        "attemptCount INTEGER NOT NULL, lastError TEXT)"
                )
                db.execSQL("CREATE UNIQUE INDEX IF NOT EXISTS index_outbox_idempotencyKey ON outbox(idempotencyKey)")
                db.execSQL("CREATE TABLE IF NOT EXISTS sync_state (key TEXT NOT NULL PRIMARY KEY, value TEXT NOT NULL)")
                db.execSQL(
                    "CREATE TABLE IF NOT EXISTS sync_conflict (" +
                        "id TEXT NOT NULL PRIMARY KEY, entityType TEXT NOT NULL, entityId TEXT NOT NULL, " +
                        "localPayloadJson TEXT, serverPayloadJson TEXT, detectedAtUtc TEXT NOT NULL)"
                )
            }
        }

        /** Adds a human-readable reason to the conflict/dead-letter store. */
        val MIGRATION_2_3 = object : Migration(2, 3) {
            override fun migrate(db: SupportSQLiteDatabase) {
                db.execSQL("ALTER TABLE sync_conflict ADD COLUMN reason TEXT")
            }
        }

        val MIGRATION_3_4 = object : Migration(3, 4) {
            override fun migrate(db: SupportSQLiteDatabase) {
                db.execSQL("DROP INDEX IF EXISTS ix_outbox_idempotency")
                db.execSQL("CREATE UNIQUE INDEX IF NOT EXISTS index_outbox_idempotencyKey ON outbox(idempotencyKey)")
                db.execSQL(
                    "CREATE TABLE IF NOT EXISTS v1_record (" +
                        "entityType TEXT NOT NULL, id TEXT NOT NULL, title TEXT NOT NULL, " +
                        "summary TEXT, payloadJson TEXT NOT NULL, revision INTEGER NOT NULL, " +
                        "updatedAtUtc TEXT NOT NULL, deleted INTEGER NOT NULL DEFAULT 0, " +
                        "PRIMARY KEY(entityType, id))"
                )
            }
        }
    }
}
