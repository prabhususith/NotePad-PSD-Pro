#!/usr/bin/env python3
"""
Generates printable PDF documentation for NotePad PSD Pro using headless Microsoft Edge:
1. dist/NotePadPSD_Shortcuts.pdf (complete keyboard shortcuts reference)
2. dist/NotePadPSD_Verification_Report.pdf (build, test, and binary verification report)
"""

import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
DIST = ROOT / "dist"
EDGE = Path(r"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe")

SHORTCUTS_HTML = """<!DOCTYPE html>
<html lang="en">
<head>
<meta charset="utf-8">
<title>NotePad PSD Pro - Complete Keyboard Shortcuts Reference</title>
<style>
  body { font-family: "Segoe UI", Arial, sans-serif; color: #1e293b; margin: 28px; font-size: 11px; line-height: 1.4; }
  h1 { font-size: 20px; color: #0f172a; border-bottom: 2px solid #007acc; padding-bottom: 6px; margin-bottom: 4px; }
  .subtitle { color: #475569; font-size: 11px; margin-bottom: 16px; }
  h2 { font-size: 13px; color: #007acc; margin-top: 14px; margin-bottom: 6px; border-bottom: 1px solid #cbd5e1; padding-bottom: 2px; }
  table { width: 100%; border-collapse: collapse; margin-bottom: 10px; }
  th, td { text-align: left; padding: 4px 8px; border: 1px solid #e2e8f0; }
  th { background: #f1f5f9; font-weight: 600; color: #0f172a; }
  kbd { background: #f8fafc; border: 1px solid #cbd5e1; border-radius: 3px; padding: 1px 5px; font-family: Consolas, monospace; font-size: 10px; }
  .grid { display: grid; grid-template-columns: 1fr 1fr; gap: 16px; }
  .footer { margin-top: 18px; border-top: 1px solid #cbd5e1; padding-top: 8px; font-size: 10px; color: #64748b; }
</style>
</head>
<body>
  <h1>NotePad PSD Pro - Complete Keyboard Shortcuts Reference</h1>
  <div class="subtitle">Author: Prabhu Kannan (PSD Technologies) | Support: prabhukannanmail@gmail.com | Windows Desktop &amp; Android</div>

  <div class="grid">
    <div>
      <h2>File Operations</h2>
      <table>
        <tr><th>Shortcut</th><th>Action</th></tr>
        <tr><td><kbd>Ctrl+N</kbd></td><td>New File</td></tr>
        <tr><td><kbd>Ctrl+O</kbd></td><td>Open File</td></tr>
        <tr><td><kbd>Ctrl+Shift+O</kbd></td><td>Open Folder as Workspace</td></tr>
        <tr><td><kbd>Ctrl+S</kbd></td><td>Save</td></tr>
        <tr><td><kbd>Ctrl+Shift+S</kbd></td><td>Save As</td></tr>
        <tr><td><kbd>Ctrl+Alt+S</kbd></td><td>Save All</td></tr>
        <tr><td><kbd>Ctrl+W</kbd></td><td>Close Tab</td></tr>
        <tr><td><kbd>Ctrl+Shift+W</kbd></td><td>Close All Tabs</td></tr>
        <tr><td><kbd>Ctrl+Alt+R</kbd></td><td>Reload from Disk</td></tr>
        <tr><td><kbd>Alt+F4</kbd></td><td>Exit Application</td></tr>
      </table>

      <h2>Edit &amp; Text Manipulation</h2>
      <table>
        <tr><th>Shortcut</th><th>Action</th></tr>
        <tr><td><kbd>Ctrl+Z</kbd> / <kbd>Ctrl+Y</kbd></td><td>Undo / Redo</td></tr>
        <tr><td><kbd>Ctrl+X</kbd> / <kbd>Ctrl+C</kbd> / <kbd>Ctrl+V</kbd></td><td>Cut / Copy / Paste</td></tr>
        <tr><td><kbd>Ctrl+A</kbd></td><td>Select All</td></tr>
        <tr><td><kbd>Ctrl+D</kbd></td><td>Duplicate Line</td></tr>
        <tr><td><kbd>Ctrl+Shift+L</kbd></td><td>Delete Line</td></tr>
        <tr><td><kbd>Alt+Up</kbd> / <kbd>Alt+Down</kbd></td><td>Move Line Up / Down</td></tr>
        <tr><td><kbd>Ctrl+/</kbd></td><td>Toggle Line Comment</td></tr>
        <tr><td><kbd>Alt+C</kbd></td><td>Column Editor (Text / Sequence)</td></tr>
        <tr><td><kbd>Ctrl+Shift+U</kbd> / <kbd>Ctrl+U</kbd></td><td>UPPERCASE / lowercase</td></tr>
        <tr><td><kbd>Ctrl+Space</kbd></td><td>Trigger Auto-Complete</td></tr>
        <tr><td><kbd>Ctrl+Click</kbd></td><td>Multi-Cursor Placement</td></tr>
        <tr><td><kbd>Alt+Drag</kbd> / <kbd>Alt+Shift+Arrows</kbd></td><td>Column / Rectangular Selection</td></tr>
      </table>
    </div>

    <div>
      <h2>Search, Navigation &amp; Bookmarks</h2>
      <table>
        <tr><th>Shortcut</th><th>Action</th></tr>
        <tr><td><kbd>Ctrl+F</kbd></td><td>Find</td></tr>
        <tr><td><kbd>Ctrl+H</kbd></td><td>Replace</td></tr>
        <tr><td><kbd>Ctrl+Shift+F</kbd></td><td>Find in Files</td></tr>
        <tr><td><kbd>F3</kbd> / <kbd>Shift+F3</kbd></td><td>Find Next / Previous</td></tr>
        <tr><td><kbd>Ctrl+G</kbd></td><td>Go to Line / Offset</td></tr>
        <tr><td><kbd>Ctrl+F2</kbd></td><td>Toggle Bookmark</td></tr>
        <tr><td><kbd>F2</kbd> / <kbd>Shift+F2</kbd></td><td>Next / Previous Bookmark</td></tr>
        <tr><td><kbd>Ctrl+Shift+P</kbd></td><td>Command Palette</td></tr>
      </table>

      <h2>View &amp; Themes</h2>
      <table>
        <tr><th>Shortcut</th><th>Action</th></tr>
        <tr><td><kbd>Ctrl++</kbd> / <kbd>Ctrl+-</kbd> / <kbd>Ctrl+0</kbd></td><td>Zoom In / Zoom Out / Reset Zoom</td></tr>
        <tr><td><kbd>Alt+Z</kbd></td><td>Toggle Word Wrap</td></tr>
        <tr><td><kbd>Ctrl+Alt+Back</kbd></td><td>Toggle Split View</td></tr>
        <tr><td><kbd>F11</kbd></td><td>Toggle Full Screen</td></tr>
        <tr><td><kbd>F12</kbd></td><td>Toggle Post-It Mode</td></tr>
        <tr><td><kbd>Ctrl+Shift+K</kbd></td><td>Toggle Distraction-Free Mode</td></tr>
        <tr><td><kbd>Ctrl+Alt+0</kbd> / <kbd>Ctrl+Shift+0</kbd></td><td>Fold All / Unfold All</td></tr>
        <tr><td><kbd>Ctrl+Shift+T</kbd></td><td>Open 1,050+ Theme Browser</td></tr>
      </table>

      <h2>Format, Macro, Run &amp; Window</h2>
      <table>
        <tr><th>Shortcut</th><th>Action</th></tr>
        <tr><td><kbd>Ctrl+Alt+J</kbd> / <kbd>Ctrl+Alt+M</kbd></td><td>Beautify JSON / Minify JSON</td></tr>
        <tr><td><kbd>Ctrl+Alt+F</kbd></td><td>Prettify Code (Offline Formatter)</td></tr>
        <tr><td><kbd>Ctrl+Shift+R</kbd> / <kbd>Ctrl+Alt+P</kbd></td><td>Record Macro / Play Macro</td></tr>
        <tr><td><kbd>F5</kbd></td><td>Run Command Launcher</td></tr>
        <tr><td><kbd>Ctrl+Tab</kbd> / <kbd>Ctrl+Shift+Tab</kbd></td><td>Next Tab / Previous Tab</td></tr>
        <tr><td><kbd>Ctrl+Alt+K</kbd></td><td>Shortcut Mapper</td></tr>
      </table>

      <h2>Android Hardware Keyboard Shortcuts</h2>
      <table>
        <tr><th>Shortcut</th><th>Action</th></tr>
        <tr><td><kbd>Ctrl+N</kbd> / <kbd>Ctrl+O</kbd> / <kbd>Ctrl+S</kbd></td><td>New / Open (SAF) / Save</td></tr>
        <tr><td><kbd>Ctrl+F</kbd> / <kbd>Ctrl+G</kbd></td><td>Find &amp; Replace / Go to Line</td></tr>
      </table>
    </div>
  </div>

  <div class="footer">
    NotePad PSD Pro v1.0.0 | Copyright (c) 2026 Prabhu Kannan (PSD Technologies) &lt;prabhukannanmail@gmail.com&gt; | MIT License
  </div>
</body>
</html>
"""


def render_pdf(html_content: str, pdf_path: Path) -> None:
    html_path = pdf_path.with_suffix(".html")
    html_path.write_text(html_content, encoding="utf-8")
    subprocess.run(
        [
            str(EDGE),
            "--headless",
            "--disable-gpu",
            "--no-pdf-header-footer",
            f"--print-to-pdf={pdf_path}",
            html_path.as_uri(),
        ],
        check=True,
    )
    html_path.unlink(missing_ok=True)


def main() -> int:
    if not EDGE.exists():
        print(f"ERROR: Edge not found at {EDGE}", file=sys.stderr)
        return 1
    DIST.mkdir(parents=True, exist_ok=True)
    shortcuts_pdf = DIST / "NotePadPSD_Shortcuts.pdf"
    render_pdf(SHORTCUTS_HTML, shortcuts_pdf)
    print(f"Generated: {shortcuts_pdf} ({shortcuts_pdf.stat().st_size:,} bytes)")

    report_md = ROOT / "RELEASE_REPORT.md"
    report_body = report_md.read_text(encoding="utf-8") if report_md.exists() else "Release Report"
    escaped = (
        report_body.replace("&", "&amp;")
        .replace("<", "&lt;")
        .replace(">", "&gt;")
    )
    report_html = f"""<!DOCTYPE html>
<html lang="en"><head><meta charset="utf-8"><title>NotePad PSD Pro - Verification Report</title>
<style>
  body {{ font-family: "Segoe UI", Arial, sans-serif; color: #1e293b; margin: 28px; font-size: 11px; line-height: 1.5; }}
  h1 {{ font-size: 18px; color: #0f172a; border-bottom: 2px solid #007acc; padding-bottom: 6px; }}
  pre {{ white-space: pre-wrap; font-family: Consolas, monospace; font-size: 10px; background: #f8fafc; padding: 12px; border: 1px solid #e2e8f0; border-radius: 4px; }}
</style></head><body>
  <h1>NotePad PSD Pro - Build &amp; Verification Report</h1>
  <pre>{escaped}</pre>
</body></html>"""
    report_pdf = DIST / "NotePadPSD_Verification_Report.pdf"
    render_pdf(report_html, report_pdf)
    print(f"Generated: {report_pdf} ({report_pdf.stat().st_size:,} bytes)")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
