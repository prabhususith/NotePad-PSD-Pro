package com.psdtechnologies.notepadpsd.ui

import android.content.Context
import android.view.LayoutInflater
import android.widget.ArrayAdapter
import android.widget.Spinner
import com.google.android.material.checkbox.MaterialCheckBox
import com.google.android.material.dialog.MaterialAlertDialogBuilder
import com.psdtechnologies.notepadpsd.R
import com.psdtechnologies.notepadpsd.core.BufferMode
import com.psdtechnologies.notepadpsd.core.EolMode
import com.psdtechnologies.notepadpsd.core.LanguageDefinition
import com.psdtechnologies.notepadpsd.core.TextEncoding
import com.psdtechnologies.notepadpsd.core.ThemeAndSyntaxRepository

/**
 * Dialog for selecting syntax language, text encoding, and EOL mode for the active tab.
 */
object LanguageAndEncodingDialog {

    fun show(
        context: Context,
        tab: EditorTab,
        repo: ThemeAndSyntaxRepository,
        onApplied: (language: LanguageDefinition?, encoding: TextEncoding, eol: EolMode, reopenFromDisk: Boolean) -> Unit
    ) {
        val view = LayoutInflater.from(context).inflate(R.layout.dialog_language_encoding, null)
        val spinnerLang = view.findViewById<Spinner>(R.id.spinnerLanguage)
        val spinnerEnc = view.findViewById<Spinner>(R.id.spinnerEncoding)
        val cbReopen = view.findViewById<MaterialCheckBox>(R.id.cbReopenEncoding)
        val spinnerEol = view.findViewById<Spinner>(R.id.spinnerEol)

        val langEntries = repo.getLanguageIndex()
        val langNames = listOf("Plain Text") + langEntries.map { it.name }
        spinnerLang.adapter = ArrayAdapter(context, android.R.layout.simple_spinner_dropdown_item, langNames)
        val currentLangIdx = if (tab.language == null) 0 else {
            val idx = langEntries.indexOfFirst { it.id == tab.language?.id }
            if (idx >= 0) idx + 1 else 0
        }
        spinnerLang.setSelection(currentLangIdx)

        val encodings = TextEncoding.values()
        spinnerEnc.adapter = ArrayAdapter(
            context,
            android.R.layout.simple_spinner_dropdown_item,
            encodings.map { it.displayName }
        )
        spinnerEnc.setSelection(encodings.indexOf(tab.buffer.encoding).coerceAtLeast(0))

        val canReopen = tab.buffer.currentFile != null && tab.buffer.currentFile?.exists() == true
        cbReopen.isEnabled = canReopen

        val eols = EolMode.values()
        spinnerEol.adapter = ArrayAdapter(
            context,
            android.R.layout.simple_spinner_dropdown_item,
            eols.map { it.displayName }
        )
        spinnerEol.setSelection(eols.indexOf(tab.buffer.eolMode).coerceAtLeast(0))
        spinnerEol.isEnabled = tab.buffer.mode == BufferMode.IN_MEMORY

        MaterialAlertDialogBuilder(context)
            .setTitle("Language, Encoding & EOL")
            .setView(view)
            .setPositiveButton("Apply") { _, _ ->
                val selectedLangPos = spinnerLang.selectedItemPosition
                val chosenLang = if (selectedLangPos <= 0) {
                    null
                } else {
                    repo.getLanguage(langEntries[selectedLangPos - 1].id)
                }
                val chosenEnc = encodings[spinnerEnc.selectedItemPosition]
                val chosenEol = eols[spinnerEol.selectedItemPosition]
                onApplied(chosenLang, chosenEnc, chosenEol, cbReopen.isChecked && canReopen)
            }
            .setNegativeButton("Cancel", null)
            .show()
    }
}
