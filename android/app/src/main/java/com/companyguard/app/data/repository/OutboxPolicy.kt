package com.companyguard.app.data.repository

/**
 * What the sync engine can send. A queued operation outside this list is not dropped silently:
 * it is moved to the conflict/dead-letter store with a French reason and surfaced to the user.
 */
object OutboxPolicy {
    val supportedTypes: Set<String> = setOf("reminder", "task", "contract", "document", "asset")
    val supportedOperations: Set<String> = setOf("create", "update", "delete")

    fun rejectionReason(entityType: String, operation: String): String? {
        val type = entityType.trim().lowercase()
        val op = operation.trim().lowercase()
        if (type !in supportedTypes) {
            return "Type de donnée non pris en charge par la synchronisation : $entityType."
        }
        if (op !in supportedOperations) {
            return "Opération de synchronisation non prise en charge : $operation."
        }
        return null
    }

    fun isSupported(entityType: String, operation: String): Boolean =
        rejectionReason(entityType, operation) == null
}
