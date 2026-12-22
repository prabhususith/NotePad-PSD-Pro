package com.psdtechnologies.notepadpsd

import com.psdtechnologies.notepadpsd.core.ChunkedFileBuffer
import com.psdtechnologies.notepadpsd.core.LanguageDefinition
import com.psdtechnologies.notepadpsd.core.PdfInspector
import com.psdtechnologies.notepadpsd.ui.SymbolOutlineDialog
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test
import java.io.ByteArrayOutputStream
import java.util.zip.Deflater

class PdfAndRestTest {

    @Test
    fun pdfInspector_rejectsNonPdfBytes() {
        val res = PdfInspector.extractTextAndMetadata("Hello world plain text".toByteArray(Charsets.UTF_8))
        assertFalse(res.isPdf)
        assertEquals(0, res.pageCountEstimate)
        assertEquals("", res.extractedText)
    }

    @Test
    fun pdfInspector_extractsFlateStreamAndMetadata() {
        val contentStream = """
            BT
            /F1 12 Tf
            72 720 Td
            (Hello Redmi Note 4) Tj
            0 -18 Td
            [(NotePad) -200 (PSD Pro)] TJ
            ET
        """.trimIndent().toByteArray(Charsets.ISO_8859_1)

        val compressed = deflateBytes(contentStream)
        val out = ByteArrayOutputStream()
        out.write("%PDF-1.4\n".toByteArray(Charsets.ISO_8859_1))
        out.write("1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n".toByteArray(Charsets.ISO_8859_1))
        out.write("2 0 obj\n<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>\nendobj\n".toByteArray(Charsets.ISO_8859_1))
        out.write("3 0 obj\n<< /Type /Page /Parent 2 0 R /Contents 5 0 R >>\nendobj\n".toByteArray(Charsets.ISO_8859_1))
        out.write("4 0 obj\n<< /Type /Page /Parent 2 0 R >>\nendobj\n".toByteArray(Charsets.ISO_8859_1))
        out.write("5 0 obj\n<< /Length ${compressed.size} /Filter /FlateDecode >>\nstream\n".toByteArray(Charsets.ISO_8859_1))
        out.write(compressed)
        out.write("\nendstream\nendobj\n%%EOF\n".toByteArray(Charsets.ISO_8859_1))

        val res = PdfInspector.extractTextAndMetadata(out.toByteArray())
        assertTrue(res.isPdf)
        assertEquals(2, res.pageCountEstimate)
        assertTrue("Expected Tj text in: ${res.extractedText}", res.extractedText.contains("Hello Redmi Note 4"))
        assertTrue("Expected TJ text in: ${res.extractedText}", res.extractedText.contains("NotePad PSD Pro"))
    }

    @Test
    fun symbolOutline_extractsFallbackSymbolsAndRespectsMaxLines() {
        val lines = mutableListOf(
            "# Architecture Overview",
            "class EditorCore {",
            "    suspend fun loadFile(path: String) {",
            "def parse_tokens(src):",
            "export async function renderPreview() {"
        )
        // Pad to 3005 lines and add a symbol past the 3000-line cap
        while (lines.size < 3002) {
            lines.add("// filler line ${lines.size}")
        }
        lines.add("fun beyondLimitSymbol() {}")

        val buffer = ChunkedFileBuffer()
        buffer.newEmpty()
        buffer.replaceAllText(lines.joinToString("\n"))

        val symbols = SymbolOutlineDialog.extractSymbols(buffer, language = null)
        assertEquals(5, symbols.size)
        assertEquals(0, symbols[0].lineIndex)
        assertEquals("Architecture Overview", symbols[0].name)
        assertEquals(1, symbols[1].lineIndex)
        assertEquals("EditorCore", symbols[1].name)
        assertEquals(2, symbols[2].lineIndex)
        assertEquals("loadFile", symbols[2].name)
        assertEquals(3, symbols[3].lineIndex)
        assertEquals("parse_tokens", symbols[3].name)
        assertEquals(4, symbols[4].lineIndex)
        assertEquals("renderPreview", symbols[4].name)
    }

    @Test
    fun symbolOutline_usesLanguageFunctionRegex() {
        val lang = LanguageDefinition(
            id = "custom",
            name = "Custom",
            scintillaLexer = "null",
            extensions = listOf(".cst"),
            lineComment = "//",
            blockCommentStart = null,
            blockCommentEnd = null,
            foldStart = "{",
            foldEnd = "}",
            functionRegex = "^\\s*proc\\s+([A-Za-z_][A-Za-z0-9_]*)",
            keywords = emptyList(),
            typeKeywords = emptyList(),
            snippets = emptyList()
        )
        val buffer = ChunkedFileBuffer()
        buffer.newEmpty()
        buffer.replaceAllText("proc alpha()\nproc beta()")

        val symbols = SymbolOutlineDialog.extractSymbols(buffer, language = lang)
        assertEquals(2, symbols.size)
        assertEquals("alpha", symbols[0].name)
        assertEquals(0, symbols[0].lineIndex)
        assertEquals("beta", symbols[1].name)
        assertEquals(1, symbols[1].lineIndex)
    }

    private fun deflateBytes(input: ByteArray): ByteArray {
        val deflater = Deflater()
        deflater.setInput(input)
        deflater.finish()
        val out = ByteArrayOutputStream()
        val buf = ByteArray(1024)
        while (!deflater.finished()) {
            val count = deflater.deflate(buf)
            if (count > 0) out.write(buf, 0, count)
        }
        deflater.end()
        return out.toByteArray()
    }
}
