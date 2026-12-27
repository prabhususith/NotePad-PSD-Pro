package com.psdtechnologies.notepadpsd

import com.psdtechnologies.notepadpsd.core.BuiltInPluginsCatalog
import com.psdtechnologies.notepadpsd.core.DataConverterAndAnalytics
import com.psdtechnologies.notepadpsd.core.MacroStep
import com.psdtechnologies.notepadpsd.core.MobileMacroEngine
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

class MobileParityEnginesTest {

    // =========================================================================
    // 1. MobileMacroEngine
    // =========================================================================

    @Test
    fun macroEngine_recordsAndReplaysStepsWithRepeatCount() {
        val engine = MobileMacroEngine()
        assertFalse(engine.isRecording)

        // Steps recorded before startRecording are ignored
        engine.recordStep(MacroStep("append", "ignored"))
        assertTrue(engine.getRecordedSteps().isEmpty())

        engine.startRecording()
        assertTrue(engine.isRecording)
        engine.recordStep(MacroStep("trim"))
        engine.recordStep(MacroStep("replace", "foo||bar"))
        engine.recordStep(MacroStep("append", "!"))
        val recorded = engine.stopRecording()

        assertFalse(engine.isRecording)
        assertEquals(3, recorded.size)

        val output = engine.play(recorded, repeatCount = 2, currentText = "  hello foo  ")
        assertEquals("hello bar!!", output)
    }

    @Test
    fun macroEngine_supportsLineAndCaseOperations() {
        val engine = MobileMacroEngine()
        val steps = listOf(
            MacroStep("removeEmptyLines"),
            MacroStep("sortAsc"),
            MacroStep("prefixLines", "- "),
            MacroStep("upper")
        )
        val result = engine.play(steps, repeatCount = 1, currentText = "beta\n\nalpha\n")
        assertEquals("- ALPHA\n- BETA", result)

        assertEquals("unchanged", engine.play(steps, repeatCount = 0, currentText = "unchanged"))
    }

    // =========================================================================
    // 2. DataConverterAndAnalytics
    // =========================================================================

    @Test
    fun analyzeDocument_computesAccurateStatsAndEntropy() {
        val empty = DataConverterAndAnalytics.analyzeDocument("")
        assertEquals(0, empty.lines)
        assertEquals(0, empty.words)
        assertEquals(0.0, empty.shannonEntropy, 1e-9)
        assertTrue(empty.topWords.isEmpty())

        val text = "Alpha beta alpha\n\ngamma alpha beta"
        val stats = DataConverterAndAnalytics.analyzeDocument(text)
        assertEquals(3, stats.lines)
        assertEquals(2, stats.nonEmptyLines)
        assertEquals(6, stats.words)
        assertEquals(3, stats.uniqueWords)
        assertEquals(text.length, stats.characters)
        assertEquals(16, stats.longestLine)
        assertEquals(6.0 / 200.0, stats.readingTimeMinutes, 1e-9)
        assertTrue(stats.shannonEntropy > 2.0)
        assertEquals("alpha" to 3, stats.topWords[0])
        assertEquals("beta" to 2, stats.topWords[1])
        assertEquals("gamma" to 1, stats.topWords[2])
    }

    @Test
    fun jsonToXmlAndXmlToJson_convertStructuredData() {
        val json = """{"user":{"name":"Alice & Bob","age":30,"roles":["admin","dev"]}}"""
        val xml = DataConverterAndAnalytics.jsonToXml(json, "Payload")
        assertTrue(xml.contains("<Payload>"))
        assertTrue(xml.contains("<name>Alice &amp; Bob</name>"))
        assertTrue(xml.contains("<item>admin</item>"))

        val roundTrippedJson = DataConverterAndAnalytics.xmlToJson(xml)
        assertTrue(roundTrippedJson.contains("\"Payload\""))
        assertTrue(roundTrippedJson.contains("\"Alice & Bob\""))
        assertTrue(roundTrippedJson.contains("\"admin\""))
    }

    @Test
    fun jsonToYamlAndYamlToJson_roundTripNestedStructures() {
        val json = """
            {
              "app": "NotePad PSD",
              "version": 2,
              "enabled": true,
              "tags": ["android", "editor"],
              "meta": {
                "author": "Prabhu"
              }
            }
        """.trimIndent()

        val yaml = DataConverterAndAnalytics.jsonToYaml(json)
        assertTrue(yaml.contains("app: NotePad PSD"))
        assertTrue(yaml.contains("version: 2"))
        assertTrue(yaml.contains("enabled: true"))
        assertTrue(yaml.contains("- android"))
        assertTrue(yaml.contains("author: Prabhu"))

        val backToJson = DataConverterAndAnalytics.yamlToJson(yaml)
        assertTrue(backToJson.contains("\"app\": \"NotePad PSD\""))
        assertTrue(backToJson.contains("\"version\": 2"))
        assertTrue(backToJson.contains("\"enabled\": true"))
        assertTrue(backToJson.contains("\"android\""))
        assertTrue(backToJson.contains("\"author\": \"Prabhu\""))
    }

    @Test
    fun evaluateXPath_extractsNodesAttributesAndScalars() {
        val xml = """
            <library>
                <book id="101"><title>Kotlin Core</title></book>
                <book id="102"><title>Android Parity</title></book>
            </library>
        """.trimIndent()

        val titles = DataConverterAndAnalytics.evaluateXPath(xml, "//book/title")
        assertEquals(listOf("Kotlin Core", "Android Parity"), titles)

        val ids = DataConverterAndAnalytics.evaluateXPath(xml, "//book/@id")
        assertEquals(listOf("101", "102"), ids)

        val count = DataConverterAndAnalytics.evaluateXPath(xml, "count(//book)")
        assertEquals(listOf("2"), count)
    }

    // =========================================================================
    // 3. BuiltInPluginsCatalog (100 Plugins)
    // =========================================================================

    @Test
    fun builtInPluginsCatalog_has100UniquePluginsAcrossAllCategories() {
        val all = BuiltInPluginsCatalog.getAll()
        assertEquals(100, all.size)

        val ids = all.map { it.id }.toSet()
        assertEquals(100, ids.size)

        all.forEachIndexed { idx, entry ->
            assertEquals(idx + 1, entry.index)
            assertTrue(entry.id.isNotBlank())
            assertTrue(entry.name.isNotBlank())
            assertTrue(entry.category.isNotBlank())
            assertTrue(entry.description.isNotBlank())
        }

        val categories = all.map { it.category }.toSet()
        assertEquals(
            setOf(
                "XML & Markup",
                "JSON & Data",
                "TextFX & Editing",
                "Code & Analysis",
                "MIME & Crypto",
                "Workspace & DevOps"
            ),
            categories
        )
    }

    @Test
    fun builtInPluginsCatalog_executesRepresentativeAndAllPluginsSafely() {
        val byId = BuiltInPluginsCatalog.getAll().associateBy { it.id }

        val (sortedText, _) = byId.getValue("textfx.sortUnique").execute("b\na\nb\nc")
        assertEquals("a\nb\nc", sortedText)

        val (jsonPretty, jsonNotice) = byId.getValue("json.viewer").execute("""{"b":1,"a":2}""")
        assertNotNull(jsonPretty)
        assertTrue(jsonPretty!!.contains("\n"))
        assertNotNull(jsonNotice)

        val (xmlValidText, xmlNotice) = byId.getValue("xml.validate").execute("<root><item>ok</item></root>")
        assertNull(xmlValidText)
        assertTrue(xmlNotice!!.contains("valid", ignoreCase = true))

        val (b64Enc, _) = byId.getValue("mime.b64Enc").execute("NotePad PSD")
        assertEquals("Tm90ZVBhZCBQU0Q=", b64Enc)
        val (b64Dec, _) = byId.getValue("mime.b64Dec").execute(b64Enc!!)
        assertEquals("NotePad PSD", b64Dec)

        val (_, sha256Notice) = byId.getValue("crypto.sha256").execute("abc")
        assertTrue(sha256Notice!!.contains("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad"))

        val (emails, emailNotice) = byId.getValue("analyze.emails").execute("a@test.com and b@test.org")
        assertEquals("a@test.com\nb@test.org", emails)
        assertTrue(emailNotice!!.contains("2"))

        val (_, bracketNotice) = byId.getValue("code.brackets").execute("fun test() { val a = [1, 2] }")
        assertTrue(bracketNotice!!.contains("balanced", ignoreCase = true))

        // Smoke-run all 100 plugins on sample text to guarantee no uncaught exceptions
        for (plugin in BuiltInPluginsCatalog.getAll()) {
            val (newText, notice) = plugin.execute("hello world\nfoo=bar\n")
            assertTrue("Plugin ${plugin.id} returned both null", newText != null || notice != null)
        }
    }
}
