package com.psdtechnologies.notepadpsd.ui

import android.content.Context
import android.view.LayoutInflater
import android.view.View
import android.view.ViewGroup
import android.widget.AdapterView
import android.widget.ArrayAdapter
import android.widget.Spinner
import android.widget.TextView
import androidx.recyclerview.widget.LinearLayoutManager
import androidx.recyclerview.widget.RecyclerView
import com.google.android.material.dialog.MaterialAlertDialogBuilder
import com.psdtechnologies.notepadpsd.R
import com.psdtechnologies.notepadpsd.core.BufferMode

/**
 * Line-by-line Diff Compare dialog comparing the active tab against another open tab.
 */
object DiffCompareDialog {

    private enum class DiffOp { SAME, ADDED, REMOVED }
    private data class DiffLine(val op: DiffOp, val text: String)

    private const val MAX_DIFF_LINES = 2000

    fun show(context: Context, currentTab: EditorTab, allTabs: List<EditorTab>) {
        val otherTabs = allTabs.filter { it.id != currentTab.id }
        if (otherTabs.isEmpty()) {
            MaterialAlertDialogBuilder(context)
                .setTitle("Diff Compare")
                .setMessage("Open at least two tabs to compare them side by side.")
                .setPositiveButton("OK", null)
                .show()
            return
        }

        val view = LayoutInflater.from(context).inflate(R.layout.dialog_diff_compare, null)
        val spinner = view.findViewById<Spinner>(R.id.spinnerCompareTab)
        val tvStats = view.findViewById<TextView>(R.id.tvDiffStats)
        val rvDiff = view.findViewById<RecyclerView>(R.id.rvDiffRows)

        val titles = otherTabs.map { it.title }
        spinner.adapter = ArrayAdapter(context, android.R.layout.simple_spinner_dropdown_item, titles)

        val adapter = DiffAdapter()
        rvDiff.layoutManager = LinearLayoutManager(context)
        rvDiff.adapter = adapter

        fun updateDiff(targetTab: EditorTab) {
            val leftLines = extractLinesSample(currentTab)
            val rightLines = extractLinesSample(targetTab)
            val diff = computeLcsDiff(leftLines, rightLines)
            val added = diff.count { it.op == DiffOp.ADDED }
            val removed = diff.count { it.op == DiffOp.REMOVED }
            tvStats.text = "+$added added, -$removed removed (comparing '${currentTab.title}' vs '${targetTab.title}')"
            adapter.submit(diff)
        }

        spinner.onItemSelectedListener = object : AdapterView.OnItemSelectedListener {
            override fun onItemSelected(parent: AdapterView<*>?, v: View?, position: Int, id: Long) {
                updateDiff(otherTabs[position])
            }
            override fun onNothingSelected(parent: AdapterView<*>?) {}
        }

        updateDiff(otherTabs[0])

        MaterialAlertDialogBuilder(context)
            .setTitle("Diff Compare")
            .setView(view)
            .setPositiveButton("Close", null)
            .show()
    }

    private fun extractLinesSample(tab: EditorTab): List<String> {
        val buf = tab.buffer
        val count = buf.lineCount.coerceAtMost(MAX_DIFF_LINES)
        return if (buf.mode == BufferMode.IN_MEMORY) {
            buf.getLines(0, count)
        } else {
            buf.getLines(0, count)
        }
    }

    private fun computeLcsDiff(left: List<String>, right: List<String>): List<DiffLine> {
        val m = left.size
        val n = right.size
        // Guard against large O(m*n) allocation on Redmi Note 4
        if (m * n > 400_000) {
            val result = ArrayList<DiffLine>(maxOf(m, n))
            val maxLen = maxOf(m, n)
            for (i in 0 until maxLen) {
                val l = left.getOrNull(i)
                val r = right.getOrNull(i)
                if (l == r && l != null) {
                    result.add(DiffLine(DiffOp.SAME, l))
                } else {
                    if (l != null) result.add(DiffLine(DiffOp.REMOVED, l))
                    if (r != null) result.add(DiffLine(DiffOp.ADDED, r))
                }
            }
            return result
        }

        val dp = Array(m + 1) { IntArray(n + 1) }
        for (i in m - 1 downTo 0) {
            for (j in n - 1 downTo 0) {
                dp[i][j] = if (left[i] == right[j]) {
                    dp[i + 1][j + 1] + 1
                } else {
                    maxOf(dp[i + 1][j], dp[i][j + 1])
                }
            }
        }

        val out = ArrayList<DiffLine>(m + n)
        var i = 0
        var j = 0
        while (i < m && j < n) {
            if (left[i] == right[j]) {
                out.add(DiffLine(DiffOp.SAME, left[i]))
                i++
                j++
            } else if (dp[i + 1][j] >= dp[i][j + 1]) {
                out.add(DiffLine(DiffOp.REMOVED, left[i]))
                i++
            } else {
                out.add(DiffLine(DiffOp.ADDED, right[j]))
                j++
            }
        }
        while (i < m) out.add(DiffLine(DiffOp.REMOVED, left[i++]))
        while (j < n) out.add(DiffLine(DiffOp.ADDED, right[j++]))
        return out
    }

    private class DiffAdapter : RecyclerView.Adapter<DiffAdapter.Holder>() {
        private var items: List<DiffLine> = emptyList()

        fun submit(newItems: List<DiffLine>) {
            items = newItems
            notifyDataSetChanged()
        }

        override fun getItemCount(): Int = items.size

        override fun onCreateViewHolder(parent: ViewGroup, viewType: Int): Holder {
            val v = LayoutInflater.from(parent.context)
                .inflate(R.layout.item_diff_row, parent, false)
            return Holder(v)
        }

        override fun onBindViewHolder(holder: Holder, position: Int) {
            val item = items[position]
            val prefix = when (item.op) {
                DiffOp.ADDED -> "+ "
                DiffOp.REMOVED -> "- "
                DiffOp.SAME -> "  "
            }
            val bg = when (item.op) {
                DiffOp.ADDED -> 0x334CAF50
                DiffOp.REMOVED -> 0x33F44336
                DiffOp.SAME -> 0x00000000
            }
            holder.tvRow.setBackgroundColor(bg)
            holder.tvRow.text = prefix + item.text
        }

        class Holder(itemView: View) : RecyclerView.ViewHolder(itemView) {
            val tvRow: TextView = itemView.findViewById(R.id.tvDiffRow)
        }
    }
}
