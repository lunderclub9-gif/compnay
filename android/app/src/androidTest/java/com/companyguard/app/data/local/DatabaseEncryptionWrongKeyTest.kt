package com.companyguard.app.data.local

import androidx.test.ext.junit.runners.AndroidJUnit4
import androidx.test.platform.app.InstrumentationRegistry
import com.companyguard.app.data.security.DatabasePassphrase
import kotlinx.coroutines.runBlocking
import org.junit.After
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Before
import org.junit.Test
import org.junit.runner.RunWith

@RunWith(AndroidJUnit4::class)
class DatabaseEncryptionWrongKeyTest {
    private val context = InstrumentationRegistry.getInstrumentation().targetContext

    @Before
    fun clean() { removeDatabase() }

    @After
    fun tearDown() { removeDatabase() }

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

        val databaseFile = context.getDatabasePath(AppDatabaseFactory.DATABASE_NAME)
        assertTrue(databaseFile.isFile)
        assertFalse(SqliteFileHeader.isPlaintext(databaseFile))
        val raw = databaseFile.readBytes()
        assertFalse(String(raw, Charsets.ISO_8859_1).contains("Dossier confidentiel"))
        assertFalse(String(raw, Charsets.ISO_8859_1).contains("45000"))

        val wrong = DatabasePassphrase.generate()
        val quarantined = AppDatabaseFactory.build(context, wrong)
        val wrongTitles = runBlocking { quarantined.reminderDao().getAllOnce().map { it.title } }
        quarantined.close()
        assertFalse(
            "A wrong key must not read the original data",
            wrongTitles == listOf("Dossier confidentiel Martin")
        )
    }

    private fun removeDatabase() {
        val parent = context.getDatabasePath(AppDatabaseFactory.DATABASE_NAME).parentFile ?: return
        parent.listFiles()?.filter { it.name.startsWith(AppDatabaseFactory.DATABASE_NAME) }?.forEach { it.delete() }
    }
}
