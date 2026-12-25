package com.psdtechnologies.notepadpsd

import com.psdtechnologies.notepadpsd.core.CsvTableEngine
import com.psdtechnologies.notepadpsd.core.DeveloperTools
import com.psdtechnologies.notepadpsd.core.RegexAndJsonPath
import com.psdtechnologies.notepadpsd.core.SnippetLibrary
import com.psdtechnologies.notepadpsd.ui.VirtualizedEditorAdapter
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

class ProToolsParityTest {

    // =========================================================================
    // 1. RegexAndJsonPath
    // =========================================================================

    @Test
    fun regex_presetsAndEvaluateWithGroupsAndReplace() {
        assertTrue(RegexAndJsonPath.REGEX_PRESETS.containsKey("Email"))
        assertTrue(RegexAndJsonPath.REGEX_PRESETS.containsKey("JWT Token"))
        assertTrue(RegexAndJsonPath.REGEX_PRESETS.containsKey("UUID v4"))

        val emailPattern = RegexAndJsonPath.REGEX_PRESETS.getValue("Email")
        val emailEval = RegexAndJsonPath.evaluateRegex(
            input = "Contact alice@example.com or bob@test.org",
            pattern = emailPattern
        )
        assertTrue(emailEval.isValid)
        assertEquals(2, emailEval.matches.size)
        assertEquals("alice@example.com", emailEval.matches[0].value)
        assertEquals("bob@test.org", emailEval.matches[1].value)

        val groupEval = RegexAndJsonPath.evaluateRegex(
            input = "User: ALICE\nUser: bob",
            pattern = "^user:\\s+(\\w+)$",
            ignoreCase = true,
            multiline = true,
            replacement = "name=$1"
        )
        assertTrue(groupEval.isValid)
        assertEquals(2, groupEval.matches.size)
        assertEquals(1, groupEval.matches[0].groups.size)
        assertEquals("ALICE", groupEval.matches[0].groups[0].value)
        assertEquals("name=ALICE\nname=bob", groupEval.replacedText)

        val invalid = RegexAndJsonPath.evaluateRegex("abc", "[unclosed")
        assertFalse(invalid.isValid)
        assertNotNull(invalid.errorMessage)
    }

    @Test
    fun jsonPath_queriesPropertiesArraysWildcardsAndRecursive() {
        val json = """
            {
              "store": {
                "name": "NotePad",
                "items": [
                  { "id": 101, "title": "Alpha" },
                  { "id": 202, "title": "Beta" }
                ]
              }
            }
        """.trimIndent()

        val nameRes = RegexAndJsonPath.queryJsonPath(json, "$.store.name")
        assertTrue(nameRes.success)
        assertEquals(1, nameRes.hits.size)
        assertEquals("String", nameRes.hits[0].valueKind)
        assertEquals("NotePad", nameRes.hits[0].valueText)

        val indexRes = RegexAndJsonPath.queryJsonPath(json, "$.store.items[1].title")
        assertTrue(indexRes.success)
        assertEquals(1, indexRes.hits.size)
        assertEquals("Beta", indexRes.hits[0].valueText)

        val wildcardRes = RegexAndJsonPath.queryJsonPath(json, "$.store.items[*].id")
        assertTrue(wildcardRes.success)
        assertEquals(2, wildcardRes.hits.size)
        assertEquals("101", wildcardRes.hits[0].valueText)
        assertEquals("202", wildcardRes.hits[1].valueText)

        val recRes = RegexAndJsonPath.queryJsonPath(json, "$..id")
        assertTrue(recRes.success)
        assertEquals(2, recRes.hits.size)

        val emptyErr = RegexAndJsonPath.queryJsonPath("", "$")
        assertFalse(emptyErr.success)
    }

    // =========================================================================
    // 2. DeveloperTools (JWT, Timestamp, Color, Number Base)
    // =========================================================================

    @Test
    fun devTools_decodeJwt_validAndInvalid() {
        // Header: {"alg":"HS256","typ":"JWT"} -> eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9
        // Payload: {"sub":"123","exp":4102444800} -> eyJzdWIiOiIxMjMiLCJleHAiOjQxMDI0NDQ4MDB9
        val token = "eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9.eyJzdWIiOiIxMjMiLCJleHAiOjQxMDI0NDQ4MDB9.sig123"
        val res = DeveloperTools.decodeJwt(token)
        assertTrue(res.isValid)
        assertTrue(res.headerJson.contains("HS256"))
        assertTrue(res.payloadJson.contains("123"))
        assertEquals("sig123", res.signatureBase64Url)
        assertNotNull(res.expiresAtUtc)
        assertEquals(false, res.isExpired)

        val bad = DeveloperTools.decodeJwt("only.two")
        assertFalse(bad.isValid)
        assertNotNull(bad.errorMessage)
    }

    @Test
    fun devTools_convertTimestamp_secondsMillisAndIso() {
        val secRes = DeveloperTools.convertTimestamp("1700000000")
        assertTrue(secRes.success)
        assertEquals(1700000000L, secRes.unixSeconds)
        assertEquals(1700000000000L, secRes.unixMilliseconds)
        assertTrue(secRes.iso8601Utc.startsWith("2023-11-14T22:13:20"))

        val msRes = DeveloperTools.convertTimestamp("1700000000123")
        assertTrue(msRes.success)
        assertEquals(1700000000L, msRes.unixSeconds)
        assertEquals(1700000000123L, msRes.unixMilliseconds)

        val isoRes = DeveloperTools.convertTimestamp("2024-01-01T00:00:00Z")
        assertTrue(isoRes.success)
        assertEquals(1704067200L, isoRes.unixSeconds)

        val nowRes = DeveloperTools.convertTimestamp("")
        assertTrue(nowRes.success)
        assertTrue(nowRes.unixSeconds > 0L)

        val errRes = DeveloperTools.convertTimestamp("not-a-date")
        assertFalse(errRes.success)
    }

    @Test
    fun devTools_convertColor_hexAndRgb() {
        val hex6 = DeveloperTools.convertColor("#3F51B5")
        assertTrue(hex6.success)
        assertEquals("#3F51B5", hex6.hex)
        assertEquals("rgb(63, 81, 181)", hex6.rgb)
        assertEquals("hsl(231, 48%, 48%)", hex6.hsl)

        val hex3 = DeveloperTools.convertColor("#f0a")
        assertTrue(hex3.success)
        assertEquals("#FF00AA", hex3.hex)
        assertEquals(255, hex3.r)
        assertEquals(0, hex3.g)
        assertEquals(170, hex3.b)

        val rgb = DeveloperTools.convertColor("rgb(255, 128, 0)")
        assertTrue(rgb.success)
        assertEquals("#FF8000", rgb.hex)

        val bad = DeveloperTools.convertColor("invalid")
        assertFalse(bad.success)
    }

    @Test
    fun devTools_convertNumberBase_allBases() {
        val dec = DeveloperTools.convertNumberBase("255", 10)
        assertEquals("255", dec.dec)
        assertEquals("0xFF", dec.hex)
        assertEquals("11111111", dec.bin)
        assertEquals("377", dec.oct)

        val hex = DeveloperTools.convertNumberBase("0xFF", 16)
        assertEquals("255", hex.dec)

        val bin = DeveloperTools.convertNumberBase("1010", 2)
        assertEquals("10", bin.dec)
        assertEquals("0xA", bin.hex)
    }

    // =========================================================================
    // 3. CsvTableEngine
    // =========================================================================

    @Test
    fun csvTableEngine_detectParseAndExports() {
        assertEquals('\t', CsvTableEngine.detectDelimiter("a\tb\tc\n1\t2\t3"))
        assertEquals(';', CsvTableEngine.detectDelimiter("a;b;c\n1;2;3"))
        assertEquals('|', CsvTableEngine.detectDelimiter("a|b|c\n1|2|3"))

        val csv = "id,name,note\n1,\"Doe, Jane\",\"He said \"\"hi\"\"\"\n2,Bob,plain"
        assertEquals(',', CsvTableEngine.detectDelimiter(csv))

        val table = CsvTableEngine.parse(csv)
        assertEquals(listOf("id", "name", "note"), table.headers)
        assertEquals(2, table.rows.size)
        assertEquals("Doe, Jane", table.rows[0][1])
        assertEquals("He said \"hi\"", table.rows[0][2])

        val json = CsvTableEngine.toJson(table)
        assertTrue(json.contains("\"name\": \"Doe, Jane\""))

        val md = CsvTableEngine.toMarkdownTable(table)
        assertTrue(md.contains("| id | name | note |"))
        assertTrue(md.contains("| --- | --- | --- |"))
        assertTrue(md.contains("| 2 | Bob | plain |"))

        val sql = CsvTableEngine.toSqlInserts(table, "users")
        assertTrue(sql.contains("INSERT INTO [users] ([id], [name], [note]) VALUES (1, 'Doe, Jane', 'He said \"hi\"');"))
        assertTrue(sql.contains("INSERT INTO [users] ([id], [name], [note]) VALUES (2, 'Bob', 'plain');"))
    }

    // =========================================================================
    // 4. SnippetLibrary & HTML5 Auto-Close
    // =========================================================================

    @Test
    fun snippetLibrary_containsRequiredSnippetsAndExpands() {
        val requiredTriggers = listOf(
            "html5", "flex", "grid", "fetch", "trycatch",
            "class", "ifmain", "gofunc", "rustfn", "sqlsel", "table"
        )
        val triggers = SnippetLibrary.BUILT_IN_SNIPPETS.map { it.trigger }.toSet()
        for (req in requiredTriggers) {
            assertTrue("Missing snippet trigger: $req", req in triggers)
        }

        val pyMain = SnippetLibrary.matchTrigger("python", "ifmain")
        assertNotNull(pyMain)
        val expanded = SnippetLibrary.expand(pyMain!!, baseIndent = "  ", eol = "\n")
        assertFalse(expanded.expandedText.contains("\$CURSOR\$"))
        assertTrue(expanded.expandedText.contains("def main() -> None:\n      \n"))
        assertTrue(expanded.caretOffset > 0)

        val htmlMatches = SnippetLibrary.findForLanguage("html", "html5")
        assertEquals(1, htmlMatches.size)
        assertEquals("html5", htmlMatches[0].trigger)
    }

    @Test
    fun htmlAutoClose_closesNormalTagsAndSkipsVoidOrSelfClosing() {
        assertEquals("</div>", VirtualizedEditorAdapter.tryGetHtmlAutoCloseTag("html", "<div>"))
        assertEquals("</span>", VirtualizedEditorAdapter.tryGetHtmlAutoCloseTag("html", "<span class=\"a\">"))
        assertNull(VirtualizedEditorAdapter.tryGetHtmlAutoCloseTag("html", "<br>"))
        assertNull(VirtualizedEditorAdapter.tryGetHtmlAutoCloseTag("html", "<img src=\"x\" />"))
        assertNull(VirtualizedEditorAdapter.tryGetHtmlAutoCloseTag("html", "<!-- comment -->"))
        assertNull(VirtualizedEditorAdapter.tryGetHtmlAutoCloseTag("kotlin", "<div>"))
    }
}
