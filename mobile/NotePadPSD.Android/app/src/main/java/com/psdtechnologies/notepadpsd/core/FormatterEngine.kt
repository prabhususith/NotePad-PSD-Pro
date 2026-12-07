package com.psdtechnologies.notepadpsd.core

import java.net.URLDecoder
import java.net.URLEncoder
import java.security.MessageDigest
import java.util.Locale

/**
 * Indentation style for JSON formatting.
 */
enum class JsonIndent(val sequence: String) {
    TWO_SPACES("  "),
    FOUR_SPACES("    "),
    TAB("\t")
}

/**
 * Result of offline JSON validation with 1-based line and column error reporting.
 */
data class JsonValidationResult(
    val isValid: Boolean,
    val errorMessage: String? = null,
    val line: Int = -1,
    val column: Int = -1
)

/**
 * Exception thrown when JSON parsing fails with exact 1-based line and column.
 */
class JsonSyntaxException(
    message: String,
    val line: Int,
    val column: Int
) : IllegalArgumentException("$message (line $line, column $column)")

/**
 * Offline JSON Beautifier, Code Prettier (brace-based languages, XML/HTML, SQL),
 * and Line/Encoding/Hash tools. Compatible with Android minSdk 23.
 */
object FormatterEngine {

    // =========================================================================
    // 1. OFFLINE JSON BEAUTIFIER & VALIDATOR
    // =========================================================================

    fun validateJson(input: String): JsonValidationResult {
        return try {
            val parser = JsonParser(input)
            parser.parseRoot()
            JsonValidationResult(isValid = true)
        } catch (e: JsonSyntaxException) {
            JsonValidationResult(
                isValid = false,
                errorMessage = e.message,
                line = e.line,
                column = e.column
            )
        }
    }

    fun formatJson(
        input: String,
        indent: JsonIndent = JsonIndent.TWO_SPACES,
        sortKeys: Boolean = false
    ): String {
        val root = JsonParser(input).parseRoot()
        val sb = StringBuilder(input.length + input.length / 4)
        writeJsonNode(root, sb, indent.sequence, depth = 0, sortKeys = sortKeys, minify = false)
        return sb.toString()
    }

    fun minifyJson(input: String): String {
        val root = JsonParser(input).parseRoot()
        val sb = StringBuilder(input.length)
        writeJsonNode(root, sb, "", depth = 0, sortKeys = false, minify = true)
        return sb.toString()
    }

    fun sortJsonKeys(
        input: String,
        indent: JsonIndent = JsonIndent.TWO_SPACES
    ): String = formatJson(input, indent = indent, sortKeys = true)

    /**
     * Strips `//` line comments and `/* ... */` block comments from JSONC input
     * while preserving comment-like sequences inside string literals.
     */
    fun stripJsoncComments(input: String): String {
        val sb = StringBuilder(input.length)
        var i = 0
        val len = input.length
        var inString = false
        var escaped = false

        while (i < len) {
            val c = input[i]
            if (inString) {
                sb.append(c)
                if (escaped) {
                    escaped = false
                } else if (c == '\\') {
                    escaped = true
                } else if (c == '"') {
                    inString = false
                }
                i++
                continue
            }

            if (c == '"') {
                inString = true
                sb.append(c)
                i++
            } else if (c == '/' && i + 1 < len && input[i + 1] == '/') {
                i += 2
                while (i < len && input[i] != '\n' && input[i] != '\r') {
                    i++
                }
            } else if (c == '/' && i + 1 < len && input[i + 1] == '*') {
                i += 2
                while (i + 1 < len && !(input[i] == '*' && input[i + 1] == '/')) {
                    if (input[i] == '\n') sb.append('\n')
                    i++
                }
                i = (i + 2).coerceAtMost(len)
            } else {
                sb.append(c)
                i++
            }
        }
        return sb.toString()
    }

    /**
     * Escapes a raw string into a JSON-safe string body (without surrounding quotes).
     */
    fun escapeJsonString(raw: String): String {
        val sb = StringBuilder(raw.length + 8)
        for (c in raw) {
            when (c) {
                '"' -> sb.append("\\\"")
                '\\' -> sb.append("\\\\")
                '\b' -> sb.append("\\b")
                '\u000C' -> sb.append("\\f")
                '\n' -> sb.append("\\n")
                '\r' -> sb.append("\\r")
                '\t' -> sb.append("\\t")
                else -> {
                    if (c.code < 0x20) {
                        sb.append(String.format(Locale.US, "\\u%04x", c.code))
                    } else {
                        sb.append(c)
                    }
                }
            }
        }
        return sb.toString()
    }

    /**
     * Unescapes a JSON string body (with or without surrounding quotes).
     */
    fun unescapeJsonString(escaped: String): String {
        val src = if (escaped.length >= 2 && escaped.startsWith('"') && escaped.endsWith('"')) {
            escaped.substring(1, escaped.length - 1)
        } else {
            escaped
        }
        val sb = StringBuilder(src.length)
        var i = 0
        while (i < src.length) {
            val c = src[i]
            if (c == '\\' && i + 1 < src.length) {
                when (val next = src[i + 1]) {
                    '"' -> { sb.append('"'); i += 2 }
                    '\\' -> { sb.append('\\'); i += 2 }
                    '/' -> { sb.append('/'); i += 2 }
                    'b' -> { sb.append('\b'); i += 2 }
                    'f' -> { sb.append('\u000C'); i += 2 }
                    'n' -> { sb.append('\n'); i += 2 }
                    'r' -> { sb.append('\r'); i += 2 }
                    't' -> { sb.append('\t'); i += 2 }
                    'u' -> {
                        if (i + 5 < src.length) {
                            val code = src.substring(i + 2, i + 6).toIntOrNull(16)
                            if (code != null) {
                                sb.append(code.toChar())
                                i += 6
                            } else {
                                sb.append('\\').append('u')
                                i += 2
                            }
                        } else {
                            sb.append('\\').append('u')
                            i += 2
                        }
                    }
                    else -> { sb.append(next); i += 2 }
                }
            } else {
                sb.append(c)
                i++
            }
        }
        return sb.toString()
    }

    // =========================================================================
    // 2. CODE PRETTIER (BRACE-BASED, XML/HTML, SQL)
    // =========================================================================

    /**
     * Formats brace-based languages (C, C++, Java, Kotlin, JS, TS, CSS, C#, Go, Rust, PHP)
     * by normalizing indentation according to `{` and `}` depth while respecting strings and comments.
     */
    fun formatBraceLanguage(code: String, indentUnit: String = "    "): String {
        val lines = code.replace("\r\n", "\n").replace('\r', '\n').split('\n')
        val out = ArrayList<String>(lines.size)
        var depth = 0
        var inBlockComment = false

        for (rawLine in lines) {
            val trimmed = rawLine.trim()
            if (trimmed.isEmpty()) {
                if (out.isNotEmpty() && out.last().isNotEmpty()) {
                    out.add("")
                }
                continue
            }

            var leadingClosers = 0
            if (!inBlockComment) {
                var idx = 0
                while (idx < trimmed.length && trimmed[idx] == '}') {
                    leadingClosers++
                    idx++
                }
            }

            val lineDepth = (depth - leadingClosers).coerceAtLeast(0)
            out.add(indentUnit.repeat(lineDepth) + trimmed)

            // Scan line to update brace depth & block comment state
            var i = 0
            var inSingleQuote = false
            var inDoubleQuote = false
            var inBacktick = false
            var escaped = false

            while (i < trimmed.length) {
                val c = trimmed[i]
                if (inBlockComment) {
                    if (c == '*' && i + 1 < trimmed.length && trimmed[i + 1] == '/') {
                        inBlockComment = false
                        i += 2
                        continue
                    }
                    i++
                    continue
                }
                if (inSingleQuote || inDoubleQuote || inBacktick) {
                    if (escaped) {
                        escaped = false
                    } else if (c == '\\') {
                        escaped = true
                    } else if (inSingleQuote && c == '\'') {
                        inSingleQuote = false
                    } else if (inDoubleQuote && c == '"') {
                        inDoubleQuote = false
                    } else if (inBacktick && c == '`') {
                        inBacktick = false
                    }
                    i++
                    continue
                }

                if (c == '/' && i + 1 < trimmed.length && trimmed[i + 1] == '/') {
                    break
                }
                if (c == '/' && i + 1 < trimmed.length && trimmed[i + 1] == '*') {
                    inBlockComment = true
                    i += 2
                    continue
                }
                when (c) {
                    '\'' -> inSingleQuote = true
                    '"' -> inDoubleQuote = true
                    '`' -> inBacktick = true
                    '{' -> depth++
                    '}' -> depth = (depth - 1).coerceAtLeast(0)
                }
                i++
            }
        }
        while (out.isNotEmpty() && out.last().isEmpty()) {
            out.removeAt(out.lastIndex)
        }
        return out.joinToString("\n")
    }

    /**
     * Pretty-prints XML or HTML markup with consistent tag indentation.
     */
    fun formatXmlOrHtml(markup: String, indentUnit: String = "  "): String {
        val tokens = tokenizeMarkup(markup)
        val out = StringBuilder(markup.length + markup.length / 4)
        var depth = 0
        var i = 0

        while (i < tokens.size) {
            val token = tokens[i]
            if (token.startsWith("</")) {
                depth = (depth - 1).coerceAtLeast(0)
                appendIndentedLine(out, indentUnit, depth, token)
                i++
            } else if (token.startsWith("<?") || token.startsWith("<!")) {
                appendIndentedLine(out, indentUnit, depth, token)
                i++
            } else if (token.startsWith("<")) {
                val isSelfClosing = token.endsWith("/>")
                // Keep <tag>inline text</tag> on one line
                if (!isSelfClosing &&
                    i + 2 < tokens.size &&
                    !tokens[i + 1].startsWith("<") &&
                    tokens[i + 2].startsWith("</")
                ) {
                    appendIndentedLine(out, indentUnit, depth, token + tokens[i + 1] + tokens[i + 2])
                    i += 3
                } else {
                    appendIndentedLine(out, indentUnit, depth, token)
                    if (!isSelfClosing) depth++
                    i++
                }
            } else {
                appendIndentedLine(out, indentUnit, depth, token)
                i++
            }
        }
        return out.toString().trimEnd('\n')
    }

    /**
     * Formats SQL statements with uppercased keywords and clean clause line breaks.
     */
    fun formatSql(sql: String, indentUnit: String = "  "): String {
        val majorClauses = setOf(
            "SELECT", "FROM", "WHERE", "GROUP BY", "ORDER BY", "HAVING", "LIMIT",
            "OFFSET", "INSERT INTO", "VALUES", "UPDATE", "SET", "DELETE FROM",
            "INNER JOIN", "LEFT JOIN", "RIGHT JOIN", "FULL JOIN", "CROSS JOIN", "JOIN",
            "ON", "UNION", "UNION ALL"
        )
        val subClauses = setOf("AND", "OR")
        val sqlKeywords = majorClauses + subClauses + setOf(
            "AS", "ASC", "DESC", "IN", "NOT", "NULL", "IS", "LIKE", "BETWEEN",
            "CASE", "WHEN", "THEN", "ELSE", "END", "DISTINCT", "CREATE", "TABLE",
            "DROP", "ALTER", "ADD", "PRIMARY", "KEY", "INTO"
        )

        val tokens = tokenizeSql(sql)
        val out = StringBuilder(sql.length + 32)
        var i = 0
        var needNewlineBefore = false

        while (i < tokens.size) {
            val tok = tokens[i]
            val upper = tok.uppercase(Locale.US)

            // Check two-word clauses like "GROUP BY", "ORDER BY", "LEFT JOIN"
            val twoWord = if (i + 1 < tokens.size) {
                "$upper ${tokens[i + 1].uppercase(Locale.US)}"
            } else null

            if (twoWord != null && twoWord in majorClauses) {
                if (out.isNotEmpty()) out.append('\n')
                out.append(twoWord)
                needNewlineBefore = false
                i += 2
                continue
            }

            if (upper in majorClauses) {
                if (out.isNotEmpty()) out.append('\n')
                out.append(upper)
                needNewlineBefore = false
            } else if (upper in subClauses) {
                if (out.isNotEmpty()) out.append('\n').append(indentUnit)
                out.append(upper)
                needNewlineBefore = false
            } else if (tok == ",") {
                out.append(',')
                needNewlineBefore = true
            } else if (tok == ";") {
                out.append(";\n")
                needNewlineBefore = false
            } else {
                if (needNewlineBefore) {
                    out.append('\n').append(indentUnit)
                    needNewlineBefore = false
                } else if (out.isNotEmpty() && out.last() != '\n' && out.last() != '(' && tok != ")") {
                    out.append(' ')
                }
                val rendered = if (upper in sqlKeywords && !tok.startsWith("'") && !tok.startsWith("\"")) {
                    upper
                } else {
                    tok
                }
                out.append(rendered)
            }
            i++
        }
        return out.toString().trim()
    }

    // =========================================================================
    // 3. LINE TOOLS, CASE CONVERSIONS, BASE64, URL & HASHING
    // =========================================================================

    fun sortLinesAsc(text: String, ignoreCase: Boolean = false): String {
        val lines = splitLines(text)
        val sorted = if (ignoreCase) {
            lines.sortedWith(String.CASE_INSENSITIVE_ORDER)
        } else {
            lines.sorted()
        }
        return sorted.joinToString("\n")
    }

    fun sortLinesDesc(text: String, ignoreCase: Boolean = false): String {
        val lines = splitLines(text)
        val sorted = if (ignoreCase) {
            lines.sortedWith(String.CASE_INSENSITIVE_ORDER.reversed())
        } else {
            lines.sortedDescending()
        }
        return sorted.joinToString("\n")
    }

    fun sortLinesNumeric(text: String, ascending: Boolean = true): String {
        val lines = splitLines(text)
        val comparator = Comparator<String> { a, b ->
            val na = a.trim().toDoubleOrNull()
            val nb = b.trim().toDoubleOrNull()
            when {
                na != null && nb != null -> na.compareTo(nb)
                na != null -> -1
                nb != null -> 1
                else -> a.compareTo(b)
            }
        }
        val sorted = lines.sortedWith(if (ascending) comparator else comparator.reversed())
        return sorted.joinToString("\n")
    }

    fun removeDuplicateLines(text: String, preserveOrder: Boolean = true): String {
        val lines = splitLines(text)
        return if (preserveOrder) {
            LinkedHashSet(lines).joinToString("\n")
        } else {
            lines.toSortedSet().joinToString("\n")
        }
    }

    fun removeEmptyLines(text: String, trimWhitespaceOnly: Boolean = true): String {
        val lines = splitLines(text)
        return lines.filter { line ->
            if (trimWhitespaceOnly) line.isNotBlank() else line.isNotEmpty()
        }.joinToString("\n")
    }

    fun trimLines(text: String): String =
        splitLines(text).joinToString("\n") { it.trim() }

    fun trimLeading(text: String): String =
        splitLines(text).joinToString("\n") { it.trimStart() }

    fun trimTrailing(text: String): String =
        splitLines(text).joinToString("\n") { it.trimEnd() }

    fun toUpperCase(text: String): String = text.uppercase(Locale.getDefault())

    fun toLowerCase(text: String): String = text.lowercase(Locale.getDefault())

    fun toTitleCase(text: String): String {
        val sb = StringBuilder(text.length)
        var capitalizeNext = true
        for (c in text) {
            if (c.isWhitespace() || c == '-' || c == '_') {
                sb.append(c)
                capitalizeNext = true
            } else if (capitalizeNext) {
                sb.append(c.titlecaseChar())
                capitalizeNext = false
            } else {
                sb.append(c.lowercaseChar())
            }
        }
        return sb.toString()
    }

    fun toSentenceCase(text: String): String {
        val sb = StringBuilder(text.length)
        var capitalizeNext = true
        for (c in text) {
            if (capitalizeNext && c.isLetter()) {
                sb.append(c.uppercaseChar())
                capitalizeNext = false
            } else {
                sb.append(c.lowercaseChar())
                if (c == '.' || c == '!' || c == '?' || c == '\n') {
                    capitalizeNext = true
                }
            }
        }
        return sb.toString()
    }

    fun toCamelCase(text: String): String {
        val words = text.split(Regex("[\\s_\\-]+")).filter { it.isNotEmpty() }
        if (words.isEmpty()) return ""
        return buildString {
            append(words[0].lowercase(Locale.US))
            for (i in 1 until words.size) {
                val w = words[i].lowercase(Locale.US)
                append(w.replaceFirstChar { it.titlecase(Locale.US) })
            }
        }
    }

    fun toSnakeCase(text: String): String {
        val withBoundaries = text.replace(Regex("([a-z0-9])([A-Z])"), "$1_$2")
        return withBoundaries
            .replace(Regex("[\\s\\-]+"), "_")
            .lowercase(Locale.US)
            .replace(Regex("_+"), "_")
            .trim('_')
    }

    fun invertCase(text: String): String {
        val sb = StringBuilder(text.length)
        for (c in text) {
            when {
                c.isUpperCase() -> sb.append(c.lowercaseChar())
                c.isLowerCase() -> sb.append(c.uppercaseChar())
                else -> sb.append(c)
            }
        }
        return sb.toString()
    }

    /**
     * Pure-Kotlin RFC 4648 Base64 encoder (minSdk 23 safe, no java.util.Base64 API 26 dependency).
     */
    fun encodeBase64(text: String): String {
        val bytes = text.toByteArray(Charsets.UTF_8)
        if (bytes.isEmpty()) return ""
        val table = BASE64_ENCODE_TABLE
        val sb = StringBuilder(((bytes.size + 2) / 3) * 4)
        var i = 0
        while (i < bytes.size) {
            val b0 = bytes[i].toInt() and 0xFF
            val hasB1 = i + 1 < bytes.size
            val hasB2 = i + 2 < bytes.size
            val b1 = if (hasB1) bytes[i + 1].toInt() and 0xFF else 0
            val b2 = if (hasB2) bytes[i + 2].toInt() and 0xFF else 0

            val triple = (b0 shl 16) or (b1 shl 8) or b2
            sb.append(table[(triple ushr 18) and 0x3F])
            sb.append(table[(triple ushr 12) and 0x3F])
            sb.append(if (hasB1) table[(triple ushr 6) and 0x3F] else '=')
            sb.append(if (hasB2) table[triple and 0x3F] else '=')
            i += 3
        }
        return sb.toString()
    }

    /**
     * Pure-Kotlin RFC 4648 Base64 decoder (minSdk 23 safe).
     */
    fun decodeBase64(encoded: String): String {
        val cleaned = encoded.filterNot { it.isWhitespace() }
        if (cleaned.isEmpty()) return ""
        require(cleaned.length % 4 == 0) { "Invalid Base64 input length" }

        val out = ByteArray((cleaned.length / 4) * 3)
        var outLen = 0
        var i = 0
        while (i < cleaned.length) {
            val c0 = decodeBase64Char(cleaned[i])
            val c1 = decodeBase64Char(cleaned[i + 1])
            val ch2 = cleaned[i + 2]
            val ch3 = cleaned[i + 3]
            val c2 = if (ch2 == '=') 0 else decodeBase64Char(ch2)
            val c3 = if (ch3 == '=') 0 else decodeBase64Char(ch3)

            val triple = (c0 shl 18) or (c1 shl 12) or (c2 shl 6) or c3
            out[outLen++] = ((triple ushr 16) and 0xFF).toByte()
            if (ch2 != '=') out[outLen++] = ((triple ushr 8) and 0xFF).toByte()
            if (ch3 != '=') out[outLen++] = (triple and 0xFF).toByte()
            i += 4
        }
        return String(out, 0, outLen, Charsets.UTF_8)
    }

    fun urlEncode(text: String): String = URLEncoder.encode(text, "UTF-8")

    fun urlDecode(encoded: String): String = URLDecoder.decode(encoded, "UTF-8")

    fun md5(text: String): String = hashHex(text, "MD5")

    fun sha256(text: String): String = hashHex(text, "SHA-256")

    // =========================================================================
    // INTERNAL HELPERS
    // =========================================================================

    private const val BASE64_ENCODE_TABLE =
        "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/"

    private fun decodeBase64Char(c: Char): Int {
        return when (c) {
            in 'A'..'Z' -> c.code - 'A'.code
            in 'a'..'z' -> c.code - 'a'.code + 26
            in '0'..'9' -> c.code - '0'.code + 52
            '+' -> 62
            '/' -> 63
            else -> throw IllegalArgumentException("Invalid Base64 character: $c")
        }
    }

    private fun hashHex(text: String, algorithm: String): String {
        val digest = MessageDigest.getInstance(algorithm).digest(text.toByteArray(Charsets.UTF_8))
        val hexChars = CharArray(digest.size * 2)
        val hexDigits = "0123456789abcdef"
        for (i in digest.indices) {
            val v = digest[i].toInt() and 0xFF
            hexChars[i * 2] = hexDigits[v ushr 4]
            hexChars[i * 2 + 1] = hexDigits[v and 0x0F]
        }
        return String(hexChars)
    }

    private fun splitLines(text: String): List<String> =
        text.replace("\r\n", "\n").replace('\r', '\n').split('\n')

    private fun appendIndentedLine(sb: StringBuilder, indentUnit: String, depth: Int, content: String) {
        if (content.isEmpty()) return
        for (i in 0 until depth) sb.append(indentUnit)
        sb.append(content).append('\n')
    }

    private fun tokenizeMarkup(markup: String): List<String> {
        val tokens = ArrayList<String>()
        var i = 0
        val len = markup.length
        while (i < len) {
            while (i < len && markup[i].isWhitespace()) i++
            if (i >= len) break
            if (markup[i] == '<') {
                val end = if (markup.startsWith("<!--", i)) {
                    val closeIdx = markup.indexOf("-->", i + 4)
                    if (closeIdx == -1) len else closeIdx + 3
                } else {
                    var idx = i + 1
                    var inQuote: Char? = null
                    while (idx < len) {
                        val c = markup[idx]
                        if (inQuote != null) {
                            if (c == inQuote) inQuote = null
                        } else {
                            if (c == '"' || c == '\'') inQuote = c
                            else if (c == '>') {
                                idx++
                                break
                            }
                        }
                        idx++
                    }
                    idx
                }
                tokens.add(markup.substring(i, end).trim())
                i = end
            } else {
                val nextTag = markup.indexOf('<', i)
                val end = if (nextTag == -1) len else nextTag
                val text = markup.substring(i, end).trim()
                if (text.isNotEmpty()) tokens.add(text)
                i = end
            }
        }
        return tokens
    }

    private fun tokenizeSql(sql: String): List<String> {
        val tokens = ArrayList<String>()
        var i = 0
        val len = sql.length
        while (i < len) {
            val c = sql[i]
            when {
                c.isWhitespace() -> i++
                c == '\'' || c == '"' -> {
                    val quote = c
                    val start = i++
                    while (i < len) {
                        if (sql[i] == quote) {
                            if (i + 1 < len && sql[i + 1] == quote) {
                                i += 2
                            } else {
                                i++
                                break
                            }
                        } else {
                            i++
                        }
                    }
                    tokens.add(sql.substring(start, i))
                }
                c == ',' || c == ';' || c == '(' || c == ')' -> {
                    tokens.add(c.toString())
                    i++
                }
                else -> {
                    val start = i
                    while (i < len && !sql[i].isWhitespace() && sql[i] !in charArrayOf(',', ';', '(', ')', '\'', '"')) {
                        i++
                    }
                    tokens.add(sql.substring(start, i))
                }
            }
        }
        return tokens
    }

    // Lightweight recursive-descent JSON AST for exact line/col validation & key-order preservation

    private sealed class JsonNode {
        data class Obj(val entries: LinkedHashMap<String, JsonNode>) : JsonNode()
        data class Arr(val items: List<JsonNode>) : JsonNode()
        data class Str(val rawQuoted: String) : JsonNode()
        data class Raw(val literal: String) : JsonNode()
    }

    private class JsonParser(private val src: String) {
        private var pos = 0
        private var line = 1
        private var col = 1

        fun parseRoot(): JsonNode {
            skipWhitespace()
            if (pos >= src.length) fail("Empty JSON input")
            val node = parseValue()
            skipWhitespace()
            if (pos < src.length) {
                fail("Unexpected trailing character '${src[pos]}'")
            }
            return node
        }

        private fun parseValue(): JsonNode {
            skipWhitespace()
            if (pos >= src.length) fail("Unexpected end of JSON")
            return when (src[pos]) {
                '{' -> parseObject()
                '[' -> parseArray()
                '"' -> parseStringNode()
                't', 'f', 'n' -> parseKeyword()
                '-', in '0'..'9' -> parseNumber()
                else -> fail("Unexpected character '${src[pos]}'")
            }
        }

        private fun parseObject(): JsonNode.Obj {
            advance() // '{'
            val map = LinkedHashMap<String, JsonNode>()
            skipWhitespace()
            if (peek() == '}') {
                advance()
                return JsonNode.Obj(map)
            }
            while (true) {
                skipWhitespace()
                if (peek() != '"') fail("Expected object key string")
                val keyQuoted = parseStringNode().rawQuoted
                val key = unescapeJsonString(keyQuoted)
                skipWhitespace()
                if (peek() != ':') fail("Expected ':' after object key")
                advance()
                val value = parseValue()
                map[key] = value
                skipWhitespace()
                when (peek()) {
                    ',' -> advance()
                    '}' -> {
                        advance()
                        return JsonNode.Obj(map)
                    }
                    else -> fail("Expected ',' or '}' in object")
                }
            }
        }

        private fun parseArray(): JsonNode.Arr {
            advance() // '['
            val items = ArrayList<JsonNode>()
            skipWhitespace()
            if (peek() == ']') {
                advance()
                return JsonNode.Arr(items)
            }
            while (true) {
                items.add(parseValue())
                skipWhitespace()
                when (peek()) {
                    ',' -> advance()
                    ']' -> {
                        advance()
                        return JsonNode.Arr(items)
                    }
                    else -> fail("Expected ',' or ']' in array")
                }
            }
        }

        private fun parseStringNode(): JsonNode.Str {
            val start = pos
            advance() // opening '"'
            while (pos < src.length) {
                val c = src[pos]
                if (c == '"') {
                    advance()
                    return JsonNode.Str(src.substring(start, pos))
                } else if (c == '\\') {
                    advance()
                    if (pos >= src.length) fail("Unterminated escape sequence in string")
                    val esc = src[pos]
                    if (esc !in charArrayOf('"', '\\', '/', 'b', 'f', 'n', 'r', 't', 'u')) {
                        fail("Invalid escape sequence '\\$esc'")
                    }
                    advance()
                    if (esc == 'u') {
                        repeat(4) {
                            if (pos >= src.length || !isHexDigit(src[pos])) {
                                fail("Invalid \\uXXXX unicode escape")
                            }
                            advance()
                        }
                    }
                } else if (c.code < 0x20) {
                    fail("Unescaped control character in JSON string")
                } else {
                    advance()
                }
            }
            fail("Unterminated JSON string")
        }

        private fun parseKeyword(): JsonNode.Raw {
            val word = when {
                src.startsWith("true", pos) -> "true"
                src.startsWith("false", pos) -> "false"
                src.startsWith("null", pos) -> "null"
                else -> fail("Invalid JSON token")
            }
            repeat(word.length) { advance() }
            return JsonNode.Raw(word)
        }

        private fun parseNumber(): JsonNode.Raw {
            val start = pos
            if (peek() == '-') advance()
            if (pos >= src.length || !src[pos].isDigit()) fail("Invalid number")
            if (src[pos] == '0') {
                advance()
            } else {
                while (pos < src.length && src[pos].isDigit()) advance()
            }
            if (pos < src.length && src[pos] == '.') {
                advance()
                if (pos >= src.length || !src[pos].isDigit()) fail("Expected digit after decimal point")
                while (pos < src.length && src[pos].isDigit()) advance()
            }
            if (pos < src.length && (src[pos] == 'e' || src[pos] == 'E')) {
                advance()
                if (pos < src.length && (src[pos] == '+' || src[pos] == '-')) advance()
                if (pos >= src.length || !src[pos].isDigit()) fail("Expected digit in exponent")
                while (pos < src.length && src[pos].isDigit()) advance()
            }
            return JsonNode.Raw(src.substring(start, pos))
        }

        private fun skipWhitespace() {
            while (pos < src.length && src[pos] in charArrayOf(' ', '\t', '\r', '\n')) {
                advance()
            }
        }

        private fun peek(): Char? = if (pos < src.length) src[pos] else null

        private fun advance() {
            if (pos < src.length) {
                if (src[pos] == '\n') {
                    line++
                    col = 1
                } else {
                    col++
                }
                pos++
            }
        }

        private fun isHexDigit(c: Char): Boolean =
            c in '0'..'9' || c in 'a'..'f' || c in 'A'..'F'

        private fun fail(message: String): Nothing {
            throw JsonSyntaxException(message, line, col)
        }
    }

    private fun writeJsonNode(
        node: JsonNode,
        sb: StringBuilder,
        indentUnit: String,
        depth: Int,
        sortKeys: Boolean,
        minify: Boolean
    ) {
        when (node) {
            is JsonNode.Raw -> sb.append(node.literal)
            is JsonNode.Str -> sb.append(node.rawQuoted)
            is JsonNode.Arr -> {
                if (node.items.isEmpty()) {
                    sb.append("[]")
                    return
                }
                sb.append('[')
                for (i in node.items.indices) {
                    if (!minify) {
                        sb.append('\n')
                        repeat(depth + 1) { sb.append(indentUnit) }
                    }
                    writeJsonNode(node.items[i], sb, indentUnit, depth + 1, sortKeys, minify)
                    if (i < node.items.lastIndex) sb.append(',')
                }
                if (!minify) {
                    sb.append('\n')
                    repeat(depth) { sb.append(indentUnit) }
                }
                sb.append(']')
            }
            is JsonNode.Obj -> {
                if (node.entries.isEmpty()) {
                    sb.append("{}")
                    return
                }
                val keys = if (sortKeys) node.entries.keys.sorted() else node.entries.keys.toList()
                sb.append('{')
                for (i in keys.indices) {
                    val key = keys[i]
                    val value = node.entries[key]!!
                    if (!minify) {
                        sb.append('\n')
                        repeat(depth + 1) { sb.append(indentUnit) }
                    }
                    sb.append('"').append(escapeJsonString(key)).append('"')
                    sb.append(if (minify) ":" else ": ")
                    writeJsonNode(value, sb, indentUnit, depth + 1, sortKeys, minify)
                    if (i < keys.lastIndex) sb.append(',')
                }
                if (!minify) {
                    sb.append('\n')
                    repeat(depth) { sb.append(indentUnit) }
                }
                sb.append('}')
            }
        }
    }
}
