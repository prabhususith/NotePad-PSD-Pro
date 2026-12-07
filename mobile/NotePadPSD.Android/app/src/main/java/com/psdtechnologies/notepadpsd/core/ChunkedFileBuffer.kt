package com.psdtechnologies.notepadpsd.core

import java.io.BufferedInputStream
import java.io.Closeable
import java.io.File
import java.io.FileInputStream
import java.io.FileOutputStream
import java.io.RandomAccessFile
import java.nio.ByteBuffer
import java.nio.channels.FileChannel
import java.nio.charset.CodingErrorAction

/**
 * Operating mode of [ChunkedFileBuffer].
 */
enum class BufferMode {
    /** File is < 5MB (or newly created) and held in an editable MutableList<String>. */
    IN_MEMORY,

    /** File is >= 5MB and streamed on-demand via FileChannel + bounded LRU page cache. */
    STREAMING_READ_ONLY
}

/**
 * Virtualized chunked file reader and editor buffer designed for constrained-RAM devices
 * (e.g., Xiaomi Redmi Note 4 with 2GB-4GB RAM, Android minSdk 23).
 *
 * - Files smaller than [inMemoryThresholdBytes] (default 5MB) open in [BufferMode.IN_MEMORY]
 *   with full editing support.
 * - Larger files (100MB+) open in [BufferMode.STREAMING_READ_ONLY]: line byte offsets are
 *   indexed in a single 64KB streaming pass into a primitive LongArray (no boxed Longs),
 *   and visible line windows are read on demand via [FileChannel] with a byte-bounded LRU
 *   page cache (<= 4MB).
 */
class ChunkedFileBuffer(
    private val inMemoryThresholdBytes: Long = DEFAULT_IN_MEMORY_THRESHOLD_BYTES,
    private val maxCacheBytes: Int = DEFAULT_MAX_CACHE_BYTES,
    private val pageSizeLines: Int = DEFAULT_PAGE_LINES
) : Closeable {

    companion object {
        const val DEFAULT_IN_MEMORY_THRESHOLD_BYTES: Long = 5L * 1024L * 1024L // 5 MB
        const val DEFAULT_MAX_CACHE_BYTES: Int = 4 * 1024 * 1024 // 4 MB
        const val STREAM_BUFFER_SIZE: Int = 64 * 1024 // 64 KB
        const val DEFAULT_PAGE_LINES: Int = 128
    }

    private class LongArrayList(initialCapacity: Int = 1024) {
        private var data = LongArray(initialCapacity)
        var size: Int = 0
            private set

        fun add(value: Long) {
            if (size == data.size) {
                val newCap = if (data.size < 65536) data.size * 2 else data.size + (data.size shr 1)
                data = data.copyOf(newCap)
            }
            data[size++] = value
        }

        operator fun get(index: Int): Long = data[index]

        fun clear() {
            size = 0
            data = LongArray(0)
        }
    }

    private data class CachedPage(
        val lines: List<String>,
        val estimatedBytes: Int
    )

    var currentFile: File? = null
        private set
    var mode: BufferMode = BufferMode.IN_MEMORY
        private set
    var encoding: TextEncoding = TextEncoding.UTF_8
        private set
    var eolMode: EolMode = EolMode.LF
        private set
    var fileSizeBytes: Long = 0L
        private set
    var isDirty: Boolean = false
        private set

    private val ioLock = Any()

    // In-memory storage for < 5MB files
    private val inMemoryLines: MutableList<String> = mutableListOf("")

    // Streaming storage for >= 5MB files
    private var lineStartOffsets = LongArrayList(0)
    private var bomOffsetBytes: Long = 0L
    private var randomAccessFile: RandomAccessFile? = null
    private var fileChannel: FileChannel? = null

    private var currentCacheBytes: Int = 0
    private val pageCache = object : LinkedHashMap<Int, CachedPage>(32, 0.75f, true) {}

    val lineCount: Int
        get() = when (mode) {
            BufferMode.IN_MEMORY -> inMemoryLines.size
            BufferMode.STREAMING_READ_ONLY -> lineStartOffsets.size
        }

    val isReadOnly: Boolean
        get() = mode == BufferMode.STREAMING_READ_ONLY

    /**
     * Initializes an empty editable in-memory buffer.
     */
    fun newEmpty(
        encoding: TextEncoding = TextEncoding.UTF_8,
        eolMode: EolMode = EolMode.LF
    ) {
        synchronized(ioLock) {
            closeStreamingHandles()
            this.currentFile = null
            this.mode = BufferMode.IN_MEMORY
            this.encoding = encoding
            this.eolMode = eolMode
            this.fileSizeBytes = 0L
            this.isDirty = false
            this.inMemoryLines.clear()
            this.inMemoryLines.add("")
        }
    }

    /**
     * Opens [file], automatically choosing [BufferMode.IN_MEMORY] or [BufferMode.STREAMING_READ_ONLY].
     * Optionally accepts [overrideEncoding] to re-open with an explicit encoding.
     */
    fun open(file: File, overrideEncoding: TextEncoding? = null) {
        require(file.exists() && file.isFile) { "File does not exist: ${file.absolutePath}" }

        synchronized(ioLock) {
            closeStreamingHandles()
            this.currentFile = file
            this.fileSizeBytes = file.length()
            this.isDirty = false

            val detected = EncodingAndEol.detectEncoding(file)
            val chosenEncoding = overrideEncoding ?: detected.encoding
            this.encoding = chosenEncoding
            this.bomOffsetBytes = if (hasBomInFile(file, chosenEncoding)) {
                chosenEncoding.bomBytes.size.toLong()
            } else {
                0L
            }

            if (fileSizeBytes < inMemoryThresholdBytes) {
                loadInMemory(file, chosenEncoding)
            } else {
                openStreaming(file, chosenEncoding)
            }
        }
    }

    /**
     * Returns a single line at [lineIndex] (0-based).
     */
    fun getLine(lineIndex: Int): String {
        if (lineIndex < 0 || lineIndex >= lineCount) return ""
        return when (mode) {
            BufferMode.IN_MEMORY -> inMemoryLines[lineIndex]
            BufferMode.STREAMING_READ_ONLY -> {
                val pageIndex = lineIndex / pageSizeLines
                val page = getOrLoadPage(pageIndex)
                val offsetInPage = lineIndex - (pageIndex * pageSizeLines)
                if (offsetInPage in page.indices) page[offsetInPage] else ""
            }
        }
    }

    /**
     * Reads a window of [count] lines starting at [startLine] (0-based).
     * Ideal for RecyclerView / virtualized editor viewport rendering.
     */
    fun getLines(startLine: Int, count: Int): List<String> {
        if (count <= 0 || lineCount == 0) return emptyList()
        val start = startLine.coerceIn(0, lineCount - 1)
        val endExclusive = (start + count).coerceAtMost(lineCount)
        if (start >= endExclusive) return emptyList()

        if (mode == BufferMode.IN_MEMORY) {
            return ArrayList(inMemoryLines.subList(start, endExclusive))
        }

        val result = ArrayList<String>(endExclusive - start)
        var current = start
        while (current < endExclusive) {
            val pageIndex = current / pageSizeLines
            val page = getOrLoadPage(pageIndex)
            val pageStartLine = pageIndex * pageSizeLines
            val fromInPage = (current - pageStartLine).coerceAtLeast(0)
            val toInPage = (endExclusive - pageStartLine).coerceAtMost(page.size)
            for (i in fromInPage until toInPage) {
                result.add(page[i])
            }
            current = pageStartLine + toInPage
            if (toInPage <= fromInPage) break
        }
        return result
    }

    /**
     * Replaces line content at [lineIndex] in [BufferMode.IN_MEMORY].
     */
    fun setLine(lineIndex: Int, text: String) {
        requireEditable()
        if (lineIndex !in 0 until inMemoryLines.size) return
        if (inMemoryLines[lineIndex] != text) {
            inMemoryLines[lineIndex] = text
            isDirty = true
        }
    }

    /**
     * Inserts a new line at [lineIndex] in [BufferMode.IN_MEMORY].
     */
    fun insertLine(lineIndex: Int, text: String) {
        requireEditable()
        val idx = lineIndex.coerceIn(0, inMemoryLines.size)
        inMemoryLines.add(idx, text)
        isDirty = true
    }

    /**
     * Removes the line at [lineIndex] in [BufferMode.IN_MEMORY].
     */
    fun removeLine(lineIndex: Int): String {
        requireEditable()
        if (lineIndex !in 0 until inMemoryLines.size) return ""
        val removed = inMemoryLines.removeAt(lineIndex)
        if (inMemoryLines.isEmpty()) {
            inMemoryLines.add("")
        }
        isDirty = true
        return removed
    }

    /**
     * Replaces all text in [BufferMode.IN_MEMORY].
     */
    fun replaceAllText(text: String) {
        requireEditable()
        inMemoryLines.clear()
        splitLinesInto(text, inMemoryLines)
        isDirty = true
    }

    /**
     * Returns full text in [BufferMode.IN_MEMORY] using [eolMode].
     * Throws [IllegalStateException] in streaming mode to prevent OOM.
     */
    fun getAllText(): String {
        requireEditable()
        return inMemoryLines.joinToString(separator = eolMode.sequence)
    }

    /**
     * Updates target [EolMode] for saving in [BufferMode.IN_MEMORY].
     */
    fun setEolMode(targetEol: EolMode) {
        requireEditable()
        if (this.eolMode != targetEol) {
            this.eolMode = targetEol
            this.isDirty = true
        }
    }

    /**
     * Updates target [TextEncoding] for saving in [BufferMode.IN_MEMORY].
     */
    fun setEncoding(targetEncoding: TextEncoding) {
        requireEditable()
        if (this.encoding != targetEncoding) {
            this.encoding = targetEncoding
            this.isDirty = true
        }
    }

    /**
     * Saves the in-memory buffer to [targetFile] (defaults to [currentFile]).
     */
    fun saveToFile(
        targetFile: File? = currentFile,
        targetEncoding: TextEncoding = encoding,
        targetEol: EolMode = eolMode
    ) {
        requireEditable()
        val file = targetFile ?: throw IllegalStateException("No target file specified for save")
        val text = inMemoryLines.joinToString(separator = targetEol.sequence)
        val encoded = EncodingAndEol.encode(text, targetEncoding, includeBom = targetEncoding.hasBom)
        file.parentFile?.mkdirs()
        FileOutputStream(file).use { fos ->
            fos.write(encoded)
            fos.flush()
        }
        this.currentFile = file
        this.encoding = targetEncoding
        this.eolMode = targetEol
        this.fileSizeBytes = encoded.size.toLong()
        this.isDirty = false
    }

    /**
     * Clears the LRU page cache (e.g. on Android `onTrimMemory`).
     */
    fun clearCache() {
        synchronized(ioLock) {
            pageCache.clear()
            currentCacheBytes = 0
        }
    }

    override fun close() {
        synchronized(ioLock) {
            closeStreamingHandles()
            inMemoryLines.clear()
            inMemoryLines.add("")
        }
    }

    private fun requireEditable() {
        check(mode == BufferMode.IN_MEMORY) {
            "Buffer is in STREAMING_READ_ONLY mode (file size: $fileSizeBytes bytes)"
        }
    }

    private fun loadInMemory(file: File, chosenEncoding: TextEncoding) {
        mode = BufferMode.IN_MEMORY
        val bytes = file.readBytes()
        val decoded = EncodingAndEol.decode(bytes, chosenEncoding, stripBom = true)
        eolMode = EncodingAndEol.detectEol(decoded)
        inMemoryLines.clear()
        splitLinesInto(decoded, inMemoryLines)
    }

    private fun openStreaming(file: File, chosenEncoding: TextEncoding) {
        mode = BufferMode.STREAMING_READ_ONLY
        val offsets = LongArrayList(4096)
        offsets.add(bomOffsetBytes)

        val isUtf16Le = chosenEncoding == TextEncoding.UTF_16_LE
        val isUtf16Be = chosenEncoding == TextEncoding.UTF_16_BE

        if (isUtf16Le || isUtf16Be) {
            indexLinesUtf16(file, bomOffsetBytes, isUtf16Le, offsets)
        } else {
            indexLinesByteStream(file, bomOffsetBytes, offsets)
        }

        lineStartOffsets = offsets
        val raf = RandomAccessFile(file, "r")
        randomAccessFile = raf
        fileChannel = raf.channel
    }

    private fun indexLinesByteStream(file: File, startOffset: Long, offsets: LongArrayList) {
        val buf = ByteArray(STREAM_BUFFER_SIZE)
        var crlfCount = 0
        var lfCount = 0
        var crCount = 0
        var pendingCr = false
        var pos = startOffset

        BufferedInputStream(FileInputStream(file), STREAM_BUFFER_SIZE).use { bis ->
            var toSkip = startOffset
            while (toSkip > 0) {
                val skipped = bis.skip(toSkip)
                if (skipped <= 0) break
                toSkip -= skipped
            }

            while (true) {
                val read = bis.read(buf)
                if (read <= 0) break
                var i = 0
                if (pendingCr) {
                    pendingCr = false
                    if (buf[0] == '\n'.code.toByte()) {
                        crlfCount++
                        offsets.add(pos + 1)
                        i = 1
                    } else {
                        crCount++
                        offsets.add(pos)
                    }
                }
                while (i < read) {
                    val b = buf[i]
                    if (b == '\r'.code.toByte()) {
                        if (i + 1 < read) {
                            if (buf[i + 1] == '\n'.code.toByte()) {
                                crlfCount++
                                offsets.add(pos + i + 2)
                                i += 2
                                continue
                            } else {
                                crCount++
                                offsets.add(pos + i + 1)
                            }
                        } else {
                            pendingCr = true
                        }
                    } else if (b == '\n'.code.toByte()) {
                        lfCount++
                        offsets.add(pos + i + 1)
                    }
                    i++
                }
                pos += read
            }
            if (pendingCr) {
                crCount++
                offsets.add(pos)
            }
        }

        eolMode = when {
            crlfCount == 0 && lfCount == 0 && crCount == 0 -> EolMode.LF
            crlfCount >= lfCount && crlfCount >= crCount -> EolMode.CRLF
            lfCount >= crlfCount && lfCount >= crCount -> EolMode.LF
            else -> EolMode.CR
        }
    }

    private fun indexLinesUtf16(
        file: File,
        startOffset: Long,
        littleEndian: Boolean,
        offsets: LongArrayList
    ) {
        val buf = ByteArray(STREAM_BUFFER_SIZE)
        var crlfCount = 0
        var lfCount = 0
        var crCount = 0
        var pendingCr = false
        var pos = startOffset
        var leftoverByte: Byte? = null

        BufferedInputStream(FileInputStream(file), STREAM_BUFFER_SIZE).use { bis ->
            var toSkip = startOffset
            while (toSkip > 0) {
                val skipped = bis.skip(toSkip)
                if (skipped <= 0) break
                toSkip -= skipped
            }

            while (true) {
                val read = bis.read(buf)
                if (read <= 0) break

                val work: ByteArray
                val workLen: Int
                val baseOffset: Long
                if (leftoverByte != null) {
                    work = ByteArray(read + 1)
                    work[0] = leftoverByte!!
                    System.arraycopy(buf, 0, work, 1, read)
                    workLen = read + 1
                    baseOffset = pos - 1
                    leftoverByte = null
                } else {
                    work = buf
                    workLen = read
                    baseOffset = pos
                }

                val evenLen = workLen and 1.inv()
                if (evenLen < workLen) {
                    leftoverByte = work[workLen - 1]
                }

                var i = 0
                if (pendingCr && evenLen >= 2) {
                    pendingCr = false
                    val ch = readUtf16Unit(work, 0, littleEndian)
                    if (ch == '\n'.code) {
                        crlfCount++
                        offsets.add(baseOffset + 2)
                        i = 2
                    } else {
                        crCount++
                        offsets.add(baseOffset)
                    }
                }

                while (i < evenLen) {
                    val ch = readUtf16Unit(work, i, littleEndian)
                    if (ch == '\r'.code) {
                        if (i + 2 < evenLen) {
                            val next = readUtf16Unit(work, i + 2, littleEndian)
                            if (next == '\n'.code) {
                                crlfCount++
                                offsets.add(baseOffset + i + 4)
                                i += 4
                                continue
                            } else {
                                crCount++
                                offsets.add(baseOffset + i + 2)
                            }
                        } else {
                            pendingCr = true
                        }
                    } else if (ch == '\n'.code) {
                        lfCount++
                        offsets.add(baseOffset + i + 2)
                    }
                    i += 2
                }
                pos += read
            }
            if (pendingCr) {
                crCount++
                offsets.add(pos)
            }
        }

        eolMode = when {
            crlfCount == 0 && lfCount == 0 && crCount == 0 -> EolMode.LF
            crlfCount >= lfCount && crlfCount >= crCount -> EolMode.CRLF
            lfCount >= crlfCount && lfCount >= crCount -> EolMode.LF
            else -> EolMode.CR
        }
    }

    private fun readUtf16Unit(buf: ByteArray, index: Int, littleEndian: Boolean): Int {
        val b0 = buf[index].toInt() and 0xFF
        val b1 = buf[index + 1].toInt() and 0xFF
        return if (littleEndian) (b1 shl 8) or b0 else (b0 shl 8) or b1
    }

    private fun getOrLoadPage(pageIndex: Int): List<String> {
        synchronized(ioLock) {
            pageCache[pageIndex]?.let { return it.lines }
            val loaded = readPageFromChannel(pageIndex)
            putPageInCache(pageIndex, loaded)
            return loaded.lines
        }
    }

    private fun readPageFromChannel(pageIndex: Int): CachedPage {
        val channel = fileChannel ?: return CachedPage(emptyList(), 0)
        val totalLines = lineStartOffsets.size
        val startLine = pageIndex * pageSizeLines
        if (startLine >= totalLines) return CachedPage(emptyList(), 0)
        val endLineExclusive = minOf(startLine + pageSizeLines, totalLines)

        val lines = ArrayList<String>(endLineExclusive - startLine)
        var estimatedBytes = 64

        val pageStartByte = lineStartOffsets[startLine]
        val pageEndByte = if (endLineExclusive < totalLines) {
            lineStartOffsets[endLineExclusive]
        } else {
            fileSizeBytes
        }

        val totalBytesLong = (pageEndByte - pageStartByte).coerceAtLeast(0L)
        // Guard against single pathological line > 4MB causing OOM on Redmi Note 4
        val maxSinglePageRead = maxCacheBytes.toLong().coerceAtLeast(256 * 1024L)
        if (totalBytesLong <= maxSinglePageRead) {
            val byteLen = totalBytesLong.toInt()
            val raw = ByteArray(byteLen)
            readFully(channel, pageStartByte, raw)
            val decoder = encoding.charset.newDecoder()
                .onMalformedInput(CodingErrorAction.REPLACE)
                .onUnmappableCharacter(CodingErrorAction.REPLACE)

            for (lineIdx in startLine until endLineExclusive) {
                val relStart = (lineStartOffsets[lineIdx] - pageStartByte).toInt()
                val absEnd = if (lineIdx + 1 < totalLines) lineStartOffsets[lineIdx + 1] else fileSizeBytes
                val relEnd = (absEnd - pageStartByte).toInt().coerceIn(relStart, byteLen)
                val lineStr = decodeTrimmedLine(raw, relStart, relEnd, decoder)
                lines.add(lineStr)
                estimatedBytes += 40 + (lineStr.length * 2)
            }
        } else {
            // Very long lines: read each line capped to safe preview length
            val decoder = encoding.charset.newDecoder()
                .onMalformedInput(CodingErrorAction.REPLACE)
                .onUnmappableCharacter(CodingErrorAction.REPLACE)
            val capBytes = 512 * 1024
            for (lineIdx in startLine until endLineExclusive) {
                val startByte = lineStartOffsets[lineIdx]
                val endByte = if (lineIdx + 1 < totalLines) lineStartOffsets[lineIdx + 1] else fileSizeBytes
                val len = (endByte - startByte).coerceIn(0L, capBytes.toLong()).toInt()
                val raw = ByteArray(len)
                readFully(channel, startByte, raw)
                val lineStr = decodeTrimmedLine(raw, 0, len, decoder)
                lines.add(lineStr)
                estimatedBytes += 40 + (lineStr.length * 2)
            }
        }

        return CachedPage(lines, estimatedBytes)
    }

    private fun readFully(channel: FileChannel, offset: Long, dst: ByteArray) {
        if (dst.isEmpty()) return
        val bb = ByteBuffer.wrap(dst)
        var pos = offset
        while (bb.hasRemaining()) {
            val n = channel.read(bb, pos)
            if (n <= 0) break
            pos += n
        }
    }

    private fun decodeTrimmedLine(
        raw: ByteArray,
        start: Int,
        end: Int,
        decoder: java.nio.charset.CharsetDecoder
    ): String {
        if (end <= start) return ""
        decoder.reset()
        val decoded = decoder.decode(ByteBuffer.wrap(raw, start, end - start)).toString()
        var trimEnd = decoded.length
        while (trimEnd > 0 && (decoded[trimEnd - 1] == '\n' || decoded[trimEnd - 1] == '\r')) {
            trimEnd--
        }
        return if (trimEnd == decoded.length) decoded else decoded.substring(0, trimEnd)
    }

    private fun putPageInCache(pageIndex: Int, page: CachedPage) {
        // Evict oldest pages until under budget
        val iter = pageCache.entries.iterator()
        while (currentCacheBytes + page.estimatedBytes > maxCacheBytes && iter.hasNext()) {
            val eldest = iter.next()
            currentCacheBytes -= eldest.value.estimatedBytes
            iter.remove()
        }
        if (page.estimatedBytes <= maxCacheBytes) {
            pageCache[pageIndex] = page
            currentCacheBytes += page.estimatedBytes
        }
    }

    private fun hasBomInFile(file: File, encoding: TextEncoding): Boolean {
        val bom = encoding.bomBytes
        if (bom.isEmpty() || file.length() < bom.size) return false
        val head = ByteArray(bom.size)
        FileInputStream(file).use { fis ->
            val n = fis.read(head)
            if (n < bom.size) return false
        }
        for (i in bom.indices) {
            if (head[i] != bom[i]) return false
        }
        return true
    }

    private fun splitLinesInto(text: String, out: MutableList<String>) {
        if (text.isEmpty()) {
            out.add("")
            return
        }
        var lineStart = 0
        var i = 0
        val len = text.length
        while (i < len) {
            val c = text[i]
            if (c == '\r') {
                out.add(text.substring(lineStart, i))
                if (i + 1 < len && text[i + 1] == '\n') {
                    i += 2
                } else {
                    i++
                }
                lineStart = i
            } else if (c == '\n') {
                out.add(text.substring(lineStart, i))
                i++
                lineStart = i
            } else {
                i++
            }
        }
        out.add(text.substring(lineStart, len))
    }

    private fun closeStreamingHandles() {
        pageCache.clear()
        currentCacheBytes = 0
        lineStartOffsets.clear()
        try {
            fileChannel?.close()
        } catch (_: Exception) {
        }
        try {
            randomAccessFile?.close()
        } catch (_: Exception) {
        }
        fileChannel = null
        randomAccessFile = null
    }
}
