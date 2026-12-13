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

/**
 * On-device proof that the Room database is encrypted at rest and that the file cannot be opened
 * without the key held by the Android Keystore.
 *
 * Run with `./gradlew :app:connectedDebugAndroidTest` on a device or an emulator.
 */
@RunWith(AndroidJUnit4::class)
class DatabaseEncryptionTest {
    private val context = InstrumentationRegistry.getInstrumentation().targetContext
    private val databaseFile get() = context.getDatabasePath(AppDatabaseFactory.DATABASE_NAME)

    @Before
    fun clean() {
        removeDatabase()
    }

    @After
    fun tearDown() {
        removeDatabase()
    }

    @Test
    fun databaseFileIsNotReadableWithoutTheKey() {
        val passphrase = DatabasePassphrase.generate()
        val database = AppDatabaseFactory.build(context, passphrase)
        runBlocking {
            database.reminderDao().insert(
                ReminderEntity(
                    id = "018f3a1e-7c2b-7c3d-9f10-2b4c6d8e0f12",
                    title = "Dossier confidentiel Martin",
                    description = "Contrat 45000 euros",
                    dueAtUtc = "2026-12-13T10:00:00Z",
                    priority = 2,
                    completed = false
                )
            )
        }
        database.close()

        assertTrue(databaseFile.isFile)
        assertFalse(
            "The database file must not stay a plain SQLite file",
            SqliteFileHeader.isPlaintext(databaseFile)
        )
        val raw = databaseFile.readBytes()
        assertFalse(String(raw, Charsets.ISO_8859_1).contains("Dossier confidentiel"))
        assertFalse(String(raw, Charsets.ISO_8859_1).contains("45000"))

        // A wrong passphrase must not open the file.
        val wrong = DatabasePassphrase.generate()
        var opened = false
        try {
            val other = AppDatabaseFactory.build(context, wrong)
            runBlocking { other.reminderDao().getAllOnce() }
            other.close()
            opened = true
        } catch (e: Exception) {
            opened = false
        }
        assertFalse("A wrong key must not open the database", opened)

        // The right passphrase still reads the data.
        val reopened = AppDatabaseFactory.build(context, passphrase)
        val titles = runBlocking { reopened.reminderDao().getAllOnce().map { it.title } }
        reopened.close()
        assertEquals(listOf("Dossier confidentiel Martin"), titles)
    }

    @Test
    fun plainSqliteDatabaseIsConvertedWithoutLosingData() {
        // A database written by a version without encryption.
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
        listOf("", "-wal", "-shm", "-journal").forEach {
            context.getDatabasePath(AppDatabaseFactory.DATABASE_NAME + it).delete()
        }
    }
}
