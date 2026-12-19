package com.companyguard.app.data.security

import android.content.Context
import com.companyguard.app.data.local.AppDatabase

/**
 * Minimal local-only placeholder.
 *
 * The real remote pairing path uses PairingApi. This class remains only for compatibility with
 * older callers and performs no network or pairing work.
 */
class PairingLocalAgent(
    private val context: Context,
    private val database: AppDatabase
) : AutoCloseable {
    fun open(key: String): PairingLocalAgentScope? {
        if (key.isBlank()) return null
        return PairingLocalAgentScope(key)
    }

    override fun close() = Unit

    class PairingLocalAgentScope(private val key: String) : AutoCloseable {
        fun redeem(): String? = key
        override fun close() = Unit
    }
}
