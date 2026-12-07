package com.psdtechnologies.notepadpsd.ui

import android.content.Context
import android.view.LayoutInflater
import android.widget.EditText
import android.widget.TextView
import com.google.android.material.bottomsheet.BottomSheetDialog
import com.google.android.material.button.MaterialButton
import com.google.android.material.checkbox.MaterialCheckBox
import com.google.android.material.chip.Chip
import com.psdtechnologies.notepadpsd.R
import com.psdtechnologies.notepadpsd.core.BufferMode
import com.psdtechnologies.notepadpsd.core.ChunkedFileBuffer
import com.psdtechnologies.notepadpsd.core.SearchEngine
import com.psdtechnologies.notepadpsd.core.SearchMatch
import com.psdtechnologies.notepadpsd.core.SearchMode
import com.psdtechnologies.notepadpsd.core.SearchOptions
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext

/**
 * Material 3 Find & Replace BottomSheet supporting Normal, Extended, and Regex modes.
 */
class FindReplaceSheet(
    private val context: Context,
    private val scope: CoroutineScope,
    private val bufferProvider: () -> ChunkedFileBuffer,
    private val onMatchesUpdated: (matches: List<SearchMatch>, current: SearchMatch?) -> Unit,
    private val onTextReplaced: (newText: String, replacementsCount: Int) -> Unit
) {

    private var cachedMatches: List<SearchMatch> = emptyList()
    private var currentMatchIdx: Int = -1
    private var lastQuerySignature: String = ""

    fun show() {
        val dialog = BottomSheetDialog(context)
        val view = LayoutInflater.from(context).inflate(R.layout.sheet_find_replace, null)
        dialog.setContentView(view)

        val etFind = view.findViewById<EditText>(R.id.etFindQuery)
        val etReplace = view.findViewById<EditText>(R.id.etReplaceText)
        val chipNormal = view.findViewById<Chip>(R.id.chipModeNormal)
        val chipExtended = view.findViewById<Chip>(R.id.chipModeExtended)
        val chipRegex = view.findViewById<Chip>(R.id.chipModeRegex)
        val cbMatchCase = view.findViewById<MaterialCheckBox>(R.id.cbMatchCase)
        val cbWholeWord = view.findViewById<MaterialCheckBox>(R.id.cbWholeWord)
        val tvStatus = view.findViewById<TextView>(R.id.tvSearchStatus)
        val btnPrev = view.findViewById<MaterialButton>(R.id.btnFindPrev)
        val btnNext = view.findViewById<MaterialButton>(R.id.btnFindNext)
        val btnReplace = view.findViewById<MaterialButton>(R.id.btnReplace)
        val btnReplaceAll = view.findViewById<MaterialButton>(R.id.btnReplaceAll)

        val buffer = bufferProvider()
        val isReadOnly = buffer.isReadOnly
        btnReplace.isEnabled = !isReadOnly
        btnReplaceAll.isEnabled = !isReadOnly
        if (isReadOnly) {
            tvStatus.text = "Read-only streaming mode: Replace disabled for >= 5 MB files"
        }

        fun buildOptions(): SearchOptions {
            val mode = when {
                chipExtended.isChecked -> SearchMode.EXTENDED
                chipRegex.isChecked -> SearchMode.REGEX
                else -> SearchMode.NORMAL
            }
            return SearchOptions(
                query = etFind.text?.toString() ?: "",
                mode = mode,
                matchCase = cbMatchCase.isChecked,
                wholeWord = cbWholeWord.isChecked
            )
        }

        fun executeSearch(stepDelta: Int) {
            val options = buildOptions()
            if (options.query.isEmpty()) {
                tvStatus.text = "Enter a search query"
                cachedMatches = emptyList()
                currentMatchIdx = -1
                onMatchesUpdated(emptyList(), null)
                return
            }
            if (!SearchEngine.isValidPattern(options)) {
                tvStatus.text = "Invalid pattern syntax"
                return
            }

            val signature = "${options.query}|${options.mode}|${options.matchCase}|${options.wholeWord}|${buffer.lineCount}"
            if (signature == lastQuerySignature && cachedMatches.isNotEmpty()) {
                currentMatchIdx = ((currentMatchIdx + stepDelta) % cachedMatches.size + cachedMatches.size) % cachedMatches.size
                val current = cachedMatches[currentMatchIdx]
                tvStatus.text = "Match ${currentMatchIdx + 1} of ${cachedMatches.size} (Ln ${current.lineIndex + 1})"
                onMatchesUpdated(cachedMatches, current)
                return
            }

            tvStatus.text = "Searching..."
            scope.launch(Dispatchers.IO) {
                val found = SearchEngine.findInBuffer(buffer, options, maxMatches = 10_000)
                withContext(Dispatchers.Main) {
                    cachedMatches = found
                    lastQuerySignature = signature
                    if (found.isEmpty()) {
                        currentMatchIdx = -1
                        tvStatus.text = "No matches found"
                        onMatchesUpdated(emptyList(), null)
                    } else {
                        currentMatchIdx = if (stepDelta >= 0) 0 else found.lastIndex
                        val current = found[currentMatchIdx]
                        tvStatus.text = "Match ${currentMatchIdx + 1} of ${found.size} (Ln ${current.lineIndex + 1})"
                        onMatchesUpdated(found, current)
                    }
                }
            }
        }

        btnNext.setOnClickListener { executeSearch(+1) }
        btnPrev.setOnClickListener { executeSearch(-1) }

        btnReplace.setOnClickListener {
            if (buffer.mode != BufferMode.IN_MEMORY) return@setOnClickListener
            val options = buildOptions()
            if (!SearchEngine.isValidPattern(options)) {
                tvStatus.text = "Invalid pattern syntax"
                return@setOnClickListener
            }
            if (cachedMatches.isEmpty() || currentMatchIdx !in cachedMatches.indices) {
                executeSearch(+1)
                return@setOnClickListener
            }
            val current = cachedMatches[currentMatchIdx]
            val replacement = etReplace.text?.toString() ?: ""
            val updatedText = SearchEngine.replaceSingle(buffer.getAllText(), current, options, replacement)
            lastQuerySignature = ""
            onTextReplaced(updatedText, 1)
            executeSearch(0)
        }

        btnReplaceAll.setOnClickListener {
            if (buffer.mode != BufferMode.IN_MEMORY) return@setOnClickListener
            val options = buildOptions()
            if (!SearchEngine.isValidPattern(options)) {
                tvStatus.text = "Invalid pattern syntax"
                return@setOnClickListener
            }
            val replacement = etReplace.text?.toString() ?: ""
            val result = SearchEngine.replaceAll(buffer.getAllText(), options, replacement)
            lastQuerySignature = ""
            cachedMatches = emptyList()
            currentMatchIdx = -1
            onTextReplaced(result.text, result.replacementsCount)
            tvStatus.text = "Replaced ${result.replacementsCount} occurrence(s)"
        }

        dialog.show()
    }
}
