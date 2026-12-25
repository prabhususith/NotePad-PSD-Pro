package com.psdtechnologies.notepadpsd.ui

import android.content.Context
import android.graphics.Color
import android.graphics.Typeface
import android.text.Editable
import android.text.InputType
import android.text.TextWatcher
import android.view.Gravity
import android.view.View
import android.view.ViewGroup
import android.widget.ArrayAdapter
import android.widget.CheckBox
import android.widget.EditText
import android.widget.HorizontalScrollView
import android.widget.LinearLayout
import android.widget.ListView
import android.widget.ScrollView
import android.widget.TableLayout
import android.widget.TableRow
import android.widget.TextView
import android.widget.Toast
import com.google.android.material.bottomsheet.BottomSheetDialog
import com.google.android.material.button.MaterialButton
import com.google.android.material.chip.Chip
import com.google.android.material.chip.ChipGroup
import com.google.android.material.dialog.MaterialAlertDialogBuilder
import com.psdtechnologies.notepadpsd.core.BufferMode
import com.psdtechnologies.notepadpsd.core.ChunkedFileBuffer
import com.psdtechnologies.notepadpsd.core.CsvTableEngine
import com.psdtechnologies.notepadpsd.core.DeveloperTools
import com.psdtechnologies.notepadpsd.core.RegexAndJsonPath
import com.psdtechnologies.notepadpsd.core.SnippetEntry
import com.psdtechnologies.notepadpsd.core.SnippetExpansion
import com.psdtechnologies.notepadpsd.core.SnippetLibrary

/**
 * Material 3 dialogs and bottom sheets for PC Pro Tools parity:
 * - [RegexJsonPathSheet]
 * - [DevToolsSheet]
 * - [CsvTableDialog]
 * - [SnippetsDialog]
 *
 * Compatible with minSdk 23 and tuned for Redmi Note 4.
 */
object ProToolsUiHelper {
    internal fun dp(context: Context, value: Int): Int =
        (value * context.resources.displayMetrics.density).toInt()

    internal fun makeLabel(context: Context, text: String, bold: Boolean = false): TextView =
        TextView(context).apply {
            this.text = text
            textSize = if (bold) 14f else 12f
            if (bold) setTypeface(typeface, Typeface.BOLD)
            setPadding(0, dp(context, 6), 0, dp(context, 2))
        }

    internal fun makeEditText(
        context: Context,
        hint: String,
        singleLine: Boolean = true,
        monospace: Boolean = true,
        initialText: String = ""
    ): EditText = EditText(context).apply {
        this.hint = hint
        setText(initialText)
        if (monospace) typeface = Typeface.MONOSPACE
        textSize = 13f
        isSingleLine = singleLine
        if (!singleLine) {
            minLines = 3
            maxLines = 6
            gravity = Gravity.TOP or Gravity.START
            inputType = InputType.TYPE_CLASS_TEXT or InputType.TYPE_TEXT_FLAG_MULTI_LINE
        }
        layoutParams = LinearLayout.LayoutParams(
            ViewGroup.LayoutParams.MATCH_PARENT,
            ViewGroup.LayoutParams.WRAP_CONTENT
        )
    }

    internal fun makeOutputBox(context: Context, initialText: String = ""): TextView =
        TextView(context).apply {
            text = initialText
            typeface = Typeface.MONOSPACE
            textSize = 12f
            setTextIsSelectable(true)
            setPadding(dp(context, 10), dp(context, 8), dp(context, 10), dp(context, 8))
            setBackgroundColor(0x18888888)
            layoutParams = LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.MATCH_PARENT,
                ViewGroup.LayoutParams.WRAP_CONTENT
            ).apply {
                topMargin = dp(context, 8)
            }
        }

    internal fun readSafeBufferPreview(buffer: ChunkedFileBuffer, maxChars: Int = 120_000): String {
        if (buffer.mode != BufferMode.IN_MEMORY) {
            val sb = StringBuilder()
            val limit = minOf(buffer.lineCount, 200)
            for (i in 0 until limit) {
                if (i > 0) sb.append('\n')
                sb.append(buffer.getLine(i))
                if (sb.length >= maxChars) break
            }
            return sb.toString()
        }
        val text = buffer.getAllText()
        return if (text.length > maxChars) text.substring(0, maxChars) else text
    }
}

// ============================================================================
// 1. Regex & JSONPath Lab Sheet
// ============================================================================

class RegexJsonPathSheet(
    private val context: Context,
    private val bufferProvider: () -> ChunkedFileBuffer,
    private val onApplyReplacedText: (String, Int) -> Unit
) {
    fun show() {
        val dialog = BottomSheetDialog(context)
        val pad = ProToolsUiHelper.dp(context, 16)
        val rootScroll = ScrollView(context)
        val root = LinearLayout(context).apply {
            orientation = LinearLayout.VERTICAL
            setPadding(pad, pad, pad, pad)
        }
        rootScroll.addView(root)

        root.addView(TextView(context).apply {
            text = "Regex & JSONPath Lab"
            textSize = 18f
            setTypeface(typeface, Typeface.BOLD)
        })

        val modeGroup = ChipGroup(context).apply {
            isSingleSelection = true
            isSelectionRequired = true
        }
        val chipRegex = Chip(context).apply {
            id = View.generateViewId()
            text = "Regex Lab"
            isCheckable = true
            isChecked = true
        }
        val chipJsonPath = Chip(context).apply {
            id = View.generateViewId()
            text = "JSONPath"
            isCheckable = true
        }
        modeGroup.addView(chipRegex)
        modeGroup.addView(chipJsonPath)
        root.addView(modeGroup)

        val buffer = bufferProvider()
        val initialDocText = ProToolsUiHelper.readSafeBufferPreview(buffer)

        // --- Regex Panel ---
        val regexPanel = LinearLayout(context).apply { orientation = LinearLayout.VERTICAL }
        regexPanel.addView(ProToolsUiHelper.makeLabel(context, "Presets"))
        val presetScroll = HorizontalScrollView(context)
        val presetRow = LinearLayout(context).apply { orientation = LinearLayout.HORIZONTAL }
        presetScroll.addView(presetRow)
        regexPanel.addView(presetScroll)

        val etPattern = ProToolsUiHelper.makeEditText(context, "Regex pattern (e.g. \\b\\w+@\\w+\\.\\w+\\b)")
        val etReplacement = ProToolsUiHelper.makeEditText(context, "Replacement (optional, supports $1, $2)")
        val cbIgnoreCase = CheckBox(context).apply { text = "Ignore Case" }
        val cbMultiline = CheckBox(context).apply { text = "Multiline"; isChecked = true }
        val flagsRow = LinearLayout(context).apply {
            orientation = LinearLayout.HORIZONTAL
            addView(cbIgnoreCase)
            addView(cbMultiline)
        }
        val etRegexInput = ProToolsUiHelper.makeEditText(context, "Test input text", singleLine = false, initialText = initialDocText)
        val tvRegexOut = ProToolsUiHelper.makeOutputBox(context, "Enter a pattern and tap Evaluate.")

        for ((name, pat) in RegexAndJsonPath.REGEX_PRESETS) {
            val chip = Chip(context).apply {
                text = name
                isCheckable = false
                setOnClickListener { etPattern.setText(pat) }
            }
            presetRow.addView(chip)
        }

        val btnEvalRegex = MaterialButton(context).apply {
            text = "Evaluate Regex"
            setOnClickListener {
                val repl = etReplacement.text.toString().ifEmpty { null }
                val res = RegexAndJsonPath.evaluateRegex(
                    input = etRegexInput.text.toString(),
                    pattern = etPattern.text.toString(),
                    ignoreCase = cbIgnoreCase.isChecked,
                    multiline = cbMultiline.isChecked,
                    replacement = repl
                )
                if (!res.isValid) {
                    tvRegexOut.text = "Invalid pattern: ${res.errorMessage}"
                } else {
                    val sb = StringBuilder()
                    sb.append("Matches: ${res.matches.size}\n")
                    val limit = minOf(res.matches.size, 50)
                    for (i in 0 until limit) {
                        val m = res.matches[i]
                        sb.append("[${i + 1}] @${m.index} (len=${m.length}): ${m.value}\n")
                        for (g in m.groups) {
                            sb.append("    Group ${g.name}: ${g.value}\n")
                        }
                    }
                    if (res.matches.size > limit) {
                        sb.append("... (${res.matches.size - limit} more matches)\n")
                    }
                    if (repl != null) {
                        sb.append("\n--- Replaced Preview ---\n")
                        sb.append(res.replacedText.take(2000))
                    }
                    tvRegexOut.text = sb.toString().trimEnd()
                }
            }
        }

        val btnApplyReplace = MaterialButton(
            context,
            null,
            com.google.android.material.R.attr.materialButtonOutlinedStyle
        ).apply {
            text = "Apply Replace to Tab"
            setOnClickListener {
                if (buffer.mode != BufferMode.IN_MEMORY) {
                    Toast.makeText(context, "Read-only streaming mode", Toast.LENGTH_SHORT).show()
                    return@setOnClickListener
                }
                val pat = etPattern.text.toString()
                if (pat.isEmpty()) {
                    Toast.makeText(context, "Enter a regex pattern", Toast.LENGTH_SHORT).show()
                    return@setOnClickListener
                }
                val res = RegexAndJsonPath.evaluateRegex(
                    input = buffer.getAllText(),
                    pattern = pat,
                    ignoreCase = cbIgnoreCase.isChecked,
                    multiline = cbMultiline.isChecked,
                    replacement = etReplacement.text.toString()
                )
                if (!res.isValid) {
                    tvRegexOut.text = "Invalid pattern: ${res.errorMessage}"
                } else {
                    onApplyReplacedText(res.replacedText, res.matches.size)
                    dialog.dismiss()
                }
            }
        }

        val regexBtnRow = LinearLayout(context).apply {
            orientation = LinearLayout.HORIZONTAL
            addView(btnEvalRegex)
            addView(btnApplyReplace)
        }

        regexPanel.addView(ProToolsUiHelper.makeLabel(context, "Pattern"))
        regexPanel.addView(etPattern)
        regexPanel.addView(flagsRow)
        regexPanel.addView(ProToolsUiHelper.makeLabel(context, "Replacement"))
        regexPanel.addView(etReplacement)
        regexPanel.addView(ProToolsUiHelper.makeLabel(context, "Input"))
        regexPanel.addView(etRegexInput)
        regexPanel.addView(regexBtnRow)
        regexPanel.addView(tvRegexOut)

        // --- JSONPath Panel ---
        val jsonPanel = LinearLayout(context).apply {
            orientation = LinearLayout.VERTICAL
            visibility = View.GONE
        }
        val etJsonPath = ProToolsUiHelper.makeEditText(context, "JSONPath (e.g. $.items[*].name or $..id)", initialText = "$")
        val etJsonInput = ProToolsUiHelper.makeEditText(context, "JSON input", singleLine = false, initialText = initialDocText)
        val tvJsonOut = ProToolsUiHelper.makeOutputBox(context, "Enter a JSONPath expression and tap Evaluate.")

        val btnEvalJson = MaterialButton(context).apply {
            text = "Evaluate JSONPath"
            setOnClickListener {
                val res = RegexAndJsonPath.queryJsonPath(
                    json = etJsonInput.text.toString(),
                    path = etJsonPath.text.toString()
                )
                if (!res.success) {
                    tvJsonOut.text = "Error: ${res.errorMessage}"
                } else {
                    val sb = StringBuilder("Hits: ${res.hits.size}\n")
                    val limit = minOf(res.hits.size, 50)
                    for (i in 0 until limit) {
                        val h = res.hits[i]
                        sb.append("${h.path} [${h.valueKind}]: ${h.valueText}\n")
                    }
                    if (res.hits.size > limit) {
                        sb.append("... (${res.hits.size - limit} more hits)")
                    }
                    tvJsonOut.text = sb.toString().trimEnd()
                }
            }
        }

        jsonPanel.addView(ProToolsUiHelper.makeLabel(context, "JSONPath Query"))
        jsonPanel.addView(etJsonPath)
        jsonPanel.addView(ProToolsUiHelper.makeLabel(context, "JSON Document"))
        jsonPanel.addView(etJsonInput)
        jsonPanel.addView(btnEvalJson)
        jsonPanel.addView(tvJsonOut)

        modeGroup.setOnCheckedStateChangeListener { _, checkedIds ->
            val isRegex = checkedIds.contains(chipRegex.id)
            regexPanel.visibility = if (isRegex) View.VISIBLE else View.GONE
            jsonPanel.visibility = if (isRegex) View.GONE else View.VISIBLE
        }

        root.addView(regexPanel)
        root.addView(jsonPanel)

        dialog.setContentView(rootScroll)
        dialog.show()
    }
}

// ============================================================================
// 2. Developer Inspector Sheet (JWT, Timestamp, Color, Number Base)
// ============================================================================

class DevToolsSheet(
    private val context: Context,
    private val bufferProvider: () -> ChunkedFileBuffer
) {
    fun show() {
        val dialog = BottomSheetDialog(context)
        val pad = ProToolsUiHelper.dp(context, 16)
        val rootScroll = ScrollView(context)
        val root = LinearLayout(context).apply {
            orientation = LinearLayout.VERTICAL
            setPadding(pad, pad, pad, pad)
        }
        rootScroll.addView(root)

        root.addView(TextView(context).apply {
            text = "Developer Inspector"
            textSize = 18f
            setTypeface(typeface, Typeface.BOLD)
        })

        val tabGroup = ChipGroup(context).apply {
            isSingleSelection = true
            isSelectionRequired = true
        }
        val chipJwt = Chip(context).apply { id = View.generateViewId(); text = "JWT"; isCheckable = true; isChecked = true }
        val chipTime = Chip(context).apply { id = View.generateViewId(); text = "Timestamp"; isCheckable = true }
        val chipColor = Chip(context).apply { id = View.generateViewId(); text = "Color"; isCheckable = true }
        val chipBase = Chip(context).apply { id = View.generateViewId(); text = "Base"; isCheckable = true }
        tabGroup.addView(chipJwt)
        tabGroup.addView(chipTime)
        tabGroup.addView(chipColor)
        tabGroup.addView(chipBase)
        root.addView(tabGroup)

        // --- JWT Panel ---
        val jwtPanel = LinearLayout(context).apply { orientation = LinearLayout.VERTICAL }
        val previewText = ProToolsUiHelper.readSafeBufferPreview(bufferProvider(), 4096).trim()
        val initialJwt = if (previewText.startsWith("eyJ") && previewText.count { it == '.' } == 2) previewText else ""
        val etJwt = ProToolsUiHelper.makeEditText(context, "Paste JWT token (header.payload.signature)", singleLine = false, initialText = initialJwt)
        val tvJwtOut = ProToolsUiHelper.makeOutputBox(context, "Paste a JWT and tap Decode.")
        val btnDecodeJwt = MaterialButton(context).apply {
            text = "Decode JWT"
            setOnClickListener {
                val res = DeveloperTools.decodeJwt(etJwt.text.toString())
                if (!res.isValid) {
                    tvJwtOut.text = "Invalid JWT: ${res.errorMessage}"
                } else {
                    val expInfo = if (res.expiresAtUtc != null) {
                        val status = if (res.isExpired == true) "EXPIRED" else "VALID"
                        "\n\nExpires (UTC): ${res.expiresAtUtc} [$status]"
                    } else ""
                    tvJwtOut.text = "=== HEADER ===\n${res.headerJson}\n\n=== PAYLOAD ===\n${res.payloadJson}\n\n=== SIGNATURE ===\n${res.signatureBase64Url}$expInfo"
                }
            }
        }
        jwtPanel.addView(ProToolsUiHelper.makeLabel(context, "JWT Token"))
        jwtPanel.addView(etJwt)
        jwtPanel.addView(btnDecodeJwt)
        jwtPanel.addView(tvJwtOut)

        // --- Timestamp Panel ---
        val timePanel = LinearLayout(context).apply { orientation = LinearLayout.VERTICAL; visibility = View.GONE }
        val etTime = ProToolsUiHelper.makeEditText(context, "Unix s/ms, ISO-8601, or blank for Now")
        val tvTimeOut = ProToolsUiHelper.makeOutputBox(context, "Tap Convert or Now.")
        fun runTimeConvert() {
            val res = DeveloperTools.convertTimestamp(etTime.text.toString())
            if (!res.success) {
                tvTimeOut.text = "Error: ${res.errorMessage}"
            } else {
                tvTimeOut.text = "Unix (s):  ${res.unixSeconds}\nUnix (ms): ${res.unixMilliseconds}\nUTC ISO:   ${res.iso8601Utc}\nLocal:     ${res.localDisplay}"
            }
        }
        val btnTimeConvert = MaterialButton(context).apply {
            text = "Convert"
            setOnClickListener { runTimeConvert() }
        }
        val btnTimeNow = MaterialButton(context, null, com.google.android.material.R.attr.materialButtonOutlinedStyle).apply {
            text = "Now"
            setOnClickListener {
                etTime.setText("")
                runTimeConvert()
            }
        }
        val timeBtnRow = LinearLayout(context).apply {
            orientation = LinearLayout.HORIZONTAL
            addView(btnTimeConvert)
            addView(btnTimeNow)
        }
        timePanel.addView(ProToolsUiHelper.makeLabel(context, "Timestamp or Date"))
        timePanel.addView(etTime)
        timePanel.addView(timeBtnRow)
        timePanel.addView(tvTimeOut)

        // --- Color Panel ---
        val colorPanel = LinearLayout(context).apply { orientation = LinearLayout.VERTICAL; visibility = View.GONE }
        val etColor = ProToolsUiHelper.makeEditText(context, "#RRGGBB, #RGB, or rgb(r, g, b)", initialText = "#3F51B5")
        val swatch = View(context).apply {
            layoutParams = LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.MATCH_PARENT,
                ProToolsUiHelper.dp(context, 36)
            ).apply {
                topMargin = ProToolsUiHelper.dp(context, 6)
            }
            setBackgroundColor(Color.parseColor("#3F51B5"))
        }
        val tvColorOut = ProToolsUiHelper.makeOutputBox(context, "Hex: #3F51B5\nRGB: rgb(63, 81, 181)\nHSL: hsl(231, 48%, 48%)")
        val btnColorConvert = MaterialButton(context).apply {
            text = "Convert Color"
            setOnClickListener {
                val res = DeveloperTools.convertColor(etColor.text.toString())
                if (!res.success) {
                    tvColorOut.text = "Error: ${res.errorMessage}"
                } else {
                    swatch.setBackgroundColor(Color.rgb(res.r, res.g, res.b))
                    tvColorOut.text = "Hex: ${res.hex}\nRGB: ${res.rgb}\nHSL: ${res.hsl}"
                }
            }
        }
        colorPanel.addView(ProToolsUiHelper.makeLabel(context, "Color Input"))
        colorPanel.addView(etColor)
        colorPanel.addView(swatch)
        colorPanel.addView(btnColorConvert)
        colorPanel.addView(tvColorOut)

        // --- Number Base Panel ---
        val basePanel = LinearLayout(context).apply { orientation = LinearLayout.VERTICAL; visibility = View.GONE }
        val etBaseInput = ProToolsUiHelper.makeEditText(context, "Number (e.g. 255, 0xFF, 11111111)")
        val baseGroup = ChipGroup(context).apply { isSingleSelection = true; isSelectionRequired = true }
        val chipDec = Chip(context).apply { id = View.generateViewId(); text = "DEC (10)"; isCheckable = true; isChecked = true }
        val chipHex = Chip(context).apply { id = View.generateViewId(); text = "HEX (16)"; isCheckable = true }
        val chipBin = Chip(context).apply { id = View.generateViewId(); text = "BIN (2)"; isCheckable = true }
        val chipOct = Chip(context).apply { id = View.generateViewId(); text = "OCT (8)"; isCheckable = true }
        baseGroup.addView(chipDec); baseGroup.addView(chipHex); baseGroup.addView(chipBin); baseGroup.addView(chipOct)
        val tvBaseOut = ProToolsUiHelper.makeOutputBox(context, "Enter a number and select its source base.")
        val btnBaseConvert = MaterialButton(context).apply {
            text = "Convert Base"
            setOnClickListener {
                val fromBase = when {
                    chipHex.isChecked -> 16
                    chipBin.isChecked -> 2
                    chipOct.isChecked -> 8
                    else -> 10
                }
                try {
                    val res = DeveloperTools.convertNumberBase(etBaseInput.text.toString(), fromBase)
                    tvBaseOut.text = "DEC: ${res.dec}\nHEX: ${res.hex}\nBIN: ${res.bin}\nOCT: ${res.oct}"
                } catch (e: Exception) {
                    tvBaseOut.text = "Invalid base-$fromBase number: ${e.message}"
                }
            }
        }
        basePanel.addView(ProToolsUiHelper.makeLabel(context, "Input Value"))
        basePanel.addView(etBaseInput)
        basePanel.addView(baseGroup)
        basePanel.addView(btnBaseConvert)
        basePanel.addView(tvBaseOut)

        tabGroup.setOnCheckedStateChangeListener { _, checkedIds ->
            jwtPanel.visibility = if (checkedIds.contains(chipJwt.id)) View.VISIBLE else View.GONE
            timePanel.visibility = if (checkedIds.contains(chipTime.id)) View.VISIBLE else View.GONE
            colorPanel.visibility = if (checkedIds.contains(chipColor.id)) View.VISIBLE else View.GONE
            basePanel.visibility = if (checkedIds.contains(chipBase.id)) View.VISIBLE else View.GONE
        }

        root.addView(jwtPanel)
        root.addView(timePanel)
        root.addView(colorPanel)
        root.addView(basePanel)

        dialog.setContentView(rootScroll)
        dialog.show()
    }
}

// ============================================================================
// 3. CSV / TSV Table Dialog
// ============================================================================

class CsvTableDialog(
    private val context: Context,
    private val bufferProvider: () -> ChunkedFileBuffer,
    private val onExportToNewTab: (title: String, content: String) -> Unit
) {
    fun show() {
        val rawText = ProToolsUiHelper.readSafeBufferPreview(bufferProvider(), 250_000)
        if (rawText.isBlank()) {
            Toast.makeText(context, "Active tab is empty", Toast.LENGTH_SHORT).show()
            return
        }

        val pad = ProToolsUiHelper.dp(context, 12)
        val root = LinearLayout(context).apply {
            orientation = LinearLayout.VERTICAL
            setPadding(pad, pad, pad, pad)
        }

        val detected = CsvTableEngine.detectDelimiter(rawText)
        var currentTable = CsvTableEngine.parse(rawText, detected)

        val tvSummary = TextView(context).apply {
            textSize = 12f
            setTypeface(typeface, Typeface.BOLD)
        }
        root.addView(tvSummary)

        val delimGroup = ChipGroup(context).apply { isSingleSelection = true; isSelectionRequired = true }
        val chipComma = Chip(context).apply { id = View.generateViewId(); text = "Comma (,)"; isCheckable = true; isChecked = detected == ',' }
        val chipTab = Chip(context).apply { id = View.generateViewId(); text = "Tab (\\t)"; isCheckable = true; isChecked = detected == '\t' }
        val chipSemi = Chip(context).apply { id = View.generateViewId(); text = "Semi (;)"; isCheckable = true; isChecked = detected == ';' }
        val chipPipe = Chip(context).apply { id = View.generateViewId(); text = "Pipe (|)"; isCheckable = true; isChecked = detected == '|' }
        delimGroup.addView(chipComma); delimGroup.addView(chipTab); delimGroup.addView(chipSemi); delimGroup.addView(chipPipe)
        root.addView(delimGroup)

        val hScroll = HorizontalScrollView(context)
        val vScroll = ScrollView(context).apply {
            layoutParams = LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.MATCH_PARENT,
                ProToolsUiHelper.dp(context, 280)
            )
        }
        val tableLayout = TableLayout(context)
        hScroll.addView(tableLayout)
        vScroll.addView(hScroll)
        root.addView(vScroll)

        fun renderTable() {
            tableLayout.removeAllViews()
            val delimLabel = if (currentTable.delimiter == '\t') "\\t" else currentTable.delimiter.toString()
            tvSummary.text = "Delimiter: '$delimLabel' | Columns: ${currentTable.headers.size} | Rows: ${currentTable.rows.size}"

            val cellPadH = ProToolsUiHelper.dp(context, 8)
            val cellPadV = ProToolsUiHelper.dp(context, 5)

            if (currentTable.headers.isNotEmpty()) {
                val headerRow = TableRow(context).apply { setBackgroundColor(0x28607D8B) }
                for (h in currentTable.headers) {
                    headerRow.addView(TextView(context).apply {
                        text = h
                        setTypeface(Typeface.MONOSPACE, Typeface.BOLD)
                        textSize = 12f
                        setPadding(cellPadH, cellPadV, cellPadH, cellPadV)
                    })
                }
                tableLayout.addView(headerRow)
            }

            val previewLimit = minOf(currentTable.rows.size, 100)
            for (r in 0 until previewLimit) {
                val rowData = currentTable.rows[r]
                val tr = TableRow(context).apply {
                    if (r % 2 == 1) setBackgroundColor(0x10888888)
                }
                for (c in currentTable.headers.indices) {
                    val valStr = if (c < rowData.size) rowData[c] else ""
                    tr.addView(TextView(context).apply {
                        text = valStr
                        typeface = Typeface.MONOSPACE
                        textSize = 12f
                        setPadding(cellPadH, cellPadV, cellPadH, cellPadV)
                    })
                }
                tableLayout.addView(tr)
            }
        }

        renderTable()

        delimGroup.setOnCheckedStateChangeListener { _, checkedIds ->
            val d = when {
                checkedIds.contains(chipTab.id) -> '\t'
                checkedIds.contains(chipSemi.id) -> ';'
                checkedIds.contains(chipPipe.id) -> '|'
                else -> ','
            }
            currentTable = CsvTableEngine.parse(rawText, d)
            renderTable()
        }

        val exportRow = LinearLayout(context).apply {
            orientation = LinearLayout.HORIZONTAL
            setPadding(0, ProToolsUiHelper.dp(context, 8), 0, 0)
        }
        val dialog = MaterialAlertDialogBuilder(context)
            .setTitle("CSV / TSV Table")
            .setView(root)
            .setNegativeButton("Close", null)
            .create()

        exportRow.addView(MaterialButton(context, null, com.google.android.material.R.attr.materialButtonOutlinedStyle).apply {
            text = "JSON"
            setOnClickListener {
                onExportToNewTab("table.json", CsvTableEngine.toJson(currentTable))
                dialog.dismiss()
            }
        })
        exportRow.addView(MaterialButton(context, null, com.google.android.material.R.attr.materialButtonOutlinedStyle).apply {
            text = "Markdown"
            setOnClickListener {
                onExportToNewTab("table.md", CsvTableEngine.toMarkdownTable(currentTable))
                dialog.dismiss()
            }
        })
        exportRow.addView(MaterialButton(context, null, com.google.android.material.R.attr.materialButtonOutlinedStyle).apply {
            text = "SQL"
            setOnClickListener {
                onExportToNewTab("inserts.sql", CsvTableEngine.toSqlInserts(currentTable))
                dialog.dismiss()
            }
        })
        root.addView(exportRow)

        dialog.show()
    }
}

// ============================================================================
// 4. Snippets Dialog
// ============================================================================

class SnippetsDialog(
    private val context: Context,
    private val activeLanguageId: String?,
    private val onInsertSnippet: (SnippetExpansion) -> Unit
) {
    fun show() {
        val pad = ProToolsUiHelper.dp(context, 12)
        val root = LinearLayout(context).apply {
            orientation = LinearLayout.VERTICAL
            setPadding(pad, pad, pad, pad)
        }

        val etFilter = ProToolsUiHelper.makeEditText(context, "Filter snippets (e.g. html5, fetch, rustfn)", monospace = false)
        val cbLangOnly = CheckBox(context).apply {
            text = "Filter by active language (${activeLanguageId ?: "All"})"
            isChecked = !activeLanguageId.isNullOrBlank()
            isEnabled = !activeLanguageId.isNullOrBlank()
        }
        val listView = ListView(context).apply {
            layoutParams = LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.MATCH_PARENT,
                ProToolsUiHelper.dp(context, 300)
            )
        }

        root.addView(etFilter)
        root.addView(cbLangOnly)
        root.addView(listView)

        var currentItems: List<SnippetEntry> = emptyList()
        fun refreshList() {
            val lang = if (cbLangOnly.isChecked) activeLanguageId else null
            currentItems = SnippetLibrary.findForLanguage(lang, etFilter.text.toString())
            val labels = currentItems.map { "[${it.languageId}] ${it.trigger} - ${it.description}" }
            listView.adapter = ArrayAdapter(context, android.R.layout.simple_list_item_1, labels)
        }

        refreshList()

        etFilter.addTextChangedListener(object : TextWatcher {
            override fun beforeTextChanged(s: CharSequence?, start: Int, count: Int, after: Int) {}
            override fun onTextChanged(s: CharSequence?, start: Int, before: Int, count: Int) {}
            override fun afterTextChanged(s: Editable?) { refreshList() }
        })
        cbLangOnly.setOnCheckedChangeListener { _, _ -> refreshList() }

        val dialog = MaterialAlertDialogBuilder(context)
            .setTitle("Code Snippets")
            .setView(root)
            .setNegativeButton("Cancel", null)
            .create()

        listView.setOnItemClickListener { _, _, position, _ ->
            val entry = currentItems.getOrNull(position) ?: return@setOnItemClickListener
            val expansion = SnippetLibrary.expand(entry)
            onInsertSnippet(expansion)
            dialog.dismiss()
        }

        dialog.show()
    }
}
