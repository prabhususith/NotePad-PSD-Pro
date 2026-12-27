package com.psdtechnologies.notepadpsd.ui

import android.content.Context
import android.text.Editable
import android.text.Spannable
import android.text.SpannableStringBuilder
import android.text.TextWatcher
import android.text.style.BackgroundColorSpan
import android.text.style.ForegroundColorSpan
import android.view.KeyEvent
import android.view.LayoutInflater
import android.view.View
import android.view.ViewGroup
import android.view.inputmethod.InputMethodManager
import android.widget.EditText
import android.widget.TextView
import androidx.recyclerview.widget.RecyclerView
import com.psdtechnologies.notepadpsd.R
import com.psdtechnologies.notepadpsd.core.ChunkedFileBuffer
import com.psdtechnologies.notepadpsd.core.EditorTheme
import com.psdtechnologies.notepadpsd.core.LanguageDefinition
import com.psdtechnologies.notepadpsd.core.SearchMatch
import com.psdtechnologies.notepadpsd.core.SnippetExpansion
import com.psdtechnologies.notepadpsd.core.ThemeAndSyntaxRepository

/**
 * Virtualized line-by-line RecyclerView adapter backed by [ChunkedFileBuffer].
 * Renders 100MB+ files without OOM on Redmi Note 4 (2GB-4GB RAM, minSdk 23),
 * applies syntax highlighting via [SpannableStringBuilder], and supports
 * inline line editing in [BufferMode.IN_MEMORY].
 */
class VirtualizedEditorAdapter(
    private var buffer: ChunkedFileBuffer,
    private val onCursorChanged: (lineIndex: Int, column: Int) -> Unit,
    private val onContentModified: (lineIndex: Int) -> Unit,
    private val onRequestFocusLine: (lineIndex: Int, column: Int) -> Unit
) : RecyclerView.Adapter<VirtualizedEditorAdapter.LineViewHolder>() {

    companion object {
        private const val MAX_HIGHLIGHT_LINE_LENGTH = 2000

        private val VOID_HTML_TAGS = hashSetOf(
            "area", "base", "br", "col", "embed", "hr", "img", "input",
            "link", "meta", "param", "source", "track", "wbr"
        )

        private val MARKUP_LANGUAGE_IDS = hashSetOf(
            "html", "xml", "xaml", "svg", "vue", "svelte", "astro",
            "jsx", "tsx", "php", "razor", "ejs", "handlebars", "twig"
        )

        private val TAG_NAME_REGEX = Regex("^[A-Za-z_][\\w:.-]*$")

        fun tryGetHtmlAutoCloseTag(languageId: String?, textBeforeCaret: String): String? {
            if (languageId.isNullOrBlank() || languageId.lowercase() !in MARKUP_LANGUAGE_IDS) {
                return null
            }
            if (!textBeforeCaret.endsWith(">")) return null
            if (textBeforeCaret.endsWith("/>") ||
                textBeforeCaret.endsWith("-->") ||
                textBeforeCaret.endsWith("?>")
            ) {
                return null
            }
            val lt = textBeforeCaret.lastIndexOf('<')
            if (lt < 0) return null
            val inside = textBeforeCaret.substring(lt + 1, textBeforeCaret.length - 1).trim()
            if (inside.isEmpty() || inside.startsWith("/") || inside.startsWith("!") || inside.startsWith("?")) {
                return null
            }
            val spaceIdx = inside.indexOfFirst { it == ' ' || it == '\t' || it == '\r' || it == '\n' }
            val tagName = if (spaceIdx > 0) inside.substring(0, spaceIdx) else inside
            if (!TAG_NAME_REGEX.matches(tagName)) return null
            if (tagName.lowercase() in VOID_HTML_TAGS) return null
            return "</$tagName>"
        }
    }

    private var theme: EditorTheme? = null
    private var language: LanguageDefinition? = null
    private var keywordSet: Set<String> = emptySet()
    private var typeKeywordSet: Set<String> = emptySet()

    // Cached ARGB colors
    private var colorBackground: Int = 0xFF1E1E1E.toInt()
    private var colorForeground: Int = 0xFFD4D4D4.toInt()
    private var colorGutterBg: Int = 0xFF252526.toInt()
    private var colorGutterFg: Int = 0xFF858585.toInt()
    private var colorBorder: Int = 0xFF333333.toInt()
    private var colorKeyword: Int = 0xFF569CD6.toInt()
    private var colorType: Int = 0xFF4EC9B0.toInt()
    private var colorString: Int = 0xFFCE9178.toInt()
    private var colorNumber: Int = 0xFFB5CEA8.toInt()
    private var colorComment: Int = 0xFF6A9955.toInt()
    private var colorSearchBg: Int = 0x55FFEB3B
    private var colorCurrentMatchBg: Int = 0xAAFF9800.toInt()

    private var activeMatchesByLine: Map<Int, List<SearchMatch>> = emptyMap()
    private var currentMatch: SearchMatch? = null

    var activeLineIndex: Int = 0
        private set
    var activeColumn: Int = 0
        private set

    private var pendingFocusLine: Int = -1
    private var pendingFocusCol: Int = 0

    private val numberRegex = Regex("\\b\\d+(?:\\.\\d+)?\\b")
    private val wordRegex = Regex("\\b[A-Za-z_][A-Za-z0-9_]*\\b")
    private val stringRegex = Regex("\"(?:\\\\.|[^\"\\\\])*\"|'(?:\\\\.|[^'\\\\])*'")

    fun setBuffer(newBuffer: ChunkedFileBuffer) {
        this.buffer = newBuffer
        activeLineIndex = 0
        activeColumn = 0
        notifyDataSetChanged()
    }

    fun setTheme(newTheme: EditorTheme?) {
        this.theme = newTheme
        if (newTheme != null) {
            colorBackground = ThemeAndSyntaxRepository.parseColorInt(newTheme.ui.windowBackground, colorBackground)
            colorForeground = ThemeAndSyntaxRepository.parseColorInt(newTheme.ui.foreground, colorForeground)
            colorGutterBg = ThemeAndSyntaxRepository.parseColorInt(newTheme.ui.gutterBackground, colorGutterBg)
            colorGutterFg = ThemeAndSyntaxRepository.parseColorInt(newTheme.ui.gutterForeground, colorGutterFg)
            colorBorder = ThemeAndSyntaxRepository.parseColorInt(newTheme.ui.border, colorBorder)
            colorKeyword = ThemeAndSyntaxRepository.parseColorInt(newTheme.tokens.keyword, colorKeyword)
            colorType = ThemeAndSyntaxRepository.parseColorInt(newTheme.tokens.type, colorType)
            colorString = ThemeAndSyntaxRepository.parseColorInt(newTheme.tokens.string, colorString)
            colorNumber = ThemeAndSyntaxRepository.parseColorInt(newTheme.tokens.number, colorNumber)
            colorComment = ThemeAndSyntaxRepository.parseColorInt(newTheme.tokens.comment, colorComment)
        }
        notifyDataSetChanged()
    }

    fun setLanguage(newLanguage: LanguageDefinition?) {
        this.language = newLanguage
        keywordSet = newLanguage?.keywords?.toHashSet() ?: emptySet()
        typeKeywordSet = newLanguage?.typeKeywords?.toHashSet() ?: emptySet()
        notifyDataSetChanged()
    }

    fun setSearchHighlights(matches: List<SearchMatch>, current: SearchMatch?) {
        activeMatchesByLine = matches.groupBy { it.lineIndex }
        currentMatch = current
        notifyDataSetChanged()
    }

    fun clearSearchHighlights() {
        if (activeMatchesByLine.isEmpty() && currentMatch == null) return
        activeMatchesByLine = emptyMap()
        currentMatch = null
        notifyDataSetChanged()
    }

    fun requestFocusAt(lineIndex: Int, column: Int) {
        pendingFocusLine = lineIndex
        pendingFocusCol = column
        notifyItemChanged(lineIndex)
    }

    fun insertSymbolAtActiveCursor(symbol: String) {
        if (buffer.isReadOnly || buffer.lineCount == 0) return
        val lineIdx = activeLineIndex.coerceIn(0, buffer.lineCount - 1)
        val line = buffer.getLine(lineIdx)
        val col = activeColumn.coerceIn(0, line.length)
        val beforeCaret = line.substring(0, col) + symbol
        val closingTag = if (symbol == ">") tryGetHtmlAutoCloseTag(language?.id, beforeCaret) else null
        val updated = buildString {
            append(beforeCaret)
            if (closingTag != null) append(closingTag)
            append(line, col, line.length)
        }
        buffer.setLine(lineIdx, updated)
        activeColumn = col + symbol.length
        pendingFocusLine = lineIdx
        pendingFocusCol = activeColumn
        notifyItemChanged(lineIdx)
        onContentModified(lineIdx)
        onCursorChanged(lineIdx, activeColumn)
    }

    fun insertSnippetAtActiveCursor(expansion: SnippetExpansion) {
        if (buffer.isReadOnly || buffer.lineCount == 0) return
        val lineIdx = activeLineIndex.coerceIn(0, buffer.lineCount - 1)
        val line = buffer.getLine(lineIdx)
        val col = activeColumn.coerceIn(0, line.length)
        val before = line.substring(0, col)
        val after = line.substring(col)

        val snippetLines = expansion.expandedText.replace("\r\n", "\n").split('\n')
        if (snippetLines.size == 1) {
            val updated = before + snippetLines[0] + after
            buffer.setLine(lineIdx, updated)
            activeColumn = col + expansion.caretOffset
            pendingFocusLine = lineIdx
            pendingFocusCol = activeColumn
            notifyItemChanged(lineIdx)
            onContentModified(lineIdx)
            onCursorChanged(lineIdx, activeColumn)
            return
        }

        buffer.setLine(lineIdx, before + snippetLines[0])
        for (i in 1 until snippetLines.lastIndex) {
            buffer.insertLine(lineIdx + i, snippetLines[i])
        }
        buffer.insertLine(lineIdx + snippetLines.lastIndex, snippetLines.last() + after)

        // Map caretOffset back to (targetLine, targetCol)
        var remaining = expansion.caretOffset
        var targetLine = lineIdx
        var targetCol = col
        for (i in snippetLines.indices) {
            val segLen = snippetLines[i].length
            if (remaining <= segLen) {
                targetLine = lineIdx + i
                targetCol = if (i == 0) col + remaining else remaining
                break
            }
            remaining -= (segLen + 1) // +1 for '\n'
            if (i == snippetLines.lastIndex) {
                targetLine = lineIdx + i
                targetCol = snippetLines[i].length
            }
        }

        activeLineIndex = targetLine
        activeColumn = targetCol
        notifyDataSetChanged()
        onContentModified(lineIdx)
        onRequestFocusLine(targetLine, targetCol)
    }

    override fun getItemCount(): Int = buffer.lineCount

    override fun onCreateViewHolder(parent: ViewGroup, viewType: Int): LineViewHolder {
        val view = LayoutInflater.from(parent.context)
            .inflate(R.layout.item_editor_line, parent, false)
        return LineViewHolder(view)
    }

    override fun onBindViewHolder(holder: LineViewHolder, position: Int) {
        holder.bind(position)
    }

    inner class LineViewHolder(itemView: View) : RecyclerView.ViewHolder(itemView) {
        private val rowRoot: View = itemView.findViewById(R.id.lineRowRoot)
        private val tvLineNumber: TextView = itemView.findViewById(R.id.tvLineNumber)
        private val gutterDivider: View = itemView.findViewById(R.id.gutterDivider)
        private val etLineContent: EditText = itemView.findViewById(R.id.etLineContent)

        private var boundLineIndex: Int = -1
        private var isBinding: Boolean = false
        private var lastInsertedGtCol: Int = -1

        private val watcher = object : TextWatcher {
            override fun beforeTextChanged(s: CharSequence?, start: Int, count: Int, after: Int) {}
            override fun onTextChanged(s: CharSequence?, start: Int, before: Int, count: Int) {
                lastInsertedGtCol = if (!isBinding && !buffer.isReadOnly && before == 0 && count == 1 &&
                    s != null && start in s.indices && s[start] == '>'
                ) {
                    start + 1
                } else {
                    -1
                }
            }

            override fun afterTextChanged(s: Editable?) {
                if (isBinding || buffer.isReadOnly || s == null) return
                val pos = boundLineIndex
                if (pos !in 0 until buffer.lineCount) return

                val gtCol = lastInsertedGtCol
                lastInsertedGtCol = -1
                if (gtCol in 1..s.length) {
                    val closingTag = tryGetHtmlAutoCloseTag(language?.id, s.substring(0, gtCol))
                    if (closingTag != null) {
                        isBinding = true
                        s.insert(gtCol, closingTag)
                        etLineContent.setSelection(gtCol)
                        buffer.setLine(pos, s.toString())
                        applySyntaxSpans(s, pos)
                        isBinding = false
                        activeLineIndex = pos
                        activeColumn = gtCol
                        onContentModified(pos)
                        onCursorChanged(pos, gtCol)
                        return
                    }
                }

                val textStr = s.toString()
                val newlineIdx = textStr.indexOf('\n')
                if (newlineIdx >= 0) {
                    val before = textStr.substring(0, newlineIdx)
                    val after = textStr.substring(newlineIdx + 1).replace("\n", "")
                    isBinding = true
                    buffer.setLine(pos, before)
                    buffer.insertLine(pos + 1, after)
                    s.replace(0, s.length, before)
                    applySyntaxSpans(s, pos)
                    isBinding = false

                    notifyItemInserted(pos + 1)
                    notifyItemRangeChanged(pos + 1, (buffer.lineCount - pos - 1).coerceAtLeast(1))
                    onContentModified(pos)
                    onRequestFocusLine(pos + 1, 0)
                    return
                }

                buffer.setLine(pos, textStr)
                isBinding = true
                applySyntaxSpans(s, pos)
                isBinding = false
                activeLineIndex = pos
                activeColumn = etLineContent.selectionStart.coerceAtLeast(0)
                onContentModified(pos)
                onCursorChanged(pos, activeColumn)
            }
        }

        init {
            etLineContent.addTextChangedListener(watcher)

            etLineContent.setOnFocusChangeListener { _, hasFocus ->
                if (hasFocus && boundLineIndex in 0 until buffer.lineCount) {
                    activeLineIndex = boundLineIndex
                    activeColumn = etLineContent.selectionStart.coerceAtLeast(0)
                    onCursorChanged(activeLineIndex, activeColumn)
                    if (!buffer.isReadOnly) {
                        showSoftKeyboard(etLineContent)
                    }
                }
            }

            etLineContent.setOnClickListener {
                if (boundLineIndex in 0 until buffer.lineCount) {
                    activeLineIndex = boundLineIndex
                    activeColumn = etLineContent.selectionStart.coerceAtLeast(0)
                    onCursorChanged(activeLineIndex, activeColumn)
                    if (!buffer.isReadOnly) {
                        etLineContent.requestFocus()
                        showSoftKeyboard(etLineContent)
                    }
                }
            }

            rowRoot.setOnClickListener {
                if (!buffer.isReadOnly && boundLineIndex in 0 until buffer.lineCount) {
                    val endCol = etLineContent.text?.length ?: 0
                    etLineContent.requestFocus()
                    etLineContent.setSelection(endCol)
                    activeLineIndex = boundLineIndex
                    activeColumn = endCol
                    onCursorChanged(boundLineIndex, endCol)
                    showSoftKeyboard(etLineContent)
                }
            }

            etLineContent.setOnKeyListener { _, keyCode, event ->
                if (buffer.isReadOnly || event.action != KeyEvent.ACTION_DOWN) return@setOnKeyListener false
                val pos = boundLineIndex
                if (pos !in 0 until buffer.lineCount) return@setOnKeyListener false

                if (keyCode == KeyEvent.KEYCODE_DEL &&
                    etLineContent.selectionStart == 0 &&
                    etLineContent.selectionEnd == 0 &&
                    pos > 0
                ) {
                    val prevLine = buffer.getLine(pos - 1)
                    val currLine = buffer.getLine(pos)
                    val mergeCol = prevLine.length
                    buffer.setLine(pos - 1, prevLine + currLine)
                    buffer.removeLine(pos)
                    notifyItemRemoved(pos)
                    notifyItemChanged(pos - 1)
                    notifyItemRangeChanged(pos, (buffer.lineCount - pos).coerceAtLeast(0))
                    onContentModified(pos - 1)
                    onRequestFocusLine(pos - 1, mergeCol)
                    return@setOnKeyListener true
                }
                false
            }
        }

        fun bind(position: Int) {
            isBinding = true
            boundLineIndex = position

            rowRoot.setBackgroundColor(colorBackground)
            tvLineNumber.setBackgroundColor(colorGutterBg)
            tvLineNumber.setTextColor(colorGutterFg)
            gutterDivider.setBackgroundColor(colorBorder)
            etLineContent.setTextColor(colorForeground)

            tvLineNumber.text = (position + 1).toString()

            val readOnly = buffer.isReadOnly
            etLineContent.isFocusable = !readOnly
            etLineContent.isFocusableInTouchMode = !readOnly
            etLineContent.isCursorVisible = !readOnly
            etLineContent.setTextIsSelectable(readOnly)

            val lineText = buffer.getLine(position)
            val ssb = SpannableStringBuilder(lineText)
            applySyntaxSpans(ssb, position)
            etLineContent.setText(ssb, TextView.BufferType.SPANNABLE)

            if (!readOnly && pendingFocusLine == position) {
                pendingFocusLine = -1
                val safeCol = pendingFocusCol.coerceIn(0, lineText.length)
                etLineContent.requestFocus()
                etLineContent.setSelection(safeCol)
                activeLineIndex = position
                activeColumn = safeCol
                onCursorChanged(position, safeCol)
                showSoftKeyboard(etLineContent)
            }

            isBinding = false
        }

        private fun showSoftKeyboard(target: EditText) {
            target.post {
                val imm = target.context.getSystemService(Context.INPUT_METHOD_SERVICE) as? InputMethodManager
                imm?.showSoftInput(target, InputMethodManager.SHOW_IMPLICIT)
            }
        }
    }

    private fun applySyntaxSpans(editable: Editable, lineIndex: Int) {
        val oldFg = editable.getSpans(0, editable.length, ForegroundColorSpan::class.java)
        for (span in oldFg) editable.removeSpan(span)
        val oldBg = editable.getSpans(0, editable.length, BackgroundColorSpan::class.java)
        for (span in oldBg) editable.removeSpan(span)

        val text = editable.toString()
        if (text.isNotEmpty() && text.length <= MAX_HIGHLIGHT_LINE_LENGTH) {
            if (keywordSet.isNotEmpty() || typeKeywordSet.isNotEmpty()) {
                for (m in wordRegex.findAll(text)) {
                    val word = m.value
                    val color = when {
                        word in keywordSet -> colorKeyword
                        word in typeKeywordSet -> colorType
                        else -> null
                    }
                    if (color != null) {
                        editable.setSpan(
                            ForegroundColorSpan(color),
                            m.range.first,
                            m.range.last + 1,
                            Spannable.SPAN_EXCLUSIVE_EXCLUSIVE
                        )
                    }
                }
            }

            for (m in numberRegex.findAll(text)) {
                editable.setSpan(
                    ForegroundColorSpan(colorNumber),
                    m.range.first,
                    m.range.last + 1,
                    Spannable.SPAN_EXCLUSIVE_EXCLUSIVE
                )
            }

            for (m in stringRegex.findAll(text)) {
                editable.setSpan(
                    ForegroundColorSpan(colorString),
                    m.range.first,
                    m.range.last + 1,
                    Spannable.SPAN_EXCLUSIVE_EXCLUSIVE
                )
            }

            val lineComment = language?.lineComment
            if (!lineComment.isNullOrEmpty()) {
                val commentIdx = text.indexOf(lineComment)
                if (commentIdx >= 0) {
                    editable.setSpan(
                        ForegroundColorSpan(colorComment),
                        commentIdx,
                        text.length,
                        Spannable.SPAN_EXCLUSIVE_EXCLUSIVE
                    )
                }
            }
        }

        val lineMatches = activeMatchesByLine[lineIndex]
        if (!lineMatches.isNullOrEmpty()) {
            for (match in lineMatches) {
                val start = match.startColumn.coerceIn(0, text.length)
                val end = match.endColumn.coerceIn(start, text.length)
                if (end > start) {
                    val isCurrent = currentMatch != null &&
                        currentMatch?.lineIndex == match.lineIndex &&
                        currentMatch?.startColumn == match.startColumn
                    val bgColor = if (isCurrent) colorCurrentMatchBg else colorSearchBg
                    editable.setSpan(
                        BackgroundColorSpan(bgColor),
                        start,
                        end,
                        Spannable.SPAN_EXCLUSIVE_EXCLUSIVE
                    )
                }
            }
        }
    }
}
