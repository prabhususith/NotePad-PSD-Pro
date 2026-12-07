package com.psdtechnologies.notepadpsd.core

import android.content.res.AssetManager
import org.json.JSONArray
import org.json.JSONObject
import java.io.BufferedReader
import java.io.InputStreamReader
import java.util.Locale

/**
 * Lightweight index entry for a theme listed in `themes.index.json`.
 */
data class ThemeIndexEntry(
    val id: String,
    val name: String,
    val category: String,
    val isDark: Boolean,
    val file: String
)

/**
 * UI surface and editor chrome colors matching `theme.schema.json`.
 */
data class ThemeUiColors(
    val windowBackground: String,
    val panelBackground: String,
    val tabActiveBackground: String,
    val tabInactiveBackground: String,
    val statusBarBackground: String,
    val foreground: String,
    val mutedForeground: String,
    val accent: String,
    val border: String,
    val gutterBackground: String,
    val gutterForeground: String,
    val activeLineBackground: String,
    val selectionBackground: String,
    val caret: String,
    val whitespace: String,
    val braceMatch: String
)

/**
 * Syntax token colors matching `theme.schema.json`.
 */
data class ThemeTokenColors(
    val keyword: String,
    val controlKeyword: String,
    val type: String,
    val string: String,
    val number: String,
    val comment: String,
    val operator: String,
    val function: String,
    val variable: String,
    val constant: String,
    val tag: String,
    val attribute: String,
    val regex: String,
    val error: String
)

/**
 * Full theme definition matching `theme.schema.json`.
 */
data class EditorTheme(
    val id: String,
    val name: String,
    val category: String,
    val isDark: Boolean,
    val author: String?,
    val fontFamily: String?,
    val fontSize: Int?,
    val ui: ThemeUiColors,
    val tokens: ThemeTokenColors
)

/**
 * Language syntax definition matching `language.schema.json`.
 */
data class LanguageDefinition(
    val id: String,
    val name: String,
    val scintillaLexer: String,
    val extensions: List<String>,
    val lineComment: String?,
    val blockCommentStart: String?,
    val blockCommentEnd: String?,
    val foldStart: String?,
    val foldEnd: String?,
    val functionRegex: String?,
    val keywords: List<String>,
    val typeKeywords: List<String>,
    val snippets: List<String>
)

/**
 * Lightweight index entry for a language definition.
 */
data class LanguageIndexEntry(
    val id: String,
    val name: String,
    val file: String,
    val extensions: List<String>
)

/**
 * Lazy-loads `themes.index.json`, individual theme JSONs, and language JSONs
 * from Android [AssetManager] (`themes/`, `languages/`) using `org.json.JSONObject`
 * and `org.json.JSONArray` with zero reflection overhead for fast startup on Snapdragon 625.
 *
 * Compatible with Android minSdk 23.
 */
class ThemeAndSyntaxRepository(private val assets: AssetManager) {

    private val lock = Any()

    private var cachedThemeIndex: List<ThemeIndexEntry>? = null
    private val themeCache = HashMap<String, EditorTheme>()

    private var cachedLanguageIndex: List<LanguageIndexEntry>? = null
    private val languageCache = HashMap<String, LanguageDefinition>()
    private val extensionToLanguageId = HashMap<String, String>()

    /**
     * Lazy-loads and caches the theme index from `themes/themes.index.json`
     * (or `themes.index.json`, or falls back to listing `themes/` assets).
     */
    fun getThemeIndex(): List<ThemeIndexEntry> {
        synchronized(lock) {
            cachedThemeIndex?.let { return it }

            val indexJson = readAssetTextOrNull("themes/themes.index.json")
                ?: readAssetTextOrNull("themes.index.json")

            val entries = if (indexJson != null) {
                parseThemeIndex(indexJson)
            } else {
                buildThemeIndexFromAssetList()
            }

            cachedThemeIndex = entries
            return entries
        }
    }

    /**
     * Lazy-loads and caches a single [EditorTheme] by [themeId].
     */
    fun getTheme(themeId: String): EditorTheme? {
        synchronized(lock) {
            themeCache[themeId]?.let { return it }

            val indexEntry = getThemeIndex().firstOrNull { it.id == themeId }
            val candidatePaths = if (indexEntry != null) {
                listOf(
                    normalizeThemePath(indexEntry.file),
                    "themes/${indexEntry.id}.json"
                )
            } else {
                listOf("themes/$themeId.json")
            }

            for (path in candidatePaths) {
                val raw = readAssetTextOrNull(path) ?: continue
                val parsed = parseTheme(JSONObject(raw))
                themeCache[themeId] = parsed
                themeCache[parsed.id] = parsed
                return parsed
            }
            return null
        }
    }

    /**
     * Lazy-loads and caches the language index from `languages/languages.index.json`
     * or by scanning `languages/` asset filenames.
     */
    fun getLanguageIndex(): List<LanguageIndexEntry> {
        synchronized(lock) {
            cachedLanguageIndex?.let { return it }

            val indexJson = readAssetTextOrNull("languages/languages.index.json")
                ?: readAssetTextOrNull("languages.index.json")

            val entries = if (indexJson != null) {
                parseLanguageIndex(indexJson)
            } else {
                buildLanguageIndexFromAssetList()
            }

            for (entry in entries) {
                for (ext in entry.extensions) {
                    val norm = normalizeExtension(ext)
                    if (norm.isNotEmpty()) {
                        extensionToLanguageId[norm] = entry.id
                    }
                }
            }

            cachedLanguageIndex = entries
            return entries
        }
    }

    /**
     * Lazy-loads and caches a single [LanguageDefinition] by [languageId].
     */
    fun getLanguage(languageId: String): LanguageDefinition? {
        synchronized(lock) {
            languageCache[languageId]?.let { return it }

            val indexEntry = getLanguageIndex().firstOrNull { it.id == languageId }
            val candidatePaths = if (indexEntry != null) {
                listOf(
                    normalizeLanguagePath(indexEntry.file),
                    "languages/${indexEntry.id}.json"
                )
            } else {
                listOf("languages/$languageId.json")
            }

            for (path in candidatePaths) {
                val raw = readAssetTextOrNull(path) ?: continue
                val parsed = parseLanguage(JSONObject(raw))
                cacheLanguage(parsed)
                return parsed
            }
            return null
        }
    }

    /**
     * Finds the [LanguageDefinition] matching a file extension (with or without leading dot).
     */
    fun findLanguageForExtension(extension: String): LanguageDefinition? {
        val norm = normalizeExtension(extension)
        if (norm.isEmpty()) return null

        synchronized(lock) {
            getLanguageIndex()
            val mappedId = extensionToLanguageId[norm]
            if (mappedId != null) {
                return getLanguage(mappedId)
            }

            // Fallback: lazy-scan uncached language files if index lacked extension metadata
            for (entry in getLanguageIndex()) {
                if (languageCache.containsKey(entry.id)) continue
                val lang = getLanguage(entry.id) ?: continue
                if (lang.extensions.any { normalizeExtension(it) == norm }) {
                    return lang
                }
            }
            return null
        }
    }

    /**
     * Finds the [LanguageDefinition] for a given [fileName] (e.g. `MainActivity.kt`).
     */
    fun findLanguageForFileName(fileName: String): LanguageDefinition? {
        val dotIdx = fileName.lastIndexOf('.')
        if (dotIdx < 0 || dotIdx == fileName.length - 1) return null
        return findLanguageForExtension(fileName.substring(dotIdx))
    }

    /**
     * Clears all cached themes and languages (e.g., on low-memory callbacks).
     */
    fun clearCache() {
        synchronized(lock) {
            themeCache.clear()
            languageCache.clear()
            extensionToLanguageId.clear()
            cachedThemeIndex = null
            cachedLanguageIndex = null
        }
    }

    companion object {
        /**
         * Parses `#RRGGBB` or `#AARRGGBB` hex color strings into an Android ARGB [Int]
         * without requiring Android's `Color.parseColor` (pure Kotlin, minSdk 23 & JVM safe).
         */
        fun parseColorInt(hex: String?, fallback: Int): Int {
            if (hex.isNullOrBlank()) return fallback
            val cleaned = hex.trim().removePrefix("#")
            return when (cleaned.length) {
                6 -> {
                    val rgb = cleaned.toIntOrNull(16) ?: return fallback
                    (0xFF shl 24) or rgb
                }
                8 -> {
                    cleaned.toLongOrNull(16)?.toInt() ?: fallback
                }
                else -> fallback
            }
        }
    }

    // =========================================================================
    // ASSET READING & JSON PARSING
    // =========================================================================

    private fun readAssetTextOrNull(assetPath: String): String? {
        return try {
            assets.open(assetPath).use { input ->
                BufferedReader(InputStreamReader(input, Charsets.UTF_8), 8192).use { reader ->
                    reader.readText()
                }
            }
        } catch (_: Exception) {
            null
        }
    }

    private fun parseThemeIndex(rawJson: String): List<ThemeIndexEntry> {
        val trimmed = rawJson.trim()
        val array: JSONArray = if (trimmed.startsWith("[")) {
            JSONArray(trimmed)
        } else {
            val root = JSONObject(trimmed)
            root.optJSONArray("themes") ?: root.optJSONArray("items") ?: JSONArray()
        }

        val list = ArrayList<ThemeIndexEntry>(array.length())
        for (i in 0 until array.length()) {
            val obj = array.optJSONObject(i) ?: continue
            val id = obj.optString("id", "").trim()
            if (id.isEmpty()) continue
            val name = obj.optString("name", id)
            val category = obj.optString("category", "General")
            val isDark = obj.optBoolean("isDark", true)
            val file = obj.optString("file", "$id.json")
            list.add(ThemeIndexEntry(id, name, category, isDark, file))
        }
        return list
    }

    private fun buildThemeIndexFromAssetList(): List<ThemeIndexEntry> {
        val files = try {
            assets.list("themes") ?: emptyArray()
        } catch (_: Exception) {
            emptyArray()
        }
        val list = ArrayList<ThemeIndexEntry>()
        for (fileName in files) {
            if (!fileName.endsWith(".json", ignoreCase = true)) continue
            if (fileName.equals("themes.index.json", ignoreCase = true)) continue
            val raw = readAssetTextOrNull("themes/$fileName") ?: continue
            try {
                val obj = JSONObject(raw)
                val id = obj.optString("id", fileName.removeSuffix(".json"))
                val name = obj.optString("name", id)
                val category = obj.optString("category", "General")
                val isDark = obj.optBoolean("isDark", true)
                list.add(ThemeIndexEntry(id, name, category, isDark, fileName))
            } catch (_: Exception) {
                // Skip malformed theme JSON
            }
        }
        return list
    }

    private fun parseTheme(root: JSONObject): EditorTheme {
        val id = root.getString("id")
        val name = root.getString("name")
        val category = root.optString("category", "General")
        val isDark = root.optBoolean("isDark", true)
        val author = root.optString("author", "").ifEmpty { null }
        val fontFamily = root.optString("fontFamily", "").ifEmpty { null }
        val fontSize = if (root.has("fontSize") && !root.isNull("fontSize")) root.optInt("fontSize") else null

        val uiObj = root.getJSONObject("ui")
        val windowBg = uiObj.getString("windowBackground")
        val fg = uiObj.getString("foreground")
        val accent = uiObj.getString("accent")
        val panelBg = uiObj.optString("panelBackground", windowBg)
        val mutedFg = uiObj.optString("mutedForeground", fg)

        val ui = ThemeUiColors(
            windowBackground = windowBg,
            panelBackground = panelBg,
            tabActiveBackground = uiObj.optString("tabActiveBackground", windowBg),
            tabInactiveBackground = uiObj.optString("tabInactiveBackground", panelBg),
            statusBarBackground = uiObj.optString("statusBarBackground", panelBg),
            foreground = fg,
            mutedForeground = mutedFg,
            accent = accent,
            border = uiObj.optString("border", panelBg),
            gutterBackground = uiObj.optString("gutterBackground", windowBg),
            gutterForeground = uiObj.optString("gutterForeground", mutedFg),
            activeLineBackground = uiObj.optString("activeLineBackground", panelBg),
            selectionBackground = uiObj.optString("selectionBackground", accent),
            caret = uiObj.optString("caret", accent),
            whitespace = uiObj.optString("whitespace", mutedFg),
            braceMatch = uiObj.optString("braceMatch", accent)
        )

        val tokObj = root.getJSONObject("tokens")
        val keyword = tokObj.getString("keyword")
        val stringColor = tokObj.getString("string")
        val commentColor = tokObj.getString("comment")
        val numberColor = tokObj.getString("number")

        val tokens = ThemeTokenColors(
            keyword = keyword,
            controlKeyword = tokObj.optString("controlKeyword", keyword),
            type = tokObj.optString("type", keyword),
            string = stringColor,
            number = numberColor,
            comment = commentColor,
            operator = tokObj.optString("operator", fg),
            function = tokObj.optString("function", accent),
            variable = tokObj.optString("variable", fg),
            constant = tokObj.optString("constant", numberColor),
            tag = tokObj.optString("tag", keyword),
            attribute = tokObj.optString("attribute", accent),
            regex = tokObj.optString("regex", stringColor),
            error = tokObj.optString("error", "#F44747")
        )

        return EditorTheme(
            id = id,
            name = name,
            category = category,
            isDark = isDark,
            author = author,
            fontFamily = fontFamily,
            fontSize = fontSize,
            ui = ui,
            tokens = tokens
        )
    }

    private fun parseLanguageIndex(rawJson: String): List<LanguageIndexEntry> {
        val trimmed = rawJson.trim()
        val array: JSONArray = if (trimmed.startsWith("[")) {
            JSONArray(trimmed)
        } else {
            val root = JSONObject(trimmed)
            root.optJSONArray("languages") ?: root.optJSONArray("items") ?: JSONArray()
        }

        val list = ArrayList<LanguageIndexEntry>(array.length())
        for (i in 0 until array.length()) {
            val obj = array.optJSONObject(i) ?: continue
            val id = obj.optString("id", "").trim()
            if (id.isEmpty()) continue
            val name = obj.optString("name", id)
            val file = obj.optString("file", "$id.json")
            val extensions = jsonArrayToStringList(obj.optJSONArray("extensions"))
            list.add(LanguageIndexEntry(id, name, file, extensions))
        }
        return list
    }

    private fun buildLanguageIndexFromAssetList(): List<LanguageIndexEntry> {
        val files = try {
            assets.list("languages") ?: emptyArray()
        } catch (_: Exception) {
            emptyArray()
        }
        val list = ArrayList<LanguageIndexEntry>()
        for (fileName in files) {
            if (!fileName.endsWith(".json", ignoreCase = true)) continue
            if (fileName.equals("languages.index.json", ignoreCase = true)) continue
            val id = fileName.removeSuffix(".json")
            list.add(LanguageIndexEntry(id, id, fileName, emptyList()))
        }
        return list
    }

    private fun parseLanguage(root: JSONObject): LanguageDefinition {
        val id = root.getString("id")
        val name = root.getString("name")
        val scintillaLexer = root.optString("scintillaLexer", "")
        val extensions = jsonArrayToStringList(root.optJSONArray("extensions"))

        return LanguageDefinition(
            id = id,
            name = name,
            scintillaLexer = scintillaLexer,
            extensions = extensions,
            lineComment = root.optString("lineComment", "").ifEmpty { null },
            blockCommentStart = root.optString("blockCommentStart", "").ifEmpty { null },
            blockCommentEnd = root.optString("blockCommentEnd", "").ifEmpty { null },
            foldStart = root.optString("foldStart", "").ifEmpty { null },
            foldEnd = root.optString("foldEnd", "").ifEmpty { null },
            functionRegex = root.optString("functionRegex", "").ifEmpty { null },
            keywords = jsonArrayToStringList(root.optJSONArray("keywords")),
            typeKeywords = jsonArrayToStringList(root.optJSONArray("typeKeywords")),
            snippets = jsonArrayToStringList(root.optJSONArray("snippets"))
        )
    }

    private fun cacheLanguage(lang: LanguageDefinition) {
        languageCache[lang.id] = lang
        for (ext in lang.extensions) {
            val norm = normalizeExtension(ext)
            if (norm.isNotEmpty()) {
                extensionToLanguageId[norm] = lang.id
            }
        }
    }

    private fun jsonArrayToStringList(arr: JSONArray?): List<String> {
        if (arr == null || arr.length() == 0) return emptyList()
        val list = ArrayList<String>(arr.length())
        for (i in 0 until arr.length()) {
            val item = arr.optString(i, "")
            if (item.isNotEmpty()) list.add(item)
        }
        return list
    }

    private fun normalizeThemePath(file: String): String {
        val cleaned = file.trimStart('/')
        return if (cleaned.startsWith("themes/")) cleaned else "themes/$cleaned"
    }

    private fun normalizeLanguagePath(file: String): String {
        val cleaned = file.trimStart('/')
        return if (cleaned.startsWith("languages/")) cleaned else "languages/$cleaned"
    }

    private fun normalizeExtension(ext: String): String {
        val trimmed = ext.trim().lowercase(Locale.US)
        if (trimmed.isEmpty()) return ""
        return if (trimmed.startsWith(".")) trimmed else ".$trimmed"
    }
}
