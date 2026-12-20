package com.companyguard.app.data.local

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
    fun roundTripAndEncryptionAtRest() {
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
        assertFalse(SqliteFileHeader.isPlaintext(databaseFile))
        val raw = databaseFile.readBytes()
        assertFalse(String(raw, Charsets.ISO_8859_1).contains("Dossier confidentiel"))

        val reopened = AppDatabaseFactory.build(context, passphrase)
        val titles = runBlocking { reopened.reminderDao().getAllOnce().map { it.title } }
        reopened.close()
        assertEquals(listOf("Dossier confidentiel Martin"), titles)
    }

    private fun removeDatabase() {
        listOf("", "-wal", "-shm", "-journal").forEach {
            context.getDatabasePath(AppDatabaseFactory.DATABASE_NAME + it).delete()
        }
    }
}
