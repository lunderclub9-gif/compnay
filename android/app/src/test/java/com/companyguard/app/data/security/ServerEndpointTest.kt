package com.companyguard.app.data.security

import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

class ServerEndpointTest {

    @Test
    fun acceptsLanAddressAndAddsTrailingSlash() {
        val result = ServerEndpoint.normalize("https://192.168.1.20:7443")
        assertTrue(result.isSuccess)
        assertEquals("https://192.168.1.20:7443/", result.getOrThrow())
    }

    @Test
    fun acceptsHostNameWithPort() {
        val result = ServerEndpoint.normalize("https://poste-bureau.local:7443/")
        assertTrue(result.isSuccess)
        assertEquals("https://poste-bureau.local:7443/", result.getOrThrow())
    }

    @Test
    fun rejectsCleartextHttp() {
        val result = ServerEndpoint.normalize("http://192.168.1.20:7443/")
        assertTrue(result.isFailure)
    }

    @Test
    fun rejectsEmptyAddress() {
        assertTrue(ServerEndpoint.normalize("   ").isFailure)
    }

    @Test
    fun rejectsAddressWithCredentials() {
        assertTrue(ServerEndpoint.normalize("https://user:secret@192.168.1.20:7443/").isFailure)
    }

    @Test
    fun rejectsAddressWithoutHost() {
        assertTrue(ServerEndpoint.normalize("https://").isFailure)
    }

    @Test
    fun rejectsQueryParameters() {
        assertTrue(ServerEndpoint.normalize("https://192.168.1.20:7443/?x=1").isFailure)
    }

    @Test
    fun normalizesPinAndRejectsWrongLength() {
        val pin = "AA".repeat(32)
        assertEquals(pin.lowercase(), ServerEndpoint.validatePin(pin).getOrThrow())
        assertTrue(ServerEndpoint.validatePin("abc").isFailure)
        assertNull(ServerEndpoint.validatePin("  ").getOrThrow())
    }

    @Test
    fun acceptsPinWithColons() {
        val pin = "aa:".repeat(32).dropLast(1)
        assertEquals("aa".repeat(32), ServerEndpoint.validatePin(pin).getOrThrow())
    }
}
