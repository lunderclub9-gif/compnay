package com.companyguard.app

import org.junit.Assert.assertTrue
import org.junit.Test

class SqlCipherLoadTest {
    @Test
    fun loadSqlCipher() {
        System.loadLibrary("sqlcipher")
        assertTrue(true)
    }
}
