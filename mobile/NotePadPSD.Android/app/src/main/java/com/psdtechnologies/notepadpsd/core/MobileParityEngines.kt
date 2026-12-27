package com.psdtechnologies.notepadpsd.core

import org.w3c.dom.Element
import org.w3c.dom.Node
import org.xml.sax.InputSource
import java.io.StringReader
import java.security.MessageDigest
import java.text.SimpleDateFormat
import java.util.Date
import java.util.Locale
import java.util.Random
import java.util.TimeZone
import java.util.UUID
import java.util.zip.CRC32
import javax.xml.parsers.DocumentBuilderFactory
import javax.xml.xpath.XPathConstants
import javax.xml.xpath.XPathExpressionException
import javax.xml.xpath.XPathFactory
import kotlin.math.ln

// =============================================================================
// 1. MACRO ENGINE
// =============================================================================

/**
 * Represents a single recorded or scripted macro operation.
 */
data class MacroStep(
    val action: String,
    val argument: String? = null
)

/**
 * Records and replays sequences of [MacroStep] transformations on document text.
 * Compatible with Android minSdk 23.
 */
class MobileMacroEngine {

    var isRecording: Boolean = false
        private set

    private val recordedSteps = ArrayList<MacroStep>()

    fun startRecording() {
        recordedSteps.clear()
        isRecording = true
    }

    fun stopRecording(): List<MacroStep> {
        isRecording = false
        return recordedSteps.toList()
    }

    fun getRecordedSteps(): List<MacroStep> = recordedSteps.toList()

    fun recordStep(step: MacroStep) {
        if (isRecording) {
            recordedSteps.add(step)
        }
    }

    fun play(steps: List<MacroStep>, repeatCount: Int = 1, currentText: String): String {
        val runs = repeatCount.coerceAtLeast(0)
        if (runs == 0 || steps.isEmpty()) return currentText
        var text = currentText
        for (i in 0 until runs) {
            for (step in steps) {
                text = applyStep(text, step)
            }
        }
        return text
    }

    private fun applyStep(text: String, step: MacroStep): String {
        val arg = step.argument.orEmpty()
        return when (step.action.trim().lowercase(Locale.US)) {
            "insert", "inserttext", "append" -> text + arg
            "prepend" -> arg + text
            "newline" -> text + "\n"
            "clear" -> ""
            "replace", "replaceall" -> {
                val pair = splitTwoArgs(arg) ?: return text
                SearchEngine.replaceAll(
                    text,
                    SearchOptions(query = pair.first, mode = SearchMode.NORMAL, matchCase = true),
                    pair.second
                ).text
            }
            "replaceregex" -> {
                val pair = splitTwoArgs(arg) ?: return text
                SearchEngine.replaceAll(
                    text,
                    SearchOptions(query = pair.first, mode = SearchMode.REGEX, matchCase = true),
                    pair.second
                ).text
            }
            "trim" -> FormatterEngine.trimLines(text)
            "trimleading" -> FormatterEngine.trimLeading(text)
            "trimtrailing" -> FormatterEngine.trimTrailing(text)
            "upper", "touppercase" -> FormatterEngine.toUpperCase(text)
            "lower", "tolowercase" -> FormatterEngine.toLowerCase(text)
            "title", "totitlecase" -> FormatterEngine.toTitleCase(text)
            "sortasc" -> FormatterEngine.sortLinesAsc(text)
            "sortdesc" -> FormatterEngine.sortLinesDesc(text)
            "removeemptylines" -> FormatterEngine.removeEmptyLines(text, true)
            "removeduplicatelines" -> FormatterEngine.removeDuplicateLines(text, true)
            "formatjson" -> runCatching { FormatterEngine.formatJson(text) }.getOrDefault(text)
            "minifyjson" -> runCatching { FormatterEngine.minifyJson(text) }.getOrDefault(text)
            "formatxml" -> FormatterEngine.formatXmlOrHtml(text)
            "formatsql" -> FormatterEngine.formatSql(text)
            "base64encode" -> FormatterEngine.encodeBase64(text)
            "base64decode" -> runCatching { FormatterEngine.decodeBase64(text) }.getOrDefault(text)
            "prefixlines" -> splitLinesNormalized(text).joinToString("\n") { arg + it }
            "suffixlines" -> splitLinesNormalized(text).joinToString("\n") { it + arg }
            "deletelinescontaining" -> splitLinesNormalized(text).filterNot { it.contains(arg) }.joinToString("\n")
            "keeplinescontaining" -> splitLinesNormalized(text).filter { it.contains(arg) }.joinToString("\n")
            else -> text
        }
    }

    private fun splitTwoArgs(arg: String): Pair<String, String>? {
        val pipeIdx = arg.indexOf("||")
        if (pipeIdx >= 0) {
            return arg.substring(0, pipeIdx) to arg.substring(pipeIdx + 2)
        }
        val arrowIdx = arg.indexOf("=>")
        if (arrowIdx >= 0) {
            return arg.substring(0, arrowIdx) to arg.substring(arrowIdx + 2)
        }
        return null
    }
}

// =============================================================================
// 2. DATA CONVERTER & DOCUMENT ANALYTICS
// =============================================================================

/**
 * Statistical and information-theoretic analysis of a text document.
 */
data class DocumentAnalyticsResult(
    val lines: Int,
    val nonEmptyLines: Int,
    val words: Int,
    val uniqueWords: Int,
    val characters: Int,
    val longestLine: Int,
    val readingTimeMinutes: Double,
    val shannonEntropy: Double,
    val topWords: List<Pair<String, Int>>
)

/**
 * Document analytics, JSON <-> XML, JSON <-> YAML, and XPath evaluation utilities.
 * Pure Kotlin + standard javax.xml; compatible with Android minSdk 23 and JVM unit tests.
 */
object DataConverterAndAnalytics {

    private val WORD_REGEX = Regex("[A-Za-z0-9_']+")
    private const val WORDS_PER_MINUTE = 200.0

    fun analyzeDocument(text: String): DocumentAnalyticsResult {
        if (text.isEmpty()) {
            return DocumentAnalyticsResult(
                lines = 0,
                nonEmptyLines = 0,
                words = 0,
                uniqueWords = 0,
                characters = 0,
                longestLine = 0,
                readingTimeMinutes = 0.0,
                shannonEntropy = 0.0,
                topWords = emptyList()
            )
        }

        val lineList = splitLinesNormalized(text)
        val nonEmpty = lineList.count { it.isNotBlank() }
        val longest = lineList.maxOfOrNull { it.length } ?: 0

        val freq = HashMap<String, Int>()
        var wordCount = 0
        for (match in WORD_REGEX.findAll(text)) {
            wordCount++
            val w = match.value.lowercase(Locale.US)
            freq[w] = (freq[w] ?: 0) + 1
        }

        val topWords = freq.entries
            .sortedWith(compareByDescending<Map.Entry<String, Int>> { it.value }.thenBy { it.key })
            .take(10)
            .map { it.key to it.value }

        val entropy = computeShannonEntropy(text)
        val readingMinutes = wordCount / WORDS_PER_MINUTE

        return DocumentAnalyticsResult(
            lines = lineList.size,
            nonEmptyLines = nonEmpty,
            words = wordCount,
            uniqueWords = freq.size,
            characters = text.length,
            longestLine = longest,
            readingTimeMinutes = readingMinutes,
            shannonEntropy = entropy,
            topWords = topWords
        )
    }

    fun jsonToXml(json: String, rootName: String = "Root"): String {
        val parsed = SimpleJsonCodec.parse(json)
        val safeRoot = sanitizeXmlTag(rootName.ifBlank { "Root" })
        val sb = StringBuilder()
        sb.append("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n")
        writeXmlNode(sb, safeRoot, parsed, 0)
        return sb.toString().trimEnd('\n')
    }

    fun xmlToJson(xml: String): String {
        val doc = parseXmlDocument(xml)
        val root = doc.documentElement
        val rootObj = LinkedHashMap<String, Any?>()
        rootObj[root.tagName] = elementToValue(root)
        return SimpleJsonCodec.stringify(rootObj, indentSpaces = 2)
    }

    fun jsonToYaml(json: String): String {
        val parsed = SimpleJsonCodec.parse(json)
        val sb = StringBuilder()
        writeYamlValue(sb, parsed, indent = 0, isListItemRoot = false)
        return sb.toString().trimEnd('\n')
    }

    fun yamlToJson(yaml: String): String {
        val parsed = SimpleYamlParser.parse(yaml)
        return SimpleJsonCodec.stringify(parsed, indentSpaces = 2)
    }

    fun evaluateXPath(xml: String, xpathExpr: String): List<String> {
        require(xpathExpr.isNotBlank()) { "XPath expression must not be empty" }
        val doc = parseXmlDocument(xml)
        val xpath = XPathFactory.newInstance().newXPath()
        val compiled = xpath.compile(xpathExpr)
        return try {
            val nodeList = compiled.evaluate(doc, XPathConstants.NODESET) as org.w3c.dom.NodeList
            val results = ArrayList<String>(nodeList.length)
            for (i in 0 until nodeList.length) {
                val node = nodeList.item(i)
                val value = when (node.nodeType) {
                    Node.ATTRIBUTE_NODE -> node.nodeValue
                    else -> node.textContent
                }
                if (value != null) {
                    results.add(value)
                }
            }
            results
        } catch (_: XPathExpressionException) {
            val scalar = compiled.evaluate(doc, XPathConstants.STRING) as? String
            if (scalar.isNullOrEmpty()) emptyList() else listOf(scalar)
        }
    }

    // -------------------------------------------------------------------------
    // Internal Analytics, XML & YAML Helpers
    // -------------------------------------------------------------------------

    private fun computeShannonEntropy(text: String): Double {
        if (text.isEmpty()) return 0.0
        val counts = HashMap<Char, Int>()
        for (c in text) {
            counts[c] = (counts[c] ?: 0) + 1
        }
        val len = text.length.toDouble()
        var entropy = 0.0
        for (count in counts.values) {
            val p = count / len
            entropy -= p * (ln(p) / ln(2.0))
        }
        return entropy
    }

    private fun parseXmlDocument(xml: String): org.w3c.dom.Document {
        val factory = DocumentBuilderFactory.newInstance()
        factory.isNamespaceAware = false
        trySetFeature(factory, "http://apache.org/xml/features/disallow-doctype-decl", true)
        trySetFeature(factory, "http://xml.org/sax/features/external-general-entities", false)
        trySetFeature(factory, "http://xml.org/sax/features/external-parameter-entities", false)
        val builder = factory.newDocumentBuilder()
        return builder.parse(InputSource(StringReader(xml)))
    }

    private fun trySetFeature(factory: DocumentBuilderFactory, feature: String, value: Boolean) {
        try {
            factory.setFeature(feature, value)
        } catch (_: Exception) {
            // Ignore if underlying parser implementation does not support this feature
        }
    }

    private fun elementToValue(element: Element): Any? {
        val result = LinkedHashMap<String, Any?>()
        val attrs = element.attributes
        for (i in 0 until attrs.length) {
            val attr = attrs.item(i)
            result["@${attr.nodeName}"] = attr.nodeValue
        }

        val childElements = ArrayList<Element>()
        val textParts = StringBuilder()
        val children = element.childNodes
        for (i in 0 until children.length) {
            val child = children.item(i)
            when (child.nodeType) {
                Node.ELEMENT_NODE -> childElements.add(child as Element)
                Node.TEXT_NODE, Node.CDATA_SECTION_NODE -> textParts.append(child.nodeValue ?: "")
            }
        }

        if (childElements.isEmpty()) {
            val text = textParts.toString().trim()
            if (result.isEmpty()) {
                return text
            }
            if (text.isNotEmpty()) {
                result["#text"] = text
            }
            return result
        }

        val grouped = LinkedHashMap<String, MutableList<Any?>>()
        for (child in childElements) {
            grouped.getOrPut(child.tagName) { ArrayList() }.add(elementToValue(child))
        }
        for ((tag, items) in grouped) {
            result[tag] = if (items.size == 1) items[0] else items
        }

        val strayText = textParts.toString().trim()
        if (strayText.isNotEmpty()) {
            result["#text"] = strayText
        }
        return result
    }

    private fun writeXmlNode(sb: StringBuilder, tagName: String, value: Any?, depth: Int) {
        val indent = "  ".repeat(depth)
        when (value) {
            null -> sb.append(indent).append('<').append(tagName).append(" />\n")
            is Map<*, *> -> {
                if (value.isEmpty()) {
                    sb.append(indent).append('<').append(tagName).append(" />\n")
                } else {
                    sb.append(indent).append('<').append(tagName).append(">\n")
                    for ((k, v) in value) {
                        val childTag = sanitizeXmlTag(k?.toString() ?: "entry")
                        writeXmlNode(sb, childTag, v, depth + 1)
                    }
                    sb.append(indent).append("</").append(tagName).append(">\n")
                }
            }
            is List<*> -> {
                if (value.isEmpty()) {
                    sb.append(indent).append('<').append(tagName).append(" />\n")
                } else {
                    sb.append(indent).append('<').append(tagName).append(">\n")
                    for (item in value) {
                        writeXmlNode(sb, "item", item, depth + 1)
                    }
                    sb.append(indent).append("</").append(tagName).append(">\n")
                }
            }
            else -> {
                sb.append(indent)
                    .append('<').append(tagName).append('>')
                    .append(escapeXml(value.toString()))
                    .append("</").append(tagName).append(">\n")
            }
        }
    }

    private fun sanitizeXmlTag(raw: String): String {
        val cleaned = raw.replace(Regex("[^A-Za-z0-9_.-]"), "_")
        if (cleaned.isEmpty()) return "node"
        return if (cleaned[0].isDigit() || cleaned[0] == '-' || cleaned[0] == '.') "_$cleaned" else cleaned
    }

    private fun escapeXml(text: String): String {
        val sb = StringBuilder(text.length)
        for (c in text) {
            when (c) {
                '&' -> sb.append("&amp;")
                '<' -> sb.append("&lt;")
                '>' -> sb.append("&gt;")
                '"' -> sb.append("&quot;")
                '\'' -> sb.append("&apos;")
                else -> sb.append(c)
            }
        }
        return sb.toString()
    }

    private fun writeYamlValue(sb: StringBuilder, value: Any?, indent: Int, isListItemRoot: Boolean) {
        val pad = "  ".repeat(indent)
        when (value) {
            null -> sb.append("null\n")
            is Boolean, is Number -> sb.append(value.toString()).append('\n')
            is String -> sb.append(formatYamlScalar(value)).append('\n')
            is Map<*, *> -> {
                if (value.isEmpty()) {
                    sb.append("{}\n")
                    return
                }
                var first = true
                for ((k, v) in value) {
                    if (!first || !isListItemRoot) {
                        sb.append(pad)
                    }
                    first = false
                    val keyStr = formatYamlKey(k?.toString().orEmpty())
                    when (v) {
                        is Map<*, *> -> {
                            if (v.isEmpty()) {
                                sb.append(keyStr).append(": {}\n")
                            } else {
                                sb.append(keyStr).append(":\n")
                                writeYamlValue(sb, v, indent + 1, false)
                            }
                        }
                        is List<*> -> {
                            if (v.isEmpty()) {
                                sb.append(keyStr).append(": []\n")
                            } else {
                                sb.append(keyStr).append(":\n")
                                writeYamlValue(sb, v, indent + 1, false)
                            }
                        }
                        else -> {
                            sb.append(keyStr).append(": ")
                            writeYamlValue(sb, v, indent + 1, false)
                        }
                    }
                }
            }
            is List<*> -> {
                if (value.isEmpty()) {
                    sb.append("[]\n")
                    return
                }
                for (item in value) {
                    sb.append(pad).append("- ")
                    when (item) {
                        is Map<*, *> -> {
                            if (item.isEmpty()) {
                                sb.append("{}\n")
                            } else {
                                writeYamlValue(sb, item, indent + 1, isListItemRoot = true)
                            }
                        }
                        is List<*> -> {
                            if (item.isEmpty()) {
                                sb.append("[]\n")
                            } else {
                                sb.append('\n')
                                writeYamlValue(sb, item, indent + 1, false)
                            }
                        }
                        else -> writeYamlValue(sb, item, indent + 1, false)
                    }
                }
            }
            else -> sb.append(formatYamlScalar(value.toString())).append('\n')
        }
    }

    private fun formatYamlKey(key: String): String {
        return if (key.isEmpty() || key.any { it == ':' || it == '#' || it == '\n' || it == '"' || it == '\'' }) {
            "\"${FormatterEngine.escapeJsonString(key)}\""
        } else {
            key
        }
    }

    private fun formatYamlScalar(value: String): String {
        val needsQuotes = value.isEmpty() ||
            value.trim() != value ||
            value == "true" || value == "false" || value == "null" || value == "~" ||
            value.toDoubleOrNull() != null ||
            value.contains(": ") || value.contains('#') || value.contains('\n') ||
            value.startsWith('-') || value.startsWith('[') || value.startsWith('{') ||
            value.startsWith('"') || value.startsWith('\'')
        return if (needsQuotes) {
            "\"${FormatterEngine.escapeJsonString(value)}\""
        } else {
            value
        }
    }
}

// =============================================================================
// 3. BUILT-IN PLUGINS CATALOG (100 TOOLS)
// =============================================================================

/**
 * Metadata and execution handler for a built-in Notepad++-compatible plugin tool.
 * Execute returns Pair(newTextOrNull, notificationOrNull).
 */
data class BuiltInPluginEntry(
    val index: Int,
    val id: String,
    val name: String,
    val category: String,
    val description: String,
    val execute: (String) -> Pair<String?, String?>
)

/**
 * Built-in catalog of 100 Notepad++-style plugins matching PC's BuiltInPluginsPack.
 * Reuses [FormatterEngine] and [SearchEngine]. Compatible with Android minSdk 23.
 */
object BuiltInPluginsCatalog {

    private val entries: List<BuiltInPluginEntry> by lazy { buildCatalog() }

    fun getAll(): List<BuiltInPluginEntry> = entries

    private fun buildCatalog(): List<BuiltInPluginEntry> {
        var idx = 1
        val list = ArrayList<BuiltInPluginEntry>(100)
        fun add(
            id: String,
            name: String,
            category: String,
            description: String,
            exec: (String) -> Pair<String?, String?>
        ) {
            list.add(BuiltInPluginEntry(idx++, id, name, category, description, exec))
        }

        // 1-15: XML & Markup
        add("xml.pretty", "XML Tools - Pretty Print", "XML & Markup", "Format XML with indentation") { text ->
            transform(text) { FormatterEngine.formatXmlOrHtml(it) }
        }
        add("xml.linearize", "XML Tools - Linearize", "XML & Markup", "Collapse XML onto a single line") { text ->
            transform(text) { Regex(">\\s+<").replace(it, "><").trim() }
        }
        add("xml.validate", "XML Tools - Validate Syntax", "XML & Markup", "Validate well-formed XML") { text ->
            try {
                DataConverterAndAnalytics.evaluateXPath(text, "/")
                null to "XML is well-formed and valid."
            } catch (ex: Exception) {
                null to "XML validation error: ${ex.message}"
            }
        }
        add("xml.escape", "XML Tools - Escape Entities", "XML & Markup", "Escape < > & \" ' to XML entities") { text ->
            transform(text, ::escapeXmlEntities)
        }
        add("xml.unescape", "XML Tools - Unescape Entities", "XML & Markup", "Decode XML entities to text") { text ->
            transform(text, ::unescapeXmlEntities)
        }
        add("html.tidy", "HTML Tidy - Pretty Print", "XML & Markup", "Format HTML indentation") { text ->
            transform(text) { FormatterEngine.formatXmlOrHtml(it) }
        }
        add("html.strip", "HTML Strip Tags", "XML & Markup", "Remove all HTML/XML tags") { text ->
            transform(text) {
                SearchEngine.replaceAll(it, SearchOptions("<[^>]+>", SearchMode.REGEX), "").text
            }
        }
        add("html.br", "HTML Wrap Lines in <p>", "XML & Markup", "Wrap each non-empty line in <p>...</p>") { text ->
            transformLines(text) { line -> if (line.isBlank()) line else "<p>$line</p>" }
        }
        add("svg.format", "SVG Optimizer / Format", "XML & Markup", "Format SVG markup cleanly") { text ->
            transform(text) { FormatterEngine.formatXmlOrHtml(it) }
        }
        add("xaml.format", "XAML Styler / Format", "XML & Markup", "Format XAML layout markup") { text ->
            transform(text) { FormatterEngine.formatXmlOrHtml(it) }
        }
        add("md.format", "Markdown++ Normalize", "XML & Markup", "Normalize Markdown headings and spacing") { text ->
            transform(text, ::normalizeMarkdown)
        }
        add("md.toc", "Markdown TOC Generator", "XML & Markup", "Generate Table of Contents from # headings") { text ->
            transform(text, ::insertMarkdownToc)
        }
        add("md.table", "CSV to Markdown Table", "XML & Markup", "Convert CSV lines into a Markdown table") { text ->
            transform(text, ::csvToMarkdownTable)
        }
        add("md.boldLines", "Markdown Bullet List", "XML & Markup", "Prefix selected lines with '- '") { text ->
            transformLines(text) { line -> if (line.isBlank()) line else "- ${line.trimStart()}" }
        }
        add("xml.attrSort", "XML Tag Summary", "XML & Markup", "Count unique XML/HTML tags in document") { text ->
            summarizePattern(text, "<([A-Za-z_][\\w:-]*)", "XML/HTML Tag Counts")
        }

        // 16-30: JSON & Data
        add("json.viewer", "JSON Viewer - Format (2 Spaces)", "JSON & Data", "Pretty-print JSON with 2-space indent") { text ->
            transformWithNotice(text, "Formatted JSON (2 spaces).") {
                FormatterEngine.formatJson(it, JsonIndent.TWO_SPACES)
            }
        }
        add("json.format4", "JSON Viewer - Format (4 Spaces)", "JSON & Data", "Pretty-print JSON with 4-space indent") { text ->
            transformWithNotice(text, "Formatted JSON (4 spaces).") {
                FormatterEngine.formatJson(it, JsonIndent.FOUR_SPACES)
            }
        }
        add("json.minify", "JSON Viewer - Compress / Minify", "JSON & Data", "Minify JSON to compact form") { text ->
            transformWithNotice(text, "Minified JSON.") { FormatterEngine.minifyJson(it) }
        }
        add("json.sort", "JSON Sort Keys Recursively", "JSON & Data", "Sort all JSON object keys alphabetically") { text ->
            transformWithNotice(text, "Sorted JSON keys.") { FormatterEngine.sortJsonKeys(it) }
        }
        add("json.validate", "JSON Syntax Validator", "JSON & Data", "Validate JSON with line/column diagnostics") { text ->
            val r = FormatterEngine.validateJson(text)
            if (r.isValid) {
                null to "JSON is valid."
            } else {
                null to "JSON error at Ln ${r.line}, Col ${r.column}: ${r.errorMessage}"
            }
        }
        add("json.stripJsonc", "JSONC Comment Stripper", "JSON & Data", "Strip // and /* */ comments from JSONC") { text ->
            transformWithNotice(text, "Stripped JSONC comments.") {
                FormatterEngine.formatJson(FormatterEngine.stripJsoncComments(it))
            }
        }
        add("json.escape", "JSON String Escape", "JSON & Data", "Escape text for JSON string literal") { text ->
            transform(text) { FormatterEngine.escapeJsonString(it) }
        }
        add("json.unescape", "JSON String Unescape", "JSON & Data", "Unescape JSON string literal") { text ->
            transform(text) { FormatterEngine.unescapeJsonString(it) }
        }
        add("yaml.format", "YAML Formatter", "JSON & Data", "Normalize YAML indentation and spacing") { text ->
            transform(text) { DataConverterAndAnalytics.jsonToYaml(DataConverterAndAnalytics.yamlToJson(it)) }
        }
        add("csv.toJson", "CSV to JSON Array", "JSON & Data", "Convert headered CSV into JSON array") { text ->
            transform(text, ::csvToJson)
        }
        add("tsv.toCsv", "TSV to CSV Converter", "JSON & Data", "Convert tab-separated values to CSV") { text ->
            transform(text) { it.replace('\t', ',') }
        }
        add("csv.toTsv", "CSV to TSV Converter", "JSON & Data", "Convert comma-separated values to TSV") { text ->
            transform(text) { it.replace(',', '\t') }
        }
        add("ini.sort", "INI / .env Sort Keys", "JSON & Data", "Sort key=value lines alphabetically") { text ->
            transform(text) { FormatterEngine.sortLinesAsc(it) }
        }
        add("query.toJson", "QueryString to JSON", "JSON & Data", "Parse URL query parameters into JSON") { text ->
            transform(text, ::queryStringToJson)
        }
        add("sql.format", "Poor Man's T-SQL Formatter", "JSON & Data", "Format SQL clauses and uppercase keywords") { text ->
            transform(text) { FormatterEngine.formatSql(it) }
        }

        // 31-55: TextFX & Editing
        add("textfx.sortAsc", "TextFX Sort Lines Asc", "TextFX & Editing", "Sort lines ascending (case-sensitive)") { text ->
            transform(text) { FormatterEngine.sortLinesAsc(it, ignoreCase = false) }
        }
        add("textfx.sortDesc", "TextFX Sort Lines Desc", "TextFX & Editing", "Sort lines descending") { text ->
            transform(text) { FormatterEngine.sortLinesDesc(it, ignoreCase = false) }
        }
        add("textfx.sortUnique", "TextFX Sort Unique Lines", "TextFX & Editing", "Sort lines and remove duplicates") { text ->
            transform(text) {
                FormatterEngine.removeDuplicateLines(FormatterEngine.sortLinesAsc(it), preserveOrder = true)
            }
        }
        add("textfx.zapGremlins", "TextFX Zap Gremlins", "TextFX & Editing", "Strip non-printable control characters") { text ->
            transform(text) { s ->
                s.filter { c -> c == '\r' || c == '\n' || c == '\t' || !c.isISOControl() }
            }
        }
        add("textfx.asciiOnly", "TextFX Strip Non-ASCII", "TextFX & Editing", "Remove non-ASCII characters") { text ->
            transform(text) { s -> s.filter { it.code <= 127 } }
        }
        add("textfx.quoteDouble", "TextFX Quote Lines (\")", "TextFX & Editing", "Wrap each line in double quotes") { text ->
            transformLines(text) { "\"$it\"" }
        }
        add("textfx.quoteSingle", "TextFX Quote Lines (')", "TextFX & Editing", "Wrap each line in single quotes") { text ->
            transformLines(text) { "'$it'" }
        }
        add("textfx.unquote", "TextFX Unquote Lines", "TextFX & Editing", "Remove surrounding quotes on each line") { text ->
            transformLines(text) { it.trim().trim('"', '\'') }
        }
        add("textfx.addLineNums", "TextFX Insert Line Numbers", "TextFX & Editing", "Prefix every line with 1-based line number") { text ->
            transform(text) { s ->
                val lines = splitLinesNormalized(s)
                val width = lines.size.toString().length
                lines.mapIndexed { i, line -> "${(i + 1).toString().padStart(width, ' ')}: $line" }
                    .joinToString("\n")
            }
        }
        add("textfx.stripLineNums", "TextFX Strip Line Numbers", "TextFX & Editing", "Remove leading numeric prefixes") { text ->
            transformLines(text) { it.replace(Regex("^\\s*\\d+[:.\\)\\s]+\\s*"), "") }
        }
        add("textfx.reverseLines", "TextFX Reverse Line Order", "TextFX & Editing", "Reverse order of all lines") { text ->
            transform(text) { splitLinesNormalized(it).reversed().joinToString("\n") }
        }
        add("textfx.shuffleLines", "TextFX Shuffle Lines", "TextFX & Editing", "Randomly shuffle lines") { text ->
            transform(text) {
                val listLines = splitLinesNormalized(it).toMutableList()
                listLines.shuffle(Random())
                listLines.joinToString("\n")
            }
        }
        add("textfx.dedup", "TextFX Remove Duplicates", "TextFX & Editing", "Remove duplicate lines preserving order") { text ->
            transform(text) { FormatterEngine.removeDuplicateLines(it, preserveOrder = true) }
        }
        add("textfx.dedupConsec", "TextFX Remove Consec Duplicates", "TextFX & Editing", "Remove consecutive duplicate lines") { text ->
            transform(text) { s ->
                val lines = splitLinesNormalized(s)
                val out = ArrayList<String>(lines.size)
                for (line in lines) {
                    if (out.isEmpty() || out.last() != line) {
                        out.add(line)
                    }
                }
                out.joinToString("\n")
            }
        }
        add("textfx.removeEmpty", "TextFX Remove Empty Lines", "TextFX & Editing", "Delete blank and whitespace-only lines") { text ->
            transform(text) { FormatterEngine.removeEmptyLines(it, trimWhitespaceOnly = true) }
        }
        add("textfx.collapseBlank", "TextFX Collapse Blank Lines", "TextFX & Editing", "Collapse multiple blank lines into one") { text ->
            transform(text) {
                SearchEngine.replaceAll(it, SearchOptions("(\\r?\\n){3,}", SearchMode.REGEX), "\n\n").text
            }
        }
        add("textfx.wrap80", "TextFX Wrap Lines (80 cols)", "TextFX & Editing", "Hard-wrap lines at 80 characters") { text ->
            transform(text) { wrapLinesAt(it, 80) }
        }
        add("textfx.unwrap", "TextFX Join / Unwrap Lines", "TextFX & Editing", "Join lines with single spaces") { text ->
            transform(text) { splitLinesNormalized(it).map { l -> l.trim() }.filter { l -> l.isNotEmpty() }.joinToString(" ") }
        }
        add("textfx.trimBoth", "TextFX Trim All Whitespace", "TextFX & Editing", "Trim leading and trailing spaces per line") { text ->
            transform(text) { FormatterEngine.trimLines(it) }
        }
        add("textfx.camelCase", "Case Converter - camelCase", "TextFX & Editing", "Convert identifiers to camelCase") { text ->
            transform(text) { FormatterEngine.toCamelCase(it) }
        }
        add("textfx.snakeCase", "Case Converter - snake_case", "TextFX & Editing", "Convert identifiers to snake_case") { text ->
            transform(text) { FormatterEngine.toSnakeCase(it) }
        }
        add("textfx.kebabCase", "Case Converter - kebab-case", "TextFX & Editing", "Convert identifiers to kebab-case") { text ->
            transform(text) { FormatterEngine.toSnakeCase(it).replace('_', '-') }
        }
        add("textfx.titleCase", "Case Converter - Title Case", "TextFX & Editing", "Convert text to Title Case") { text ->
            transform(text) { FormatterEngine.toTitleCase(it) }
        }
        add("textfx.invertCase", "Case Converter - iNVERT cASE", "TextFX & Editing", "Invert character casing") { text ->
            transform(text) { FormatterEngine.invertCase(it) }
        }
        add("textfx.smartQuotes", "Smart Quotes to ASCII", "TextFX & Editing", "Replace curly quotes and dashes with ASCII") { text ->
            transform(text) {
                it.replace('\u201C', '"')
                    .replace('\u201D', '"')
                    .replace('\u2018', '\'')
                    .replace('\u2019', '\'')
                    .replace('\u2014', '-')
                    .replace('\u2013', '-')
            }
        }

        // 56-75: Code & Analysis
        add("code.jsFormat", "JSTool / JSMin - Format JS", "Code & Analysis", "Format JavaScript/TypeScript code") { text ->
            transform(text) { FormatterEngine.formatBraceLanguage(it) }
        }
        add("code.jsMinify", "JSMin - Minify JS", "Code & Analysis", "Strip comments and extra whitespace from JS") { text ->
            transform(text, ::minifyBraceCode)
        }
        add("code.cssFormat", "CSS Pretty Print", "Code & Analysis", "Format CSS/SCSS stylesheets") { text ->
            transform(text) { FormatterEngine.formatBraceLanguage(it) }
        }
        add("code.cssMinify", "CSS Minifier", "Code & Analysis", "Minify CSS stylesheet") { text ->
            transform(text, ::minifyBraceCode)
        }
        add("code.csFormat", "C# Code Formatter", "Code & Analysis", "Format C# source code") { text ->
            transform(text) { FormatterEngine.formatBraceLanguage(it) }
        }
        add("code.pyFormat", "Python PEP-8 Indenter", "Code & Analysis", "Normalize Python indentation") { text ->
            transform(text) { it.replace("\t", "    ") }
        }
        add("code.alignEq", "CodeAlignment - Align on '='", "Code & Analysis", "Align assignment operators vertically") { text ->
            transform(text) { alignOnDelimiter(it, "=") }
        }
        add("code.alignColon", "CodeAlignment - Align on ':'", "Code & Analysis", "Align colons vertically") { text ->
            transform(text) { alignOnDelimiter(it, ":") }
        }
        add("code.alignComma", "CodeAlignment - Align on ','", "Code & Analysis", "Align CSV/list columns on commas") { text ->
            transform(text) { alignOnDelimiter(it, ",") }
        }
        add("code.brackets", "BracketsCheck - Balance Audit", "Code & Analysis", "Check (), {}, [] balance in document") { text ->
            null to checkBrackets(text)
        }
        add("code.stripCComments", "Strip C-Style Comments", "Code & Analysis", "Remove // and /* */ comments") { text ->
            transform(text) { FormatterEngine.stripJsoncComments(it) }
        }
        add("code.stripHashComments", "Strip Hash (#) Comments", "Code & Analysis", "Remove # comments") { text ->
            transformLines(text) { it.replace(Regex("#.*$"), "").trimEnd() }
        }
        add("analyze.urls", "AnalyzePlugin - Extract URLs", "Code & Analysis", "List all http/https URLs in document") { text ->
            extractMatches(text, "https?://[^\\s\"'<>]+", "Extracted URLs")
        }
        add("analyze.emails", "AnalyzePlugin - Extract Emails", "Code & Analysis", "List all email addresses in document") { text ->
            extractMatches(text, "[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\\.[A-Za-z]{2,}", "Extracted Emails")
        }
        add("analyze.ips", "AnalyzePlugin - Extract IPv4", "Code & Analysis", "List all IPv4 addresses in document") { text ->
            extractMatches(text, "\\b(?:\\d{1,3}\\.){3}\\d{1,3}\\b", "Extracted IPv4 Addresses")
        }
        add("analyze.numbers", "AnalyzePlugin - Sum All Numbers", "Code & Analysis", "Sum all numeric values in document") { text ->
            null to sumNumbers(text)
        }
        add("analyze.wordFreq", "Text Analysis - Word Frequency", "Code & Analysis", "Show Top 10 most frequent words") { text ->
            summarizePattern(text, "\\b([A-Za-z_][A-Za-z0-9_]{2,})\\b", "Top Words")
        }
        add("analyze.lineLen", "Text Analysis - Max Line Length", "Code & Analysis", "Report longest line and average length") { text ->
            val lines = splitLinesNormalized(text)
            val maxLen = lines.maxOfOrNull { it.length } ?: 0
            val avg = if (lines.isEmpty()) 0.0 else lines.sumOf { it.length }.toDouble() / lines.size
            null to String.format(Locale.US, "Lines: %d | Max Length: %d | Avg Length: %.1f", lines.size, maxLen, avg)
        }
        add("analyze.trailWs", "Whitespace Audit", "Code & Analysis", "Count lines with trailing spaces or tabs") { text ->
            val lines = splitLinesNormalized(text)
            val count = lines.count { it.isNotEmpty() && it.last().isWhitespace() }
            null to "Lines with trailing whitespace: $count of ${lines.size}"
        }
        add("analyze.tabsTo4", "IndentByFold - Tabs to 4 Spaces", "Code & Analysis", "Convert all TAB characters to 4 spaces") { text ->
            transform(text) { it.replace("\t", "    ") }
        }

        // 76-92: MIME & Crypto
        add("mime.b64Enc", "MIME Tools - Base64 Encode", "MIME & Crypto", "Encode text to Base64") { text ->
            transform(text) { FormatterEngine.encodeBase64(it) }
        }
        add("mime.b64Dec", "MIME Tools - Base64 Decode", "MIME & Crypto", "Decode Base64 to UTF-8 text") { text ->
            transform(text) { FormatterEngine.decodeBase64(it) }
        }
        add("mime.urlEnc", "MIME Tools - URL Encode", "MIME & Crypto", "Percent-encode URL string") { text ->
            transform(text) { FormatterEngine.urlEncode(it) }
        }
        add("mime.urlDec", "MIME Tools - URL Decode", "MIME & Crypto", "Decode percent-encoded URL string") { text ->
            transform(text) { FormatterEngine.urlDecode(it) }
        }
        add("conv.asciiHex", "Converter - ASCII to HEX", "MIME & Crypto", "Convert text bytes to space-separated HEX") { text ->
            transform(text) { s ->
                s.toByteArray(Charsets.UTF_8).joinToString(" ") { b ->
                    String.format(Locale.US, "%02X", b.toInt() and 0xFF)
                }
            }
        }
        add("conv.hexAscii", "Converter - HEX to ASCII", "MIME & Crypto", "Convert hex bytes back to UTF-8 text") { text ->
            transform(text, ::hexToAscii)
        }
        add("conv.decHex", "Converter - Decimal to Hex", "MIME & Crypto", "Convert decimal integers per line to 0xHEX") { text ->
            transformLines(text) { line ->
                val v = line.trim().toLongOrNull()
                if (v != null) "0x${v.toString(16).uppercase(Locale.US)}" else line
            }
        }
        add("conv.hexDec", "Converter - Hex to Decimal", "MIME & Crypto", "Convert 0xHEX values per line to decimal") { text ->
            transformLines(text) { line ->
                val cleaned = line.trim().removePrefix("0x").removePrefix("0X")
                val v = cleaned.toLongOrNull(16)
                v?.toString() ?: line
            }
        }
        add("conv.decBin", "Converter - Decimal to Binary", "MIME & Crypto", "Convert decimal integers to binary") { text ->
            transformLines(text) { line ->
                val v = line.trim().toLongOrNull()
                v?.toString(2) ?: line
            }
        }
        add("conv.unixIso", "Converter - Unix Epoch to ISO8601", "MIME & Crypto", "Convert Unix seconds to UTC ISO8601") { text ->
            transformLines(text) { line ->
                val v = line.trim().toLongOrNull()
                if (v != null) formatUtcIso8601(v * 1000L) else line
            }
        }
        add("conv.rot13", "NppCrypt - ROT13 Cipher", "MIME & Crypto", "Apply ROT13 substitution cipher") { text ->
            transform(text, ::rot13)
        }
        add("crypto.guid", "UUID / GUID Generator", "MIME & Crypto", "Append a new lowercase UUID v4") { text ->
            (text + UUID.randomUUID().toString().lowercase(Locale.US)) to null
        }
        add("crypto.md5", "NppCrypt - MD5 Digest", "MIME & Crypto", "Compute MD5 hash of active text") { text ->
            null to "MD5: ${FormatterEngine.md5(text)}"
        }
        add("crypto.sha1", "NppCrypt - SHA-1 Digest", "MIME & Crypto", "Compute SHA-1 hash of active text") { text ->
            null to "SHA-1: ${hashHex(text, "SHA-1")}"
        }
        add("crypto.sha256", "NppCrypt - SHA-256 Digest", "MIME & Crypto", "Compute SHA-256 hash of active text") { text ->
            null to "SHA-256: ${FormatterEngine.sha256(text)}"
        }
        add("crypto.sha512", "NppCrypt - SHA-512 Digest", "MIME & Crypto", "Compute SHA-512 hash of active text") { text ->
            null to "SHA-512: ${hashHex(text, "SHA-512")}"
        }
        add("crypto.crc32", "NppCrypt - CRC32 Checksum", "MIME & Crypto", "Compute CRC32 checksum of active text") { text ->
            val crc = CRC32()
            crc.update(text.toByteArray(Charsets.UTF_8))
            null to String.format(Locale.US, "CRC32: %08X", crc.value)
        }

        // 93-100: Workspace & DevOps
        add("util.insertDate", "TakeNotes - Insert ISO Timestamp", "Workspace & DevOps", "Append current UTC ISO8601 timestamp") { text ->
            (text + formatUtcIso8601(System.currentTimeMillis())) to null
        }
        add("util.header", "File Header Banner Generator", "Workspace & DevOps", "Insert PSD Technologies author header comment") { text ->
            ("// NotePad PSD Pro | Author: Prabhu Kannan (PSD Technologies)\n$text") to null
        }
        add("util.pathForward", "PathSlasher - Backslash to '/'", "Workspace & DevOps", "Convert Windows paths to POSIX slashes") { text ->
            transform(text) { it.replace('\\', '/') }
        }
        add("util.pathBack", "PathSlasher - Slash to '\\'", "Workspace & DevOps", "Convert POSIX paths to Windows backslashes") { text ->
            transform(text) { it.replace('/', '\\') }
        }
        add("util.lineCount", "Document Word & Line Stats", "Workspace & DevOps", "Show lines, words, and character counts") { text ->
            val stats = DataConverterAndAnalytics.analyzeDocument(text)
            null to "Lines: ${stats.lines} | Words: ${stats.words} | Chars: ${stats.characters}"
        }
        add("util.lorem", "Lorem Ipsum Generator", "Workspace & DevOps", "Append standard Lorem Ipsum paragraph") { text ->
            ("$text\nLorem ipsum dolor sit amet, consectetur adipiscing elit, sed do eiusmod tempor incididunt ut labore et dolore magna aliqua.\n") to null
        }
        add("util.spacesTo2", "Indent Converter - 4 to 2 Spaces", "Workspace & DevOps", "Convert 4-space indentation to 2 spaces") { text ->
            transformLines(text) { line ->
                Regex("^(    )+").replace(line) { m -> " ".repeat(m.value.length / 2) }
            }
        }
        add("util.spacesTo4", "Indent Converter - 2 to 4 Spaces", "Workspace & DevOps", "Convert 2-space indentation to 4 spaces") { text ->
            transformLines(text) { line ->
                Regex("^(  )+").replace(line) { m -> " ".repeat(m.value.length * 2) }
            }
        }

        return list
    }

    private fun transform(text: String, fn: (String) -> String): Pair<String?, String?> {
        return try {
            fn(text) to null
        } catch (ex: Exception) {
            null to "Plugin error: ${ex.message}"
        }
    }

    private fun transformWithNotice(
        text: String,
        successMessage: String,
        fn: (String) -> String
    ): Pair<String?, String?> {
        return try {
            fn(text) to successMessage
        } catch (ex: Exception) {
            null to "Plugin error: ${ex.message}"
        }
    }

    private fun transformLines(text: String, lineFn: (String) -> String): Pair<String?, String?> {
        return transform(text) { s ->
            splitLinesNormalized(s).joinToString("\n", transform = lineFn)
        }
    }

    private fun escapeXmlEntities(text: String): String {
        return text.replace("&", "&amp;")
            .replace("<", "&lt;")
            .replace(">", "&gt;")
            .replace("\"", "&quot;")
            .replace("'", "&#39;")
    }

    private fun unescapeXmlEntities(text: String): String {
        return text.replace("&lt;", "<")
            .replace("&gt;", ">")
            .replace("&quot;", "\"")
            .replace("&#39;", "'")
            .replace("&apos;", "'")
            .replace("&amp;", "&")
    }

    private fun normalizeMarkdown(text: String): String {
        val lines = splitLinesNormalized(text)
        return lines.joinToString("\n") { line ->
            val trimmed = line.trimEnd()
            Regex("^(#{1,6})([^#\\s])").replace(trimmed) { m ->
                "${m.groupValues[1]} ${m.groupValues[2]}"
            }
        }
    }

    private fun insertMarkdownToc(text: String): String {
        val toc = StringBuilder("## Table of Contents\n\n")
        for (line in splitLinesNormalized(text)) {
            val m = Regex("^(#{1,6})\\s+(.+)$").matchEntire(line)
            if (m != null) {
                val level = m.groupValues[1].length
                val title = m.groupValues[2].trim()
                val slug = title.lowercase(Locale.US)
                    .replace(Regex("[^a-z0-9\\s-]"), "")
                    .replace(' ', '-')
                toc.append("  ".repeat(level - 1))
                    .append("- [").append(title).append("](#").append(slug).append(")\n")
            }
        }
        return toc.toString() + "\n" + text
    }

    private fun csvToMarkdownTable(csv: String): String {
        val lines = splitLinesNormalized(csv).filter { it.isNotBlank() }
        if (lines.isEmpty()) return csv
        val sb = StringBuilder()
        for (i in lines.indices) {
            val cols = lines[i].split(',').map { it.trim() }
            sb.append("| ").append(cols.joinToString(" | ")).append(" |\n")
            if (i == 0) {
                sb.append("| ").append(cols.joinToString(" | ") { "---" }).append(" |\n")
            }
        }
        return sb.toString().trimEnd('\n')
    }

    private fun csvToJson(csv: String): String {
        val lines = splitLinesNormalized(csv).filter { it.isNotBlank() }
        if (lines.size < 2) return "[]"
        val headers = lines[0].split(',').map { it.trim() }
        val rows = ArrayList<Map<String, String>>(lines.size - 1)
        for (i in 1 until lines.size) {
            val vals = lines[i].split(',')
            val row = LinkedHashMap<String, String>()
            for (c in headers.indices) {
                row[headers[c]] = if (c < vals.size) vals[c].trim() else ""
            }
            rows.add(row)
        }
        return SimpleJsonCodec.stringify(rows, indentSpaces = 2)
    }

    private fun queryStringToJson(input: String): String {
        val q = input.trim().trimStart('?')
        val dict = LinkedHashMap<String, String>()
        for (pair in q.split('&')) {
            if (pair.isEmpty()) continue
            val parts = pair.split('=', limit = 2)
            val key = FormatterEngine.urlDecode(parts[0])
            val value = if (parts.size > 1) FormatterEngine.urlDecode(parts[1]) else ""
            dict[key] = value
        }
        return SimpleJsonCodec.stringify(dict, indentSpaces = 2)
    }

    private fun wrapLinesAt(text: String, width: Int): String {
        val out = ArrayList<String>()
        for (line in splitLinesNormalized(text)) {
            if (line.length <= width) {
                out.add(line)
            } else {
                var pos = 0
                while (pos < line.length) {
                    val end = (pos + width).coerceAtMost(line.length)
                    out.add(line.substring(pos, end))
                    pos = end
                }
            }
        }
        return out.joinToString("\n")
    }

    private fun minifyBraceCode(code: String): String {
        val noComments = FormatterEngine.stripJsoncComments(code)
        return Regex("\\s+").replace(noComments, " ").trim()
    }

    private fun alignOnDelimiter(text: String, delim: String): String {
        val lines = splitLinesNormalized(text)
        val maxCol = lines.map { it.indexOf(delim) }.filter { it >= 0 }.maxOrNull() ?: return text
        return lines.joinToString("\n") { line ->
            val pos = line.indexOf(delim)
            if (pos < 0) line else line.substring(0, pos).padEnd(maxCol, ' ') + line.substring(pos)
        }
    }

    private fun checkBrackets(text: String): String {
        val stack = ArrayDeque<Char>()
        for (c in text) {
            when (c) {
                '(', '{', '[' -> stack.addLast(c)
                ')', '}', ']' -> {
                    if (stack.isEmpty()) return "Unmatched closing '$c'."
                    val open = stack.removeLast()
                    val matches = (open == '(' && c == ')') ||
                        (open == '{' && c == '}') ||
                        (open == '[' && c == ']')
                    if (!matches) return "Mismatched '$open' and '$c'."
                }
            }
        }
        return if (stack.isEmpty()) {
            "All brackets (), {}, [] are balanced."
        } else {
            "Unclosed '${stack.last()}' remaining (${stack.size} unclosed)."
        }
    }

    private fun extractMatches(text: String, pattern: String, title: String): Pair<String?, String?> {
        val matches = SearchEngine.findAll(text, SearchOptions(pattern, SearchMode.REGEX, matchCase = true))
            .map { it.matchedText }
            .distinct()
        val notice = "$title: ${matches.size} unique items found."
        return if (matches.isEmpty()) null to notice else matches.joinToString("\n") to notice
    }

    private fun summarizePattern(text: String, pattern: String, title: String): Pair<String?, String?> {
        val regex = Regex(pattern)
        val counts = HashMap<String, Int>()
        for (m in regex.findAll(text)) {
            val key = m.groupValues.getOrElse(1) { m.value }.lowercase(Locale.US)
            counts[key] = (counts[key] ?: 0) + 1
        }
        val top = counts.entries
            .sortedWith(compareByDescending<Map.Entry<String, Int>> { it.value }.thenBy { it.key })
            .take(10)
            .joinToString(", ") { "${it.key}(${it.value})" }
        return null to "$title: $top"
    }

    private fun sumNumbers(text: String): String {
        val matches = SearchEngine.findAll(text, SearchOptions("-?\\d+(?:\\.\\d+)?", SearchMode.REGEX))
        var sum = 0.0
        var count = 0
        for (m in matches) {
            val v = m.matchedText.toDoubleOrNull()
            if (v != null) {
                sum += v
                count++
            }
        }
        return "Sum of $count numbers = $sum"
    }

    private fun hexToAscii(hex: String): String {
        val clean = hex.filterNot { it.isWhitespace() }
        require(clean.length % 2 == 0) { "Hex input must have an even number of digits" }
        val bytes = ByteArray(clean.length / 2)
        for (i in bytes.indices) {
            val byteVal = clean.substring(i * 2, i * 2 + 2).toInt(16)
            bytes[i] = byteVal.toByte()
        }
        return String(bytes, Charsets.UTF_8)
    }

    private fun rot13(input: String): String {
        val sb = StringBuilder(input.length)
        for (c in input) {
            when (c) {
                in 'a'..'z' -> sb.append(('a'.code + (c.code - 'a'.code + 13) % 26).toChar())
                in 'A'..'Z' -> sb.append(('A'.code + (c.code - 'A'.code + 13) % 26).toChar())
                else -> sb.append(c)
            }
        }
        return sb.toString()
    }

    private fun hashHex(text: String, algorithm: String): String {
        val digest = MessageDigest.getInstance(algorithm).digest(text.toByteArray(Charsets.UTF_8))
        val sb = StringBuilder(digest.size * 2)
        for (b in digest) {
            sb.append(String.format(Locale.US, "%02x", b.toInt() and 0xFF))
        }
        return sb.toString()
    }

    private fun formatUtcIso8601(epochMillis: Long): String {
        val sdf = SimpleDateFormat("yyyy-MM-dd'T'HH:mm:ss'Z'", Locale.US)
        sdf.timeZone = TimeZone.getTimeZone("UTC")
        return sdf.format(Date(epochMillis))
    }
}

// =============================================================================
// 4. SHARED PURE-KOTLIN JSON & YAML HELPERS
// =============================================================================

private fun splitLinesNormalized(text: String): List<String> =
    text.replace("\r\n", "\n").replace('\r', '\n').split('\n')

private object SimpleJsonCodec {

    fun parse(json: String): Any? = Parser(json).parseRoot()

    fun stringify(value: Any?, indentSpaces: Int = 2, depth: Int = 0): String {
        val pad = " ".repeat(depth * indentSpaces)
        val childPad = " ".repeat((depth + 1) * indentSpaces)
        return when (value) {
            null -> "null"
            is Boolean -> value.toString()
            is Number -> value.toString()
            is String -> "\"${FormatterEngine.escapeJsonString(value)}\""
            is Map<*, *> -> {
                if (value.isEmpty()) return "{}"
                val entries = value.entries.joinToString(",\n") { (k, v) ->
                    "$childPad\"${FormatterEngine.escapeJsonString(k?.toString().orEmpty())}\": ${stringify(v, indentSpaces, depth + 1)}"
                }
                "{\n$entries\n$pad}"
            }
            is List<*> -> {
                if (value.isEmpty()) return "[]"
                val items = value.joinToString(",\n") { item ->
                    "$childPad${stringify(item, indentSpaces, depth + 1)}"
                }
                "[\n$items\n$pad]"
            }
            else -> "\"${FormatterEngine.escapeJsonString(value.toString())}\""
        }
    }

    private class Parser(private val src: String) {
        private var pos = 0

        fun parseRoot(): Any? {
            skipWs()
            val value = parseValue()
            skipWs()
            require(pos >= src.length) { "Unexpected trailing content at index $pos" }
            return value
        }

        private fun skipWs() {
            while (pos < src.length && src[pos].isWhitespace()) pos++
        }

        private fun parseValue(): Any? {
            skipWs()
            require(pos < src.length) { "Unexpected end of JSON" }
            return when (src[pos]) {
                '{' -> parseObject()
                '[' -> parseArray()
                '"' -> parseString()
                't' -> { expectLiteral("true"); true }
                'f' -> { expectLiteral("false"); false }
                'n' -> { expectLiteral("null"); null }
                '-', in '0'..'9' -> parseNumber()
                else -> throw IllegalArgumentException("Unexpected character '${src[pos]}' at index $pos")
            }
        }

        private fun parseObject(): LinkedHashMap<String, Any?> {
            pos++ // '{'
            skipWs()
            val map = LinkedHashMap<String, Any?>()
            if (pos < src.length && src[pos] == '}') {
                pos++
                return map
            }
            while (true) {
                skipWs()
                require(pos < src.length && src[pos] == '"') { "Expected string key at index $pos" }
                val key = parseString()
                skipWs()
                require(pos < src.length && src[pos] == ':') { "Expected ':' at index $pos" }
                pos++
                map[key] = parseValue()
                skipWs()
                require(pos < src.length) { "Unterminated JSON object" }
                when (src[pos]) {
                    ',' -> pos++
                    '}' -> { pos++; return map }
                    else -> throw IllegalArgumentException("Expected ',' or '}' at index $pos")
                }
            }
        }

        private fun parseArray(): ArrayList<Any?> {
            pos++ // '['
            skipWs()
            val list = ArrayList<Any?>()
            if (pos < src.length && src[pos] == ']') {
                pos++
                return list
            }
            while (true) {
                list.add(parseValue())
                skipWs()
                require(pos < src.length) { "Unterminated JSON array" }
                when (src[pos]) {
                    ',' -> pos++
                    ']' -> { pos++; return list }
                    else -> throw IllegalArgumentException("Expected ',' or ']' at index $pos")
                }
            }
        }

        private fun parseString(): String {
            pos++ // '"'
            val sb = StringBuilder()
            while (pos < src.length) {
                val c = src[pos++]
                when (c) {
                    '"' -> return sb.toString()
                    '\\' -> {
                        require(pos < src.length) { "Unterminated escape sequence" }
                        when (val esc = src[pos++]) {
                            '"' -> sb.append('"')
                            '\\' -> sb.append('\\')
                            '/' -> sb.append('/')
                            'b' -> sb.append('\b')
                            'f' -> sb.append('\u000C')
                            'n' -> sb.append('\n')
                            'r' -> sb.append('\r')
                            't' -> sb.append('\t')
                            'u' -> {
                                require(pos + 4 <= src.length) { "Invalid unicode escape" }
                                val code = src.substring(pos, pos + 4).toInt(16)
                                sb.append(code.toChar())
                                pos += 4
                            }
                            else -> sb.append(esc)
                        }
                    }
                    else -> sb.append(c)
                }
            }
            throw IllegalArgumentException("Unterminated JSON string")
        }

        private fun parseNumber(): Number {
            val start = pos
            if (src[pos] == '-') pos++
            while (pos < src.length && src[pos].isDigit()) pos++
            var isFloat = false
            if (pos < src.length && src[pos] == '.') {
                isFloat = true
                pos++
                while (pos < src.length && src[pos].isDigit()) pos++
            }
            if (pos < src.length && (src[pos] == 'e' || src[pos] == 'E')) {
                isFloat = true
                pos++
                if (pos < src.length && (src[pos] == '+' || src[pos] == '-')) pos++
                while (pos < src.length && src[pos].isDigit()) pos++
            }
            val raw = src.substring(start, pos)
            return if (isFloat) {
                raw.toDouble()
            } else {
                raw.toLongOrNull() ?: raw.toDouble()
            }
        }

        private fun expectLiteral(lit: String) {
            require(src.startsWith(lit, pos)) { "Expected '$lit' at index $pos" }
            pos += lit.length
        }
    }
}

private object SimpleYamlParser {

    private data class YamlLine(val indent: Int, val content: String)

    fun parse(yaml: String): Any? {
        val lines = ArrayList<YamlLine>()
        for (raw in splitLinesNormalized(yaml)) {
            val stripped = stripYamlComment(raw)
            val trimmed = stripped.trim()
            if (trimmed.isEmpty() || trimmed == "---" || trimmed == "...") continue
            val indent = stripped.indexOfFirst { !it.isWhitespace() }.coerceAtLeast(0)
            lines.add(YamlLine(indent, trimmed))
        }
        if (lines.isEmpty()) return LinkedHashMap<String, Any?>()
        val (value, _) = parseBlock(lines, 0, lines[0].indent)
        return value
    }

    private fun parseBlock(lines: List<YamlLine>, startIdx: Int, expectedIndent: Int): Pair<Any?, Int> {
        val first = lines[startIdx]
        return if (first.content.startsWith("- ") || first.content == "-") {
            parseSequence(lines, startIdx, first.indent)
        } else if (findUnquotedColon(first.content) >= 0) {
            parseMapping(lines, startIdx, first.indent)
        } else {
            parseScalar(first.content) to (startIdx + 1)
        }
    }

    private fun parseMapping(lines: List<YamlLine>, startIdx: Int, baseIndent: Int): Pair<LinkedHashMap<String, Any?>, Int> {
        val map = LinkedHashMap<String, Any?>()
        var idx = startIdx
        while (idx < lines.size) {
            val line = lines[idx]
            if (line.indent < baseIndent) break
            if (line.indent > baseIndent) break
            if (line.content.startsWith("- ") || line.content == "-") break

            val colonIdx = findUnquotedColon(line.content)
            if (colonIdx < 0) break

            val key = unquoteScalar(line.content.substring(0, colonIdx).trim())
            val rest = line.content.substring(colonIdx + 1).trim()
            if (rest.isNotEmpty()) {
                map[key] = parseScalar(rest)
                idx++
            } else {
                if (idx + 1 < lines.size && lines[idx + 1].indent > baseIndent) {
                    val (child, nextIdx) = parseBlock(lines, idx + 1, lines[idx + 1].indent)
                    map[key] = child
                    idx = nextIdx
                } else {
                    map[key] = null
                    idx++
                }
            }
        }
        return map to idx
    }

    private fun parseSequence(lines: List<YamlLine>, startIdx: Int, baseIndent: Int): Pair<ArrayList<Any?>, Int> {
        val list = ArrayList<Any?>()
        var idx = startIdx
        while (idx < lines.size) {
            val line = lines[idx]
            if (line.indent < baseIndent) break
            if (line.indent > baseIndent) break
            if (!(line.content.startsWith("- ") || line.content == "-")) break

            val afterDash = if (line.content.length > 2) line.content.substring(2).trim() else ""
            if (afterDash.isEmpty()) {
                if (idx + 1 < lines.size && lines[idx + 1].indent > baseIndent) {
                    val (child, nextIdx) = parseBlock(lines, idx + 1, lines[idx + 1].indent)
                    list.add(child)
                    idx = nextIdx
                } else {
                    list.add(null)
                    idx++
                }
            } else {
                val colonIdx = findUnquotedColon(afterDash)
                if (colonIdx >= 0) {
                    val itemMap = LinkedHashMap<String, Any?>()
                    val key = unquoteScalar(afterDash.substring(0, colonIdx).trim())
                    val rest = afterDash.substring(colonIdx + 1).trim()
                    val itemIndent = baseIndent + 2
                    if (rest.isNotEmpty()) {
                        itemMap[key] = parseScalar(rest)
                        idx++
                    } else if (idx + 1 < lines.size && lines[idx + 1].indent > itemIndent) {
                        val (child, nextIdx) = parseBlock(lines, idx + 1, lines[idx + 1].indent)
                        itemMap[key] = child
                        idx = nextIdx
                    } else {
                        itemMap[key] = null
                        idx++
                    }
                    if (idx < lines.size && lines[idx].indent >= itemIndent &&
                        !(lines[idx].indent == baseIndent && lines[idx].content.startsWith("-"))
                    ) {
                        val (extraMap, nextIdx) = parseMapping(lines, idx, lines[idx].indent)
                        itemMap.putAll(extraMap)
                        idx = nextIdx
                    }
                    list.add(itemMap)
                } else {
                    list.add(parseScalar(afterDash))
                    idx++
                }
            }
        }
        return list to idx
    }

    private fun stripYamlComment(line: String): String {
        var inSingle = false
        var inDouble = false
        var escaped = false
        for (i in line.indices) {
            val c = line[i]
            if (inDouble) {
                if (escaped) escaped = false
                else if (c == '\\') escaped = true
                else if (c == '"') inDouble = false
            } else if (inSingle) {
                if (c == '\'') inSingle = false
            } else {
                when (c) {
                    '"' -> inDouble = true
                    '\'' -> inSingle = true
                    '#' -> if (i == 0 || line[i - 1].isWhitespace()) return line.substring(0, i)
                }
            }
        }
        return line
    }

    private fun findUnquotedColon(text: String): Int {
        var inSingle = false
        var inDouble = false
        var escaped = false
        for (i in text.indices) {
            val c = text[i]
            if (inDouble) {
                if (escaped) escaped = false
                else if (c == '\\') escaped = true
                else if (c == '"') inDouble = false
            } else if (inSingle) {
                if (c == '\'') inSingle = false
            } else {
                when (c) {
                    '"' -> inDouble = true
                    '\'' -> inSingle = true
                    ':' -> if (i + 1 == text.length || text[i + 1].isWhitespace()) return i
                }
            }
        }
        return -1
    }

    private fun parseScalar(raw: String): Any? {
        val trimmed = raw.trim()
        if (trimmed.startsWith('"') && trimmed.endsWith('"') && trimmed.length >= 2) {
            return FormatterEngine.unescapeJsonString(trimmed)
        }
        if (trimmed.startsWith('\'') && trimmed.endsWith('\'') && trimmed.length >= 2) {
            return trimmed.substring(1, trimmed.length - 1).replace("''", "'")
        }
        if (trimmed == "[]") return emptyList<Any?>()
        if (trimmed == "{}") return emptyMap<String, Any?>()
        if (trimmed.startsWith('[') && trimmed.endsWith(']')) {
            return splitFlowItems(trimmed.substring(1, trimmed.length - 1)).map { parseScalar(it) }
        }
        if (trimmed.startsWith('{') && trimmed.endsWith('}')) {
            val map = LinkedHashMap<String, Any?>()
            for (item in splitFlowItems(trimmed.substring(1, trimmed.length - 1))) {
                val idx = findUnquotedColon(item)
                if (idx >= 0) {
                    map[unquoteScalar(item.substring(0, idx).trim())] = parseScalar(item.substring(idx + 1))
                }
            }
            return map
        }
        return when (trimmed) {
            "null", "~" -> null
            "true" -> true
            "false" -> false
            else -> trimmed.toLongOrNull() ?: trimmed.toDoubleOrNull() ?: trimmed
        }
    }

    private fun unquoteScalar(raw: String): String {
        return if ((raw.startsWith('"') && raw.endsWith('"') && raw.length >= 2) ||
            (raw.startsWith('\'') && raw.endsWith('\'') && raw.length >= 2)
        ) {
            raw.substring(1, raw.length - 1)
        } else {
            raw
        }
    }

    private fun splitFlowItems(body: String): List<String> {
        if (body.isBlank()) return emptyList()
        val items = ArrayList<String>()
        val cur = StringBuilder()
        var depth = 0
        var inSingle = false
        var inDouble = false
        for (c in body) {
            when {
                inDouble -> { cur.append(c); if (c == '"') inDouble = false }
                inSingle -> { cur.append(c); if (c == '\'') inSingle = false }
                c == '"' -> { inDouble = true; cur.append(c) }
                c == '\'' -> { inSingle = true; cur.append(c) }
                c == '[' || c == '{' -> { depth++; cur.append(c) }
                c == ']' || c == '}' -> { depth--; cur.append(c) }
                c == ',' && depth == 0 -> { items.add(cur.toString().trim()); cur.setLength(0) }
                else -> cur.append(c)
            }
        }
        if (cur.isNotEmpty()) items.add(cur.toString().trim())
        return items
    }
}
