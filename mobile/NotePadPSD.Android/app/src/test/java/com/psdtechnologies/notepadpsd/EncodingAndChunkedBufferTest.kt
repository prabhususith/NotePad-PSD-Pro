package com.psdtechnologies.notepadpsd

import com.psdtechnologies.notepadpsd.core.BufferMode
import com.psdtechnologies.notepadpsd.core.ChunkedFileBuffer
import com.psdtechnologies.notepadpsd.core.EncodingAndEol
import com.psdtechnologies.notepadpsd.core.EolMode
import com.psdtechnologies.notepadpsd.core.TextEncoding
import org.junit.Assert.assertArrayEquals
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertThrows
import org.junit.Assert.assertTrue
import org.junit.Rule
import org.junit.Test
import org.junit.rules.TemporaryFolder
import java.io.File
import java.io.FileOutputStream

class EncodingAndChunkedBufferTest {

    @Rule
    @JvmField
    val tempFolder = TemporaryFolder()

    // =========================================================================
    // EncodingAndEol tests
    // =========================================================================

    @Test
    fun detectEncoding_utf8Bom_detectedFromBytesAndFile() {
        val sample = "Hello NotePad"
        val bytes = EncodingAndEol.encode(sample, TextEncoding.UTF_8_BOM, includeBom = true)

        assertTrue(bytes.size > sample.length)
        assertEquals(0xEF.toByte(), bytes[0])
        assertEquals(0xBB.toByte(), bytes[1])
        assertEquals(0xBF.toByte(), bytes[2])

        val fromBytes = EncodingAndEol.detectEncoding(bytes)
        assertEquals(TextEncoding.UTF_8_BOM, fromBytes.encoding)
        assertEquals(3, fromBytes.bomLength)
        assertEquals(1.0f, fromBytes.confidence, 0.001f)

        val file = tempFolder.newFile("utf8_bom.txt")
        file.writeBytes(bytes)
        val fromFile = EncodingAndEol.detectEncoding(file)
        assertEquals(TextEncoding.UTF_8_BOM, fromFile.encoding)
        assertEquals(3, fromFile.bomLength)
    }

    @Test
    fun decodeAndEncode_utf8Bom_stripAndIncludeBom() {
        val text = "Line 1\nLine 2"
        val withBom = EncodingAndEol.encode(text, TextEncoding.UTF_8_BOM, includeBom = true)
        val withoutBom = EncodingAndEol.encode(text, TextEncoding.UTF_8_BOM, includeBom = false)

        assertEquals(text, EncodingAndEol.decode(withBom, TextEncoding.UTF_8_BOM, stripBom = true))
        val unstripped = EncodingAndEol.decode(withBom, TextEncoding.UTF_8_BOM, stripBom = false)
        assertTrue(unstripped.startsWith("\uFEFF"))
        assertEquals("\uFEFF$text", unstripped)
        assertArrayEquals(text.toByteArray(Charsets.UTF_8), withoutBom)
    }

    @Test
    fun detectEncodeDecode_utf16LeAndBe_roundTrip() {
        val text = "NotePad PSD\ncafe resume"

        val leBytes = EncodingAndEol.encode(text, TextEncoding.UTF_16_LE, includeBom = true)
        assertEquals(0xFF.toByte(), leBytes[0])
        assertEquals(0xFE.toByte(), leBytes[1])
        val leDetected = EncodingAndEol.detectEncoding(leBytes)
        assertEquals(TextEncoding.UTF_16_LE, leDetected.encoding)
        assertEquals(2, leDetected.bomLength)
        assertEquals(text, EncodingAndEol.decode(leBytes, TextEncoding.UTF_16_LE, stripBom = true))

        val beBytes = EncodingAndEol.encode(text, TextEncoding.UTF_16_BE, includeBom = true)
        assertEquals(0xFE.toByte(), beBytes[0])
        assertEquals(0xFF.toByte(), beBytes[1])
        val beDetected = EncodingAndEol.detectEncoding(beBytes)
        assertEquals(TextEncoding.UTF_16_BE, beDetected.encoding)
        assertEquals(2, beDetected.bomLength)
        assertEquals(text, EncodingAndEol.decode(beBytes, TextEncoding.UTF_16_BE, stripBom = true))
    }

    @Test
    fun detectAndDecode_iso88591_andWindows1252_andUtf8() {
        // ISO-8859-1 bytes outside ASCII, avoiding 0x80..0x9F so it classifies as ISO-8859-1
        val isoText = "caf\u00E9 na\u00EFve \u00FCber"
        val isoBytes = isoText.toByteArray(Charsets.ISO_8859_1)
        val isoDetected = EncodingAndEol.detectEncoding(isoBytes)
        assertEquals(TextEncoding.ISO_8859_1, isoDetected.encoding)
        assertEquals(0, isoDetected.bomLength)
        assertEquals(isoText, EncodingAndEol.decode(isoBytes, TextEncoding.ISO_8859_1))

        // Windows-1252 byte in 0x80..0x9F (0x80 is Euro sign in Windows-1252)
        val winBytes = byteArrayOf(0x41, 0x80.toByte(), 0x42)
        val winDetected = EncodingAndEol.detectEncoding(winBytes)
        assertEquals(TextEncoding.WINDOWS_1252, winDetected.encoding)

        // Valid UTF-8 multibyte without BOM
        val utf8Bytes = "caf\u00E9 \u20AC".toByteArray(Charsets.UTF_8)
        val utf8Detected = EncodingAndEol.detectEncoding(utf8Bytes)
        assertEquals(TextEncoding.UTF_8, utf8Detected.encoding)
        assertEquals(0.98f, utf8Detected.confidence, 0.001f)

        // Empty input defaults to UTF-8
        val emptyDetected = EncodingAndEol.detectEncoding(ByteArray(0))
        assertEquals(TextEncoding.UTF_8, emptyDetected.encoding)
    }

    @Test
    fun detectAndConvertEol_crlfLfCr_convertsAllLineEndings() {
        assertEquals(EolMode.LF, EncodingAndEol.detectEol("single line"))
        assertEquals(EolMode.CRLF, EncodingAndEol.detectEol("a\r\nb\r\nc"))
        assertEquals(EolMode.LF, EncodingAndEol.detectEol("a\nb\nc"))
        assertEquals(EolMode.CR, EncodingAndEol.detectEol("a\rb\rc"))

        assertEquals(EolMode.CRLF, EncodingAndEol.detectEolFromBytes("a\r\nb\r\n".toByteArray()))
        assertEquals(EolMode.LF, EncodingAndEol.detectEolFromBytes("a\nb\n".toByteArray()))
        assertEquals(EolMode.CR, EncodingAndEol.detectEolFromBytes("a\rb\r".toByteArray()))

        val mixed = "line1\r\nline2\nline3\rline4"
        assertEquals("line1\nline2\nline3\nline4", EncodingAndEol.convertEol(mixed, EolMode.LF))
        assertEquals("line1\r\nline2\r\nline3\r\nline4", EncodingAndEol.convertEol(mixed, EolMode.CRLF))
        assertEquals("line1\rline2\rline3\rline4", EncodingAndEol.convertEol(mixed, EolMode.CR))
        assertEquals("", EncodingAndEol.convertEol("", EolMode.CRLF))
    }

    // =========================================================================
    // ChunkedFileBuffer in-memory mode tests
    // =========================================================================

    @Test
    fun chunkedBuffer_inMemory_editAndSaveAndReopen() {
        val file = tempFolder.newFile("in_memory.txt")
        ChunkedFileBuffer().use { buffer ->
            buffer.newEmpty(TextEncoding.UTF_8, EolMode.LF)
            assertEquals(BufferMode.IN_MEMORY, buffer.mode)
            assertFalse(buffer.isReadOnly)
            assertFalse(buffer.isDirty)
            assertEquals(1, buffer.lineCount)
            assertEquals("", buffer.getLine(0))

            buffer.setLine(0, "alpha")
            buffer.insertLine(1, "beta")
            buffer.insertLine(2, "gamma")
            assertTrue(buffer.isDirty)
            assertEquals(3, buffer.lineCount)
            assertEquals(listOf("alpha", "beta", "gamma"), buffer.getLines(0, 10))
            assertEquals("", buffer.getLine(-1))
            assertEquals("", buffer.getLine(99))

            val removed = buffer.removeLine(1)
            assertEquals("beta", removed)
            assertEquals(2, buffer.lineCount)
            assertEquals("alpha\ngamma", buffer.getAllText())

            buffer.setEolMode(EolMode.CRLF)
            buffer.setEncoding(TextEncoding.UTF_8_BOM)
            buffer.saveToFile(file)
            assertFalse(buffer.isDirty)
        }

        ChunkedFileBuffer().use { reopened ->
            reopened.open(file)
            assertEquals(BufferMode.IN_MEMORY, reopened.mode)
            assertEquals(TextEncoding.UTF_8_BOM, reopened.encoding)
            assertEquals(EolMode.CRLF, reopened.eolMode)
            assertEquals(2, reopened.lineCount)
            assertEquals("alpha", reopened.getLine(0))
            assertEquals("gamma", reopened.getLine(1))

            reopened.replaceAllText("one\rtwo\r\nthree")
            assertEquals(3, reopened.lineCount)
            assertEquals(listOf("one", "two", "three"), reopened.getLines(0, 3))
        }
    }

    // =========================================================================
    // ChunkedFileBuffer streaming read-only mode tests
    // =========================================================================

    @Test
    fun chunkedBuffer_streamingReadOnly_exceedsThreshold_verifiesLinesAndCache() {
        val thresholdBytes = 32L * 1024L // 32 KB threshold
        val maxCacheBytes = 16 * 1024    // 16 KB LRU cache to force page evictions
        val pageLines = 64
        val totalLines = 3000

        val largeFile = tempFolder.newFile("large_streaming.txt")
        FileOutputStream(largeFile).bufferedWriter(Charsets.UTF_8).use { writer ->
            for (i in 0 until totalLines) {
                writer.write("Line-$i-payload-0123456789abcdef0123456789abcdef")
                if (i < totalLines - 1) {
                    writer.write("\n")
                }
            }
        }
        assertTrue(largeFile.length() > thresholdBytes)
        // Also ensure it crosses multiple 64KB STREAM_BUFFER_SIZE chunks
        assertTrue(largeFile.length() > ChunkedFileBuffer.STREAM_BUFFER_SIZE * 2L)

        ChunkedFileBuffer(
            inMemoryThresholdBytes = thresholdBytes,
            maxCacheBytes = maxCacheBytes,
            pageSizeLines = pageLines
        ).use { buffer ->
            buffer.open(largeFile)
            assertEquals(BufferMode.STREAMING_READ_ONLY, buffer.mode)
            assertTrue(buffer.isReadOnly)
            assertEquals(EolMode.LF, buffer.eolMode)
            assertEquals(totalLines, buffer.lineCount)

            // Verify first, middle, and last lines
            assertEquals("Line-0-payload-0123456789abcdef0123456789abcdef", buffer.getLine(0))
            assertEquals("Line-1500-payload-0123456789abcdef0123456789abcdef", buffer.getLine(1500))
            assertEquals("Line-2999-payload-0123456789abcdef0123456789abcdef", buffer.getLine(2999))

            // Out-of-bounds line access returns empty string
            assertEquals("", buffer.getLine(-1))
            assertEquals("", buffer.getLine(totalLines))

            // Verify getLines across a page boundary (pageLines = 64)
            val window = buffer.getLines(60, 10)
            assertEquals(10, window.size)
            for (idx in 0 until 10) {
                assertEquals("Line-${60 + idx}-payload-0123456789abcdef0123456789abcdef", window[idx])
            }

            // Read across all pages sequentially to exercise LRU eviction without OOM
            var checked = 0
            while (checked < totalLines) {
                val batch = buffer.getLines(checked, 200)
                assertTrue(batch.isNotEmpty())
                assertEquals("Line-$checked-payload-0123456789abcdef0123456789abcdef", batch.first())
                checked += batch.size
            }
            assertEquals(totalLines, checked)

            // Mutations and getAllText must fail in STREAMING_READ_ONLY mode
            assertThrows(IllegalStateException::class.java) { buffer.getAllText() }
            assertThrows(IllegalStateException::class.java) { buffer.setLine(0, "mutated") }

            buffer.clearCache()
            assertEquals("Line-42-payload-0123456789abcdef0123456789abcdef", buffer.getLine(42))
        }
    }

    @Test
    fun chunkedBuffer_streamingReadOnly_utf16Le_verifiesLineIndexing() {
        val thresholdBytes = 8L * 1024L
        val totalLines = 400
        val sb = StringBuilder()
        for (i in 0 until totalLines) {
            sb.append("UTF16-Line-").append(i).append("-data-0123456789")
            if (i < totalLines - 1) sb.append("\r\n")
        }

        val utf16File: File = tempFolder.newFile("large_utf16le.txt")
        utf16File.writeBytes(EncodingAndEol.encode(sb.toString(), TextEncoding.UTF_16_LE, includeBom = true))
        assertTrue(utf16File.length() > thresholdBytes)

        ChunkedFileBuffer(
            inMemoryThresholdBytes = thresholdBytes,
            maxCacheBytes = 32 * 1024,
            pageSizeLines = 32
        ).use { buffer ->
            buffer.open(utf16File)
            assertEquals(BufferMode.STREAMING_READ_ONLY, buffer.mode)
            assertEquals(TextEncoding.UTF_16_LE, buffer.encoding)
            assertEquals(EolMode.CRLF, buffer.eolMode)
            assertEquals(totalLines, buffer.lineCount)
            assertEquals("UTF16-Line-0-data-0123456789", buffer.getLine(0))
            assertEquals("UTF16-Line-250-data-0123456789", buffer.getLine(250))
            assertEquals("UTF16-Line-399-data-0123456789", buffer.getLine(399))
        }
    }
}
