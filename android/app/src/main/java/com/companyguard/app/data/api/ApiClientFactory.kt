package com.companyguard.app.data.api

import okhttp3.CertificatePinner
import okhttp3.HttpUrl.Companion.toHttpUrl
import okhttp3.OkHttpClient
import retrofit2.Retrofit
import retrofit2.converter.gson.GsonConverterFactory
import java.util.concurrent.TimeUnit

/**
 * Builds the API client for the configured server.
 *
 * TLS is never weakened: the default platform trust store and hostname verification stay in
 * place. When the owner records a certificate pin during device pairing, it is added as an
 * additional constraint, never as a replacement for certificate validation.
 */
object ApiClientFactory {
    fun create(baseUrl: String, pinSha256: String?): ApiService {
        val builder = OkHttpClient.Builder()
            .connectTimeout(15, TimeUnit.SECONDS)
            .readTimeout(30, TimeUnit.SECONDS)
            .writeTimeout(60, TimeUnit.SECONDS)
            .retryOnConnectionFailure(true)

        if (!pinSha256.isNullOrBlank()) {
            val host = runCatching { baseUrl.toHttpUrl().host }.getOrNull()
            if (!host.isNullOrBlank()) {
                builder.certificatePinner(
                    CertificatePinner.Builder()
                        .add(host, "sha256/$pinSha256")
                        .build()
                )
            }
        }

        return Retrofit.Builder()
            .baseUrl(baseUrl)
            .client(builder.build())
            .addConverterFactory(GsonConverterFactory.create())
            .build()
            .create(ApiService::class.java)
    }
}
