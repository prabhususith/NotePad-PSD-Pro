package com.psdtechnologies.notepadpsd

import android.content.ComponentCallbacks2
import android.content.Context
import android.net.Uri
import android.os.Bundle
import android.provider.OpenableColumns
import android.text.InputType
import android.view.KeyEvent
import android.view.Menu
import android.view.MenuItem
import android.view.MotionEvent
import android.view.View
import android.view.ViewConfiguration
import android.view.inputmethod.InputMethodManager
import android.widget.EditText
import android.widget.LinearLayout
import android.widget.Toast
import androidx.activity.result.contract.ActivityResultContracts
import androidx.appcompat.app.AppCompatActivity
import androidx.lifecycle.lifecycleScope
import androidx.recyclerview.widget.LinearLayoutManager
import com.google.android.material.button.MaterialButton
import com.google.android.material.dialog.MaterialAlertDialogBuilder
import com.google.android.material.tabs.TabLayout
import com.psdtechnologies.notepadpsd.core.BufferMode
import com.psdtechnologies.notepadpsd.core.ChunkedFileBuffer
import com.psdtechnologies.notepadpsd.core.EditorTheme
import com.psdtechnologies.notepadpsd.core.FormatterEngine
import com.psdtechnologies.notepadpsd.core.MobileMacroEngine
import com.psdtechnologies.notepadpsd.core.PdfInspector
import com.psdtechnologies.notepadpsd.core.ThemeAndSyntaxRepository
import com.psdtechnologies.notepadpsd.databinding.ActivityMainBinding
import com.psdtechnologies.notepadpsd.ui.AboutDialog
import com.psdtechnologies.notepadpsd.ui.CommandPaletteDialog
import com.psdtechnologies.notepadpsd.ui.CsvTableDialog
import com.psdtechnologies.notepadpsd.ui.CustomThemeStudioDialog
import com.psdtechnologies.notepadpsd.ui.DataConverterAnalyticsDialog
import com.psdtechnologies.notepadpsd.ui.DevToolsSheet
import com.psdtechnologies.notepadpsd.ui.DiffCompareDialog
import com.psdtechnologies.notepadpsd.ui.EditorTab
import com.psdtechnologies.notepadpsd.ui.FindReplaceSheet
import com.psdtechnologies.notepadpsd.ui.HexViewerDialog
import com.psdtechnologies.notepadpsd.ui.LanguageAndEncodingDialog
import com.psdtechnologies.notepadpsd.ui.MacroAndBookmarksDialog
import com.psdtechnologies.notepadpsd.ui.MarkdownPreviewDialog
import com.psdtechnologies.notepadpsd.ui.PaletteAction
import com.psdtechnologies.notepadpsd.ui.PluginManagerDialog
import com.psdtechnologies.notepadpsd.ui.RegexJsonPathSheet
import com.psdtechnologies.notepadpsd.ui.RestClientSheet
import com.psdtechnologies.notepadpsd.ui.SnippetsDialog
import com.psdtechnologies.notepadpsd.ui.SymbolOutlineDialog
import com.psdtechnologies.notepadpsd.ui.TabManager
import com.psdtechnologies.notepadpsd.ui.ThemeBrowserSheet
import com.psdtechnologies.notepadpsd.ui.ToolsAndFormatterSheet
import com.psdtechnologies.notepadpsd.ui.VirtualizedEditorAdapter
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import java.io.File
import java.io.FileOutputStream

/**
 * Main Material 3 editor activity for NotePad PSD Pro.
 * Tuned for Xiaomi Redmi Note 4 (minSdk 23, 2GB-4GB RAM).
 */
class MainActivity : AppCompatActivity() {

    companion object {
        private const val PREFS_NAME = "notepad_psd_prefs"
        private const val KEY_THEME_ID = "selected_theme_id"
        private const val DEFAULT_THEME_ID = "dark-abyss-0001"
        private const val IO_COPY_BUFFER_SIZE = 64 * 1024
    }

    private lateinit var binding: ActivityMainBinding
    private lateinit var repo: ThemeAndSyntaxRepository
    private lateinit var tabManager: TabManager
    private lateinit var editorAdapter: VirtualizedEditorAdapter
    private lateinit var layoutManager: LinearLayoutManager

    private val macroEngine = MobileMacroEngine()
    private var activeTheme: EditorTheme? = null
    private var suppressTabCallbacks = false

    private val openDocumentLauncher = registerForActivityResult(
        ActivityResultContracts.OpenDocument()
    ) { uri: Uri? ->
        if (uri != null) {
            openUriInNewTab(uri)
        }
    }

    private val createDocumentLauncher = registerForActivityResult(
        ActivityResultContracts.CreateDocument("text/plain")
    ) { uri: Uri? ->
        if (uri != null) {
            val tab = tabManager.activeTab
            tab.uri = uri
            tab.title = resolveDisplayName(uri) ?: tab.title
            saveTabToUri(tab, uri)
        }
    }

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        binding = ActivityMainBinding.inflate(layoutInflater)
        setContentView(binding.root)

        setSupportActionBar(binding.toolbar)

        repo = ThemeAndSyntaxRepository(assets)
        tabManager = TabManager(this)

        if (!tabManager.restoreBackups(repo)) {
            tabManager.createNewTab()
        }

        layoutManager = LinearLayoutManager(this)
        editorAdapter = VirtualizedEditorAdapter(
            buffer = tabManager.activeTab.buffer,
            onCursorChanged = { line, col ->
                val tab = tabManager.activeTab
                tab.activeLine = line
                tab.activeColumn = col
                updateStatusBar()
            },
            onContentModified = {
                refreshActiveTabTitle()
                updateStatusBar()
            },
            onRequestFocusLine = { line, col ->
                binding.editorRecyclerView.post {
                    layoutManager.scrollToPosition(line)
                    editorAdapter.requestFocusAt(line, col)
                }
            }
        )

        binding.editorRecyclerView.layoutManager = layoutManager
        binding.editorRecyclerView.adapter = editorAdapter
        binding.editorRecyclerView.itemAnimator = null

        setupEmptyEditorTapToKeyboard()
        setupTabBar()
        setupQuickSymbolBar()
        loadInitialTheme()
        bindActiveTabToEditor()

        val incomingUri = intent?.data
        if (incomingUri != null) {
            openUriInNewTab(incomingUri)
        }
    }

    override fun onPause() {
        super.onPause()
        tabManager.backupAllTabs()
    }

    override fun onDestroy() {
        super.onDestroy()
        if (isFinishing) {
            tabManager.closeAll()
        }
    }

    override fun onTrimMemory(level: Int) {
        super.onTrimMemory(level)
        if (level >= ComponentCallbacks2.TRIM_MEMORY_RUNNING_LOW) {
            repo.clearCache()
            for (tab in tabManager.tabs) {
                tab.buffer.clearCache()
            }
        }
    }

    override fun onCreateOptionsMenu(menu: Menu): Boolean {
        menuInflater.inflate(R.menu.main_menu, menu)
        return true
    }

    override fun onOptionsItemSelected(item: MenuItem): Boolean {
        return when (item.itemId) {
            R.id.action_new_tab -> {
                createNewTab()
                true
            }
            R.id.action_open -> {
                openFilePicker()
                true
            }
            R.id.action_save -> {
                saveActiveTab()
                true
            }
            R.id.action_save_as -> {
                saveActiveTabAs()
                true
            }
            R.id.action_find_replace -> {
                showFindReplaceSheet()
                true
            }
            R.id.action_goto_line -> {
                showGoToLineDialog()
                true
            }
            R.id.action_goto_symbol -> {
                showSymbolOutlineDialog()
                true
            }
            R.id.action_tools -> {
                showToolsSheet()
                true
            }
            R.id.action_regex_jsonpath -> {
                showRegexJsonPathSheet()
                true
            }
            R.id.action_dev_tools -> {
                showDevToolsSheet()
                true
            }
            R.id.action_csv_table -> {
                showCsvTableDialog()
                true
            }
            R.id.action_snippets -> {
                showSnippetsDialog()
                true
            }
            R.id.action_rest_client -> {
                showRestClientSheet()
                true
            }
            R.id.action_themes -> {
                showThemeBrowser()
                true
            }
            R.id.action_language_encoding -> {
                showLanguageEncodingDialog()
                true
            }
            R.id.action_hex_viewer -> {
                HexViewerDialog.show(this, tabManager.activeTab.buffer)
                true
            }
            R.id.action_diff_compare -> {
                DiffCompareDialog.show(this, tabManager.activeTab, tabManager.tabs)
                true
            }
            R.id.action_markdown_preview -> {
                MarkdownPreviewDialog.show(this, tabManager.activeTab.buffer, activeTheme)
                true
            }
            R.id.action_command_palette -> {
                showCommandPalette()
                true
            }
            R.id.action_plugin_manager -> {
                showPluginManager()
                true
            }
            R.id.action_custom_theme_studio -> {
                showCustomThemeStudio()
                true
            }
            R.id.action_data_converter_analytics -> {
                showDataConverterAnalytics()
                true
            }
            R.id.action_macros_bookmarks -> {
                showMacrosAndBookmarks()
                true
            }
            R.id.action_close_tab -> {
                closeActiveTab()
                true
            }
            R.id.action_about -> {
                AboutDialog.show(this)
                true
            }
            else -> super.onOptionsItemSelected(item)
        }
    }

    override fun dispatchKeyEvent(event: KeyEvent): Boolean {
        if (event.action == KeyEvent.ACTION_DOWN && event.isCtrlPressed) {
            when (event.keyCode) {
                KeyEvent.KEYCODE_S -> {
                    saveActiveTab()
                    return true
                }
                KeyEvent.KEYCODE_O -> {
                    openFilePicker()
                    return true
                }
                KeyEvent.KEYCODE_N -> {
                    createNewTab()
                    return true
                }
                KeyEvent.KEYCODE_F -> {
                    showFindReplaceSheet()
                    return true
                }
                KeyEvent.KEYCODE_G -> {
                    showGoToLineDialog()
                    return true
                }
            }
        }
        return super.dispatchKeyEvent(event)
    }

    private fun setupTabBar() {
        binding.tabLayout.addOnTabSelectedListener(object : TabLayout.OnTabSelectedListener {
            override fun onTabSelected(tab: TabLayout.Tab) {
                if (suppressTabCallbacks) return
                val pos = tab.position
                if (pos in tabManager.tabs.indices && pos != tabManager.activeIndex) {
                    tabManager.activeTab.scrollLine = layoutManager.findFirstVisibleItemPosition().coerceAtLeast(0)
                    tabManager.selectTab(pos)
                    bindActiveTabToEditor()
                }
            }

            override fun onTabUnselected(tab: TabLayout.Tab) {}
            override fun onTabReselected(tab: TabLayout.Tab) {}
        })

        binding.btnNewTab.setOnClickListener { createNewTab() }
        binding.btnCloseTab.setOnClickListener { closeActiveTab() }
        rebuildTabStrip()
    }

    private fun rebuildTabStrip() {
        suppressTabCallbacks = true
        binding.tabLayout.removeAllTabs()
        for ((idx, tab) in tabManager.tabs.withIndex()) {
            val tlTab = binding.tabLayout.newTab().setText(tabManager.getTabDisplayTitle(tab))
            binding.tabLayout.addTab(tlTab, idx == tabManager.activeIndex)
        }
        suppressTabCallbacks = false
    }

    private fun refreshActiveTabTitle() {
        val idx = tabManager.activeIndex
        val tlTab = binding.tabLayout.getTabAt(idx)
        tlTab?.text = tabManager.getTabDisplayTitle(tabManager.activeTab)
        binding.toolbar.subtitle = tabManager.getTabDisplayTitle(tabManager.activeTab)
    }

    private fun setupQuickSymbolBar() {
        val symbols = listOf(
            "Tab" to "    ",
            "{" to "{",
            "}" to "}",
            "(" to "(",
            ")" to ")",
            ";" to ";",
            "/" to "/",
            "=" to "=",
            "<" to "<",
            ">" to ">"
        )
        val density = resources.displayMetrics.density
        val minW = (42 * density).toInt()
        val height = (34 * density).toInt()
        val marginEnd = (4 * density).toInt()

        for ((label, insertText) in symbols) {
            val btn = MaterialButton(this, null, com.google.android.material.R.attr.materialButtonOutlinedStyle).apply {
                text = label
                textSize = 12f
                minWidth = minW
                minimumWidth = minW
                setPadding(10, 0, 10, 0)
                insetTop = 0
                insetBottom = 0
                layoutParams = LinearLayout.LayoutParams(
                    LinearLayout.LayoutParams.WRAP_CONTENT,
                    height
                ).apply {
                    this.marginEnd = marginEnd
                }
                setOnClickListener {
                    if (tabManager.activeTab.buffer.isReadOnly) {
                        Toast.makeText(this@MainActivity, "Read-only streaming mode", Toast.LENGTH_SHORT).show()
                    } else {
                        editorAdapter.insertSymbolAtActiveCursor(insertText)
                    }
                }
            }
            binding.quickSymbolContainer.addView(btn)
        }
    }

    private fun loadInitialTheme() {
        val prefs = getSharedPreferences(PREFS_NAME, Context.MODE_PRIVATE)
        val savedId = prefs.getString(KEY_THEME_ID, DEFAULT_THEME_ID) ?: DEFAULT_THEME_ID
        val theme = repo.getTheme(savedId)
            ?: repo.getThemeIndex().firstOrNull()?.let { repo.getTheme(it.id) }
        if (theme != null) {
            applyTheme(theme)
        }
    }

    private fun applyTheme(theme: EditorTheme) {
        activeTheme = theme
        getSharedPreferences(PREFS_NAME, Context.MODE_PRIVATE)
            .edit()
            .putString(KEY_THEME_ID, theme.id)
            .apply()

        val windowBg = ThemeAndSyntaxRepository.parseColorInt(theme.ui.windowBackground, 0xFF1E1E1E.toInt())
        val panelBg = ThemeAndSyntaxRepository.parseColorInt(theme.ui.panelBackground, 0xFF252526.toInt())
        val statusBg = ThemeAndSyntaxRepository.parseColorInt(theme.ui.statusBarBackground, 0xFF007ACC.toInt())
        val fg = ThemeAndSyntaxRepository.parseColorInt(theme.ui.foreground, 0xFFFFFFFF.toInt())
        val mutedFg = ThemeAndSyntaxRepository.parseColorInt(theme.ui.mutedForeground, 0xFFCCCCCC.toInt())
        val accent = ThemeAndSyntaxRepository.parseColorInt(theme.ui.accent, 0xFF569CD6.toInt())

        binding.rootContainer.setBackgroundColor(windowBg)
        binding.editorRecyclerView.setBackgroundColor(windowBg)
        binding.toolbar.setBackgroundColor(panelBg)
        binding.toolbar.setTitleTextColor(fg)
        binding.toolbar.setSubtitleTextColor(mutedFg)
        binding.tabBarContainer.setBackgroundColor(panelBg)
        binding.tabLayout.setTabTextColors(mutedFg, fg)
        binding.tabLayout.setSelectedTabIndicatorColor(accent)
        binding.quickSymbolScroll.setBackgroundColor(panelBg)
        binding.statusBar.setBackgroundColor(statusBg)
        binding.tvStatusPosition.setTextColor(fg)
        binding.tvStatusLanguage.setTextColor(fg)
        binding.tvStatusEncoding.setTextColor(fg)

        editorAdapter.setTheme(theme)
    }

    private fun bindActiveTabToEditor() {
        val tab = tabManager.activeTab
        editorAdapter.clearSearchHighlights()
        editorAdapter.setBuffer(tab.buffer)
        editorAdapter.setLanguage(tab.language)
        binding.tvReadOnlyBanner.visibility =
            if (tab.buffer.isReadOnly) View.VISIBLE else View.GONE
        binding.toolbar.subtitle = tabManager.getTabDisplayTitle(tab)
        layoutManager.scrollToPositionWithOffset(tab.scrollLine, 0)
        updateStatusBar()
    }

    private fun updateStatusBar() {
        val tab = tabManager.activeTab
        val ln = tab.activeLine + 1
        val col = tab.activeColumn + 1
        val total = tab.buffer.lineCount
        val modeTag = if (tab.buffer.isReadOnly) " [RO]" else ""
        binding.tvStatusPosition.text = "Ln $ln, Col $col | $total lines$modeTag"
        binding.tvStatusLanguage.text = tab.language?.name ?: "Plain Text"
        binding.tvStatusEncoding.text = "${tab.buffer.encoding.displayName} | ${tab.buffer.eolMode.displayName}"
    }

    private fun createNewTab() {
        tabManager.activeTab.scrollLine = layoutManager.findFirstVisibleItemPosition().coerceAtLeast(0)
        tabManager.createNewTab()
        rebuildTabStrip()
        bindActiveTabToEditor()
    }

    private fun closeActiveTab() {
        val tab = tabManager.activeTab
        if (tab.buffer.isDirty) {
            MaterialAlertDialogBuilder(this)
                .setTitle("Unsaved Changes")
                .setMessage("Close '${tab.title}' without saving?")
                .setPositiveButton("Close") { _, _ ->
                    tabManager.closeTab(tabManager.activeIndex)
                    rebuildTabStrip()
                    bindActiveTabToEditor()
                }
                .setNegativeButton("Cancel", null)
                .show()
        } else {
            tabManager.closeTab(tabManager.activeIndex)
            rebuildTabStrip()
            bindActiveTabToEditor()
        }
    }

    private fun openFilePicker() {
        openDocumentLauncher.launch(arrayOf("*/*"))
    }

    private fun openUriInNewTab(uri: Uri) {
        val displayName = resolveDisplayName(uri) ?: "OpenedFile.txt"
        val cacheFile = tabManager.createCacheFileForUri(displayName)
        val isPdfCandidate = displayName.endsWith(".pdf", ignoreCase = true) ||
            contentResolver.getType(uri)?.equals("application/pdf", ignoreCase = true) == true

        Toast.makeText(this, "Opening $displayName...", Toast.LENGTH_SHORT).show()
        lifecycleScope.launch(Dispatchers.IO) {
            try {
                copyUriToFile(uri, cacheFile)
                val buffer = ChunkedFileBuffer()
                var tabUri: Uri? = uri
                var detectedLang = repo.findLanguageForFileName(displayName)
                var pdfPageNotice: String? = null

                if (isPdfCandidate) {
                    val pdfBytes = readFileUpTo(cacheFile, 16 * 1024 * 1024)
                    val pdfResult = PdfInspector.extractTextAndMetadata(pdfBytes)
                    if (pdfResult.isPdf) {
                        val extracted = pdfResult.extractedText.ifBlank {
                            "[PDF: ${pdfResult.pageCountEstimate} page(s) - no extractable text found]"
                        }
                        cacheFile.writeText(extracted, Charsets.UTF_8)
                        buffer.open(cacheFile)
                        tabUri = null
                        detectedLang = null
                        pdfPageNotice = "PDF inspected: ${pdfResult.pageCountEstimate} page(s)"
                    } else {
                        buffer.open(cacheFile)
                    }
                } else {
                    buffer.open(cacheFile)
                }

                withContext(Dispatchers.Main) {
                    val tab = EditorTab(
                        title = displayName,
                        uri = tabUri,
                        cachedFile = cacheFile,
                        buffer = buffer,
                        language = detectedLang
                    )
                    tabManager.tabs.add(tab)
                    tabManager.selectTab(tabManager.tabs.lastIndex)
                    rebuildTabStrip()
                    bindActiveTabToEditor()
                    if (pdfPageNotice != null) {
                        Toast.makeText(this@MainActivity, pdfPageNotice, Toast.LENGTH_SHORT).show()
                    }
                }
            } catch (e: Exception) {
                withContext(Dispatchers.Main) {
                    Toast.makeText(this@MainActivity, "Failed to open: ${e.message}", Toast.LENGTH_LONG).show()
                }
            }
        }
    }

    private fun saveActiveTab() {
        val tab = tabManager.activeTab
        if (tab.buffer.isReadOnly) {
            Toast.makeText(this, "Cannot save read-only streaming file (>= 5 MB)", Toast.LENGTH_SHORT).show()
            return
        }
        val uri = tab.uri
        if (uri == null) {
            saveActiveTabAs()
        } else {
            saveTabToUri(tab, uri)
        }
    }

    private fun saveActiveTabAs() {
        val tab = tabManager.activeTab
        if (tab.buffer.isReadOnly) {
            Toast.makeText(this, "Cannot save read-only streaming file (>= 5 MB)", Toast.LENGTH_SHORT).show()
            return
        }
        createDocumentLauncher.launch(tab.title)
    }

    private fun saveTabToUri(tab: EditorTab, uri: Uri) {
        val cacheTarget = tab.cachedFile ?: tabManager.createCacheFileForUri(tab.title).also {
            tab.cachedFile = it
        }
        lifecycleScope.launch(Dispatchers.IO) {
            try {
                tab.buffer.saveToFile(cacheTarget)
                contentResolver.openOutputStream(uri, "wt")?.use { os ->
                    cacheTarget.inputStream().use { input ->
                        val buf = ByteArray(IO_COPY_BUFFER_SIZE)
                        while (true) {
                            val read = input.read(buf)
                            if (read <= 0) break
                            os.write(buf, 0, read)
                        }
                        os.flush()
                    }
                } ?: throw IllegalStateException("Unable to open output stream for URI")

                withContext(Dispatchers.Main) {
                    refreshActiveTabTitle()
                    updateStatusBar()
                    Toast.makeText(this@MainActivity, "Saved ${tab.title}", Toast.LENGTH_SHORT).show()
                }
            } catch (e: Exception) {
                withContext(Dispatchers.Main) {
                    Toast.makeText(this@MainActivity, "Save failed: ${e.message}", Toast.LENGTH_LONG).show()
                }
            }
        }
    }

    private fun copyUriToFile(uri: Uri, dest: File) {
        contentResolver.openInputStream(uri)?.use { input ->
            FileOutputStream(dest).use { output ->
                val buf = ByteArray(IO_COPY_BUFFER_SIZE)
                while (true) {
                    val read = input.read(buf)
                    if (read <= 0) break
                    output.write(buf, 0, read)
                }
                output.flush()
            }
        } ?: throw IllegalStateException("Unable to read selected file")
    }

    private fun resolveDisplayName(uri: Uri): String? {
        if (uri.scheme == "file") return uri.lastPathSegment
        contentResolver.query(uri, arrayOf(OpenableColumns.DISPLAY_NAME), null, null, null)?.use { c ->
            if (c.moveToFirst()) {
                val idx = c.getColumnIndex(OpenableColumns.DISPLAY_NAME)
                if (idx >= 0) return c.getString(idx)
            }
        }
        return uri.lastPathSegment
    }

    private fun showFindReplaceSheet() {
        FindReplaceSheet(
            context = this,
            scope = lifecycleScope,
            bufferProvider = { tabManager.activeTab.buffer },
            onMatchesUpdated = { matches, current ->
                editorAdapter.setSearchHighlights(matches, current)
                if (current != null) {
                    layoutManager.scrollToPositionWithOffset(current.lineIndex, 80)
                }
            },
            onTextReplaced = { newText, count ->
                val tab = tabManager.activeTab
                if (tab.buffer.mode == BufferMode.IN_MEMORY) {
                    tab.buffer.replaceAllText(newText)
                    editorAdapter.notifyDataSetChanged()
                    refreshActiveTabTitle()
                    updateStatusBar()
                    Toast.makeText(this, "Replaced $count match(es)", Toast.LENGTH_SHORT).show()
                }
            }
        ).show()
    }

    private fun showGoToLineDialog() {
        val total = tabManager.activeTab.buffer.lineCount
        val input = EditText(this).apply {
            inputType = InputType.TYPE_CLASS_NUMBER
            hint = "Line number (1 - $total)"
        }
        MaterialAlertDialogBuilder(this)
            .setTitle("Go to Line")
            .setView(input)
            .setPositiveButton("Go") { _, _ ->
                val target = input.text?.toString()?.toIntOrNull() ?: return@setPositiveButton
                val zeroBased = (target - 1).coerceIn(0, (total - 1).coerceAtLeast(0))
                layoutManager.scrollToPositionWithOffset(zeroBased, 40)
                tabManager.activeTab.activeLine = zeroBased
                tabManager.activeTab.activeColumn = 0
                updateStatusBar()
            }
            .setNegativeButton("Cancel", null)
            .show()
    }

    private fun showToolsSheet() {
        ToolsAndFormatterSheet(
            context = this,
            bufferProvider = { tabManager.activeTab.buffer },
            onApplyTransformedText = { updatedText, actionLabel ->
                val tab = tabManager.activeTab
                if (tab.buffer.mode == BufferMode.IN_MEMORY) {
                    tab.buffer.replaceAllText(updatedText)
                    editorAdapter.notifyDataSetChanged()
                    refreshActiveTabTitle()
                    updateStatusBar()
                    Toast.makeText(this, actionLabel, Toast.LENGTH_SHORT).show()
                }
            }
        ).show()
    }

    private fun showSymbolOutlineDialog() {
        val tab = tabManager.activeTab
        SymbolOutlineDialog.show(this, tab.buffer, tab.language) { lineIndex ->
            layoutManager.scrollToPositionWithOffset(lineIndex, 40)
            tab.activeLine = lineIndex
            tab.activeColumn = 0
            updateStatusBar()
        }
    }

    private fun showRestClientSheet() {
        RestClientSheet(this, lifecycleScope).show()
    }

    private fun showRegexJsonPathSheet() {
        RegexJsonPathSheet(
            context = this,
            bufferProvider = { tabManager.activeTab.buffer },
            onApplyReplacedText = { updatedText, count ->
                val tab = tabManager.activeTab
                if (tab.buffer.mode == BufferMode.IN_MEMORY) {
                    tab.buffer.replaceAllText(updatedText)
                    editorAdapter.notifyDataSetChanged()
                    refreshActiveTabTitle()
                    updateStatusBar()
                    Toast.makeText(this, "Replaced $count match(es)", Toast.LENGTH_SHORT).show()
                }
            }
        ).show()
    }

    private fun showDevToolsSheet() {
        DevToolsSheet(this) { tabManager.activeTab.buffer }.show()
    }

    private fun showCsvTableDialog() {
        CsvTableDialog(
            context = this,
            bufferProvider = { tabManager.activeTab.buffer },
            onExportToNewTab = { title, content ->
                tabManager.activeTab.scrollLine = layoutManager.findFirstVisibleItemPosition().coerceAtLeast(0)
                val lang = repo.findLanguageForFileName(title)
                val newTab = tabManager.createNewTab(title = title, language = lang)
                newTab.buffer.replaceAllText(content)
                rebuildTabStrip()
                bindActiveTabToEditor()
                Toast.makeText(this, "Exported to $title", Toast.LENGTH_SHORT).show()
            }
        ).show()
    }

    private fun showSnippetsDialog() {
        val activeLangId = tabManager.activeTab.language?.id
        SnippetsDialog(this, activeLangId) { expansion ->
            if (tabManager.activeTab.buffer.isReadOnly) {
                Toast.makeText(this, "Read-only streaming mode", Toast.LENGTH_SHORT).show()
            } else {
                editorAdapter.insertSnippetAtActiveCursor(expansion)
            }
        }.show()
    }

    private fun readFileUpTo(file: File, maxBytes: Int): ByteArray {
        val len = minOf(file.length(), maxBytes.toLong()).toInt().coerceAtLeast(0)
        val out = ByteArray(len)
        file.inputStream().use { input ->
            var offset = 0
            while (offset < len) {
                val read = input.read(out, offset, len - offset)
                if (read <= 0) break
                offset += read
            }
            return if (offset == len) out else out.copyOf(offset)
        }
    }

    private fun showThemeBrowser() {
        ThemeBrowserSheet(
            context = this,
            repo = repo,
            onThemeSelected = { selected ->
                applyTheme(selected)
                Toast.makeText(this, "Theme: ${selected.name}", Toast.LENGTH_SHORT).show()
            }
        ).show()
    }

    private fun showLanguageEncodingDialog() {
        val tab = tabManager.activeTab
        LanguageAndEncodingDialog.show(this, tab, repo) { language, encoding, eol, reopenFromDisk ->
            tab.language = language
            editorAdapter.setLanguage(language)

            if (reopenFromDisk && tab.buffer.currentFile != null) {
                tab.buffer.open(tab.buffer.currentFile!!, encoding)
                editorAdapter.setBuffer(tab.buffer)
            } else if (tab.buffer.mode == BufferMode.IN_MEMORY) {
                tab.buffer.setEncoding(encoding)
                tab.buffer.setEolMode(eol)
            }
            refreshActiveTabTitle()
            updateStatusBar()
        }
    }

    private fun setupEmptyEditorTapToKeyboard() {
        val touchSlop = ViewConfiguration.get(this).scaledTouchSlop
        var downX = 0f
        var downY = 0f

        binding.editorRecyclerView.setOnTouchListener { _, event ->
            when (event.actionMasked) {
                MotionEvent.ACTION_DOWN -> {
                    downX = event.x
                    downY = event.y
                }
                MotionEvent.ACTION_UP -> {
                    val dx = kotlin.math.abs(event.x - downX)
                    val dy = kotlin.math.abs(event.y - downY)
                    val child = binding.editorRecyclerView.findChildViewUnder(event.x, event.y)
                    if (child == null && dx <= touchSlop && dy <= touchSlop) {
                        focusLastLineAndShowKeyboard()
                    }
                }
            }
            false
        }
    }

    private fun focusLastLineAndShowKeyboard() {
        val tab = tabManager.activeTab
        if (tab.buffer.isReadOnly || tab.buffer.lineCount == 0) return

        val lastLine = (tab.buffer.lineCount - 1).coerceAtLeast(0)
        val lastCol = tab.buffer.getLine(lastLine).length
        tab.activeLine = lastLine
        tab.activeColumn = lastCol
        layoutManager.scrollToPosition(lastLine)
        editorAdapter.requestFocusAt(lastLine, lastCol)

        binding.editorRecyclerView.post {
            val vh = binding.editorRecyclerView.findViewHolderForAdapterPosition(lastLine)
            val target = vh?.itemView?.findViewById<View>(R.id.etLineContent) ?: binding.editorRecyclerView
            target.requestFocus()
            val imm = getSystemService(Context.INPUT_METHOD_SERVICE) as? InputMethodManager
            imm?.showSoftInput(target, InputMethodManager.SHOW_IMPLICIT)
        }
    }

    private fun applyFullTextUpdate(updatedText: String, notification: String) {
        val tab = tabManager.activeTab
        if (tab.buffer.mode == BufferMode.IN_MEMORY) {
            tab.buffer.replaceAllText(updatedText)
            editorAdapter.notifyDataSetChanged()
            refreshActiveTabTitle()
            updateStatusBar()
            Toast.makeText(this, notification, Toast.LENGTH_SHORT).show()
        } else {
            Toast.makeText(this, "Read-only streaming mode", Toast.LENGTH_SHORT).show()
        }
    }

    private fun showCommandPalette() {
        val actions = listOf(
            PaletteAction("save", "Save", "File") { saveActiveTab() },
            PaletteAction("open", "Open", "File") { openFilePicker() },
            PaletteAction("themes", "Themes (1,050+)", "Appearance") { showThemeBrowser() },
            PaletteAction("languages", "Languages & Encoding", "Editor") { showLanguageEncodingDialog() },
            PaletteAction("find_replace", "Find & Replace", "Search") { showFindReplaceSheet() },
            PaletteAction("prettier", "JSON / Code Prettier", "Format") {
                val tab = tabManager.activeTab
                if (tab.buffer.isReadOnly) {
                    Toast.makeText(this, "Read-only streaming mode", Toast.LENGTH_SHORT).show()
                } else {
                    val raw = tab.buffer.getAllText()
                    val formatted = runCatching { FormatterEngine.formatJson(raw) }
                        .getOrElse { FormatterEngine.formatXmlOrHtml(raw) }
                    applyFullTextUpdate(formatted, "Formatted document")
                }
            },
            PaletteAction("regex_jsonpath", "Regex & JSONPath Lab", "Search") { showRegexJsonPathSheet() },
            PaletteAction("dev_inspector", "Dev Inspector", "Tools") { showDevToolsSheet() },
            PaletteAction("csv_table", "CSV Table", "Data") { showCsvTableDialog() },
            PaletteAction("snippets", "Snippets", "Editor") { showSnippetsDialog() },
            PaletteAction("rest_client", "REST Client", "Network") { showRestClientSheet() },
            PaletteAction("symbol_outline", "Symbol Outline", "Navigate") { showSymbolOutlineDialog() },
            PaletteAction("data_converter", "Data Converter & Analytics", "Data") { showDataConverterAnalytics() },
            PaletteAction("plugin_manager", "Plugin Manager (100 Plugins)", "Plugins") { showPluginManager() },
            PaletteAction("custom_theme", "Custom Theme Studio", "Appearance") { showCustomThemeStudio() },
            PaletteAction("macros", "Macros", "Automation") { showMacrosAndBookmarks() },
            PaletteAction("bookmarks", "Bookmarks", "Navigate") { showMacrosAndBookmarks() },
            PaletteAction("hex_viewer", "Hex Viewer", "Inspect") { HexViewerDialog.show(this, tabManager.activeTab.buffer) },
            PaletteAction("diff_compare", "Diff Compare", "Compare") { DiffCompareDialog.show(this, tabManager.activeTab, tabManager.tabs) },
            PaletteAction("markdown_preview", "Markdown Preview", "Preview") { MarkdownPreviewDialog.show(this, tabManager.activeTab.buffer, activeTheme) }
        )
        CommandPaletteDialog.show(this, actions)
    }

    private fun showPluginManager() {
        PluginManagerDialog.show(
            context = this,
            bufferProvider = { tabManager.activeTab.buffer },
            onApplyText = { newText, notification ->
                applyFullTextUpdate(newText, notification)
            }
        )
    }

    private fun showCustomThemeStudio() {
        CustomThemeStudioDialog.show(
            context = this,
            currentTheme = activeTheme,
            onApplyTheme = { customTheme ->
                applyTheme(customTheme)
            },
            onExportJson = { themeName, jsonText ->
                tabManager.activeTab.scrollLine = layoutManager.findFirstVisibleItemPosition().coerceAtLeast(0)
                val lang = repo.findLanguageForFileName("theme.json")
                val newTab = tabManager.createNewTab(title = "$themeName.json", language = lang)
                newTab.buffer.replaceAllText(jsonText)
                rebuildTabStrip()
                bindActiveTabToEditor()
                Toast.makeText(this, "Theme JSON copied & opened in tab", Toast.LENGTH_SHORT).show()
            }
        )
    }

    private fun showDataConverterAnalytics() {
        DataConverterAnalyticsDialog.show(
            context = this,
            bufferProvider = { tabManager.activeTab.buffer },
            onApplyText = { newText, label ->
                applyFullTextUpdate(newText, label)
            }
        )
    }

    private fun showMacrosAndBookmarks() {
        val tab = tabManager.activeTab
        MacroAndBookmarksDialog.show(
            context = this,
            macroEngine = macroEngine,
            bufferProvider = { tabManager.activeTab.buffer },
            activeLineProvider = { tabManager.activeTab.activeLine },
            bookmarks = tab.bookmarks,
            onApplyMacroText = { newText, label ->
                applyFullTextUpdate(newText, label)
            },
            onJumpToLine = { lineIndex ->
                val safeLine = lineIndex.coerceIn(0, (tab.buffer.lineCount - 1).coerceAtLeast(0))
                layoutManager.scrollToPositionWithOffset(safeLine, 40)
                tab.activeLine = safeLine
                tab.activeColumn = 0
                updateStatusBar()
            }
        )
    }
}
