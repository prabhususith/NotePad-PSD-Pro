using System.Drawing;
using System.Drawing.Printing;
using System.Windows.Forms;

namespace NotePadPSD.UI.Services;

/// <summary>
/// Native Windows printing and print preview for documents with optional line numbers and headers.
/// </summary>
public sealed class DocumentPrintService
{
    public static IReadOnlyList<string> PaginateLines(string text, int linesPerPage, bool includeLineNumbers)
    {
        if (linesPerPage < 1) linesPerPage = 60;
        string[] raw = (text ?? string.Empty).Replace("\r\n", "\n").Split('\n');
        int width = raw.Length.ToString().Length;

        var pages = new List<string>();
        for (int i = 0; i < raw.Length; i += linesPerPage)
        {
            int take = Math.Min(linesPerPage, raw.Length - i);
            var chunk = new string[take];
            for (int j = 0; j < take; j++)
            {
                chunk[j] = includeLineNumbers
                    ? $"{(i + j + 1).ToString().PadLeft(width)} | {raw[i + j]}"
                    : raw[i + j];
            }
            pages.Add(string.Join(Environment.NewLine, chunk));
        }

        if (pages.Count == 0)
            pages.Add(string.Empty);
        return pages;
    }

    public bool Print(string title, string text, string fontFamily = "Consolas", float fontSize = 9.5f, bool includeLineNumbers = true)
    {
        using var doc = BuildPrintDocument(title, text, fontFamily, fontSize, includeLineNumbers);
        using var dlg = new PrintDialog
        {
            Document = doc,
            UseEXDialog = true
        };
        if (dlg.ShowDialog() != DialogResult.OK)
            return false;

        doc.Print();
        return true;
    }

    public void ShowPrintPreview(string title, string text, string fontFamily = "Consolas", float fontSize = 9.5f, bool includeLineNumbers = true)
    {
        using var doc = BuildPrintDocument(title, text, fontFamily, fontSize, includeLineNumbers);
        using var preview = new PrintPreviewDialog
        {
            Document = doc,
            Width = 900,
            Height = 700
        };
        preview.ShowDialog();
    }

    private static PrintDocument BuildPrintDocument(string title, string text, string fontFamily, float fontSize, bool includeLineNumbers)
    {
        var doc = new PrintDocument { DocumentName = title };
        IReadOnlyList<string> pages = Array.Empty<string>();
        int pageIndex = 0;

        doc.BeginPrint += (_, _) =>
        {
            pageIndex = 0;
        };

        doc.PrintPage += (_, e) =>
        {
            using var bodyFont = new Font(fontFamily, fontSize);
            using var headerFont = new Font("Segoe UI", 8.5f, FontStyle.Bold);
            float lineHeight = bodyFont.GetHeight(e.Graphics!);
            int linesPerPage = Math.Max(10, (int)((e.MarginBounds.Height - 28) / lineHeight));

            if (pages.Count == 0)
            {
                pages = PaginateLines(text, linesPerPage, includeLineNumbers);
            }

            string header = $"{title}  |  Page {pageIndex + 1} of {pages.Count}  |  NotePad PSD Pro";
            e.Graphics!.DrawString(header, headerFont, Brushes.DimGray, e.MarginBounds.Left, e.MarginBounds.Top - 18);
            e.Graphics.DrawString(pages[pageIndex], bodyFont, Brushes.Black, e.MarginBounds, StringFormat.GenericTypographic);

            pageIndex++;
            e.HasMorePages = pageIndex < pages.Count;
        };

        return doc;
    }
}
