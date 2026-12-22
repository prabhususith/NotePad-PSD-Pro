package com.psdtechnologies.notepadpsd.ui

import android.content.Context
import android.view.LayoutInflater
import android.widget.TextView
import com.google.android.material.bottomsheet.BottomSheetDialog
import com.google.android.material.button.MaterialButton
import com.google.android.material.chip.Chip
import com.google.android.material.textfield.TextInputEditText
import com.psdtechnologies.notepadpsd.R
import com.psdtechnologies.notepadpsd.core.FormatterEngine
import com.psdtechnologies.notepadpsd.core.JsonIndent
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import java.io.ByteArrayOutputStream
import java.io.InputStream
import java.net.HttpURLConnection
import java.net.URL

/**
 * Material 3 BottomSheetDialog HTTP/REST Client supporting GET, POST, PUT, DELETE
 * via [HttpURLConnection] on [Dispatchers.IO], with automatic JSON pretty-printing
 * via [FormatterEngine]. Compatible with minSdk 23.
 */
class RestClientSheet(
    private val context: Context,
    private val scope: CoroutineScope
) {

    companion object {
        private const val CONNECT_TIMEOUT_MS = 15_000
        private const val READ_TIMEOUT_MS = 15_000
        private const val MAX_RESPONSE_BYTES = 2 * 1024 * 1024 // 2 MB cap for Redmi Note 4
    }

    private data class HttpResponseResult(
        val statusCode: Int,
        val statusMessage: String,
        val elapsedMs: Long,
        val formattedBody: String
    )

    fun show() {
        val dialog = BottomSheetDialog(context)
        val view = LayoutInflater.from(context).inflate(R.layout.sheet_rest_client, null)
        dialog.setContentView(view)

        val chipGet = view.findViewById<Chip>(R.id.chipMethodGet)
        val chipPost = view.findViewById<Chip>(R.id.chipMethodPost)
        val chipPut = view.findViewById<Chip>(R.id.chipMethodPut)
        val chipDelete = view.findViewById<Chip>(R.id.chipMethodDelete)
        val etUrl = view.findViewById<TextInputEditText>(R.id.etRestUrl)
        val etBody = view.findViewById<TextInputEditText>(R.id.etRestBody)
        val btnSend = view.findViewById<MaterialButton>(R.id.btnRestSend)
        val tvStatus = view.findViewById<TextView>(R.id.tvRestStatus)
        val tvResponse = view.findViewById<TextView>(R.id.tvRestResponse)

        fun selectedMethod(): String = when {
            chipPost.isChecked -> "POST"
            chipPut.isChecked -> "PUT"
            chipDelete.isChecked -> "DELETE"
            chipGet.isChecked -> "GET"
            else -> "GET"
        }

        btnSend.setOnClickListener {
            val rawUrl = etUrl.text?.toString()?.trim().orEmpty()
            if (rawUrl.isEmpty()) {
                tvStatus.text = "Enter a URL"
                return@setOnClickListener
            }
            val method = selectedMethod()
            val bodyText = etBody.text?.toString().orEmpty()

            btnSend.isEnabled = false
            tvStatus.text = "Sending $method..."
            tvResponse.text = "Loading..."

            scope.launch(Dispatchers.IO) {
                val startNs = System.nanoTime()
                try {
                    val result = executeHttpRequest(rawUrl, method, bodyText, startNs)
                    withContext(Dispatchers.Main) {
                        if (!dialog.isShowing) return@withContext
                        btnSend.isEnabled = true
                        val statusLabel = if (result.statusMessage.isNotBlank()) {
                            "HTTP ${result.statusCode} ${result.statusMessage} | ${result.elapsedMs} ms"
                        } else {
                            "HTTP ${result.statusCode} | ${result.elapsedMs} ms"
                        }
                        tvStatus.text = statusLabel
                        tvResponse.text = result.formattedBody.ifEmpty { "(Empty body)" }
                    }
                } catch (e: Exception) {
                    val elapsedMs = ((System.nanoTime() - startNs) / 1_000_000L).coerceAtLeast(0L)
                    withContext(Dispatchers.Main) {
                        if (!dialog.isShowing) return@withContext
                        btnSend.isEnabled = true
                        tvStatus.text = "Error | $elapsedMs ms"
                        tvResponse.text = "${e.javaClass.simpleName}: ${e.message ?: "Request failed"}"
                    }
                }
            }
        }

        dialog.show()
    }

    private fun executeHttpRequest(
        rawUrl: String,
        method: String,
        bodyText: String,
        startNs: Long
    ): HttpResponseResult {
        val url = URL(rawUrl)
        val conn = (url.openConnection() as HttpURLConnection).apply {
            requestMethod = method
            connectTimeout = CONNECT_TIMEOUT_MS
            readTimeout = READ_TIMEOUT_MS
            setRequestProperty("Accept", "application/json, text/plain, */*")
            setRequestProperty("User-Agent", "NotePadPSD-Android/1.0")
        }

        return try {
            val shouldSendBody = (method == "POST" || method == "PUT") ||
                (method == "DELETE" && bodyText.isNotBlank())
            if (shouldSendBody) {
                conn.doOutput = true
                conn.setRequestProperty("Content-Type", "application/json; charset=UTF-8")
                conn.outputStream.use { os ->
                    os.write(bodyText.toByteArray(Charsets.UTF_8))
                    os.flush()
                }
            }

            val code = conn.responseCode
            val message = conn.responseMessage.orEmpty()
            val stream: InputStream? = if (code in 200..299) {
                conn.inputStream
            } else {
                conn.errorStream ?: conn.inputStream
            }
            val rawBody = stream?.use { readBoundedUtf8(it) }.orEmpty()
            val elapsedMs = ((System.nanoTime() - startNs) / 1_000_000L).coerceAtLeast(0L)
            val formatted = tryFormatJson(rawBody)

            HttpResponseResult(
                statusCode = code,
                statusMessage = message,
                elapsedMs = elapsedMs,
                formattedBody = formatted
            )
        } finally {
            conn.disconnect()
        }
    }

    private fun readBoundedUtf8(input: InputStream): String {
        val out = ByteArrayOutputStream()
        val buf = ByteArray(8192)
        var total = 0
        while (total < MAX_RESPONSE_BYTES) {
            val read = input.read(buf, 0, minOf(buf.size, MAX_RESPONSE_BYTES - total))
            if (read <= 0) break
            out.write(buf, 0, read)
            total += read
        }
        val text = out.toString(Charsets.UTF_8.name())
        return if (total >= MAX_RESPONSE_BYTES) {
            "$text\n\n[Truncated at 2 MB]"
        } else {
            text
        }
    }

    private fun tryFormatJson(rawBody: String): String {
        val trimmed = rawBody.trim()
        if (trimmed.isEmpty()) return ""
        return if (trimmed.startsWith("{") || trimmed.startsWith("[")) {
            try {
                FormatterEngine.formatJson(trimmed, indent = JsonIndent.TWO_SPACES)
            } catch (_: Exception) {
                rawBody
            }
        } else {
            rawBody
        }
    }
}
