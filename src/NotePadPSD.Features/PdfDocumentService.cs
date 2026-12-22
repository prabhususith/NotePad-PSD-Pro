using System.Text;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;

namespace NotePadPSD.Features;

public sealed record PdfExtractResult(
    bool Success,
    string? ErrorMessage,
    int PageCount,
    string Title,
    string Author,
    string ExtractedText);

/// <summary>
/// Extracts metadata and page-by-page text from PDF documents using PdfPig.
/// </summary>
public sealed class PdfDocumentService
{
    public PdfExtractResult ExtractFromFile(string filePath, int maxPages = 500)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
        {
            return new PdfExtractResult(
                false,
                "PDF file not found.",
                0,
                string.Empty,
                string.Empty,
                string.Empty);
        }

        try
        {
            using var document = PdfDocument.Open(filePath);
            int totalPages = document.NumberOfPages;
            string title = document.Information?.Title ?? string.Empty;
            string author = document.Information?.Author ?? string.Empty;

            int pagesToRead = maxPages <= 0 ? 0 : Math.Min(totalPages, maxPages);
            var sb = new StringBuilder();

            for (int pageNumber = 1; pageNumber <= pagesToRead; pageNumber++)
            {
                var page = document.GetPage(pageNumber);
                string pageText = ContentOrderTextExtractor.GetText(page);
                if (string.IsNullOrWhiteSpace(pageText))
                {
                    pageText = page.Text ?? string.Empty;
                }

                if (pageNumber > 1)
                {
                    sb.AppendLine();
                }

                sb.AppendLine($"=== Page {pageNumber} of {totalPages} ===");
                sb.AppendLine(pageText.TrimEnd());
            }

            if (totalPages > pagesToRead)
            {
                sb.AppendLine();
                sb.AppendLine($"[Truncated: extracted {pagesToRead} of {totalPages} pages.]");
            }

            return new PdfExtractResult(
                true,
                null,
                totalPages,
                title,
                author,
                sb.ToString());
        }
        catch (Exception ex)
        {
            return new PdfExtractResult(
                false,
                ex.Message,
                0,
                string.Empty,
                string.Empty,
                string.Empty);
        }
    }
}
