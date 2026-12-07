package com.psdtechnologies.notepadpsd.ui

import android.content.Context
import android.view.LayoutInflater
import android.webkit.WebView
import com.google.android.material.dialog.MaterialAlertDialogBuilder
import com.psdtechnologies.notepadpsd.R
import com.psdtechnologies.notepadpsd.core.BufferMode
import com.psdtechnologies.notepadpsd.core.ChunkedFileBuffer
import com.psdtechnologies.notepadpsd.core.EditorTheme

/**
 * Offline Markdown Live Preview dialog powered by Android [WebView].
 */
object MarkdownPreviewDialog {

    fun show(context: Context, buffer: ChunkedFileBuffer, theme: EditorTheme?) {
        val view = LayoutInflater.from(context).inflate(R.layout.dialog_markdown_preview, null)
        val webView = view.findViewById<WebView>(R.id.webViewMarkdown)
        webView.settings.javaScriptEnabled = false

        val markdown = if (buffer.mode == BufferMode.IN_MEMORY) {
            buffer.getAllText()
        } else {
            buffer.getLines(0, 500).joinToString("\n")
        }

        val bg = theme?.ui?.windowBackground ?: "#FFFFFF"
        val fg = theme?.ui?.foreground ?: "#1E1E1E"
        val accent = theme?.ui?.accent ?: "#1976D2"
        val codeBg = theme?.ui?.panelBackground ?: "#F0F0F0"

        val html = buildHtmlDocument(markdownToHtml(markdown), bg, fg, accent, codeBg)
        webView.loadDataWithBaseURL(null, html, "text/html", "UTF-8", null)

        MaterialAlertDialogBuilder(context)
            .setTitle("Markdown Preview")
            .setView(view)
            .setPositiveButton("Close", null)
            .show()
    }

    private fun buildHtmlDocument(
        bodyHtml: String,
        bgHex: String,
        fgHex: String,
        accentHex: String,
        codeBgHex: String
    ): String {
        return """
            <!DOCTYPE html>
            <html>
            <head>
            <meta charset="utf-8" />
            <style>
              body { background: $bgHex; color: $fgHex; font-family: sans-serif; line-height: 1.5; padding: 12px; }
              a { color: $accentHex; }
              code { background: $codeBgHex; padding: 2px 5px; border-radius: 4px; font-family: monospace; }
              pre { background: $codeBgHex; padding: 10px; border-radius: 6px; overflow-x: auto; }
              pre code { padding: 0; background: transparent; }
              blockquote { border-left: 3px solid $accentHex; margin: 8px 0; padding-left: 10px; opacity: 0.85; }
              hr { border: none; border-top: 1px solid $accentHex; opacity: 0.3; }
            </style>
            </head>
            <body>$bodyHtml</body>
            </html>
        """.trimIndent()
    }

    private fun markdownToHtml(md: String): String {
        val lines = md.replace("\r\n", "\n").replace('\r', '\n').split('\n')
        val sb = StringBuilder(md.length + 128)
        var inCodeBlock = false
        var inList = false

        for (line in lines) {
            val trimmed = line.trim()
            if (trimmed.startsWith("```")) {
                if (inList) {
                    sb.append("</ul>\n")
                    inList = false
                }
                if (inCodeBlock) {
                    sb.append("</code></pre>\n")
                    inCodeBlock = false
                } else {
                    sb.append("<pre><code>")
                    inCodeBlock = true
                }
                continue
            }

            if (inCodeBlock) {
                sb.append(escapeHtml(line)).append('\n')
                continue
            }

            if (trimmed.isEmpty()) {
                if (inList) {
                    sb.append("</ul>\n")
                    inList = false
                }
                continue
            }

            if (trimmed == "---" || trimmed == "***") {
                if (inList) {
                    sb.append("</ul>\n")
                    inList = false
                }
                sb.append("<hr/>\n")
                continue
            }

            if (trimmed.startsWith("- ") || trimmed.startsWith("* ")) {
                if (!inList) {
                    sb.append("<ul>\n")
                    inList = true
                }
                sb.append("<li>").append(formatInline(trimmed.substring(2))).append("</li>\n")
                continue
            }

            if (inList) {
                sb.append("</ul>\n")
                inList = false
            }

            when {
                trimmed.startsWith("### ") -> sb.append("<h3>").append(formatInline(trimmed.substring(4))).append("</h3>\n")
                trimmed.startsWith("## ") -> sb.append("<h2>").append(formatInline(trimmed.substring(3))).append("</h2>\n")
                trimmed.startsWith("# ") -> sb.append("<h1>").append(formatInline(trimmed.substring(2))).append("</h1>\n")
                trimmed.startsWith("> ") -> sb.append("<blockquote>").append(formatInline(trimmed.substring(2))).append("</blockquote>\n")
                else -> sb.append("<p>").append(formatInline(trimmed)).append("</p>\n")
            }
        }

        if (inList) sb.append("</ul>\n")
        if (inCodeBlock) sb.append("</code></pre>\n")
        return sb.toString()
    }

    private fun formatInline(raw: String): String {
        var s = escapeHtml(raw)
        s = s.replace(Regex("`([^`]+)`"), "<code>$1</code>")
        s = s.replace(Regex("\\*\\*([^*]+)\\*\\*"), "<strong>$1</strong>")
        s = s.replace(Regex("\\*([^*]+)\\*"), "<em>$1</em>")
        s = s.replace(Regex("\\[([^\\]]+)]\\(([^)]+)\\)"), "<a href=\"$2\">$1</a>")
        return s
    }

    private fun escapeHtml(text: String): String = text
        .replace("&", "&amp;")
        .replace("<", "&lt;")
        .replace(">", "&gt;")
}
