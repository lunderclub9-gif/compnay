package com.companyguard.app.data.repository

import org.junit.Assert.assertFalse
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

class OutboxPolicyTest {

    @Test
    fun acceptsEverySupportedTypeAndOperation() {
        for (type in OutboxPolicy.supportedTypes) {
            for (operation in OutboxPolicy.supportedOperations) {
                assertTrue("$type/$operation", OutboxPolicy.isSupported(type, operation))
            }
        }
    }

    @Test
    fun rejectsUnknownTypeWithReason() {
        val reason = OutboxPolicy.rejectionReason("payroll", "create")
        assertNotNull(reason)
        assertTrue(reason!!.contains("non pris en charge"))
        assertFalse(OutboxPolicy.isSupported("payroll", "create"))
    }

    @Test
    fun rejectsUnknownOperationWithReason() {
        val reason = OutboxPolicy.rejectionReason("reminder", "upsert")
        assertNotNull(reason)
        assertTrue(reason!!.contains("Opération"))
        assertFalse(OutboxPolicy.isSupported("reminder", "upsert"))
    }

    @Test
    fun normalisesCaseAndWhitespace() {
        assertTrue(OutboxPolicy.isSupported(" Reminder ", " CREATE "))
        assertNull(OutboxPolicy.rejectionReason("TASK", "delete"))
    }
}
