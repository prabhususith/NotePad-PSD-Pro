package com.psdtechnologies.notepadpsd.core

import java.io.File
import java.io.FileInputStream
import java.nio.ByteBuffer
import java.nio.CharBuffer
import java.nio.charset.Charset
import java.nio.charset.CodingErrorAction

/**
 * Supported text file encodings for NotePad PSD Mobile.
 */
enum class TextEncoding(
    val displayName: String,
    val charset: Charset,
    val hasBom: Boolean,
    val bomBytes: ByteArray
) {
    UTF_8("UTF-8", Charsets.UTF_8, false, ByteArray(0)),
    UTF_8_BOM("UTF-8 BOM", Charsets.UTF_8, true, byteArrayOf(0xEF.toByte(), 0xBB.toByte(), 0xBF.toByte())),
    UTF_16_LE("UTF-16 LE", Charsets.UTF_16LE, true, byteArrayOf(0xFF.toByte(), 0xFE.toByte())),
    UTF_16_BE("UTF-16 BE", Charsets.UTF_16BE, true, byteArrayOf(0xFE.toByte(), 0xFF.toByte())),
    WINDOWS_1252("Windows-1252", Charset.forName("windows-1252"), false, ByteArray(0)),
    ISO_8859_1("ISO-8859-1", Charsets.ISO_8859_1, false, ByteArray(0))
}

/**
 * Supported end-of-line sequences.
 */
enum class EolMode(val displayName: String, val sequence: String) {
    LF("LF", "\n"),
    CRLF("CRLF", "\r\n"),
    CR("CR", "\r")
}

/**
 * Result of encoding detection on a byte sample or file.
 */
data class EncodingDetectionResult(
    val encoding: TextEncoding,
    val bomLength: Int,
    val confidence: Float
)

/**
 * Encoding detection (UTF-8 BOM, UTF-16 LE/BE BOM, UTF-8, ISO-8859-1 / Windows-1252)
 * and EOL detection/conversion (CRLF, LF, CR).
 * Compatible with Android minSdk 23.
 */
object EncodingAndEol {

    private const val DEFAULT_SAMPLE_SIZE = 65536

    /**
     * Detects text encoding from a byte array sample.
     */
    fun detectEncoding(bytes: ByteArray, length: Int = bytes.size): EncodingDetectionResult {
        val len = length.coerceIn(0, bytes.size)

        // 1. Check BOM markers first
        if (len >= 3 &&
            bytes[0] == 0xEF.toByte() &&
            bytes[1] == 0xBB.toByte() &&
            bytes[2] == 0xBF.toByte()
        ) {
            return EncodingDetectionResult(TextEncoding.UTF_8_BOM, 3, 1.0f)
        }
        if (len >= 2 &&
            bytes[0] == 0xFF.toByte() &&
            bytes[1] == 0xFE.toByte()
        ) {
            return EncodingDetectionResult(TextEncoding.UTF_16_LE, 2, 1.0f)
        }
        if (len >= 2 &&
            bytes[0] == 0xFE.toByte() &&
            bytes[1] == 0xFF.toByte()
        ) {
            return EncodingDetectionResult(TextEncoding.UTF_16_BE, 2, 1.0f)
        }

        if (len == 0) {
            return EncodingDetectionResult(TextEncoding.UTF_8, 0, 1.0f)
        }

        // 2. Validate UTF-8 byte sequences (ignoring a potentially truncated multi-byte char at sample end)
        val utf8Status = analyzeUtf8(bytes, len)
        if (utf8Status.isValid) {
            val confidence = if (utf8Status.hasMultibyte) 0.98f else 0.90f
            return EncodingDetectionResult(TextEncoding.UTF_8, 0, confidence)
        }

        // 3. Distinguish Windows-1252 vs ISO-8859-1 by presence of 0x80..0x9F printable range
        var hasWin1252Range = false
        for (i in 0 until len) {
            val b = bytes[i].toInt() and 0xFF
            if (b in 0x80..0x9F) {
                hasWin1252Range = true
                break
            }
        }
        return if (hasWin1252Range) {
            EncodingDetectionResult(TextEncoding.WINDOWS_1252, 0, 0.80f)
        } else {
            EncodingDetectionResult(TextEncoding.ISO_8859_1, 0, 0.80f)
        }
    }

    /**
     * Detects text encoding by reading up to [sampleSize] bytes from [file].
     */
    fun detectEncoding(file: File, sampleSize: Int = DEFAULT_SAMPLE_SIZE): EncodingDetectionResult {
        if (!file.exists() || !file.isFile || file.length() == 0L) {
            return EncodingDetectionResult(TextEncoding.UTF_8, 0, 1.0f)
        }
        val toRead = minOf(file.length(), sampleSize.toLong()).toInt()
        val buffer = ByteArray(toRead)
        var totalRead = 0
        FileInputStream(file).use { fis ->
            while (totalRead < toRead) {
                val n = fis.read(buffer, totalRead, toRead - totalRead)
                if (n <= 0) break
                totalRead += n
            }
        }
        return detectEncoding(buffer, totalRead)
    }

    /**
     * Decodes [bytes] using [encoding], optionally stripping the leading BOM if present.
     */
    fun decode(bytes: ByteArray, encoding: TextEncoding, stripBom: Boolean = true): String {
        val offset = if (stripBom && hasMatchingBom(bytes, encoding)) encoding.bomBytes.size else 0
        val length = (bytes.size - offset).coerceAtLeast(0)
        if (length == 0) return ""
        val decoder = encoding.charset.newDecoder()
            .onMalformedInput(CodingErrorAction.REPLACE)
            .onUnmappableCharacter(CodingErrorAction.REPLACE)
        val out: CharBuffer = decoder.decode(ByteBuffer.wrap(bytes, offset, length))
        return out.toString()
    }

    /**
     * Encodes [text] into bytes using [encoding], optionally prepending BOM.
     */
    fun encode(text: String, encoding: TextEncoding, includeBom: Boolean = encoding.hasBom): ByteArray {
        val payload = text.toByteArray(encoding.charset)
        if (!includeBom || encoding.bomBytes.isEmpty()) {
            return payload
        }
        val result = ByteArray(encoding.bomBytes.size + payload.size)
        System.arraycopy(encoding.bomBytes, 0, result, 0, encoding.bomBytes.size)
        System.arraycopy(payload, 0, result, encoding.bomBytes.size, payload.size)
        return result
    }

    /**
     * Detects the dominant EOL style in [text]. Defaults to [EolMode.LF] if no line breaks exist.
     */
    fun detectEol(text: CharSequence): EolMode {
        var crlfCount = 0
        var lfCount = 0
        var crCount = 0
        var i = 0
        val len = text.length
        while (i < len) {
            val c = text[i]
            if (c == '\r') {
                if (i + 1 < len && text[i + 1] == '\n') {
                    crlfCount++
                    i += 2
                    continue
                } else {
                    crCount++
                }
            } else if (c == '\n') {
                lfCount++
            }
            i++
        }
        return when {
            crlfCount == 0 && lfCount == 0 && crCount == 0 -> EolMode.LF
            crlfCount >= lfCount && crlfCount >= crCount -> EolMode.CRLF
            lfCount >= crlfCount && lfCount >= crCount -> EolMode.LF
            else -> EolMode.CR
        }
    }

    /**
     * Detects dominant EOL directly from raw bytes (ASCII-compatible encodings).
     */
    fun detectEolFromBytes(bytes: ByteArray, length: Int = bytes.size): EolMode {
        val len = length.coerceIn(0, bytes.size)
        var crlfCount = 0
        var lfCount = 0
        var crCount = 0
        var i = 0
        while (i < len) {
            val b = bytes[i]
            if (b == '\r'.code.toByte()) {
                if (i + 1 < len && bytes[i + 1] == '\n'.code.toByte()) {
                    crlfCount++
                    i += 2
                    continue
                } else {
                    crCount++
                }
            } else if (b == '\n'.code.toByte()) {
                lfCount++
            }
            i++
        }
        return when {
            crlfCount == 0 && lfCount == 0 && crCount == 0 -> EolMode.LF
            crlfCount >= lfCount && crlfCount >= crCount -> EolMode.CRLF
            lfCount >= crlfCount && lfCount >= crCount -> EolMode.LF
            else -> EolMode.CR
        }
    }

    /**
     * Converts all line endings in [text] (CRLF, LF, CR) to [targetEol].
     */
    fun convertEol(text: String, targetEol: EolMode): String {
        if (text.isEmpty()) return text
        val seq = targetEol.sequence
        val sb = StringBuilder(text.length)
        var i = 0
        val len = text.length
        while (i < len) {
            val c = text[i]
            if (c == '\r') {
                sb.append(seq)
                if (i + 1 < len && text[i + 1] == '\n') {
                    i += 2
                } else {
                    i++
                }
            } else if (c == '\n') {
                sb.append(seq)
                i++
            } else {
                sb.append(c)
                i++
            }
        }
        return sb.toString()
    }

    private fun hasMatchingBom(bytes: ByteArray, encoding: TextEncoding): Boolean {
        val bom = encoding.bomBytes
        if (bom.isEmpty() || bytes.size < bom.size) return false
        for (i in bom.indices) {
            if (bytes[i] != bom[i]) return false
        }
        return true
    }

    private data class Utf8Analysis(val isValid: Boolean, val hasMultibyte: Boolean)

    private fun analyzeUtf8(bytes: ByteArray, len: Int): Utf8Analysis {
        var i = 0
        var hasMultibyte = false
        while (i < len) {
            val b0 = bytes[i].toInt() and 0xFF
            if (b0 <= 0x7F) {
                i++
                continue
            }
            hasMultibyte = true
            val extraBytes = when {
                b0 in 0xC2..0xDF -> 1
                b0 in 0xE0..0xEF -> 2
                b0 in 0xF0..0xF4 -> 3
                else -> return Utf8Analysis(false, true)
            }
            if (i + extraBytes >= len) {
                // Truncated sequence at end of sample buffer; treat as valid if prefix is valid
                for (j in i + 1 until len) {
                    val bx = bytes[j].toInt() and 0xFF
                    if (bx !in 0x80..0xBF) return Utf8Analysis(false, true)
                }
                return Utf8Analysis(true, hasMultibyte)
            }
            val b1 = bytes[i + 1].toInt() and 0xFF
            if (b1 !in 0x80..0xBF) return Utf8Analysis(false, true)
            // Overlong / surrogate checks
            if (b0 == 0xE0 && b1 < 0xA0) return Utf8Analysis(false, true)
            if (b0 == 0xED && b1 > 0x9F) return Utf8Analysis(false, true)
            if (b0 == 0xF0 && b1 < 0x90) return Utf8Analysis(false, true)
            if (b0 == 0xF4 && b1 > 0x8F) return Utf8Analysis(false, true)

            for (k in 2..extraBytes) {
                val bk = bytes[i + k].toInt() and 0xFF
                if (bk !in 0x80..0xBF) return Utf8Analysis(false, true)
            }
            i += extraBytes + 1
        }
        return Utf8Analysis(true, hasMultibyte)
    }
}
