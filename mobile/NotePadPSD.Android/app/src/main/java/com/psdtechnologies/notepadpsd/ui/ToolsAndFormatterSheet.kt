package com.psdtechnologies.notepadpsd.ui

import android.content.ClipData
import android.content.ClipboardManager
import android.content.Context
import android.view.LayoutInflater
import android.view.View
import android.widget.TextView
import com.google.android.material.bottomsheet.BottomSheetDialog
import com.google.android.material.chip.Chip
import com.google.android.material.dialog.MaterialAlertDialogBuilder
import com.psdtechnologies.notepadpsd.R
import com.psdtechnologies.notepadpsd.core.BufferMode
import com.psdtechnologies.notepadpsd.core.ChunkedFileBuffer
import com.psdtechnologies.notepadpsd.core.FormatterEngine
import com.psdtechnologies.notepadpsd.core.JsonIndent
import org.json.JSONArray
import org.json.JSONObject
import org.json.JSONTokener

/**
 * Material 3 BottomSheet for JSON Beautifier, JSON Tree, Code Prettier,
 * Line Tools, Case conversions, Base64/URL encode/decode, and MD5/SHA-256 hashing.
 */
class ToolsAndFormatterSheet(
    private val context: Context,
    private val bufferProvider: () -> ChunkedFileBuffer,
    private val onApplyTransformedText: (String, String) -> Unit
) {

    fun show() {
        val dialog = BottomSheetDialog(context)
        val view = LayoutInflater.from(context).inflate(R.layout.sheet_tools_formatter, null)
        dialog.setContentView(view)

        val buffer = bufferProvider()
        val isEditable = buffer.mode == BufferMode.IN_MEMORY
        val tvStatus = view.findViewById<TextView>(R.id.tvToolsStatus)
        val tvOutput = view.findViewById<TextView>(R.id.tvToolOutput)

        if (!isEditable) {
            tvStatus.visibility = View.VISIBLE
            tvStatus.text = "Streaming Read-Only mode: text-mutating tools are disabled for >= 5 MB files."
        }

        val chipIndent2 = view.findViewById<Chip>(R.id.chipIndent2)
        val chipIndent4 = view.findViewById<Chip>(R.id.chipIndent4)
        val chipIndentTab = view.findViewById<Chip>(R.id.chipIndentTab)

        fun selectedJsonIndent(): JsonIndent = when {
            chipIndent4.isChecked -> JsonIndent.FOUR_SPACES
            chipIndentTab.isChecked -> JsonIndent.TAB
            else -> JsonIndent.TWO_SPACES
        }

        fun runTransform(label: String, transform: (String) -> String) {
            if (!isEditable) {
                showOutput(tvOutput, "Cannot modify read-only file >= 5 MB")
                return
            }
            try {
                val updated = transform(buffer.getAllText())
                onApplyTransformedText(updated, label)
                dialog.dismiss()
            } catch (e: Exception) {
                showOutput(tvOutput, "$label error: ${e.message}")
            }
        }

        // JSON tools
        view.findViewById<Chip>(R.id.btnJsonBeautify).setOnClickListener {
            runTransform("JSON Beautified") { FormatterEngine.formatJson(it, selectedJsonIndent(), sortKeys = false) }
        }
        view.findViewById<Chip>(R.id.btnJsonMinify).setOnClickListener {
            runTransform("JSON Minified") { FormatterEngine.minifyJson(it) }
        }
        view.findViewById<Chip>(R.id.btnJsonSortKeys).setOnClickListener {
            runTransform("JSON Keys Sorted") { FormatterEngine.sortJsonKeys(it, selectedJsonIndent()) }
        }
        view.findViewById<Chip>(R.id.btnJsonStripComments).setOnClickListener {
            runTransform("JSONC Comments Stripped") { FormatterEngine.stripJsoncComments(it) }
        }
        view.findViewById<Chip>(R.id.btnJsonValidate).setOnClickListener {
            if (!isEditable) {
                showOutput(tvOutput, "Validate JSON requires an in-memory file (< 5 MB)")
                return@setOnClickListener
            }
            val res = FormatterEngine.validateJson(buffer.getAllText())
            if (res.isValid) {
                showOutput(tvOutput, "JSON is valid.")
            } else {
                showOutput(tvOutput, "Invalid JSON at line ${res.line}, col ${res.column}: ${res.errorMessage}")
            }
        }
        view.findViewById<Chip>(R.id.btnJsonTree).setOnClickListener {
            if (!isEditable) {
                showOutput(tvOutput, "JSON Tree requires an in-memory file (< 5 MB)")
                return@setOnClickListener
            }
            showJsonTreeDialog(buffer.getAllText(), tvOutput)
        }

        // Code Prettier
        view.findViewById<Chip>(R.id.btnFormatBrace).setOnClickListener {
            runTransform("Brace Code Formatted") { FormatterEngine.formatBraceLanguage(it) }
        }
        view.findViewById<Chip>(R.id.btnFormatXml).setOnClickListener {
            runTransform("XML/HTML Formatted") { FormatterEngine.formatXmlOrHtml(it) }
        }
        view.findViewById<Chip>(R.id.btnFormatSql).setOnClickListener {
            runTransform("SQL Formatted") { FormatterEngine.formatSql(it) }
        }

        // Line tools
        view.findViewById<Chip>(R.id.btnSortAsc).setOnClickListener {
            runTransform("Sorted A-Z") { FormatterEngine.sortLinesAsc(it) }
        }
        view.findViewById<Chip>(R.id.btnSortDesc).setOnClickListener {
            runTransform("Sorted Z-A") { FormatterEngine.sortLinesDesc(it) }
        }
        view.findViewById<Chip>(R.id.btnSortNum).setOnClickListener {
            runTransform("Sorted Numeric") { FormatterEngine.sortLinesNumeric(it) }
        }
        view.findViewById<Chip>(R.id.btnDedupe).setOnClickListener {
            runTransform("Duplicates Removed") { FormatterEngine.removeDuplicateLines(it) }
        }
        view.findViewById<Chip>(R.id.btnRemoveEmpty).setOnClickListener {
            runTransform("Empty Lines Removed") { FormatterEngine.removeEmptyLines(it) }
        }
        view.findViewById<Chip>(R.id.btnTrimAll).setOnClickListener {
            runTransform("Lines Trimmed") { FormatterEngine.trimLines(it) }
        }

        // Case & Encode/Hash
        view.findViewById<Chip>(R.id.btnCaseUpper).setOnClickListener {
            runTransform("UPPERCASE") { FormatterEngine.toUpperCase(it) }
        }
        view.findViewById<Chip>(R.id.btnCaseLower).setOnClickListener {
            runTransform("lowercase") { FormatterEngine.toLowerCase(it) }
        }
        view.findViewById<Chip>(R.id.btnCaseTitle).setOnClickListener {
            runTransform("Title Case") { FormatterEngine.toTitleCase(it) }
        }
        view.findViewById<Chip>(R.id.btnCaseCamel).setOnClickListener {
            runTransform("camelCase") { FormatterEngine.toCamelCase(it) }
        }
        view.findViewById<Chip>(R.id.btnCaseSnake).setOnClickListener {
            runTransform("snake_case") { FormatterEngine.toSnakeCase(it) }
        }
        view.findViewById<Chip>(R.id.btnBase64Enc).setOnClickListener {
            runTransform("Base64 Encoded") { FormatterEngine.encodeBase64(it) }
        }
        view.findViewById<Chip>(R.id.btnBase64Dec).setOnClickListener {
            runTransform("Base64 Decoded") { FormatterEngine.decodeBase64(it) }
        }
        view.findViewById<Chip>(R.id.btnUrlEnc).setOnClickListener {
            runTransform("URL Encoded") { FormatterEngine.urlEncode(it) }
        }
        view.findViewById<Chip>(R.id.btnUrlDec).setOnClickListener {
            runTransform("URL Decoded") { FormatterEngine.urlDecode(it) }
        }
        view.findViewById<Chip>(R.id.btnMd5).setOnClickListener {
            if (!isEditable) {
                showOutput(tvOutput, "MD5 requires an in-memory file (< 5 MB)")
                return@setOnClickListener
            }
            val hash = FormatterEngine.md5(buffer.getAllText())
            copyToClipboard("MD5", hash)
            showOutput(tvOutput, "MD5 (copied):\n$hash")
        }
        view.findViewById<Chip>(R.id.btnSha256).setOnClickListener {
            if (!isEditable) {
                showOutput(tvOutput, "SHA-256 requires an in-memory file (< 5 MB)")
                return@setOnClickListener
            }
            val hash = FormatterEngine.sha256(buffer.getAllText())
            copyToClipboard("SHA-256", hash)
            showOutput(tvOutput, "SHA-256 (copied):\n$hash")
        }

        dialog.show()
    }

    private fun showOutput(tvOutput: TextView, message: String) {
        tvOutput.visibility = View.VISIBLE
        tvOutput.text = message
    }

    private fun copyToClipboard(label: String, text: String) {
        val cm = context.getSystemService(Context.CLIPBOARD_SERVICE) as? ClipboardManager ?: return
        cm.setPrimaryClip(ClipData.newPlainText(label, text))
    }

    private fun showJsonTreeDialog(rawJson: String, tvOutput: TextView) {
        try {
            val root = JSONTokener(rawJson).nextValue()
            val sb = StringBuilder()
            buildJsonTreeString("root", root, 0, sb)
            MaterialAlertDialogBuilder(context)
                .setTitle("JSON Tree")
                .setMessage(sb.toString())
                .setPositiveButton("Close", null)
                .show()
        } catch (e: Exception) {
            showOutput(tvOutput, "JSON Tree error: ${e.message}")
        }
    }

    private fun buildJsonTreeString(key: String, value: Any?, depth: Int, sb: StringBuilder) {
        val indent = "  ".repeat(depth)
        when (value) {
            is JSONObject -> {
                sb.append(indent).append(key).append(" {Object: ").append(value.length()).append("}\n")
                val keys = value.keys()
                while (keys.hasNext()) {
                    val childKey = keys.next()
                    buildJsonTreeString(childKey, value.get(childKey), depth + 1, sb)
                }
            }
            is JSONArray -> {
                sb.append(indent).append(key).append(" [Array: ").append(value.length()).append("]\n")
                for (i in 0 until value.length()) {
                    buildJsonTreeString("[$i]", value.get(i), depth + 1, sb)
                }
            }
            else -> {
                sb.append(indent).append(key).append(": ").append(value.toString()).append('\n')
            }
        }
    }
}
