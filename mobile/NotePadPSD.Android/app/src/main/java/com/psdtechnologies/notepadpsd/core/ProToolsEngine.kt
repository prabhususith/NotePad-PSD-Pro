package com.psdtechnologies.notepadpsd.core

import android.util.Base64
import org.json.JSONArray
import org.json.JSONObject
import org.json.JSONTokener
import java.text.ParseException
import java.text.SimpleDateFormat
import java.util.Date
import java.util.Locale
import java.util.TimeZone
import java.util.regex.Matcher
import java.util.regex.Pattern
import kotlin.math.abs
import kotlin.math.max
import kotlin.math.min
import kotlin.math.roundToInt

// ============================================================================
// 1. Regex & JSONPath Lab
// ============================================================================

data class RegexGroupHit(
    val name: String,
    val value: String,
    val index: Int,
    val length: Int
)

data class RegexMatchHit(
    val index: Int,
    val length: Int,
    val value: String,
    val groups: List<RegexGroupHit>
)

data class RegexEvalResult(
    val isValid: Boolean,
    val errorMessage: String?,
    val matches: List<RegexMatchHit>,
    val replacedText: String
)

data class JsonPathHit(
    val path: String,
    val valueKind: String,
    val valueText: String
)

data class JsonPathResult(
    val success: Boolean,
    val errorMessage: String?,
    val hits: List<JsonPathHit>
)

object RegexAndJsonPath {

    val REGEX_PRESETS: Map<String, String> = linkedMapOf(
        "Email" to "[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\\.[A-Za-z]{2,}",
        "URL (HTTP/HTTPS)" to "https?://[^\\s\"'<>]+",
        "IPv4 Address" to "\\b(?:(?:25[0-5]|2[0-4]\\d|[01]?\\d\\d?)\\.){3}(?:25[0-5]|2[0-4]\\d|[01]?\\d\\d?)\\b",
        "ISO-8601 Date" to "\\b\\d{4}-\\d{2}-\\d{2}(?:[T ]\\d{2}:\\d{2}:\\d{2}(?:\\.\\d+)?(?:Z|[+-]\\d{2}:\\d{2})?)?\\b",
        "UUID v4" to "\\b[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-4[0-9a-fA-F]{3}-[89abAB][0-9a-fA-F]{3}-[0-9a-fA-F]{12}\\b",
        "SemVer" to "\\b(?:0|[1-9]\\d*)\\.(?:0|[1-9]\\d*)\\.(?:0|[1-9]\\d*)(?:-[0-9A-Za-z.-]+)?(?:\\+[0-9A-Za-z.-]+)?\\b",
        "Hex Color" to "#(?:[0-9a-fA-F]{3}|[0-9a-fA-F]{6}|[0-9a-fA-F]{8})\\b",
        "JWT Token" to "\\beyJ[A-Za-z0-9_-]+\\.eyJ[A-Za-z0-9_-]+\\.[A-Za-z0-9_-]+\\b"
    )

    fun evaluateRegex(
        input: String,
        pattern: String,
        ignoreCase: Boolean = false,
        multiline: Boolean = true,
        replacement: String? = null
    ): RegexEvalResult {
        if (pattern.isEmpty()) {
            return RegexEvalResult(true, null, emptyList(), input)
        }

        return try {
            var flags = 0
            if (ignoreCase) flags = flags or Pattern.CASE_INSENSITIVE
            if (multiline) flags = flags or Pattern.MULTILINE

            val compiled = Pattern.compile(pattern, flags)
            val matcher = compiled.matcher(input)
            val matches = mutableListOf<RegexMatchHit>()

            while (matcher.find()) {
                val groups = mutableListOf<RegexGroupHit>()
                val groupCount = matcher.groupCount()
                for (i in 1..groupCount) {
                    val gVal = matcher.group(i)
                    if (gVal != null) {
                        groups.add(
                            RegexGroupHit(
                                name = i.toString(),
                                value = gVal,
                                index = matcher.start(i),
                                length = matcher.end(i) - matcher.start(i)
                            )
                        )
                    }
                }
                matches.add(
                    RegexMatchHit(
                        index = matcher.start(),
                        length = matcher.end() - matcher.start(),
                        value = matcher.group() ?: "",
                        groups = groups
                    )
                )
            }

            val replaced = if (replacement != null) {
                try {
                    compiled.matcher(input).replaceAll(replacement)
                } catch (_: Exception) {
                    compiled.matcher(input).replaceAll(Matcher.quoteReplacement(replacement))
                }
            } else {
                input
            }

            RegexEvalResult(true, null, matches, replaced)
        } catch (e: Exception) {
            RegexEvalResult(false, e.message ?: "Invalid regular expression", emptyList(), input)
        }
    }

    private data class PathToken(val kind: String, val value: String)

    /**
     * Evaluates JSONPath expressions supporting root '$', dot properties, array indices '[0]',
     * array/object wildcards '[*]' / '.*', bracketed keys, and recursive descent '..prop'.
     */
    fun queryJsonPath(json: String, path: String): JsonPathResult {
        if (json.isBlank()) {
            return JsonPathResult(false, "JSON input is empty.", emptyList())
        }

        val normalizedPath = path.trim().ifEmpty { "$" }
        return try {
            val rootValue = try {
                JSONTokener(json).nextValue()
            } catch (e: RuntimeException) {
                if (isNotMocked(e)) PureJsonFallback.parse(json) else throw e
            }
            val tokens = tokenizePath(normalizedPath)
            var current = listOf("$" to rootValue)

            for (token in tokens) {
                val next = mutableListOf<Pair<String, Any?>>()
                for ((curPath, elem) in current) {
                    applyToken(curPath, elem, token, next)
                }
                current = next
            }

            val hits = current.map { (p, v) ->
                JsonPathHit(
                    path = p,
                    valueKind = valueKindOf(v),
                    valueText = formatValue(v)
                )
            }
            JsonPathResult(true, null, hits)
        } catch (e: Exception) {
            JsonPathResult(false, e.message ?: "JSONPath evaluation failed", emptyList())
        }
    }

    private fun tokenizePath(path: String): List<PathToken> {
        val tokens = mutableListOf<PathToken>()
        var i = if (path.startsWith("$")) 1 else 0

        while (i < path.length) {
            when {
                i + 1 < path.length && path[i] == '.' && path[i + 1] == '.' -> {
                    i += 2
                    val name = readIdent(path, i).also { i += it.length }
                    if (name.isNotEmpty()) {
                        tokens.add(PathToken("Recursive", name))
                    }
                }
                path[i] == '.' -> {
                    i++
                    if (i < path.length && path[i] == '*') {
                        i++
                        tokens.add(PathToken("Wildcard", "*"))
                    } else {
                        val name = readIdent(path, i).also { i += it.length }
                        if (name.isNotEmpty()) {
                            tokens.add(PathToken("Property", name))
                        }
                    }
                }
                path[i] == '[' -> {
                    val close = path.indexOf(']', i + 1)
                    if (close < 0) break
                    val inner = path.substring(i + 1, close).trim().trim('\'', '"')
                    i = close + 1
                    when {
                        inner == "*" -> tokens.add(PathToken("Wildcard", "*"))
                        inner.toIntOrNull() != null -> tokens.add(PathToken("Index", inner))
                        else -> tokens.add(PathToken("Property", inner))
                    }
                }
                else -> {
                    val name = readIdent(path, i).also { i += it.length }
                    if (name.isNotEmpty()) {
                        tokens.add(PathToken("Property", name))
                    } else {
                        i++
                    }
                }
            }
        }
        return tokens
    }

    private fun readIdent(s: String, start: Int): String {
        var i = start
        while (i < s.length && s[i] != '.' && s[i] != '[') {
            i++
        }
        return s.substring(start, i)
    }

    private fun applyToken(
        curPath: String,
        elem: Any?,
        token: PathToken,
        output: MutableList<Pair<String, Any?>>
    ) {
        when (token.kind) {
            "Property" -> {
                if (elem is JSONObject && elem.has(token.value)) {
                    output.add("$curPath.${token.value}" to elem.get(token.value))
                } else if (elem is Map<*, *> && elem.containsKey(token.value)) {
                    output.add("$curPath.${token.value}" to elem[token.value])
                }
            }
            "Index" -> {
                val idx = token.value.toIntOrNull() ?: return
                if (elem is JSONArray && idx in 0 until elem.length()) {
                    output.add("$curPath[$idx]" to elem.get(idx))
                } else if (elem is List<*> && idx in elem.indices) {
                    output.add("$curPath[$idx]" to elem[idx])
                }
            }
            "Wildcard" -> {
                when (elem) {
                    is JSONArray -> {
                        for (idx in 0 until elem.length()) {
                            output.add("$curPath[$idx]" to elem.get(idx))
                        }
                    }
                    is JSONObject -> {
                        val keys = elem.keys()
                        while (keys.hasNext()) {
                            val k = keys.next()
                            output.add("$curPath.$k" to elem.get(k))
                        }
                    }
                    is List<*> -> {
                        for (idx in elem.indices) {
                            output.add("$curPath[$idx]" to elem[idx])
                        }
                    }
                    is Map<*, *> -> {
                        for ((k, v) in elem) {
                            output.add("$curPath.$k" to v)
                        }
                    }
                }
            }
            "Recursive" -> {
                collectRecursive(curPath, elem, token.value, output)
            }
        }
    }

    private fun collectRecursive(
        curPath: String,
        elem: Any?,
        propName: String,
        output: MutableList<Pair<String, Any?>>
    ) {
        when (elem) {
            is JSONObject -> {
                val keys = elem.keys()
                while (keys.hasNext()) {
                    val key = keys.next()
                    val childVal = elem.get(key)
                    val childPath = "$curPath.$key"
                    if (key == propName) {
                        output.add(childPath to childVal)
                    }
                    collectRecursive(childPath, childVal, propName, output)
                }
            }
            is JSONArray -> {
                for (i in 0 until elem.length()) {
                    collectRecursive("$curPath[$i]", elem.get(i), propName, output)
                }
            }
            is Map<*, *> -> {
                for ((k, childVal) in elem) {
                    val key = k?.toString() ?: continue
                    val childPath = "$curPath.$key"
                    if (key == propName) {
                        output.add(childPath to childVal)
                    }
                    collectRecursive(childPath, childVal, propName, output)
                }
            }
            is List<*> -> {
                for (i in elem.indices) {
                    collectRecursive("$curPath[$i]", elem[i], propName, output)
                }
            }
        }
    }

    private fun valueKindOf(v: Any?): String = when (v) {
        null, JSONObject.NULL -> "Null"
        is JSONObject, is Map<*, *> -> "Object"
        is JSONArray, is List<*> -> "Array"
        is String -> "String"
        is Boolean -> "Boolean"
        is Number -> "Number"
        else -> "String"
    }

    private fun formatValue(v: Any?): String = when (v) {
        null, JSONObject.NULL -> "null"
        is JSONObject -> v.toString(2)
        is JSONArray -> v.toString(2)
        is Map<*, *>, is List<*> -> PureJsonFallback.stringify(v, 2)
        is Boolean -> if (v) "true" else "false"
        else -> v.toString()
    }
}

// ============================================================================
// 2. Developer Tools (JWT, Timestamp, Color, Number Base)
// ============================================================================

data class JwtDecodeResult(
    val isValid: Boolean,
    val errorMessage: String?,
    val headerJson: String,
    val payloadJson: String,
    val signatureBase64Url: String,
    val expiresAtUtc: String?,
    val isExpired: Boolean?
)

data class TimestampConversionResult(
    val success: Boolean,
    val errorMessage: String?,
    val unixSeconds: Long,
    val unixMilliseconds: Long,
    val iso8601Utc: String,
    val localDisplay: String
)

data class ColorConversionResult(
    val success: Boolean,
    val errorMessage: String?,
    val hex: String,
    val rgb: String,
    val hsl: String,
    val r: Int,
    val g: Int,
    val b: Int
)

data class NumberBaseResult(
    val dec: String,
    val hex: String,
    val bin: String,
    val oct: String
)

object DeveloperTools {

    fun decodeJwt(token: String): JwtDecodeResult {
        if (token.isBlank()) {
            return JwtDecodeResult(false, "JWT token is empty.", "", "", "", null, null)
        }

        val parts = token.trim().split('.')
        if (parts.size != 3) {
            return JwtDecodeResult(false, "JWT must have exactly 3 dot-separated segments.", "", "", "", null, null)
        }

        return try {
            val headerRaw = String(decodeBase64Url(parts[0]), Charsets.UTF_8)
            val payloadRaw = String(decodeBase64Url(parts[1]), Charsets.UTF_8)

            var expUtc: String? = null
            var isExpired: Boolean? = null
            val (headerPretty, payloadPretty) = try {
                val headerObj = JSONObject(headerRaw)
                val payloadObj = JSONObject(payloadRaw)
                if (payloadObj.has("exp")) {
                    val expSec = payloadObj.optLong("exp", Long.MIN_VALUE)
                    if (expSec != Long.MIN_VALUE) {
                        val expMs = expSec * 1000L
                        expUtc = formatUtcIso(Date(expMs))
                        isExpired = expMs < System.currentTimeMillis()
                    }
                }
                headerObj.toString(2) to payloadObj.toString(2)
            } catch (e: RuntimeException) {
                if (!isNotMocked(e)) throw e
                val headerMap = PureJsonFallback.parse(headerRaw)
                val payloadMap = PureJsonFallback.parse(payloadRaw)
                val expRaw = (payloadMap as? Map<*, *>)?.get("exp") as? Number
                if (expRaw != null) {
                    val expMs = expRaw.toLong() * 1000L
                    expUtc = formatUtcIso(Date(expMs))
                    isExpired = expMs < System.currentTimeMillis()
                }
                PureJsonFallback.stringify(headerMap, 2) to PureJsonFallback.stringify(payloadMap, 2)
            }

            JwtDecodeResult(true, null, headerPretty, payloadPretty, parts[2], expUtc, isExpired)
        } catch (e: Exception) {
            JwtDecodeResult(false, e.message ?: "Failed to decode JWT", "", "", "", null, null)
        }
    }

    fun convertTimestamp(input: String): TimestampConversionResult {
        val trimmed = input.trim()
        if (trimmed.isEmpty()) {
            val nowMs = System.currentTimeMillis()
            val d = Date(nowMs)
            return TimestampConversionResult(
                success = true,
                errorMessage = null,
                unixSeconds = nowMs / 1000L,
                unixMilliseconds = nowMs,
                iso8601Utc = formatUtcIso(d),
                localDisplay = formatLocalDisplay(d)
            )
        }

        val num = trimmed.toLongOrNull()
        if (num != null) {
            val ms = if (abs(num) > 99_999_999_999L) num else num * 1000L
            val d = Date(ms)
            return TimestampConversionResult(
                success = true,
                errorMessage = null,
                unixSeconds = ms / 1000L,
                unixMilliseconds = ms,
                iso8601Utc = formatUtcIso(d),
                localDisplay = formatLocalDisplay(d)
            )
        }

        val parsed = parseDateFlexible(trimmed)
        if (parsed != null) {
            val ms = parsed.time
            return TimestampConversionResult(
                success = true,
                errorMessage = null,
                unixSeconds = ms / 1000L,
                unixMilliseconds = ms,
                iso8601Utc = formatUtcIso(parsed),
                localDisplay = formatLocalDisplay(parsed)
            )
        }

        return TimestampConversionResult(false, "Unrecognized timestamp or date format.", 0L, 0L, "", "")
    }

    fun convertColor(input: String): ColorConversionResult {
        if (input.isBlank()) {
            return ColorConversionResult(false, "Color input is empty.", "", "", "", 0, 0, 0)
        }

        val s = input.trim()
        val r: Int
        val g: Int
        val b: Int

        if (s.startsWith("#")) {
            var hex = s.substring(1)
            if (hex.length == 3) {
                hex = buildString {
                    append(hex[0]).append(hex[0])
                    append(hex[1]).append(hex[1])
                    append(hex[2]).append(hex[2])
                }
            }
            if (hex.length != 6) {
                return ColorConversionResult(false, "Invalid hex color.", "", "", "", 0, 0, 0)
            }
            val rVal = hex.substring(0, 2).toIntOrNull(16)
            val gVal = hex.substring(2, 4).toIntOrNull(16)
            val bVal = hex.substring(4, 6).toIntOrNull(16)
            if (rVal == null || gVal == null || bVal == null) {
                return ColorConversionResult(false, "Invalid hex color.", "", "", "", 0, 0, 0)
            }
            r = rVal
            g = gVal
            b = bVal
        } else if (s.startsWith("rgb", ignoreCase = true)) {
            val open = s.indexOf('(')
            val close = s.indexOf(')')
            if (open < 0 || close <= open) {
                return ColorConversionResult(false, "Invalid rgb() syntax.", "", "", "", 0, 0, 0)
            }
            val parts = s.substring(open + 1, close).split(',')
            if (parts.size < 3) {
                return ColorConversionResult(false, "Invalid RGB channel values.", "", "", "", 0, 0, 0)
            }
            val rVal = parts[0].trim().toIntOrNull()
            val gVal = parts[1].trim().toIntOrNull()
            val bVal = parts[2].trim().toIntOrNull()
            if (rVal == null || gVal == null || bVal == null ||
                rVal !in 0..255 || gVal !in 0..255 || bVal !in 0..255
            ) {
                return ColorConversionResult(false, "Invalid RGB channel values.", "", "", "", 0, 0, 0)
            }
            r = rVal
            g = gVal
            b = bVal
        } else {
            return ColorConversionResult(false, "Use #RRGGBB, #RGB, or rgb(r, g, b).", "", "", "", 0, 0, 0)
        }

        val hexOut = String.format(Locale.US, "#%02X%02X%02X", r, g, b)
        val rgbOut = "rgb($r, $g, $b)"
        val (h, sat, l) = rgbToHsl(r, g, b)
        val hslOut = "hsl(${h.roundToInt()}, ${sat.roundToInt()}%, ${l.roundToInt()}%)"
        return ColorConversionResult(true, null, hexOut, rgbOut, hslOut, r, g, b)
    }

    fun convertNumberBase(input: String, fromBase: Int): NumberBaseResult {
        var cleaned = input.trim()
        if (fromBase == 16) {
            cleaned = cleaned.removePrefix("0x").removePrefix("0X")
        } else if (fromBase == 2) {
            cleaned = cleaned.removePrefix("0b").removePrefix("0B")
        } else if (fromBase == 8) {
            cleaned = cleaned.removePrefix("0o").removePrefix("0O")
        }
        val value = cleaned.toLong(fromBase)
        return NumberBaseResult(
            dec = value.toString(10),
            hex = "0x" + value.toString(16).uppercase(Locale.US),
            bin = value.toString(2),
            oct = value.toString(8)
        )
    }

    private fun decodeBase64Url(segment: String): ByteArray {
        var padded = segment.replace('-', '+').replace('_', '/')
        when (padded.length % 4) {
            2 -> padded += "=="
            3 -> padded += "="
        }
        return try {
            Base64.decode(padded, Base64.DEFAULT)
        } catch (e: RuntimeException) {
            // Fallback for unmocked JVM unit tests where android.util.Base64 throws Stub!
            if (e.message?.contains("not mocked", ignoreCase = true) == true) {
                FormatterEngine.decodeBase64(padded).toByteArray(Charsets.ISO_8859_1)
            } else {
                throw e
            }
        }
    }

    private fun formatUtcIso(date: Date): String {
        val sdf = SimpleDateFormat("yyyy-MM-dd'T'HH:mm:ss.SSS'Z'", Locale.US)
        sdf.timeZone = TimeZone.getTimeZone("UTC")
        return sdf.format(date)
    }

    private fun formatLocalDisplay(date: Date): String {
        val sdf = SimpleDateFormat("yyyy-MM-dd HH:mm:ss Z", Locale.US)
        sdf.timeZone = TimeZone.getDefault()
        return sdf.format(date)
    }

    private fun parseDateFlexible(text: String): Date? {
        val patterns = listOf(
            "yyyy-MM-dd'T'HH:mm:ss.SSS'Z'",
            "yyyy-MM-dd'T'HH:mm:ss'Z'",
            "yyyy-MM-dd'T'HH:mm:ss.SSSXXX",
            "yyyy-MM-dd'T'HH:mm:ssXXX",
            "yyyy-MM-dd'T'HH:mm:ss",
            "yyyy-MM-dd HH:mm:ss",
            "yyyy-MM-dd"
        )
        for (pat in patterns) {
            try {
                val sdf = SimpleDateFormat(pat, Locale.US)
                sdf.isLenient = false
                if (!pat.contains("X") && !pat.contains("Z")) {
                    sdf.timeZone = TimeZone.getTimeZone("UTC")
                } else if (pat.endsWith("'Z'")) {
                    sdf.timeZone = TimeZone.getTimeZone("UTC")
                }
                val parsed = sdf.parse(text)
                if (parsed != null) return parsed
            } catch (_: ParseException) {
            }
        }
        return null
    }

    private fun rgbToHsl(rByte: Int, gByte: Int, bByte: Int): Triple<Double, Double, Double> {
        val r = rByte / 255.0
        val g = gByte / 255.0
        val b = bByte / 255.0
        val maxVal = max(r, max(g, b))
        val minVal = min(r, min(g, b))
        val l = (maxVal + minVal) / 2.0
        if (abs(maxVal - minVal) < 1e-6) {
            return Triple(0.0, 0.0, l * 100.0)
        }
        val d = maxVal - minVal
        val s = if (l > 0.5) d / (2.0 - maxVal - minVal) else d / (maxVal + minVal)
        val h = when (maxVal) {
            r -> (g - b) / d + (if (g < b) 6.0 else 0.0)
            g -> (b - r) / d + 2.0
            else -> (r - g) / d + 4.0
        }
        return Triple(h * 60.0, s * 100.0, l * 100.0)
    }
}

// ============================================================================
// 3. CSV / TSV Table Engine
// ============================================================================

data class CsvTable(
    val delimiter: Char,
    val headers: List<String>,
    val rows: List<List<String>>
)

object CsvTableEngine {

    private val CANDIDATE_DELIMITERS = charArrayOf(',', '\t', ';', '|')

    fun detectDelimiter(text: String): Char {
        if (text.isEmpty()) return ','
        val firstLine = text.substringBefore('\n')
        var best = ','
        var bestCount = 0
        for (d in CANDIDATE_DELIMITERS) {
            val count = firstLine.count { it == d }
            if (count > bestCount) {
                bestCount = count
                best = d
            }
        }
        return best
    }

    fun parse(text: String, delim: Char? = null): CsvTable {
        val delimiter = delim ?: detectDelimiter(text)
        if (text.isBlank()) {
            return CsvTable(delimiter, emptyList(), emptyList())
        }

        val parsedRows = mutableListOf<List<String>>()
        var currentRow = mutableListOf<String>()
        val field = StringBuilder()
        var inQuotes = false
        var i = 0

        while (i < text.length) {
            val c = text[i]
            if (inQuotes) {
                if (c == '"') {
                    if (i + 1 < text.length && text[i + 1] == '"') {
                        field.append('"')
                        i++
                    } else {
                        inQuotes = false
                    }
                } else {
                    field.append(c)
                }
            } else {
                when (c) {
                    '"' -> inQuotes = true
                    delimiter -> {
                        currentRow.add(field.toString())
                        field.setLength(0)
                    }
                    '\r', '\n' -> {
                        if (c == '\r' && i + 1 < text.length && text[i + 1] == '\n') {
                            i++
                        }
                        currentRow.add(field.toString())
                        field.setLength(0)
                        if (currentRow.any { it.isNotEmpty() } || currentRow.size > 1) {
                            parsedRows.add(currentRow)
                        }
                        currentRow = mutableListOf()
                    }
                    else -> field.append(c)
                }
            }
            i++
        }

        if (field.isNotEmpty() || currentRow.isNotEmpty()) {
            currentRow.add(field.toString())
            parsedRows.add(currentRow)
        }

        if (parsedRows.isEmpty()) {
            return CsvTable(delimiter, emptyList(), emptyList())
        }

        val headers = parsedRows[0]
        val rows = parsedRows.drop(1)
        return CsvTable(delimiter, headers, rows)
    }

    fun toJson(table: CsvTable): String {
        return try {
            val arr = JSONArray()
            for (row in table.rows) {
                val obj = JSONObject()
                for (c in table.headers.indices) {
                    val key = table.headers[c].ifBlank { "Column${c + 1}" }
                    val valStr = if (c < row.size) row[c] else ""
                    obj.put(key, valStr)
                }
                arr.put(obj)
            }
            arr.toString(2)
        } catch (e: RuntimeException) {
            if (!isNotMocked(e)) throw e
            val list = table.rows.map { row ->
                val map = linkedMapOf<String, String>()
                for (c in table.headers.indices) {
                    val key = table.headers[c].ifBlank { "Column${c + 1}" }
                    map[key] = if (c < row.size) row[c] else ""
                }
                map
            }
            PureJsonFallback.stringify(list, 2)
        }
    }

    fun toMarkdownTable(table: CsvTable): String {
        if (table.headers.isEmpty()) return ""
        val sb = StringBuilder()
        sb.append("| ").append(table.headers.joinToString(" | ")).append(" |\n")
        sb.append("| ").append(table.headers.joinToString(" | ") { "---" }).append(" |\n")
        for (row in table.rows) {
            val cells = table.headers.indices.map { idx ->
                val v = if (idx < row.size) row[idx] else ""
                v.replace("|", "\\|")
            }
            sb.append("| ").append(cells.joinToString(" | ")).append(" |\n")
        }
        return sb.toString()
    }

    fun toSqlInserts(table: CsvTable, tableName: String = "records"): String {
        if (table.headers.isEmpty() || table.rows.isEmpty()) return ""
        val cols = table.headers.joinToString(", ") { h -> "[${h.replace("]", "]]")}]" }
        val sb = StringBuilder()
        for (row in table.rows) {
            val vals = table.headers.indices.joinToString(", ") { idx ->
                val v = if (idx < row.size) row[idx] else ""
                if (v.toDoubleOrNull() != null && v.isNotBlank()) {
                    v
                } else {
                    "'${v.replace("'", "''")}'"
                }
            }
            sb.append("INSERT INTO [$tableName] ($cols) VALUES ($vals);\n")
        }
        return sb.toString()
    }
}

// ============================================================================
// 4. Snippet Library
// ============================================================================

data class SnippetEntry(
    val id: String,
    val trigger: String,
    val languageId: String,
    val description: String,
    val body: String
)

data class SnippetExpansion(
    val expandedText: String,
    val caretOffset: Int
)

object SnippetLibrary {

    val BUILT_IN_SNIPPETS: List<SnippetEntry> = listOf(
        SnippetEntry(
            id = "html5",
            trigger = "html5",
            languageId = "html",
            description = "HTML5 Boilerplate Document",
            body = "<!DOCTYPE html>\n<html lang=\"en\">\n<head>\n  <meta charset=\"UTF-8\">\n  <meta name=\"viewport\" content=\"width=device-width, initial-scale=1.0\">\n  <title>Document</title>\n</head>\n<body>\n  \$CURSOR\$\n</body>\n</html>"
        ),
        SnippetEntry(
            id = "css.flex",
            trigger = "flex",
            languageId = "css",
            description = "CSS3 Flexbox Center Container",
            body = "display: flex;\njustify-content: center;\nalign-items: center;\ngap: 1rem;\$CURSOR\$"
        ),
        SnippetEntry(
            id = "css.grid",
            trigger = "grid",
            languageId = "css",
            description = "CSS3 Responsive Auto-Fit Grid",
            body = "display: grid;\ngrid-template-columns: repeat(auto-fit, minmax(240px, 1fr));\ngap: 1rem;\$CURSOR\$"
        ),
        SnippetEntry(
            id = "js.fetch",
            trigger = "fetch",
            languageId = "javascript",
            description = "Async Fetch JSON Pattern",
            body = "const res = await fetch(\"\$CURSOR\$\");\nif (!res.ok) throw new Error(`HTTP \${res.status}`);\nconst data = await res.json();"
        ),
        SnippetEntry(
            id = "js.trycatch",
            trigger = "trycatch",
            languageId = "javascript",
            description = "Try / Catch Block",
            body = "try {\n  \$CURSOR\$\n} catch (err) {\n  console.error(err);\n}"
        ),
        SnippetEntry(
            id = "cs.class",
            trigger = "class",
            languageId = "csharp",
            description = "Public Sealed Class",
            body = "public sealed class \$CURSOR\$\n{\n}"
        ),
        SnippetEntry(
            id = "py.ifmain",
            trigger = "ifmain",
            languageId = "python",
            description = "Python __main__ Guard",
            body = "def main() -> None:\n    \$CURSOR\$\n\n\nif __name__ == \"__main__\":\n    main()"
        ),
        SnippetEntry(
            id = "go.func",
            trigger = "gofunc",
            languageId = "go",
            description = "Go Function with Error Return",
            body = "func \$CURSOR\$() error {\n\treturn nil\n}"
        ),
        SnippetEntry(
            id = "rust.fn",
            trigger = "rustfn",
            languageId = "rust",
            description = "Rust Function returning Result",
            body = "fn \$CURSOR\$() -> Result<(), Box<dyn std::error::Error>> {\n    Ok(())\n}"
        ),
        SnippetEntry(
            id = "sql.sel",
            trigger = "sqlsel",
            languageId = "sql",
            description = "SQL Select with Where and Order",
            body = "SELECT *\nFROM \$CURSOR\$\nWHERE 1 = 1\nORDER BY 1 DESC;"
        ),
        SnippetEntry(
            id = "md.table",
            trigger = "table",
            languageId = "markdown",
            description = "Markdown 2-Column Table",
            body = "| Column 1 | Column 2 |\n| --- | --- |\n| \$CURSOR\$ | Value |"
        )
    )

    fun findForLanguage(languageId: String?, query: String? = null): List<SnippetEntry> {
        var items: List<SnippetEntry> = BUILT_IN_SNIPPETS
        if (!languageId.isNullOrBlank() && !languageId.equals("plaintext", ignoreCase = true)) {
            val filtered = items.filter { it.languageId.equals(languageId, ignoreCase = true) }
            if (filtered.isNotEmpty()) {
                items = filtered
            }
        }
        if (!query.isNullOrBlank()) {
            val q = query.trim()
            items = items.filter {
                it.trigger.contains(q, ignoreCase = true) ||
                    it.description.contains(q, ignoreCase = true) ||
                    it.languageId.contains(q, ignoreCase = true)
            }
        }
        return items
    }

    fun matchTrigger(languageId: String?, trigger: String): SnippetEntry? {
        if (trigger.isBlank()) return null
        return BUILT_IN_SNIPPETS.firstOrNull {
            it.trigger.equals(trigger, ignoreCase = true) &&
                (languageId.isNullOrBlank() || it.languageId.equals(languageId, ignoreCase = true))
        }
    }

    fun expand(snippet: SnippetEntry, baseIndent: String = "", eol: String = "\n"): SnippetExpansion {
        val lines = snippet.body.replace("\r\n", "\n").split('\n')
        val sb = StringBuilder()
        var caretOffset = -1

        for (i in lines.indices) {
            if (i > 0) {
                sb.append(eol)
                sb.append(baseIndent)
            }
            val line = lines[i]
            val cursorIdx = line.indexOf("\$CURSOR\$")
            if (cursorIdx >= 0) {
                sb.append(line, 0, cursorIdx)
                caretOffset = sb.length
                sb.append(line, cursorIdx + "\$CURSOR\$".length, line.length)
            } else {
                sb.append(line)
            }
        }

        val text = sb.toString()
        return SnippetExpansion(text, if (caretOffset >= 0) caretOffset else text.length)
    }
}

private fun isNotMocked(e: RuntimeException): Boolean {
    val msg = e.message ?: return false
    return msg.contains("not mocked", ignoreCase = true) || msg.contains("Stub!", ignoreCase = true)
}

/**
 * Pure-Kotlin JSON parser/serializer fallback used only when running under
 * unmocked JVM unit tests where android.jar stubs throw RuntimeException.
 */
private object PureJsonFallback {

    fun parse(json: String): Any? {
        val parser = Parser(json)
        val value = parser.parseValue()
        parser.skipWhitespace()
        if (!parser.isEof()) {
            throw IllegalArgumentException("Unexpected trailing JSON content at index ${parser.pos}")
        }
        return value
    }

    fun stringify(value: Any?, indentSpaces: Int = 2, depth: Int = 0): String {
        val pad = " ".repeat(indentSpaces * depth)
        val childPad = " ".repeat(indentSpaces * (depth + 1))
        return when (value) {
            null -> "null"
            is Boolean -> if (value) "true" else "false"
            is Number -> value.toString()
            is String -> quoteString(value)
            is Map<*, *> -> {
                if (value.isEmpty()) return "{}"
                val entries = value.entries.joinToString(",\n") { (k, v) ->
                    "$childPad${quoteString(k.toString())}: ${stringify(v, indentSpaces, depth + 1)}"
                }
                "{\n$entries\n$pad}"
            }
            is List<*> -> {
                if (value.isEmpty()) return "[]"
                val items = value.joinToString(",\n") { item ->
                    "$childPad${stringify(item, indentSpaces, depth + 1)}"
                }
                "[\n$items\n$pad]"
            }
            else -> quoteString(value.toString())
        }
    }

    private fun quoteString(s: String): String {
        val sb = StringBuilder(s.length + 2)
        sb.append('"')
        for (ch in s) {
            when (ch) {
                '"' -> sb.append("\\\"")
                '\\' -> sb.append("\\\\")
                '\b' -> sb.append("\\b")
                '\u000C' -> sb.append("\\f")
                '\n' -> sb.append("\\n")
                '\r' -> sb.append("\\r")
                '\t' -> sb.append("\\t")
                else -> if (ch.code < 0x20) {
                    sb.append(String.format(Locale.US, "\\u%04x", ch.code))
                } else {
                    sb.append(ch)
                }
            }
        }
        sb.append('"')
        return sb.toString()
    }

    private class Parser(private val src: String) {
        var pos: Int = 0

        fun isEof(): Boolean = pos >= src.length

        fun skipWhitespace() {
            while (pos < src.length && src[pos].isWhitespace()) pos++
        }

        fun parseValue(): Any? {
            skipWhitespace()
            if (isEof()) throw IllegalArgumentException("Unexpected end of JSON")
            return when (src[pos]) {
                '{' -> parseObject()
                '[' -> parseArray()
                '"' -> parseString()
                't', 'f' -> parseBoolean()
                'n' -> parseNull()
                else -> parseNumber()
            }
        }

        private fun parseObject(): Map<String, Any?> {
            pos++ // '{'
            skipWhitespace()
            val map = linkedMapOf<String, Any?>()
            if (pos < src.length && src[pos] == '}') {
                pos++
                return map
            }
            while (true) {
                skipWhitespace()
                if (isEof() || src[pos] != '"') throw IllegalArgumentException("Expected string key at $pos")
                val key = parseString()
                skipWhitespace()
                if (isEof() || src[pos] != ':') throw IllegalArgumentException("Expected ':' at $pos")
                pos++
                map[key] = parseValue()
                skipWhitespace()
                if (isEof()) throw IllegalArgumentException("Unterminated object")
                when (src[pos]) {
                    ',' -> pos++
                    '}' -> {
                        pos++
                        return map
                    }
                    else -> throw IllegalArgumentException("Expected ',' or '}' at $pos")
                }
            }
        }

        private fun parseArray(): List<Any?> {
            pos++ // '['
            skipWhitespace()
            val list = mutableListOf<Any?>()
            if (pos < src.length && src[pos] == ']') {
                pos++
                return list
            }
            while (true) {
                list.add(parseValue())
                skipWhitespace()
                if (isEof()) throw IllegalArgumentException("Unterminated array")
                when (src[pos]) {
                    ',' -> pos++
                    ']' -> {
                        pos++
                        return list
                    }
                    else -> throw IllegalArgumentException("Expected ',' or ']' at $pos")
                }
            }
        }

        private fun parseString(): String {
            pos++ // '"'
            val sb = StringBuilder()
            while (pos < src.length) {
                val ch = src[pos++]
                if (ch == '"') return sb.toString()
                if (ch == '\\') {
                    if (isEof()) throw IllegalArgumentException("Unterminated escape")
                    when (val esc = src[pos++]) {
                        '"', '\\', '/' -> sb.append(esc)
                        'b' -> sb.append('\b')
                        'f' -> sb.append('\u000C')
                        'n' -> sb.append('\n')
                        'r' -> sb.append('\r')
                        't' -> sb.append('\t')
                        'u' -> {
                            val hex = src.substring(pos, pos + 4)
                            pos += 4
                            sb.append(hex.toInt(16).toChar())
                        }
                        else -> throw IllegalArgumentException("Invalid escape \\$esc")
                    }
                } else {
                    sb.append(ch)
                }
            }
            throw IllegalArgumentException("Unterminated string")
        }

        private fun parseBoolean(): Boolean {
            return if (src.startsWith("true", pos)) {
                pos += 4
                true
            } else if (src.startsWith("false", pos)) {
                pos += 5
                false
            } else {
                throw IllegalArgumentException("Invalid boolean at $pos")
            }
        }

        private fun parseNull(): Any? {
            if (src.startsWith("null", pos)) {
                pos += 4
                return null
            }
            throw IllegalArgumentException("Invalid null at $pos")
        }

        private fun parseNumber(): Number {
            val start = pos
            if (pos < src.length && src[pos] == '-') pos++
            while (pos < src.length && src[pos].isDigit()) pos++
            var isFloat = false
            if (pos < src.length && src[pos] == '.') {
                isFloat = true
                pos++
                while (pos < src.length && src[pos].isDigit()) pos++
            }
            if (pos < src.length && (src[pos] == 'e' || src[pos] == 'E')) {
                isFloat = true
                pos++
                if (pos < src.length && (src[pos] == '+' || src[pos] == '-')) pos++
                while (pos < src.length && src[pos].isDigit()) pos++
            }
            val raw = src.substring(start, pos)
            return if (isFloat) raw.toDouble() else raw.toLongOrNull() ?: raw.toDouble()
        }
    }
}
