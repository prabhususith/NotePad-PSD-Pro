package com.psdtechnologies.notepadpsd.core

/**
 * Search modes supported by NotePad PSD Mobile.
 */
enum class SearchMode {
    NORMAL,
    EXTENDED,
    REGEX
}

/**
 * Configuration for search and replace operations.
 */
data class SearchOptions(
    val query: String,
    val mode: SearchMode = SearchMode.NORMAL,
    val matchCase: Boolean = false,
    val wholeWord: Boolean = false
)

/**
 * Represents a single search match in text or a [ChunkedFileBuffer].
 */
data class SearchMatch(
    val lineIndex: Int,
    val startColumn: Int,
    val endColumn: Int,
    val absoluteStart: Int,
    val absoluteEnd: Int,
    val matchedText: String
)

/**
 * Result of a replace-all operation.
 */
data class ReplaceResult(
    val text: String,
    val replacementsCount: Int
)

/**
 * Normal, Extended (\n, \r, \t, \0, \xHH), and Regex search/replace engine
 * with match case and whole word support. Compatible with Android minSdk 23.
 */
object SearchEngine {

    /**
     * Unescapes extended search/replace sequences:
     * `\n`, `\r`, `\t`, `\0`, `\\`, `\xHH` (2-digit hex), and `\uHHHH` (4-digit hex).
     */
    fun unescapeExtended(input: String): String {
        if (input.indexOf('\\') == -1) return input
        val sb = StringBuilder(input.length)
        var i = 0
        val len = input.length
        while (i < len) {
            val c = input[i]
            if (c == '\\' && i + 1 < len) {
                when (val next = input[i + 1]) {
                    'n' -> {
                        sb.append('\n')
                        i += 2
                    }
                    'r' -> {
                        sb.append('\r')
                        i += 2
                    }
                    't' -> {
                        sb.append('\t')
                        i += 2
                    }
                    '0' -> {
                        sb.append('\u0000')
                        i += 2
                    }
                    '\\' -> {
                        sb.append('\\')
                        i += 2
                    }
                    'x' -> {
                        if (i + 3 < len) {
                            val hex = input.substring(i + 2, i + 4)
                            val code = hex.toIntOrNull(16)
                            if (code != null) {
                                sb.append(code.toChar())
                                i += 4
                            } else {
                                sb.append('\\').append(next)
                                i += 2
                            }
                        } else {
                            sb.append('\\').append(next)
                            i += 2
                        }
                    }
                    'u' -> {
                        if (i + 5 < len) {
                            val hex = input.substring(i + 2, i + 6)
                            val code = hex.toIntOrNull(16)
                            if (code != null) {
                                sb.append(code.toChar())
                                i += 6
                            } else {
                                sb.append('\\').append(next)
                                i += 2
                            }
                        } else {
                            sb.append('\\').append(next)
                            i += 2
                        }
                    }
                    else -> {
                        sb.append('\\').append(next)
                        i += 2
                    }
                }
            } else {
                sb.append(c)
                i++
            }
        }
        return sb.toString()
    }

    /**
     * Compiles [options] into a Kotlin [Regex].
     * Throws [IllegalArgumentException] if the query is empty or regex syntax is invalid.
     */
    fun compilePattern(options: SearchOptions): Regex {
        require(options.query.isNotEmpty()) { "Search query must not be empty" }

        val rawPattern = when (options.mode) {
            SearchMode.NORMAL -> Regex.escape(options.query)
            SearchMode.EXTENDED -> Regex.escape(unescapeExtended(options.query))
            SearchMode.REGEX -> options.query
        }

        val finalPattern = if (options.wholeWord) {
            "(?<!\\w)(?:$rawPattern)(?!\\w)"
        } else {
            rawPattern
        }

        val regexOptions = if (options.matchCase) {
            emptySet()
        } else {
            setOf(RegexOption.IGNORE_CASE)
        }

        return Regex(finalPattern, regexOptions)
    }

    /**
     * Validates whether [options] compiles into a valid pattern.
     */
    fun isValidPattern(options: SearchOptions): Boolean {
        if (options.query.isEmpty()) return false
        return try {
            compilePattern(options)
            true
        } catch (_: Exception) {
            false
        }
    }

    /**
     * Finds all matches in [text]. Zero-length regex matches advance by 1 to avoid infinite loops.
     */
    fun findAll(text: CharSequence, options: SearchOptions, maxMatches: Int = Int.MAX_VALUE): List<SearchMatch> {
        if (options.query.isEmpty() || text.isEmpty() || maxMatches <= 0) return emptyList()
        val regex = compilePattern(options)
        val lineStarts = computeLineStarts(text)
        val matches = ArrayList<SearchMatch>()

        var searchFrom = 0
        while (searchFrom <= text.length && matches.size < maxMatches) {
            val m = regex.find(text, searchFrom) ?: break
            val start = m.range.first
            val endExclusive = m.range.last + 1
            val (lineIdx, col) = offsetToLineCol(lineStarts, start)
            val endCol = col + (endExclusive - start)
            matches.add(
                SearchMatch(
                    lineIndex = lineIdx,
                    startColumn = col,
                    endColumn = endCol,
                    absoluteStart = start,
                    absoluteEnd = endExclusive,
                    matchedText = m.value
                )
            )
            searchFrom = if (endExclusive > start) endExclusive else start + 1
        }
        return matches
    }

    /**
     * Finds the next match at or after [fromIndex], optionally wrapping around to the beginning.
     */
    fun findNext(
        text: CharSequence,
        options: SearchOptions,
        fromIndex: Int = 0,
        wrapAround: Boolean = true
    ): SearchMatch? {
        if (options.query.isEmpty() || text.isEmpty()) return null
        val regex = compilePattern(options)
        val safeFrom = fromIndex.coerceIn(0, text.length)
        val found = regex.find(text, safeFrom)
            ?: if (wrapAround && safeFrom > 0) regex.find(text, 0) else null
        if (found == null) return null

        val lineStarts = computeLineStarts(text)
        val start = found.range.first
        val endExclusive = found.range.last + 1
        val (lineIdx, col) = offsetToLineCol(lineStarts, start)
        return SearchMatch(
            lineIndex = lineIdx,
            startColumn = col,
            endColumn = col + (endExclusive - start),
            absoluteStart = start,
            absoluteEnd = endExclusive,
            matchedText = found.value
        )
    }

    /**
     * Finds the previous match ending at or before [fromIndex], optionally wrapping around to the end.
     */
    fun findPrevious(
        text: CharSequence,
        options: SearchOptions,
        fromIndex: Int = text.length,
        wrapAround: Boolean = true
    ): SearchMatch? {
        val all = findAll(text, options)
        if (all.isEmpty()) return null
        for (i in all.indices.reversed()) {
            if (all[i].absoluteStart < fromIndex) {
                return all[i]
            }
        }
        return if (wrapAround) all.last() else null
    }

    /**
     * Searches line-by-line across a [ChunkedFileBuffer] in bounded memory windows,
     * safe for 100MB+ files on Redmi Note 4.
     */
    fun findInBuffer(
        buffer: ChunkedFileBuffer,
        options: SearchOptions,
        maxMatches: Int = 10_000
    ): List<SearchMatch> {
        if (options.query.isEmpty() || buffer.lineCount == 0 || maxMatches <= 0) return emptyList()
        if (buffer.mode == BufferMode.IN_MEMORY) {
            return findAll(buffer.getAllText(), options, maxMatches)
        }

        val regex = compilePattern(options)
        val matches = ArrayList<SearchMatch>()
        val totalLines = buffer.lineCount
        val windowSize = ChunkedFileBuffer.DEFAULT_PAGE_LINES
        var lineIdx = 0

        while (lineIdx < totalLines && matches.size < maxMatches) {
            val lines = buffer.getLines(lineIdx, windowSize)
            if (lines.isEmpty()) break
            for (i in lines.indices) {
                val line = lines[i]
                var searchFrom = 0
                while (searchFrom <= line.length && matches.size < maxMatches) {
                    val m = regex.find(line, searchFrom) ?: break
                    val start = m.range.first
                    val endExclusive = m.range.last + 1
                    matches.add(
                        SearchMatch(
                            lineIndex = lineIdx + i,
                            startColumn = start,
                            endColumn = endExclusive,
                            absoluteStart = -1,
                            absoluteEnd = -1,
                            matchedText = m.value
                        )
                    )
                    searchFrom = if (endExclusive > start) endExclusive else start + 1
                }
            }
            lineIdx += lines.size
        }
        return matches
    }

    /**
     * Replaces all matches of [options] in [text] with [replacement].
     * - In [SearchMode.EXTENDED], [replacement] unescapes `\n`, `\r`, `\t`, `\0`, `\xHH`.
     * - In [SearchMode.REGEX], [replacement] supports `$0`, `$1`, etc.
     * - In [SearchMode.NORMAL], [replacement] is inserted literally.
     */
    fun replaceAll(text: String, options: SearchOptions, replacement: String): ReplaceResult {
        if (options.query.isEmpty() || text.isEmpty()) return ReplaceResult(text, 0)
        val regex = compilePattern(options)
        val preparedReplacement = when (options.mode) {
            SearchMode.NORMAL -> Regex.escapeReplacement(replacement)
            SearchMode.EXTENDED -> Regex.escapeReplacement(unescapeExtended(replacement))
            SearchMode.REGEX -> replacement
        }

        var count = 0
        val replaced = regex.replace(text) { matchResult ->
            count++
            if (options.mode == SearchMode.REGEX) {
                expandRegexReplacement(preparedReplacement, matchResult)
            } else {
                when (options.mode) {
                    SearchMode.NORMAL -> replacement
                    SearchMode.EXTENDED -> unescapeExtended(replacement)
                    SearchMode.REGEX -> replacement
                }
            }
        }
        return ReplaceResult(replaced, count)
    }

    /**
     * Replaces a single [match] in [text] with [replacement].
     */
    fun replaceSingle(
        text: String,
        match: SearchMatch,
        options: SearchOptions,
        replacement: String
    ): String {
        if (match.absoluteStart < 0 || match.absoluteEnd > text.length || match.absoluteStart > match.absoluteEnd) {
            return text
        }
        val effectiveReplacement = when (options.mode) {
            SearchMode.NORMAL -> replacement
            SearchMode.EXTENDED -> unescapeExtended(replacement)
            SearchMode.REGEX -> {
                val regex = compilePattern(options)
                val m = regex.find(text, match.absoluteStart)
                if (m != null && m.range.first == match.absoluteStart) {
                    expandRegexReplacement(replacement, m)
                } else {
                    replacement
                }
            }
        }
        return buildString(text.length - (match.absoluteEnd - match.absoluteStart) + effectiveReplacement.length) {
            append(text, 0, match.absoluteStart)
            append(effectiveReplacement)
            append(text, match.absoluteEnd, text.length)
        }
    }

    private fun expandRegexReplacement(template: String, match: MatchResult): String {
        if (template.indexOf('$') == -1 && template.indexOf('\\') == -1) return template
        val sb = StringBuilder(template.length)
        var i = 0
        while (i < template.length) {
            val c = template[i]
            if (c == '\\' && i + 1 < template.length) {
                sb.append(template[i + 1])
                i += 2
            } else if (c == '$' && i + 1 < template.length && template[i + 1].isDigit()) {
                var end = i + 1
                while (end < template.length && template[end].isDigit()) end++
                val groupIdx = template.substring(i + 1, end).toIntOrNull()
                if (groupIdx != null && groupIdx in 0 until match.groupValues.size) {
                    sb.append(match.groupValues[groupIdx])
                }
                i = end
            } else {
                sb.append(c)
                i++
            }
        }
        return sb.toString()
    }

    private fun computeLineStarts(text: CharSequence): IntArray {
        var count = 1
        var i = 0
        val len = text.length
        while (i < len) {
            val c = text[i]
            if (c == '\r') {
                count++
                if (i + 1 < len && text[i + 1] == '\n') i++
            } else if (c == '\n') {
                count++
            }
            i++
        }
        val starts = IntArray(count)
        var idx = 1
        i = 0
        while (i < len) {
            val c = text[i]
            if (c == '\r') {
                if (i + 1 < len && text[i + 1] == '\n') i++
                if (idx < count) starts[idx++] = i + 1
            } else if (c == '\n') {
                if (idx < count) starts[idx++] = i + 1
            }
            i++
        }
        return starts
    }

    private fun offsetToLineCol(lineStarts: IntArray, offset: Int): Pair<Int, Int> {
        var low = 0
        var high = lineStarts.size - 1
        while (low <= high) {
            val mid = (low + high) ushr 1
            if (lineStarts[mid] <= offset) {
                low = mid + 1
            } else {
                high = mid - 1
            }
        }
        val line = high.coerceAtLeast(0)
        return line to (offset - lineStarts[line])
    }
}
