package com.psdtechnologies.notepadpsd.ui

import android.content.Context
import com.google.android.material.dialog.MaterialAlertDialogBuilder
import com.psdtechnologies.notepadpsd.core.ChunkedFileBuffer
import com.psdtechnologies.notepadpsd.core.LanguageDefinition

/**
 * Symbol outline entry extracted from a document.
 */
data class SymbolEntry(
    val lineIndex: Int,
    val name: String,
    val kind: String
)

/**
 * Extracts functions, classes, and Markdown headings from the first 3,000 lines of
 * a [ChunkedFileBuffer] using the active [LanguageDefinition.functionRegex] or
 * fallback patterns, and jumps to the selected line in [MainActivity].
 */
object SymbolOutlineDialog {

    const val DEFAULT_MAX_LINES = 3000

    private val HEADING_REGEX = Regex("^#{1,6}\\s+(.+?)\\s*$")
    private val FUN_REGEX = Regex("^\\s*(?:public|private|internal|protected|override|open|inline|suspend|static|final|\\s)*fun\\s+(?:<[^>]+>\\s*)?([A-Za-z_][A-Za-z0-9_.]*)")
    private val DEF_REGEX = Regex("^\\s*(?:async\\s+)?def\\s+([A-Za-z_][A-Za-z0-9_]*)")
    private val CLASS_REGEX = Regex("^\\s*(?:public|private|internal|protected|open|abstract|data|sealed|final|export|default|\\s)*(?:class|interface|object|struct|enum)\\s+([A-Za-z_][A-Za-z0-9_]*)")
    private val JS_FUNCTION_REGEX = Regex("^\\s*(?:export\\s+)?(?:default\\s+)?(?:async\\s+)?function\\s*\\*?\\s*([A-Za-z_\$][A-Za-z0-9_\$]*)")

    fun show(
        context: Context,
        buffer: ChunkedFileBuffer,
        language: LanguageDefinition?,
        onSymbolSelected: (lineIndex: Int) -> Unit
    ) {
        val symbols = extractSymbols(buffer, language, DEFAULT_MAX_LINES)
        if (symbols.isEmpty()) {
            MaterialAlertDialogBuilder(context)
                .setTitle("Go to Symbol")
                .setMessage("No symbols found in the first $DEFAULT_MAX_LINES lines.")
                .setPositiveButton("OK", null)
                .show()
            return
        }

        val labels = Array(symbols.size) { i ->
            val s = symbols[i]
            "Ln ${s.lineIndex + 1} [${s.kind}] ${s.name}"
        }

        MaterialAlertDialogBuilder(context)
            .setTitle("Go to Symbol (${symbols.size})")
            .setItems(labels) { _, which ->
                if (which in symbols.indices) {
                    onSymbolSelected(symbols[which].lineIndex)
                }
            }
            .setNegativeButton("Cancel", null)
            .show()
    }

    /**
     * Extracts symbol entries from up to [maxLines] lines of [buffer].
     */
    fun extractSymbols(
        buffer: ChunkedFileBuffer,
        language: LanguageDefinition?,
        maxLines: Int = DEFAULT_MAX_LINES
    ): List<SymbolEntry> {
        val count = minOf(buffer.lineCount, maxLines)
        if (count <= 0) return emptyList()
        val lines = buffer.getLines(0, count)
        return extractSymbolsFromLines(lines, language, maxLines)
    }

    /**
     * Pure-Kotlin symbol extraction over [lines], capped at [maxLines].
     */
    fun extractSymbolsFromLines(
        lines: List<String>,
        language: LanguageDefinition?,
        maxLines: Int = DEFAULT_MAX_LINES
    ): List<SymbolEntry> {
        val limit = minOf(lines.size, maxLines)
        if (limit <= 0) return emptyList()

        val customRegex = language?.functionRegex
            ?.takeIf { it.isNotBlank() }
            ?.let { pattern ->
                try {
                    Regex(pattern)
                } catch (_: Exception) {
                    null
                }
            }

        val results = ArrayList<SymbolEntry>()
        for (i in 0 until limit) {
            val line = lines[i]
            if (line.isBlank()) continue

            if (customRegex != null) {
                val match = customRegex.find(line)
                if (match != null) {
                    val captured = match.groupValues.drop(1).firstOrNull { it.isNotBlank() }
                        ?: match.value.trim()
                    if (captured.isNotBlank()) {
                        results.add(SymbolEntry(i, captured.take(100), "symbol"))
                        continue
                    }
                }
            }

            extractFallbackSymbol(i, line)?.let { results.add(it) }
        }
        return results
    }

    private fun extractFallbackSymbol(lineIndex: Int, line: String): SymbolEntry? {
        HEADING_REGEX.find(line)?.let { m ->
            return SymbolEntry(lineIndex, m.groupValues[1].trim().take(100), "heading")
        }
        CLASS_REGEX.find(line)?.let { m ->
            return SymbolEntry(lineIndex, m.groupValues[1].take(100), "class")
        }
        FUN_REGEX.find(line)?.let { m ->
            return SymbolEntry(lineIndex, m.groupValues[1].take(100), "fun")
        }
        DEF_REGEX.find(line)?.let { m ->
            return SymbolEntry(lineIndex, m.groupValues[1].take(100), "def")
        }
        JS_FUNCTION_REGEX.find(line)?.let { m ->
            return SymbolEntry(lineIndex, m.groupValues[1].take(100), "function")
        }
        return null
    }
}
