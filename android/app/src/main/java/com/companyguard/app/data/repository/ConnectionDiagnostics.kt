package com.companyguard.app.data.repository

import com.companyguard.app.data.api.ApiService
import com.companyguard.app.data.security.SecureSettingsStore
import com.companyguard.app.data.security.ServerEndpoint
import retrofit2.Response
import java.io.IOException
import java.net.SocketTimeoutException
import java.net.UnknownHostException

/**
 * Connection check for the server settings screen. It reports what failed in plain French:
 * missing configuration, TLS/pin failure, unreachable host, timeout, or an unhealthy service.
 * TLS validation is never bypassed for this probe.
 */
class ConnectionDiagnostics(
    private val settings: SecureSettingsStore,
    private val apiProvider: () -> ApiService?
) {
    suspend fun test(): Result<String> {
        val configured = settings.serverBaseUrl
            ?: return Result.failure(Exception("Aucune adresse de serveur n'est enregistrée."))
        val normalized = ServerEndpoint.normalize(configured).getOrElse { return Result.failure(it) }
        val api = apiProvider()
            ?: return Result.failure(Exception("Client du serveur indisponible."))

        return try {
            val response: Response<Map<String, Any>> = api.health()
            when {
                response.isSuccessful -> Result.success("Serveur joignable : $normalized")
                response.code() == 404 -> Result.failure(Exception("Le serveur répond mais l'adresse semble incorrecte (404)."))
                response.code() in 500..599 ->
                    Result.failure(Exception("Le serveur est joignable mais n'est pas prêt (${response.code()})."))
                else -> Result.failure(Exception("Le serveur a répondu ${response.code()}."))
            }
        } catch (e: java.security.cert.CertificateException) {
            Result.failure(Exception("Certificat refusé. Vérifiez l'empreinte du certificat ou installez le certificat de l'entreprise."))
        } catch (e: javax.net.ssl.SSLPeerUnverifiedException) {
            Result.failure(Exception("Certificat du serveur non approuvé. Vérifiez l'empreinte du certificat."))
        } catch (e: UnknownHostException) {
            Result.failure(Exception("Serveur introuvable. Vérifiez l'adresse et le réseau local."))
        } catch (e: SocketTimeoutException) {
            Result.failure(Exception("Délai dépassé. Le serveur est peut-être éteint ou bloqué par le pare-feu."))
        } catch (e: IOException) {
            Result.failure(Exception("Réseau indisponible. Vérifiez le Wi-Fi et l'adresse du serveur."))
        } catch (e: Exception) {
            Result.failure(Exception("Test de connexion impossible : ${e.message ?: "erreur inconnue"}"))
        }
    }
}
