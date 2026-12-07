package com.psdtechnologies.notepadpsd.ui

import android.content.Context
import android.view.LayoutInflater
import com.google.android.material.dialog.MaterialAlertDialogBuilder
import com.psdtechnologies.notepadpsd.R

/**
 * Displays NotePad PSD Pro author, support email, and technical capabilities.
 */
object AboutDialog {

    fun show(context: Context) {
        val view = LayoutInflater.from(context).inflate(R.layout.dialog_about, null)
        MaterialAlertDialogBuilder(context)
            .setView(view)
            .setPositiveButton("Close", null)
            .show()
    }
}
