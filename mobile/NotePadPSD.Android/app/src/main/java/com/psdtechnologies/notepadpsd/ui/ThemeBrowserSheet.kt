package com.psdtechnologies.notepadpsd.ui

import android.content.Context
import android.text.Editable
import android.text.TextWatcher
import android.view.LayoutInflater
import android.view.View
import android.view.ViewGroup
import android.widget.EditText
import android.widget.TextView
import androidx.recyclerview.widget.LinearLayoutManager
import androidx.recyclerview.widget.RecyclerView
import com.google.android.material.bottomsheet.BottomSheetDialog
import com.google.android.material.chip.Chip
import com.google.android.material.chip.ChipGroup
import com.psdtechnologies.notepadpsd.R
import com.psdtechnologies.notepadpsd.core.EditorTheme
import com.psdtechnologies.notepadpsd.core.ThemeAndSyntaxRepository
import com.psdtechnologies.notepadpsd.core.ThemeIndexEntry
import java.util.Locale

/**
 * Lazy-loaded Material 3 BottomSheet browser for 1,050+ themes from `themes.index.json`.
 */
class ThemeBrowserSheet(
    private val context: Context,
    private val repo: ThemeAndSyntaxRepository,
    private val onThemeSelected: (EditorTheme) -> Unit
) {

    fun show() {
        val dialog = BottomSheetDialog(context)
        val view = LayoutInflater.from(context).inflate(R.layout.sheet_theme_browser, null)
        dialog.setContentView(view)

        val etSearch = view.findViewById<EditText>(R.id.etThemeSearch)
        val chipGroup = view.findViewById<ChipGroup>(R.id.chipGroupCategories)
        val tvCount = view.findViewById<TextView>(R.id.tvThemeCount)
        val rvThemes = view.findViewById<RecyclerView>(R.id.rvThemes)

        val allThemes = repo.getThemeIndex()
        val categories = listOf("All") + allThemes.map { it.category }.distinct().sorted()
        var selectedCategory = "All"
        var searchQuery = ""

        val adapter = ThemeEntryAdapter { entry ->
            val loaded = repo.getTheme(entry.id)
            if (loaded != null) {
                onThemeSelected(loaded)
                dialog.dismiss()
            }
        }

        rvThemes.layoutManager = LinearLayoutManager(context)
        rvThemes.adapter = adapter

        fun applyFilter() {
            val q = searchQuery.trim().lowercase(Locale.US)
            val filtered = allThemes.filter { entry ->
                val catMatch = selectedCategory == "All" || entry.category == selectedCategory
                val queryMatch = q.isEmpty() ||
                    entry.name.lowercase(Locale.US).contains(q) ||
                    entry.category.lowercase(Locale.US).contains(q)
                catMatch && queryMatch
            }
            adapter.submitList(filtered)
            tvCount.text = "${filtered.size} of ${allThemes.size} themes"
        }

        for (cat in categories) {
            val chip = Chip(context).apply {
                text = cat
                isCheckable = true
                isChecked = cat == "All"
                setOnClickListener {
                    selectedCategory = cat
                    applyFilter()
                }
            }
            chipGroup.addView(chip)
        }

        etSearch.addTextChangedListener(object : TextWatcher {
            override fun beforeTextChanged(s: CharSequence?, start: Int, count: Int, after: Int) {}
            override fun onTextChanged(s: CharSequence?, start: Int, before: Int, count: Int) {}
            override fun afterTextChanged(s: Editable?) {
                searchQuery = s?.toString() ?: ""
                applyFilter()
            }
        })

        applyFilter()
        dialog.show()
    }

    private class ThemeEntryAdapter(
        private val onClick: (ThemeIndexEntry) -> Unit
    ) : RecyclerView.Adapter<ThemeEntryAdapter.Holder>() {

        private var items: List<ThemeIndexEntry> = emptyList()

        fun submitList(newItems: List<ThemeIndexEntry>) {
            items = newItems
            notifyDataSetChanged()
        }

        override fun getItemCount(): Int = items.size

        override fun onCreateViewHolder(parent: ViewGroup, viewType: Int): Holder {
            val v = LayoutInflater.from(parent.context)
                .inflate(R.layout.item_theme_entry, parent, false)
            return Holder(v)
        }

        override fun onBindViewHolder(holder: Holder, position: Int) {
            holder.bind(items[position])
        }

        inner class Holder(itemView: View) : RecyclerView.ViewHolder(itemView) {
            private val tvName: TextView = itemView.findViewById(R.id.tvThemeName)
            private val tvCategory: TextView = itemView.findViewById(R.id.tvThemeCategory)
            private val tvBadge: TextView = itemView.findViewById(R.id.tvThemeModeBadge)

            fun bind(entry: ThemeIndexEntry) {
                tvName.text = entry.name
                tvCategory.text = entry.category
                tvBadge.text = if (entry.isDark) "Dark" else "Light"
                itemView.setOnClickListener { onClick(entry) }
            }
        }
    }
}
