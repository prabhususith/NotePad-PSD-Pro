package com.psdtechnologies.notepadpsd.core

import java.io.ByteArrayOutputStream
import java.util.zip.DataFormatException
import java.util.zip.Inflater

/**
 * Result of inspecting a PDF byte stream.
 */
data class PdfInspectResult(
    val isPdf: Boolean,
    val pageCountEstimate: Int,
    val extractedText: String
)

/**
 * Pure-Kotlin lightweight PDF metadata and text extractor.
 * Compatible with Android minSdk 23 with zero external dependencies,
 * tuned for low-RAM devices (e.g., Redmi Note 4) with a 4 MB decompression cap.
 */
object PdfInspector {

    private const val MAX_DECOMPRESSED_BYTES = 4 * 1024 * 1024 // 4 MB
    private const val INFLATE_CHUNK_BYTES = 8 * 1024
    private const val HEADER_SCAN_LIMIT = 1024

    private val PAGE_TYPE_REGEX = Regex("/Type\\s*/Page\\b")
    private val FLATE_FILTER_REGEX = Regex("/Filter\\s*(?:/FlateDecode|\\[[^\\]]*/FlateDecode[^\\]]*\\])|/FlateDecode\\b")

    /**
     * Inspects [bytes] for a `%PDF-` header, estimates page count via `/Type /Page`,
     * decompresses `FlateDecode` streams (bounded to 4 MB total), and extracts
     * readable text from `Tj` / `TJ` operators or ASCII runs.
     */
    fun extractTextAndMetadata(bytes: ByteArray): PdfInspectResult {
        if (!hasPdfHeader(bytes)) {
            return PdfInspectResult(
                isPdf = false,
                pageCountEstimate = 0,
                extractedText = ""
            )
        }

        val latin1 = String(bytes, Charsets.ISO_8859_1)
        val pageCount = PAGE_TYPE_REGEX.findAll(latin1).count()

        val extractedChunks = ArrayList<String>()
        var totalDecompressedBytes = 0

        val streamRanges = findStreamRanges(bytes)
        for (range in streamRanges) {
            if (totalDecompressedBytes >= MAX_DECOMPRESSED_BYTES) break

            val dictStart = (range.keywordStart - 512).coerceAtLeast(0)
            val dictSlice = String(bytes, dictStart, range.keywordStart - dictStart, Charsets.ISO_8859_1)
            val isFlate = FLATE_FILTER_REGEX.containsMatchIn(dictSlice)

            val streamBytes: ByteArray? = if (isFlate) {
                val remainingBudget = MAX_DECOMPRESSED_BYTES - totalDecompressedBytes
                val inflated = inflateStream(bytes, range.dataStart, range.dataLength, remainingBudget)
                if (inflated != null) {
                    totalDecompressedBytes += inflated.size
                }
                inflated
            } else {
                bytes.copyOfRange(range.dataStart, range.dataStart + range.dataLength)
            }

            if (streamBytes != null && streamBytes.isNotEmpty()) {
                val content = String(streamBytes, Charsets.ISO_8859_1)
                val opsText = extractTextOperators(content)
                if (opsText.isNotBlank()) {
                    extractedChunks.add(opsText)
                }
            }
        }

        if (extractedChunks.isEmpty()) {
            val directOpsText = extractTextOperators(latin1)
            if (directOpsText.isNotBlank()) {
                extractedChunks.add(directOpsText)
            }
        }

        val finalText = if (extractedChunks.isNotEmpty()) {
            extractedChunks.joinToString("\n").trim()
        } else {
            extractReadableAsciiRuns(latin1)
        }

        return PdfInspectResult(
            isPdf = true,
            pageCountEstimate = pageCount,
            extractedText = finalText
        )
    }

    private fun hasPdfHeader(bytes: ByteArray): Boolean {
        if (bytes.size < 5) return false
        val limit = minOf(bytes.size - 5, HEADER_SCAN_LIMIT)
        for (i in 0..limit) {
            if (bytes[i] == '%'.code.toByte() &&
                bytes[i + 1] == 'P'.code.toByte() &&
                bytes[i + 2] == 'D'.code.toByte() &&
                bytes[i + 3] == 'F'.code.toByte() &&
                bytes[i + 4] == '-'.code.toByte()
            ) {
                return true
            }
        }
        return false
    }

    private data class StreamRange(
        val keywordStart: Int,
        val dataStart: Int,
        val dataLength: Int
    )

    private fun findStreamRanges(bytes: ByteArray): List<StreamRange> {
        val result = ArrayList<StreamRange>()
        val streamTag = "stream".toByteArray(Charsets.ISO_8859_1)
        val endStreamTag = "endstream".toByteArray(Charsets.ISO_8859_1)

        var pos = 0
        while (pos < bytes.size) {
            val idx = indexOfBytes(bytes, streamTag, pos)
            if (idx < 0) break

            // Ensure "stream" is not part of "endstream" or another identifier.
            val prevIsWord = idx > 0 && isPdfWordChar(bytes[idx - 1])
            val afterKeyword = idx + streamTag.size
            if (prevIsWord || afterKeyword >= bytes.size) {
                pos = afterKeyword
                continue
            }

            val dataStart = when {
                afterKeyword + 1 < bytes.size &&
                    bytes[afterKeyword] == '\r'.code.toByte() &&
                    bytes[afterKeyword + 1] == '\n'.code.toByte() -> afterKeyword + 2
                bytes[afterKeyword] == '\n'.code.toByte() ||
                    bytes[afterKeyword] == '\r'.code.toByte() -> afterKeyword + 1
                else -> {
                    pos = afterKeyword
                    continue
                }
            }

            val endIdx = indexOfBytes(bytes, endStreamTag, dataStart)
            if (endIdx < 0) break

            var dataEnd = endIdx
            if (dataEnd > dataStart && bytes[dataEnd - 1] == '\n'.code.toByte()) {
                dataEnd--
            }
            if (dataEnd > dataStart && bytes[dataEnd - 1] == '\r'.code.toByte()) {
                dataEnd--
            }

            if (dataEnd > dataStart) {
                result.add(StreamRange(idx, dataStart, dataEnd - dataStart))
            }
            pos = endIdx + endStreamTag.size
        }
        return result
    }

    private fun isPdfWordChar(b: Byte): Boolean {
        val c = b.toInt() and 0xFF
        return (c in 'a'.code..'z'.code) ||
            (c in 'A'.code..'Z'.code) ||
            (c in '0'.code..'9'.code) ||
            c == '_'.code
    }

    private fun indexOfBytes(haystack: ByteArray, needle: ByteArray, fromIndex: Int): Int {
        if (needle.isEmpty()) return fromIndex
        val limit = haystack.size - needle.size
        var i = fromIndex.coerceAtLeast(0)
        while (i <= limit) {
            if (haystack[i] == needle[0]) {
                var matched = true
                for (j in 1 until needle.size) {
                    if (haystack[i + j] != needle[j]) {
                        matched = false
                        break
                    }
                }
                if (matched) return i
            }
            i++
        }
        return -1
    }

    private fun inflateStream(
        bytes: ByteArray,
        offset: Int,
        length: Int,
        maxOutputBytes: Int
    ): ByteArray? {
        if (length <= 0 || maxOutputBytes <= 0) return null
        return tryInflate(bytes, offset, length, maxOutputBytes, nowrap = false)
            ?: tryInflate(bytes, offset, length, maxOutputBytes, nowrap = true)
    }

    private fun tryInflate(
        bytes: ByteArray,
        offset: Int,
        length: Int,
        maxOutputBytes: Int,
        nowrap: Boolean
    ): ByteArray? {
        val inflater = Inflater(nowrap)
        return try {
            inflater.setInput(bytes, offset, length)
            val out = ByteArrayOutputStream(minOf(length * 2, 65536))
            val buffer = ByteArray(INFLATE_CHUNK_BYTES)
            while (!inflater.finished() && out.size() < maxOutputBytes) {
                val count = inflater.inflate(buffer)
                if (count == 0) {
                    if (inflater.needsInput() || inflater.needsDictionary()) break
                } else {
                    val allowed = minOf(count, maxOutputBytes - out.size())
                    out.write(buffer, 0, allowed)
                }
            }
            if (out.size() > 0) out.toByteArray() else null
        } catch (_: DataFormatException) {
            null
        } catch (_: Exception) {
            null
        } finally {
            inflater.end()
        }
    }

    /**
     * Extracts text from PDF `(...) Tj` and `[ ... ] TJ` content-stream operators.
     */
    internal fun extractTextOperators(content: String): String {
        val sb = StringBuilder()
        val len = content.length
        var i = 0

        while (i < len) {
            val c = content[i]
            when {
                c == '(' -> {
                    val parsed = readPdfLiteralString(content, i)
                    val afterLiteral = skipWhitespace(content, parsed.nextIndex)
                    if (matchesOperator(content, afterLiteral, "Tj") ||
                        matchesOperator(content, afterLiteral, "'") ||
                        matchesOperator(content, afterLiteral, "\"")
                    ) {
                        if (parsed.text.isNotEmpty()) {
                            sb.append(parsed.text).append('\n')
                        }
                        i = afterLiteral + if (content[afterLiteral] == 'T') 2 else 1
                    } else {
                        i = parsed.nextIndex
                    }
                }
                c == '[' -> {
                    val arrayEnd = findMatchingArrayEnd(content, i)
                    if (arrayEnd > i) {
                        val afterArray = skipWhitespace(content, arrayEnd + 1)
                        if (matchesOperator(content, afterArray, "TJ")) {
                            val line = extractTjArrayText(content, i + 1, arrayEnd)
                            if (line.isNotBlank()) {
                                sb.append(line).append('\n')
                            }
                            i = afterArray + 2
                        } else {
                            i++
                        }
                    } else {
                        i++
                    }
                }
                else -> i++
            }
        }
        return sb.toString().trim()
    }

    private data class ParsedLiteral(val text: String, val nextIndex: Int)

    private fun readPdfLiteralString(content: String, openParenIndex: Int): ParsedLiteral {
        val sb = StringBuilder()
        var i = openParenIndex + 1
        var depth = 1
        val len = content.length

        while (i < len && depth > 0) {
            val ch = content[i]
            if (ch == '\\') {
                i++
                if (i >= len) break
                val esc = content[i]
                when (esc) {
                    'n' -> sb.append('\n')
                    'r' -> sb.append('\r')
                    't' -> sb.append('\t')
                    'b' -> sb.append('\b')
                    'f' -> sb.append('\u000C')
                    '(', ')', '\\' -> sb.append(esc)
                    '\r' -> {
                        if (i + 1 < len && content[i + 1] == '\n') i++
                    }
                    '\n' -> { /* line continuation */ }
                    in '0'..'7' -> {
                        var oct = esc - '0'
                        var digits = 1
                        while (digits < 3 && i + 1 < len && content[i + 1] in '0'..'7') {
                            i++
                            oct = (oct * 8) + (content[i] - '0')
                            digits++
                        }
                        sb.append((oct and 0xFF).toChar())
                    }
                    else -> sb.append(esc)
                }
                i++
            } else if (ch == '(') {
                depth++
                sb.append(ch)
                i++
            } else if (ch == ')') {
                depth--
                if (depth > 0) sb.append(ch)
                i++
            } else {
                sb.append(ch)
                i++
            }
        }
        return ParsedLiteral(sb.toString(), i)
    }

    private fun findMatchingArrayEnd(content: String, openBracketIndex: Int): Int {
        var i = openBracketIndex + 1
        val len = content.length
        while (i < len) {
            val ch = content[i]
            when (ch) {
                '(' -> i = readPdfLiteralString(content, i).nextIndex
                ']' -> return i
                else -> i++
            }
        }
        return -1
    }

    private fun extractTjArrayText(content: String, start: Int, endExclusive: Int): String {
        val sb = StringBuilder()
        var i = start
        while (i < endExclusive) {
            val ch = content[i]
            if (ch == '(') {
                val parsed = readPdfLiteralString(content, i)
                sb.append(parsed.text)
                i = parsed.nextIndex
            } else if (ch == '-' || ch in '0'..'9') {
                val numStart = i
                i++
                while (i < endExclusive && (content[i] in '0'..'9' || content[i] == '.')) {
                    i++
                }
                val num = content.substring(numStart, i).toDoubleOrNull()
                if (num != null && num <= -120.0 && sb.isNotEmpty() && sb[sb.length - 1] != ' ') {
                    sb.append(' ')
                }
            } else {
                i++
            }
        }
        return sb.toString()
    }

    private fun skipWhitespace(content: String, startIndex: Int): Int {
        var i = startIndex
        while (i < content.length && content[i].isWhitespace()) {
            i++
        }
        return i
    }

    private fun matchesOperator(content: String, index: Int, op: String): Boolean {
        if (index + op.length > content.length) return false
        for (k in op.indices) {
            if (content[index + k] != op[k]) return false
        }
        val after = index + op.length
        return after >= content.length || !isPdfWordChar(content[after].code.toByte())
    }

    private fun extractReadableAsciiRuns(content: String): String {
        val runs = ArrayList<String>()
        val current = StringBuilder()
        for (ch in content) {
            if (ch in ' '..'~') {
                current.append(ch)
            } else {
                if (current.length >= 6) {
                    runs.add(current.toString().trim())
                }
                current.setLength(0)
            }
        }
        if (current.length >= 6) {
            runs.add(current.toString().trim())
        }
        return runs.filter { it.isNotEmpty() }.joinToString("\n")
    }
}
