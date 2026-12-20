package com.companyguard.app.data.local

import android.content.ContentValues
import android.database.sqlite.SQLiteDatabase as PlainSQLiteDatabase
import androidx.test.ext.junit.runners.AndroidJUnit4
import androidx.test.platform.app.InstrumentationRegistry
import com.companyguard.app.data.security.DatabasePassphrase
import kotlinx.coroutines.runBlocking
import org.junit.After
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Before
import org.junit.Test
import org.junit.runner.RunWith

@RunWith(AndroidJUnit4::class)
class DatabaseEncryptionTest {
    private val context = InstrumentationRegistry.getInstrumentation().targetContext
    private val databaseFile get() = context.getDatabasePath(AppDatabaseFactory.DATABASE_NAME)

    @Before
    fun clean() { removeDatabase() }

    @After
    fun tearDown() { removeDatabase() }

    @Test
    fun plainSqliteDatabaseIsConvertedWithoutLosingData() {
        preparePlainDatabase()
        assertTrue(SqliteFileHeader.isPlaintext(databaseFile))

        val passphrase = DatabasePassphrase.generate()
        val database = AppDatabaseFactory.build(context, passphrase)
        val titles = runBlocking { database.reminderDao().getAllOnce().map { it.title } }
        database.close()

        assertEquals(listOf("Ancien rappel"), titles)
        assertFalse(SqliteFileHeader.isPlaintext(databaseFile))
    }

    private fun preparePlainDatabase() {
        removeDatabase()
        databaseFile.parentFile?.mkdirs()
        val plain = PlainSQLiteDatabase.openOrCreateDatabase(databaseFile, null)
        plain.execSQL(
            "CREATE TABLE reminders (id TEXT NOT NULL PRIMARY KEY, title TEXT NOT NULL, " +
                "description TEXT, dueAtUtc TEXT NOT NULL, priority INTEGER NOT NULL, " +
                "completed INTEGER NOT NULL, revision INTEGER NOT NULL DEFAULT 0)"
        )
        plain.execSQL(
            "CREATE TABLE IF NOT EXISTS outbox (id TEXT NOT NULL PRIMARY KEY, entityType TEXT NOT NULL, " +
                "entityId TEXT NOT NULL, operation TEXT NOT NULL, payloadJson TEXT, " +
                "baseRevision INTEGER NOT NULL, idempotencyKey TEXT NOT NULL, " +
                "createdAtUtc TEXT NOT NULL, attemptCount INTEGER NOT NULL DEFAULT 0, lastError TEXT)"
        )
        plain.execSQL("CREATE UNIQUE INDEX IF NOT EXISTS ix_outbox_idempotency ON outbox(idempotencyKey)")
        plain.execSQL("CREATE TABLE IF NOT EXISTS sync_state (key TEXT NOT NULL PRIMARY KEY, value TEXT NOT NULL)")
        plain.execSQL(
            "CREATE TABLE IF NOT EXISTS sync_conflict (id TEXT NOT NULL PRIMARY KEY, " +
                "entityType TEXT NOT NULL, entityId TEXT NOT NULL, localPayloadJson TEXT, " +
                "serverPayloadJson TEXT, detectedAtUtc TEXT NOT NULL, reason TEXT)"
        )
        plain.execSQL("PRAGMA user_version = 3")
        val values = ContentValues().apply {
            put("id", "018f3a1e-7c2b-7c3d-9f10-2b4c6d8e0f99")
            put("title", "Ancien rappel")
            putNull("description")
            put("dueAtUtc", "2026-01-01T08:00:00Z")
            put("priority", 1)
            put("completed", 0)
            put("revision", 0)
        }
        plain.insertOrThrow("reminders", null, values)
        plain.close()
    }

    private fun removeDatabase() {
        val parent = context.getDatabasePath(AppDatabaseFactory.DATABASE_NAME).parentFile ?: return
        parent.listFiles()?.filter { it.name.startsWith(AppDatabaseFactory.DATABASE_NAME) }?.forEach { it.delete() }
    }
}
