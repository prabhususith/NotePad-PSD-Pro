package com.psdtechnologies.notepadpsd.ui

import android.content.ClipData
import android.content.ClipboardManager
import android.content.Context
import android.graphics.Color
import android.graphics.Typeface
import android.text.Editable
import android.text.InputType
import android.text.TextWatcher
import android.view.View
import android.widget.AdapterView
import android.widget.ArrayAdapter
import android.widget.EditText
import android.widget.LinearLayout
import android.widget.ListView
import android.widget.ScrollView
import android.widget.Spinner
import android.widget.TextView
import android.widget.Toast
import com.google.android.material.button.MaterialButton
import com.google.android.material.dialog.MaterialAlertDialogBuilder
import com.psdtechnologies.notepadpsd.core.BuiltInPluginEntry
import com.psdtechnologies.notepadpsd.core.BuiltInPluginsCatalog
import com.psdtechnologies.notepadpsd.core.ChunkedFileBuffer
import com.psdtechnologies.notepadpsd.core.DataConverterAndAnalytics
import com.psdtechnologies.notepadpsd.core.EditorTheme
import com.psdtechnologies.notepadpsd.core.MacroStep
import com.psdtechnologies.notepadpsd.core.MobileMacroEngine
import com.psdtechnologies.notepadpsd.core.ThemeTokenColors
import com.psdtechnologies.notepadpsd.core.ThemeUiColors
import org.json.JSONObject
import java.util.Locale

data class PaletteAction(
    val id: String,
    val title: String,
    val category: String,
    val onExecute: () -> Unit
)

/**
 * Searchable fuzzy Command Palette dialog for all editor actions.
 */
object CommandPaletteDialog {

    fun show(context: Context, actions: List<PaletteAction>) {
        val density = context.resources.displayMetrics.density
        val pad = (14 * density).toInt()

        val root = LinearLayout(context).apply {
            orientation = LinearLayout.VERTICAL
            setPadding(pad, pad, pad, pad / 2)
        }

        val etSearch = EditText(context).apply {
            hint = "Type a command (e.g. json, theme, plugin, macro)..."
            inputType = InputType.TYPE_CLASS_TEXT
            setSingleLine(true)
        }
        root.addView(etSearch)

        val listView = ListView(context).apply {
            layoutParams = LinearLayout.LayoutParams(
                LinearLayout.LayoutParams.MATCH_PARENT,
                (340 * density).toInt()
            ).apply {
                topMargin = (8 * density).toInt()
            }
        }
        root.addView(listView)

        var filtered: List<PaletteAction> = actions
        val adapter = ArrayAdapter<String>(
            context,
            android.R.layout.simple_list_item_1,
            filtered.map { "${it.title}  [${it.category}]" }.toMutableList()
        )
        listView.adapter = adapter

        fun refresh(query: String) {
            val q = query.trim().lowercase(Locale.US)
            filtered = if (q.isEmpty()) {
                actions
            } else {
                actions.mapNotNull { action ->
                    val score = fuzzyScore(q, "${action.title} ${action.category}".lowercase(Locale.US))
                    if (score > 0) action to score else null
                }.sortedByDescending { it.second }.map { it.first }
            }
            adapter.clear()
            adapter.addAll(filtered.map { "${it.title}  [${it.category}]" })
            adapter.notifyDataSetChanged()
        }

        etSearch.addTextChangedListener(object : TextWatcher {
            override fun beforeTextChanged(s: CharSequence?, start: Int, count: Int, after: Int) {}
            override fun onTextChanged(s: CharSequence?, start: Int, before: Int, count: Int) {}
            override fun afterTextChanged(s: Editable?) {
                refresh(s?.toString().orEmpty())
            }
        })

        val dialog = MaterialAlertDialogBuilder(context)
            .setTitle("Command Palette")
            .setView(root)
            .setNegativeButton("Close", null)
            .create()

        listView.setOnItemClickListener { _, _, position, _ ->
            val picked = filtered.getOrNull(position) ?: return@setOnItemClickListener
            dialog.dismiss()
            picked.onExecute()
        }

        dialog.show()
    }

    private fun fuzzyScore(query: String, target: String): Int {
        if (target.contains(query)) {
            return if (target.startsWith(query)) 200 else 100
        }
        var qi = 0
        var consecutive = 0
        var score = 0
        for (c in target) {
            if (qi < query.length && c == query[qi]) {
                qi++
                consecutive++
                score += 5 + consecutive * 2
            } else {
                consecutive = 0
            }
        }
        return if (qi == query.length) score else 0
    }
}

/**
 * Searchable Plugin Manager dialog backed by [BuiltInPluginsCatalog.getAll].
 */
object PluginManagerDialog {

    fun show(
        context: Context,
        bufferProvider: () -> ChunkedFileBuffer,
        onApplyText: (newText: String, notification: String) -> Unit
    ) {
        val allPlugins = BuiltInPluginsCatalog.getAll()
        val categories = listOf("All Categories") + allPlugins.map { it.category }.distinct()

        val density = context.resources.displayMetrics.density
        val pad = (14 * density).toInt()

        val root = LinearLayout(context).apply {
            orientation = LinearLayout.VERTICAL
            setPadding(pad, pad, pad, pad / 2)
        }

        val etSearch = EditText(context).apply {
            hint = "Search 100 built-in plugins..."
            inputType = InputType.TYPE_CLASS_TEXT
            setSingleLine(true)
        }
        root.addView(etSearch)

        val spCategory = Spinner(context).apply {
            layoutParams = LinearLayout.LayoutParams(
                LinearLayout.LayoutParams.MATCH_PARENT,
                LinearLayout.LayoutParams.WRAP_CONTENT
            ).apply {
                topMargin = (6 * density).toInt()
            }
        }
        spCategory.adapter = ArrayAdapter(
            context,
            android.R.layout.simple_spinner_dropdown_item,
            categories
        )
        root.addView(spCategory)

        val tvCount = TextView(context).apply {
            textSize = 12f
            setPadding(0, (6 * density).toInt(), 0, (4 * density).toInt())
        }
        root.addView(tvCount)

        val listView = ListView(context).apply {
            layoutParams = LinearLayout.LayoutParams(
                LinearLayout.LayoutParams.MATCH_PARENT,
                (320 * density).toInt()
            )
        }
        root.addView(listView)

        var filtered: List<BuiltInPluginEntry> = allPlugins
        val adapter = ArrayAdapter<String>(
            context,
            android.R.layout.simple_list_item_1,
            mutableListOf()
        )
        listView.adapter = adapter

        fun applyFilter() {
            val q = etSearch.text?.toString().orEmpty().trim().lowercase(Locale.US)
            val catIdx = spCategory.selectedItemPosition
            val selectedCat = categories.getOrNull(catIdx) ?: "All Categories"
            filtered = allPlugins.filter { entry ->
                val catOk = selectedCat == "All Categories" || entry.category == selectedCat
                val qOk = q.isEmpty() ||
                    entry.name.lowercase(Locale.US).contains(q) ||
                    entry.description.lowercase(Locale.US).contains(q) ||
                    entry.category.lowercase(Locale.US).contains(q)
                catOk && qOk
            }
            tvCount.text = "${filtered.size} plugin(s) shown"
            adapter.clear()
            adapter.addAll(filtered.map { "#${it.index} ${it.name} (${it.category}) - ${it.description}" })
            adapter.notifyDataSetChanged()
        }

        etSearch.addTextChangedListener(object : TextWatcher {
            override fun beforeTextChanged(s: CharSequence?, start: Int, count: Int, after: Int) {}
            override fun onTextChanged(s: CharSequence?, start: Int, before: Int, count: Int) {}
            override fun afterTextChanged(s: Editable?) { applyFilter() }
        })

        spCategory.onItemSelectedListener = object : AdapterView.OnItemSelectedListener {
            override fun onItemSelected(parent: AdapterView<*>?, view: View?, position: Int, id: Long) {
                applyFilter()
            }
            override fun onNothingSelected(parent: AdapterView<*>?) {}
        }

        applyFilter()

        val dialog = MaterialAlertDialogBuilder(context)
            .setTitle("Plugin Manager (100 Plugins)")
            .setView(root)
            .setNegativeButton("Close", null)
            .create()

        listView.setOnItemClickListener { _, _, position, _ ->
            val plugin = filtered.getOrNull(position) ?: return@setOnItemClickListener
            val buffer = bufferProvider()
            val inputText = buffer.getAllText()
            val (newText, message) = try {
                plugin.execute(inputText)
            } catch (ex: Exception) {
                null to "Plugin error: ${ex.message}"
            }

            if (newText != null) {
                if (buffer.isReadOnly) {
                    Toast.makeText(context, "Read-only buffer: cannot modify text", Toast.LENGTH_SHORT).show()
                } else {
                    onApplyText(newText, message ?: "Executed: ${plugin.name}")
                    dialog.dismiss()
                }
            } else {
                val msg = message ?: "Executed: ${plugin.name}"
                if (msg.length > 80 || msg.contains('\n')) {
                    MaterialAlertDialogBuilder(context)
                        .setTitle(plugin.name)
                        .setMessage(msg)
                        .setPositiveButton("OK", null)
                        .show()
                } else {
                    Toast.makeText(context, msg, Toast.LENGTH_LONG).show()
                }
            }
        }

        dialog.show()
    }
}

/**
 * Custom Theme Studio dialog for editing core UI and syntax hex colors,
 * applying live, and exporting theme JSON.
 */
object CustomThemeStudioDialog {

    fun show(
        context: Context,
        currentTheme: EditorTheme?,
        onApplyTheme: (EditorTheme) -> Unit,
        onExportJson: (themeName: String, jsonText: String) -> Unit
    ) {
        val density = context.resources.displayMetrics.density
        val pad = (14 * density).toInt()

        val scroll = ScrollView(context)
        val root = LinearLayout(context).apply {
            orientation = LinearLayout.VERTICAL
            setPadding(pad, pad, pad, pad / 2)
        }
        scroll.addView(root)

        fun addField(label: String, initialValue: String): EditText {
            val tv = TextView(context).apply {
                text = label
                textSize = 12f
                setPadding(0, (8 * density).toInt(), 0, (2 * density).toInt())
            }
            val et = EditText(context).apply {
                setText(initialValue)
                setSingleLine(true)
                typeface = Typeface.MONOSPACE
            }
            root.addView(tv)
            root.addView(et)
            return et
        }

        val etName = addField("Theme Name", currentTheme?.name ?: "My Custom Theme")
        val etWindowBg = addField("windowBackground (hex)", currentTheme?.ui?.windowBackground ?: "#1E1E1E")
        val etForeground = addField("foreground (hex)", currentTheme?.ui?.foreground ?: "#D4D4D4")
        val etAccent = addField("accent (hex)", currentTheme?.ui?.accent ?: "#569CD6")
        val etKeyword = addField("keyword (hex)", currentTheme?.tokens?.keyword ?: "#569CD6")
        val etString = addField("string (hex)", currentTheme?.tokens?.string ?: "#CE9178")
        val etComment = addField("comment (hex)", currentTheme?.tokens?.comment ?: "#6A9955")

        fun normalizeHex(raw: String, fallback: String): String {
            val trimmed = raw.trim()
            val candidate = if (trimmed.startsWith("#")) trimmed else "#$trimmed"
            return try {
                Color.parseColor(candidate)
                candidate.uppercase(Locale.US)
            } catch (_: Exception) {
                fallback
            }
        }

        fun buildTheme(): EditorTheme {
            val name = etName.text?.toString()?.trim().orEmpty().ifEmpty { "Custom Studio Theme" }
            val windowBg = normalizeHex(etWindowBg.text?.toString().orEmpty(), "#1E1E1E")
            val fg = normalizeHex(etForeground.text?.toString().orEmpty(), "#D4D4D4")
            val accent = normalizeHex(etAccent.text?.toString().orEmpty(), "#569CD6")
            val kw = normalizeHex(etKeyword.text?.toString().orEmpty(), "#569CD6")
            val str = normalizeHex(etString.text?.toString().orEmpty(), "#CE9178")
            val cmt = normalizeHex(etComment.text?.toString().orEmpty(), "#6A9955")

            val baseUi = currentTheme?.ui
            val baseTokens = currentTheme?.tokens
            val idSlug = name.lowercase(Locale.US).replace(Regex("[^a-z0-9]+"), "-").trim('-').ifEmpty { "custom" }

            return EditorTheme(
                id = "custom-$idSlug",
                name = name,
                category = "Custom Studio",
                isDark = isColorDark(windowBg),
                author = "NotePad PSD User",
                fontFamily = currentTheme?.fontFamily ?: "monospace",
                fontSize = currentTheme?.fontSize ?: 14,
                ui = ThemeUiColors(
                    windowBackground = windowBg,
                    panelBackground = baseUi?.panelBackground ?: "#252526",
                    tabActiveBackground = windowBg,
                    tabInactiveBackground = baseUi?.tabInactiveBackground ?: "#2D2D2D",
                    statusBarBackground = accent,
                    foreground = fg,
                    mutedForeground = baseUi?.mutedForeground ?: "#9E9E9E",
                    accent = accent,
                    border = baseUi?.border ?: "#333333",
                    gutterBackground = baseUi?.gutterBackground ?: "#252526",
                    gutterForeground = baseUi?.gutterForeground ?: "#858585",
                    activeLineBackground = baseUi?.activeLineBackground ?: "#2A2D2E",
                    selectionBackground = baseUi?.selectionBackground ?: "#264F78",
                    caret = accent,
                    whitespace = baseUi?.whitespace ?: "#404040",
                    braceMatch = accent
                ),
                tokens = ThemeTokenColors(
                    keyword = kw,
                    controlKeyword = baseTokens?.controlKeyword ?: kw,
                    type = baseTokens?.type ?: "#4EC9B0",
                    string = str,
                    number = baseTokens?.number ?: "#B5CEA8",
                    comment = cmt,
                    operator = baseTokens?.operator ?: fg,
                    function = baseTokens?.function ?: "#DCDCAA",
                    variable = baseTokens?.variable ?: fg,
                    constant = baseTokens?.constant ?: "#4FC1FF",
                    tag = baseTokens?.tag ?: kw,
                    attribute = baseTokens?.attribute ?: "#9CDCFE",
                    regex = baseTokens?.regex ?: "#D16969",
                    error = baseTokens?.error ?: "#F44747"
                )
            )
        }

        fun themeToJson(theme: EditorTheme): String {
            val uiJson = JSONObject().apply {
                put("windowBackground", theme.ui.windowBackground)
                put("panelBackground", theme.ui.panelBackground)
                put("tabActiveBackground", theme.ui.tabActiveBackground)
                put("tabInactiveBackground", theme.ui.tabInactiveBackground)
                put("statusBarBackground", theme.ui.statusBarBackground)
                put("foreground", theme.ui.foreground)
                put("mutedForeground", theme.ui.mutedForeground)
                put("accent", theme.ui.accent)
                put("border", theme.ui.border)
                put("gutterBackground", theme.ui.gutterBackground)
                put("gutterForeground", theme.ui.gutterForeground)
                put("activeLineBackground", theme.ui.activeLineBackground)
                put("selectionBackground", theme.ui.selectionBackground)
                put("caret", theme.ui.caret)
                put("whitespace", theme.ui.whitespace)
                put("braceMatch", theme.ui.braceMatch)
            }
            val tokJson = JSONObject().apply {
                put("keyword", theme.tokens.keyword)
                put("controlKeyword", theme.tokens.controlKeyword)
                put("type", theme.tokens.type)
                put("string", theme.tokens.string)
                put("number", theme.tokens.number)
                put("comment", theme.tokens.comment)
                put("operator", theme.tokens.operator)
                put("function", theme.tokens.function)
                put("variable", theme.tokens.variable)
                put("constant", theme.tokens.constant)
                put("tag", theme.tokens.tag)
                put("attribute", theme.tokens.attribute)
                put("regex", theme.tokens.regex)
                put("error", theme.tokens.error)
            }
            return JSONObject().apply {
                put("id", theme.id)
                put("name", theme.name)
                put("category", theme.category)
                put("isDark", theme.isDark)
                put("author", theme.author)
                put("fontFamily", theme.fontFamily)
                put("fontSize", theme.fontSize)
                put("ui", uiJson)
                put("tokens", tokJson)
            }.toString(2)
        }

        MaterialAlertDialogBuilder(context)
            .setTitle("Custom Theme Studio")
            .setView(scroll)
            .setPositiveButton("Apply") { _, _ ->
                val theme = buildTheme()
                onApplyTheme(theme)
                Toast.makeText(context, "Applied theme: ${theme.name}", Toast.LENGTH_SHORT).show()
            }
            .setNeutralButton("Export JSON") { _, _ ->
                val theme = buildTheme()
                val json = themeToJson(theme)
                val cm = context.getSystemService(Context.CLIPBOARD_SERVICE) as? ClipboardManager
                cm?.setPrimaryClip(ClipData.newPlainText("${theme.name}.json", json))
                onExportJson(theme.name, json)
            }
            .setNegativeButton("Cancel", null)
            .show()
    }

    private fun isColorDark(hex: String): Boolean {
        return try {
            val c = Color.parseColor(hex)
            val luminance = (0.299 * Color.red(c) + 0.587 * Color.green(c) + 0.114 * Color.blue(c)) / 255.0
            luminance < 0.5
        } catch (_: Exception) {
            true
        }
    }
}

/**
 * 2-mode dialog for Data Converter (JSON/XML/YAML + XPath) and Document Analytics.
 */
object DataConverterAnalyticsDialog {

    fun show(
        context: Context,
        bufferProvider: () -> ChunkedFileBuffer,
        onApplyText: (newText: String, label: String) -> Unit
    ) {
        val density = context.resources.displayMetrics.density
        val pad = (14 * density).toInt()

        val scroll = ScrollView(context)
        val root = LinearLayout(context).apply {
            orientation = LinearLayout.VERTICAL
            setPadding(pad, pad, pad, pad / 2)
        }
        scroll.addView(root)

        val modeRow = LinearLayout(context).apply {
            orientation = LinearLayout.HORIZONTAL
        }
        val btnModeConverter = MaterialButton(context).apply {
            text = "Converter & XPath"
            layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f).apply {
                marginEnd = (6 * density).toInt()
            }
        }
        val btnModeAnalytics = MaterialButton(context).apply {
            text = "Document Analytics"
            layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f)
        }
        modeRow.addView(btnModeConverter)
        modeRow.addView(btnModeAnalytics)
        root.addView(modeRow)

        val converterPanel = LinearLayout(context).apply {
            orientation = LinearLayout.VERTICAL
            setPadding(0, (10 * density).toInt(), 0, 0)
        }
        val analyticsPanel = LinearLayout(context).apply {
            orientation = LinearLayout.VERTICAL
            setPadding(0, (10 * density).toInt(), 0, 0)
            visibility = View.GONE
        }
        root.addView(converterPanel)
        root.addView(analyticsPanel)

        // Mode 1: Converter & XPath
        val tvOutput = TextView(context).apply {
            typeface = Typeface.MONOSPACE
            textSize = 12f
            setTextIsSelectable(true)
            setPadding(0, (8 * density).toInt(), 0, (8 * density).toInt())
        }
        var lastConvertedResult: String? = null

        fun runConversion(label: String, block: (String) -> String) {
            try {
                val input = bufferProvider().getAllText()
                val out = block(input)
                lastConvertedResult = out
                tvOutput.text = if (out.length > 4000) out.substring(0, 4000) + "\n...[truncated]" else out
            } catch (ex: Exception) {
                lastConvertedResult = null
                tvOutput.text = "$label error: ${ex.message}"
            }
        }

        val row1 = LinearLayout(context).apply { orientation = LinearLayout.HORIZONTAL }
        val row2 = LinearLayout(context).apply { orientation = LinearLayout.HORIZONTAL }

        fun makeActionBtn(label: String, onClick: () -> Unit): MaterialButton {
            return MaterialButton(context).apply {
                text = label
                textSize = 12f
                layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f).apply {
                    marginEnd = (4 * density).toInt()
                }
                setOnClickListener { onClick() }
            }
        }

        row1.addView(makeActionBtn("JSON -> XML") {
            runConversion("JSON -> XML") { DataConverterAndAnalytics.jsonToXml(it) }
        })
        row1.addView(makeActionBtn("XML -> JSON") {
            runConversion("XML -> JSON") { DataConverterAndAnalytics.xmlToJson(it) }
        })
        row2.addView(makeActionBtn("JSON -> YAML") {
            runConversion("JSON -> YAML") { DataConverterAndAnalytics.jsonToYaml(it) }
        })
        row2.addView(makeActionBtn("YAML -> JSON") {
            runConversion("YAML -> JSON") { DataConverterAndAnalytics.yamlToJson(it) }
        })

        converterPanel.addView(row1)
        converterPanel.addView(row2)

        val etXPath = EditText(context).apply {
            hint = "XPath expression (e.g. //item/@id or //title)"
            setSingleLine(true)
        }
        val btnXPath = MaterialButton(context).apply {
            text = "Evaluate XPath"
            setOnClickListener {
                val expr = etXPath.text?.toString().orEmpty()
                runConversion("XPath") { xml ->
                    val matches = DataConverterAndAnalytics.evaluateXPath(xml, expr)
                    if (matches.isEmpty()) "(no XPath matches)" else matches.joinToString("\n")
                }
                lastConvertedResult = null
            }
        }
        converterPanel.addView(etXPath)
        converterPanel.addView(btnXPath)
        converterPanel.addView(tvOutput)

        // Mode 2: Analytics
        val tvAnalytics = TextView(context).apply {
            typeface = Typeface.MONOSPACE
            textSize = 13f
            setTextIsSelectable(true)
        }
        analyticsPanel.addView(tvAnalytics)

        fun populateAnalytics() {
            val res = DataConverterAndAnalytics.analyzeDocument(bufferProvider().getAllText())
            val topWordsStr = if (res.topWords.isEmpty()) {
                "(none)"
            } else {
                res.topWords.joinToString("\n") { "  ${it.first}: ${it.second}" }
            }
            tvAnalytics.text = buildString {
                appendLine("Lines: ${res.lines} (Non-empty: ${res.nonEmptyLines})")
                appendLine("Words: ${res.words} (Unique: ${res.uniqueWords})")
                appendLine("Characters: ${res.characters}")
                appendLine("Longest line: ${res.longestLine} chars")
                appendLine(String.format(Locale.US, "Reading time: %.2f min", res.readingTimeMinutes))
                appendLine(String.format(Locale.US, "Shannon entropy: %.3f bits/char", res.shannonEntropy))
                appendLine("Top words:")
                append(topWordsStr)
            }
        }

        btnModeConverter.setOnClickListener {
            converterPanel.visibility = View.VISIBLE
            analyticsPanel.visibility = View.GONE
        }
        btnModeAnalytics.setOnClickListener {
            converterPanel.visibility = View.GONE
            analyticsPanel.visibility = View.VISIBLE
            populateAnalytics()
        }

        populateAnalytics()

        MaterialAlertDialogBuilder(context)
            .setTitle("Data Converter, XPath & Analytics")
            .setView(scroll)
            .setPositiveButton("Apply Result") { _, _ ->
                val result = lastConvertedResult
                val buf = bufferProvider()
                if (result == null) {
                    Toast.makeText(context, "No converted output to apply", Toast.LENGTH_SHORT).show()
                } else if (buf.isReadOnly) {
                    Toast.makeText(context, "Read-only buffer: cannot modify text", Toast.LENGTH_SHORT).show()
                } else {
                    onApplyText(result, "Applied converted output")
                }
            }
            .setNegativeButton("Close", null)
            .show()
    }
}

/**
 * Dialog for Macro recording/playback via [MobileMacroEngine] and per-tab Bookmarks management.
 */
object MacroAndBookmarksDialog {

    private val QUICK_MACRO_ACTIONS = listOf(
        "trim" to "Trim Lines",
        "upper" to "UPPERCASE",
        "lower" to "lowercase",
        "title" to "Title Case",
        "sortasc" to "Sort Lines Asc",
        "sortdesc" to "Sort Lines Desc",
        "removeemptylines" to "Remove Empty Lines",
        "removeduplicatelines" to "Remove Duplicate Lines",
        "formatjson" to "Format JSON",
        "minifyjson" to "Minify JSON",
        "formatxml" to "Format XML/HTML",
        "formatsql" to "Format SQL",
        "base64encode" to "Base64 Encode",
        "base64decode" to "Base64 Decode"
    )

    fun show(
        context: Context,
        macroEngine: MobileMacroEngine,
        bufferProvider: () -> ChunkedFileBuffer,
        activeLineProvider: () -> Int,
        bookmarks: MutableSet<Int>,
        onApplyMacroText: (newText: String, label: String) -> Unit,
        onJumpToLine: (lineIndex: Int) -> Unit
    ) {
        val density = context.resources.displayMetrics.density
        val pad = (14 * density).toInt()

        val scroll = ScrollView(context)
        val root = LinearLayout(context).apply {
            orientation = LinearLayout.VERTICAL
            setPadding(pad, pad, pad, pad / 2)
        }
        scroll.addView(root)

        // --- Section 1: Macros ---
        val tvMacroHeader = TextView(context).apply {
            text = "Macros"
            textSize = 15f
            setTypeface(typeface, Typeface.BOLD)
        }
        val tvMacroStatus = TextView(context).apply {
            textSize = 12f
            setPadding(0, (4 * density).toInt(), 0, (6 * density).toInt())
        }
        fun updateMacroStatus() {
            val state = if (macroEngine.isRecording) "RECORDING" else "Idle"
            val count = macroEngine.getRecordedSteps().size
            tvMacroStatus.text = "Status: $state | Recorded steps: $count"
        }
        updateMacroStatus()

        val macroBtnRow = LinearLayout(context).apply { orientation = LinearLayout.HORIZONTAL }
        val btnRecord = MaterialButton(context).apply {
            text = "Record"
            textSize = 12f
            layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f).apply {
                marginEnd = (4 * density).toInt()
            }
            setOnClickListener {
                macroEngine.startRecording()
                updateMacroStatus()
                Toast.makeText(context, "Macro recording started", Toast.LENGTH_SHORT).show()
            }
        }
        val btnStop = MaterialButton(context).apply {
            text = "Stop"
            textSize = 12f
            layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f).apply {
                marginEnd = (4 * density).toInt()
            }
            setOnClickListener {
                val steps = macroEngine.stopRecording()
                updateMacroStatus()
                Toast.makeText(context, "Stopped (${steps.size} step(s))", Toast.LENGTH_SHORT).show()
            }
        }
        val btnPlay = MaterialButton(context).apply {
            text = "Play"
            textSize = 12f
            layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f)
            setOnClickListener {
                val buf = bufferProvider()
                val steps = macroEngine.getRecordedSteps()
                if (steps.isEmpty()) {
                    Toast.makeText(context, "No macro steps recorded", Toast.LENGTH_SHORT).show()
                    return@setOnClickListener
                }
                if (buf.isReadOnly) {
                    Toast.makeText(context, "Read-only buffer: cannot apply macro", Toast.LENGTH_SHORT).show()
                    return@setOnClickListener
                }
                val result = macroEngine.play(steps, repeatCount = 1, currentText = buf.getAllText())
                onApplyMacroText(result, "Played macro (${steps.size} step(s))")
            }
        }
        macroBtnRow.addView(btnRecord)
        macroBtnRow.addView(btnStop)
        macroBtnRow.addView(btnPlay)

        val spStep = Spinner(context).apply {
            adapter = ArrayAdapter(
                context,
                android.R.layout.simple_spinner_dropdown_item,
                QUICK_MACRO_ACTIONS.map { it.second }
            )
        }
        val btnAddStep = MaterialButton(context).apply {
            text = "Add Step to Recording"
            textSize = 12f
            setOnClickListener {
                if (!macroEngine.isRecording) {
                    macroEngine.startRecording()
                }
                val action = QUICK_MACRO_ACTIONS[spStep.selectedItemPosition].first
                macroEngine.recordStep(MacroStep(action))
                updateMacroStatus()
            }
        }

        root.addView(tvMacroHeader)
        root.addView(tvMacroStatus)
        root.addView(macroBtnRow)
        root.addView(spStep)
        root.addView(btnAddStep)

        // --- Section 2: Bookmarks ---
        val tvBmHeader = TextView(context).apply {
            text = "Bookmarks (Current Tab)"
            textSize = 15f
            setTypeface(typeface, Typeface.BOLD)
            setPadding(0, (14 * density).toInt(), 0, (4 * density).toInt())
        }
        val tvBmList = TextView(context).apply {
            typeface = Typeface.MONOSPACE
            textSize = 12f
            setPadding(0, (6 * density).toInt(), 0, (6 * density).toInt())
        }

        fun refreshBookmarksText() {
            if (bookmarks.isEmpty()) {
                tvBmList.text = "No bookmarks set. Current line: ${activeLineProvider() + 1}"
            } else {
                val buf = bufferProvider()
                val sorted = bookmarks.sorted()
                tvBmList.text = sorted.joinToString("\n") { idx ->
                    val preview = if (idx in 0 until buf.lineCount) buf.getLine(idx).trim().take(50) else ""
                    "Line ${idx + 1}: $preview"
                }
            }
        }
        refreshBookmarksText()

        val bmRow = LinearLayout(context).apply { orientation = LinearLayout.HORIZONTAL }
        val btnToggleBm = MaterialButton(context).apply {
            text = "Toggle Line"
            textSize = 12f
            layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f).apply {
                marginEnd = (4 * density).toInt()
            }
            setOnClickListener {
                val ln = activeLineProvider()
                if (bookmarks.contains(ln)) {
                    bookmarks.remove(ln)
                    Toast.makeText(context, "Removed bookmark on line ${ln + 1}", Toast.LENGTH_SHORT).show()
                } else {
                    bookmarks.add(ln)
                    Toast.makeText(context, "Bookmarked line ${ln + 1}", Toast.LENGTH_SHORT).show()
                }
                refreshBookmarksText()
            }
        }
        val btnNextBm = MaterialButton(context).apply {
            text = "Next"
            textSize = 12f
            layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f).apply {
                marginEnd = (4 * density).toInt()
            }
            setOnClickListener {
                if (bookmarks.isEmpty()) {
                    Toast.makeText(context, "No bookmarks", Toast.LENGTH_SHORT).show()
                    return@setOnClickListener
                }
                val current = activeLineProvider()
                val sorted = bookmarks.sorted()
                val next = sorted.firstOrNull { it > current } ?: sorted.first()
                onJumpToLine(next)
                Toast.makeText(context, "Jumped to bookmark line ${next + 1}", Toast.LENGTH_SHORT).show()
            }
        }
        val btnClearBm = MaterialButton(context).apply {
            text = "Clear"
            textSize = 12f
            layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f)
            setOnClickListener {
                bookmarks.clear()
                refreshBookmarksText()
                Toast.makeText(context, "Cleared all bookmarks", Toast.LENGTH_SHORT).show()
            }
        }
        bmRow.addView(btnToggleBm)
        bmRow.addView(btnNextBm)
        bmRow.addView(btnClearBm)

        root.addView(tvBmHeader)
        root.addView(bmRow)
        root.addView(tvBmList)

        MaterialAlertDialogBuilder(context)
            .setTitle("Macros & Bookmarks")
            .setView(scroll)
            .setNegativeButton("Close", null)
            .show()
    }
}
