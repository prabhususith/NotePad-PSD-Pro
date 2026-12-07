package com.psdtechnologies.notepadpsd

import com.psdtechnologies.notepadpsd.core.BufferMode
import com.psdtechnologies.notepadpsd.core.ChunkedFileBuffer
import com.psdtechnologies.notepadpsd.core.FormatterEngine
import com.psdtechnologies.notepadpsd.core.JsonIndent
import com.psdtechnologies.notepadpsd.core.SearchEngine
import com.psdtechnologies.notepadpsd.core.SearchMode
import com.psdtechnologies.notepadpsd.core.SearchOptions
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertNull
import org.junit.Assert.assertThrows
import org.junit.Assert.assertTrue
import org.junit.Rule
import org.junit.Test
import org.junit.rules.TemporaryFolder
import java.io.FileOutputStream

class SearchAndFormatterTest {

    @Rule
    @JvmField
    val tempFolder = TemporaryFolder()

    // =========================================================================
    // SearchEngine tests
    // =========================================================================

    @Test
    fun search_normalMode_caseAndWholeWordAndNavigation() {
        val text = "Cat scatter CAT\ncat_1 cat"

        // Case-insensitive substring
        val allInsensitive = SearchEngine.findAll(
            text,
            SearchOptions(query = "cat", mode = SearchMode.NORMAL, matchCase = false, wholeWord = false)
        )
        assertEquals(5, allInsensitive.size)
        assertEquals(0, allInsensitive[0].lineIndex)
        assertEquals(1, allInsensitive[3].lineIndex)

        // Case-sensitive + whole word
        val wholeSensitive = SearchEngine.findAll(
            text,
            SearchOptions(query = "cat", mode = SearchMode.NORMAL, matchCase = true, wholeWord = true)
        )
        assertEquals(1, wholeSensitive.size)
        assertEquals(1, wholeSensitive[0].lineIndex)
        assertEquals("cat", wholeSensitive[0].matchedText)

        // Normal mode escapes regex metacharacters
        val metaText = "a.b[0] and axb00"
        val metaMatches = SearchEngine.findAll(
            metaText,
            SearchOptions(query = "a.b[0]", mode = SearchMode.NORMAL)
        )
        assertEquals(1, metaMatches.size)
        assertEquals("a.b[0]", metaMatches[0].matchedText)

        // findNext and findPrevious with wrapAround
        val opts = SearchOptions(query = "cat", mode = SearchMode.NORMAL, matchCase = false)
        val wrappedNext = SearchEngine.findNext(text, opts, fromIndex = text.length, wrapAround = true)
        assertNotNull(wrappedNext)
        assertEquals(0, wrappedNext!!.absoluteStart)

        val noWrapNext = SearchEngine.findNext(text, opts, fromIndex = text.length, wrapAround = false)
        assertNull(noWrapNext)

        val prev = SearchEngine.findPrevious(text, opts, fromIndex = 0, wrapAround = true)
        assertNotNull(prev)
        assertEquals(allInsensitive.last().absoluteStart, prev!!.absoluteStart)
    }

    @Test
    fun search_extendedMode_unescapeFindAndReplace() {
        assertEquals("a\nb\rc\td\u0000\\AB", SearchEngine.unescapeExtended("a\\nb\\rc\\td\\0\\\\\\x41\\u0042"))

        val text = "col1\tcol2\nrow1\trow2"
        val matches = SearchEngine.findAll(
            text,
            SearchOptions(query = "\\t", mode = SearchMode.EXTENDED)
        )
        assertEquals(2, matches.size)

        val replaced = SearchEngine.replaceAll(
            text,
            SearchOptions(query = "\\t", mode = SearchMode.EXTENDED),
            replacement = ",\\n"
        )
        assertEquals(2, replaced.replacementsCount)
        assertEquals("col1,\ncol2\nrow1,\nrow2", replaced.text)
    }

    @Test
    fun search_regexMode_validationFindAndReplaceWithGroups() {
        assertTrue(SearchEngine.isValidPattern(SearchOptions(query = "\\d+", mode = SearchMode.REGEX)))
        assertFalse(SearchEngine.isValidPattern(SearchOptions(query = "[unclosed", mode = SearchMode.REGEX)))
        assertFalse(SearchEngine.isValidPattern(SearchOptions(query = "", mode = SearchMode.REGEX)))

        val text = "user_12, user_345"
        val opts = SearchOptions(query = "user_(\\d+)", mode = SearchMode.REGEX)
        val matches = SearchEngine.findAll(text, opts)
        assertEquals(2, matches.size)
        assertEquals("user_12", matches[0].matchedText)
        assertEquals("user_345", matches[1].matchedText)

        val replaced = SearchEngine.replaceAll(text, opts, "id=$1")
        assertEquals(2, replaced.replacementsCount)
        assertEquals("id=12, id=345", replaced.text)

        val singleReplaced = SearchEngine.replaceSingle(text, matches[0], opts, "id=$1")
        assertEquals("id=12, user_345", singleReplaced)
    }

    @Test
    fun search_replaceAll_normalModeAndEmptyInputs() {
        val res = SearchEngine.replaceAll(
            "foo bar foo",
            SearchOptions(query = "foo", mode = SearchMode.NORMAL),
            "$1"
        )
        assertEquals(2, res.replacementsCount)
        assertEquals("$1 bar $1", res.text)

        val emptyRes = SearchEngine.replaceAll("", SearchOptions(query = "a"), "b")
        assertEquals(0, emptyRes.replacementsCount)
        assertEquals("", emptyRes.text)
    }

    @Test
    fun search_findInBuffer_streamingMode() {
        val file = tempFolder.newFile("search_stream.txt")
        FileOutputStream(file).bufferedWriter(Charsets.UTF_8).use { writer ->
            for (i in 0 until 1500) {
                if (i == 500 || i == 1200) {
                    writer.write("line-$i-NEEDLE-value\n")
                } else {
                    writer.write("line-$i-padding-0123456789abcdef0123456789abcdef\n")
                }
            }
        }

        ChunkedFileBuffer(inMemoryThresholdBytes = 16 * 1024L, maxCacheBytes = 32 * 1024, pageSizeLines = 64).use { buf ->
            buf.open(file)
            assertEquals(BufferMode.STREAMING_READ_ONLY, buf.mode)

            val matches = SearchEngine.findInBuffer(
                buf,
                SearchOptions(query = "NEEDLE", mode = SearchMode.NORMAL, matchCase = true)
            )
            assertEquals(2, matches.size)
            assertEquals(500, matches[0].lineIndex)
            assertEquals(1200, matches[1].lineIndex)
            assertEquals("NEEDLE", matches[0].matchedText)
        }
    }

    // =========================================================================
    // FormatterEngine JSON tests
    // =========================================================================

    @Test
    fun formatter_json_indentTwoFourTab_minifyAndSortKeys() {
        val raw = "{\"z\":1,\"a\":[2,3]}"

        assertEquals(
            "{\n  \"z\": 1,\n  \"a\": [\n    2,\n    3\n  ]\n}",
            FormatterEngine.formatJson(raw, JsonIndent.TWO_SPACES)
        )
        assertEquals(
            "{\n    \"z\": 1,\n    \"a\": [\n        2,\n        3\n    ]\n}",
            FormatterEngine.formatJson(raw, JsonIndent.FOUR_SPACES)
        )
        assertEquals(
            "{\n\t\"z\": 1,\n\t\"a\": [\n\t\t2,\n\t\t3\n\t]\n}",
            FormatterEngine.formatJson(raw, JsonIndent.TAB)
        )

        val spaced = "{\n  \"b\": 2,\n  \"a\": \"hello world\"\n}"
        assertEquals("{\"b\":2,\"a\":\"hello world\"}", FormatterEngine.minifyJson(spaced))

        val nested = "{\"z\":1,\"m\":{\"y\":1,\"x\":2},\"a\":0}"
        val sorted = FormatterEngine.sortJsonKeys(nested, JsonIndent.TWO_SPACES)
        assertEquals(
            "{\n  \"a\": 0,\n  \"m\": {\n    \"x\": 2,\n    \"y\": 1\n  },\n  \"z\": 1\n}",
            sorted
        )
    }

    @Test
    fun formatter_jsonc_stripCommentsPreservingStrings() {
        val jsonc = "{\n  // line comment\n  \"url\": \"https://example.com/*keep*/\",\n  /* block\n     comment */\n  \"k\": 1\n}"
        val stripped = FormatterEngine.stripJsoncComments(jsonc)
        val validation = FormatterEngine.validateJson(stripped)
        assertTrue(validation.isValid)
        assertEquals(
            "{\"url\":\"https://example.com/*keep*/\",\"k\":1}",
            FormatterEngine.minifyJson(stripped)
        )
    }

    @Test
    fun formatter_json_validateLineAndColumnError() {
        val valid = FormatterEngine.validateJson("{\"ok\":true,\"items\":[1,2,3]}")
        assertTrue(valid.isValid)
        assertNull(valid.errorMessage)
        assertEquals(-1, valid.line)
        assertEquals(-1, valid.column)

        val invalid = "{\n  \"a\": 1,\n  \"b\": invalid\n}"
        val result = FormatterEngine.validateJson(invalid)
        assertFalse(result.isValid)
        assertNotNull(result.errorMessage)
        assertEquals(3, result.line)
        assertEquals(8, result.column)
    }

    @Test
    fun formatter_json_escapeAndUnescapeString() {
        val raw = "quote:\" slash:\\ nl:\n tab:\t"
        val escaped = FormatterEngine.escapeJsonString(raw)
        assertEquals("quote:\\\" slash:\\\\ nl:\\n tab:\\t", escaped)
        assertEquals(raw, FormatterEngine.unescapeJsonString(escaped))
        assertEquals("A", FormatterEngine.unescapeJsonString("\"\\u0041\""))
    }

    // =========================================================================
    // FormatterEngine Code Prettier tests
    // =========================================================================

    @Test
    fun formatter_braceLanguage_xml_andSql() {
        val code = "if (x) {\nval s = \"}\";\n// {\nreturn 1;\n}"
        assertEquals(
            "if (x) {\n    val s = \"}\";\n    // {\n    return 1;\n}",
            FormatterEngine.formatBraceLanguage(code, "    ")
        )

        val xml = "<?xml version=\"1.0\"?><root><item id=\"1\"/><title>Hello</title></root>"
        assertEquals(
            "<?xml version=\"1.0\"?>\n<root>\n  <item id=\"1\"/>\n  <title>Hello</title>\n</root>",
            FormatterEngine.formatXmlOrHtml(xml, "  ")
        )

        val sql = "select id, name from users where active = 1 and age > 18 order by name"
        assertEquals(
            "SELECT id,\n  name\nFROM users\nWHERE active = 1\n  AND age > 18\nORDER BY name",
            FormatterEngine.formatSql(sql, "  ")
        )
    }

    // =========================================================================
    // FormatterEngine Line, Base64, URL, and Hash tests
    // =========================================================================

    @Test
    fun formatter_lineTools_sortAndRemoveDuplicates() {
        val lines = "banana\nApple\ncherry\napple"
        assertEquals("Apple\napple\nbanana\ncherry", FormatterEngine.sortLinesAsc(lines, ignoreCase = false))
        assertEquals("banana\nApple\ncherry", FormatterEngine.removeDuplicateLines("banana\nApple\nbanana\ncherry", preserveOrder = true))
        assertEquals("Apple\nbanana\ncherry", FormatterEngine.removeDuplicateLines("banana\nApple\nbanana\ncherry", preserveOrder = false))
        assertEquals("1\n2\n10", FormatterEngine.sortLinesNumeric("10\n2\n1", ascending = true))
        assertEquals("a\nb", FormatterEngine.removeEmptyLines("a\n  \n\nb"))
        assertEquals("a\nb", FormatterEngine.trimLines("  a  \n\tb\t"))
    }

    @Test
    fun formatter_base64_url_md5_sha256() {
        // RFC 4648 Base64 test vectors
        assertEquals("", FormatterEngine.encodeBase64(""))
        assertEquals("Zg==", FormatterEngine.encodeBase64("f"))
        assertEquals("Zm8=", FormatterEngine.encodeBase64("fo"))
        assertEquals("Zm9v", FormatterEngine.encodeBase64("foo"))
        assertEquals("Zm9vYmFy", FormatterEngine.encodeBase64("foobar"))
        assertEquals("foobar", FormatterEngine.decodeBase64("Zm9vYmFy"))
        assertEquals("NotePad PSD!", FormatterEngine.decodeBase64(FormatterEngine.encodeBase64("NotePad PSD!")))
        assertThrows(IllegalArgumentException::class.java) { FormatterEngine.decodeBase64("abc") }

        // URL encode/decode
        val rawUrl = "hello world & more=1"
        val encodedUrl = FormatterEngine.urlEncode(rawUrl)
        assertEquals(rawUrl, FormatterEngine.urlDecode(encodedUrl))

        // MD5 & SHA-256 standard vectors
        assertEquals("900150983cd24fb0d6963f7d28e17f72", FormatterEngine.md5("abc"))
        assertEquals(
            "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad",
            FormatterEngine.sha256("abc")
        )
    }
}
