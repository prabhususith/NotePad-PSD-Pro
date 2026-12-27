package com.psdtechnologies.notepadpsd.ui

import android.content.Context
import android.net.Uri
import com.psdtechnologies.notepadpsd.core.BufferMode
import com.psdtechnologies.notepadpsd.core.ChunkedFileBuffer
import com.psdtechnologies.notepadpsd.core.EolMode
import com.psdtechnologies.notepadpsd.core.LanguageDefinition
import com.psdtechnologies.notepadpsd.core.TextEncoding
import com.psdtechnologies.notepadpsd.core.ThemeAndSyntaxRepository
import org.json.JSONArray
import org.json.JSONObject
import java.io.File
import java.util.UUID

/**
 * Represents a single open document tab in the editor.
 */
data class EditorTab(
    val id: String = UUID.randomUUID().toString(),
    var title: String,
    var uri: Uri? = null,
    var cachedFile: File? = null,
    val buffer: ChunkedFileBuffer = ChunkedFileBuffer(),
    var language: LanguageDefinition? = null,
    var scrollLine: Int = 0,
    var activeLine: Int = 0,
    var activeColumn: Int = 0,
    val bookmarks: MutableSet<Int> = mutableSetOf()
)

/**
 * Manages open [EditorTab] instances and crash-safe auto-backup in `cacheDir`.
 * Compatible with Android minSdk 23.
 */
class TabManager(private val context: Context) {

    private val backupDir: File = File(context.cacheDir, "autosave_tabs")
    private val openFilesCacheDir: File = File(context.cacheDir, "open_files")

    val tabs: MutableList<EditorTab> = mutableListOf()
    var activeIndex: Int = 0
        private set

    private var untitledCounter = 1

    val activeTab: EditorTab
        get() = tabs[activeIndex.coerceIn(0, tabs.lastIndex)]

    init {
        if (!backupDir.exists()) backupDir.mkdirs()
        if (!openFilesCacheDir.exists()) openFilesCacheDir.mkdirs()
    }

    fun createNewTab(
        title: String? = null,
        language: LanguageDefinition? = null
    ): EditorTab {
        val resolvedTitle = title ?: "Untitled ${untitledCounter++}"
        val buffer = ChunkedFileBuffer()
        buffer.newEmpty(TextEncoding.UTF_8, EolMode.LF)
        val tab = EditorTab(
            title = resolvedTitle,
            buffer = buffer,
            language = language
        )
        tabs.add(tab)
        activeIndex = tabs.lastIndex
        return tab
    }

    fun selectTab(index: Int): EditorTab {
        activeIndex = index.coerceIn(0, tabs.lastIndex)
        return activeTab
    }

    fun closeTab(index: Int): EditorTab {
        if (index !in tabs.indices) return activeTab
        val removed = tabs.removeAt(index)
        removed.buffer.close()
        deleteTabBackup(removed.id)

        if (tabs.isEmpty()) {
            return createNewTab()
        }
        if (activeIndex >= tabs.size) {
            activeIndex = tabs.lastIndex
        } else if (index < activeIndex) {
            activeIndex--
        }
        return activeTab
    }

    fun getTabDisplayTitle(tab: EditorTab): String {
        return if (tab.buffer.isDirty) "* ${tab.title}" else tab.title
    }

    fun createCacheFileForUri(fileName: String): File {
        val safeName = fileName.replace(Regex("[^A-Za-z0-9._-]"), "_")
        return File(openFilesCacheDir, "${UUID.randomUUID()}_$safeName")
    }

    /**
     * Persists in-memory tab contents and metadata into `cacheDir/autosave_tabs`
     * so unsaved edits survive process death or crashes.
     */
    fun backupAllTabs() {
        if (!backupDir.exists()) backupDir.mkdirs()
        val manifest = JSONArray()

        for ((idx, tab) in tabs.withIndex()) {
            val meta = JSONObject().apply {
                put("id", tab.id)
                put("title", tab.title)
                put("uri", tab.uri?.toString() ?: "")
                put("cachedFile", tab.cachedFile?.absolutePath ?: "")
                put("encoding", tab.buffer.encoding.name)
                put("eolMode", tab.buffer.eolMode.name)
                put("languageId", tab.language?.id ?: "")
                put("mode", tab.buffer.mode.name)
                put("isDirty", tab.buffer.isDirty)
                put("activeLine", tab.activeLine)
                put("activeColumn", tab.activeColumn)
                put("bookmarks", JSONArray(tab.bookmarks.sorted()))
                put("isActive", idx == activeIndex)
            }
            manifest.put(meta)

            if (tab.buffer.mode == BufferMode.IN_MEMORY) {
                val contentFile = File(backupDir, "tab_${tab.id}.txt")
                try {
                    contentFile.writeText(tab.buffer.getAllText(), Charsets.UTF_8)
                } catch (_: Exception) {
                    // Ignore transient cache write failure
                }
            }
        }

        try {
            File(backupDir, "tabs_manifest.json").writeText(manifest.toString(), Charsets.UTF_8)
        } catch (_: Exception) {
            // Ignore transient manifest write failure
        }
    }

    /**
     * Restores backed-up tabs from `cacheDir/autosave_tabs`.
     * Returns true if at least one tab was restored.
     */
    fun restoreBackups(repo: ThemeAndSyntaxRepository): Boolean {
        val manifestFile = File(backupDir, "tabs_manifest.json")
        if (!manifestFile.exists()) return false

        return try {
            val arr = JSONArray(manifestFile.readText(Charsets.UTF_8))
            if (arr.length() == 0) return false

            tabs.clear()
            var restoredActiveIndex = 0

            for (i in 0 until arr.length()) {
                val obj = arr.getJSONObject(i)
                val id = obj.optString("id", UUID.randomUUID().toString())
                val title = obj.optString("title", "Untitled")
                val uriStr = obj.optString("uri", "")
                val cachedPath = obj.optString("cachedFile", "")
                val encodingName = obj.optString("encoding", TextEncoding.UTF_8.name)
                val eolName = obj.optString("eolMode", EolMode.LF.name)
                val langId = obj.optString("languageId", "")
                val modeName = obj.optString("mode", BufferMode.IN_MEMORY.name)
                val isActive = obj.optBoolean("isActive", false)

                val encoding = runCatching { TextEncoding.valueOf(encodingName) }
                    .getOrDefault(TextEncoding.UTF_8)
                val eol = runCatching { EolMode.valueOf(eolName) }
                    .getOrDefault(EolMode.LF)
                val language = if (langId.isNotEmpty()) repo.getLanguage(langId) else null

                val buffer = ChunkedFileBuffer()
                val contentFile = File(backupDir, "tab_$id.txt")
                val cachedFile = if (cachedPath.isNotEmpty()) File(cachedPath) else null

                if (modeName == BufferMode.STREAMING_READ_ONLY.name && cachedFile != null && cachedFile.exists()) {
                    buffer.open(cachedFile, encoding)
                } else if (contentFile.exists()) {
                    buffer.newEmpty(encoding, eol)
                    val restoredText = contentFile.readText(Charsets.UTF_8)
                    buffer.replaceAllText(restoredText)
                } else if (cachedFile != null && cachedFile.exists()) {
                    buffer.open(cachedFile, encoding)
                } else {
                    buffer.newEmpty(encoding, eol)
                }

                val restoredBookmarks = mutableSetOf<Int>()
                val bmArr = obj.optJSONArray("bookmarks")
                if (bmArr != null) {
                    for (b in 0 until bmArr.length()) {
                        restoredBookmarks.add(bmArr.optInt(b, -1))
                    }
                    restoredBookmarks.remove(-1)
                }
                val tab = EditorTab(
                    id = id,
                    title = title,
                    uri = if (uriStr.isNotEmpty()) Uri.parse(uriStr) else null,
                    cachedFile = cachedFile,
                    buffer = buffer,
                    language = language,
                    activeLine = obj.optInt("activeLine", 0),
                    activeColumn = obj.optInt("activeColumn", 0),
                    bookmarks = restoredBookmarks
                )
                tabs.add(tab)
                if (isActive) {
                    restoredActiveIndex = tabs.lastIndex
                }
            }

            if (tabs.isEmpty()) return false
            activeIndex = restoredActiveIndex.coerceIn(0, tabs.lastIndex)
            true
        } catch (_: Exception) {
            false
        }
    }

    private fun deleteTabBackup(tabId: String) {
        try {
            File(backupDir, "tab_$tabId.txt").delete()
        } catch (_: Exception) {
        }
    }

    fun closeAll() {
        for (tab in tabs) {
            tab.buffer.close()
        }
        tabs.clear()
    }
}
