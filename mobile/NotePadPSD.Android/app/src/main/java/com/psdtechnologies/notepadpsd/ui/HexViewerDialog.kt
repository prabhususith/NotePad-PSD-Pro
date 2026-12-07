package com.psdtechnologies.notepadpsd.ui

import android.content.Context
import android.view.LayoutInflater
import android.view.View
import android.view.ViewGroup
import android.widget.TextView
import androidx.recyclerview.widget.LinearLayoutManager
import androidx.recyclerview.widget.RecyclerView
import com.google.android.material.dialog.MaterialAlertDialogBuilder
import com.psdtechnologies.notepadpsd.R
import com.psdtechnologies.notepadpsd.core.BufferMode
import com.psdtechnologies.notepadpsd.core.ChunkedFileBuffer
import com.psdtechnologies.notepadpsd.core.EncodingAndEol
import java.io.RandomAccessFile
import java.util.Locale

/**
 * Virtualized Hex Viewer dialog reading 16-byte rows on-demand.
 * Safe for 100MB+ files in [BufferMode.STREAMING_READ_ONLY] without OOM.
 */
object HexViewerDialog {

    private const val BYTES_PER_ROW = 16

    fun show(context: Context, buffer: ChunkedFileBuffer) {
        val view = LayoutInflater.from(context).inflate(R.layout.dialog_hex_viewer, null)
        val tvSummary = view.findViewById<TextView>(R.id.tvHexSummary)
        val rvHex = view.findViewById<RecyclerView>(R.id.rvHexRows)

        val diskFile = buffer.currentFile
        val inMemoryBytes: ByteArray?
        val raf: RandomAccessFile?
        val totalBytes: Long

        if (buffer.mode == BufferMode.STREAMING_READ_ONLY && diskFile != null && diskFile.exists()) {
            inMemoryBytes = null
            raf = RandomAccessFile(diskFile, "r")
            totalBytes = diskFile.length()
        } else {
            raf = null
            inMemoryBytes = EncodingAndEol.encode(
                buffer.getAllText(),
                buffer.encoding,
                includeBom = buffer.encoding.hasBom
            )
            totalBytes = inMemoryBytes.size.toLong()
        }

        val totalRows = ((totalBytes + BYTES_PER_ROW - 1) / BYTES_PER_ROW).toInt().coerceAtLeast(1)
        tvSummary.text = "Hex Viewer ($totalBytes bytes, $totalRows rows)"

        rvHex.layoutManager = LinearLayoutManager(context)
        rvHex.adapter = HexRowAdapter(totalBytes, totalRows, inMemoryBytes, raf)

        val dialog = MaterialAlertDialogBuilder(context)
            .setView(view)
            .setPositiveButton("Close", null)
            .create()

        dialog.setOnDismissListener {
            try {
                raf?.close()
            } catch (_: Exception) {
            }
        }
        dialog.show()
    }

    private class HexRowAdapter(
        private val totalBytes: Long,
        private val totalRows: Int,
        private val inMemoryBytes: ByteArray?,
        private val raf: RandomAccessFile?
    ) : RecyclerView.Adapter<HexRowAdapter.Holder>() {

        override fun getItemCount(): Int = totalRows

        override fun onCreateViewHolder(parent: ViewGroup, viewType: Int): Holder {
            val v = LayoutInflater.from(parent.context)
                .inflate(R.layout.item_hex_row, parent, false)
            return Holder(v)
        }

        override fun onBindViewHolder(holder: Holder, position: Int) {
            if (totalBytes == 0L) {
                holder.tvRow.text = "00000000: (empty)"
                return
            }

            val offset = position.toLong() * BYTES_PER_ROW
            val count = minOf(BYTES_PER_ROW.toLong(), totalBytes - offset).toInt().coerceAtLeast(0)
            val rowBytes = ByteArray(count)

            if (inMemoryBytes != null) {
                System.arraycopy(inMemoryBytes, offset.toInt(), rowBytes, 0, count)
            } else if (raf != null) {
                synchronized(raf) {
                    raf.seek(offset)
                    raf.readFully(rowBytes, 0, count)
                }
            }

            val sb = StringBuilder(80)
            sb.append(String.format(Locale.US, "%08X: ", offset))
            for (i in 0 until BYTES_PER_ROW) {
                if (i < count) {
                    sb.append(String.format(Locale.US, "%02X ", rowBytes[i].toInt() and 0xFF))
                } else {
                    sb.append("   ")
                }
                if (i == 7) sb.append(' ')
            }
            sb.append("| ")
            for (i in 0 until count) {
                val c = rowBytes[i].toInt() and 0xFF
                sb.append(if (c in 32..126) c.toChar() else '.')
            }
            holder.tvRow.text = sb.toString()
        }

        class Holder(itemView: View) : RecyclerView.ViewHolder(itemView) {
            val tvRow: TextView = itemView.findViewById(R.id.tvHexRow)
        }
    }
}
