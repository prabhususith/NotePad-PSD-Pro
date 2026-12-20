using System.Text.RegularExpressions;
using NotePadPSD.Core.Contracts;
using NotePadPSD.Syntax;

namespace NotePadPSD.Editor;

/// <summary>
/// Pure-logic IntelliSense completion ranking and HTML5/XML tag auto-close helper.
/// </summary>
public static class IntelliSenseHelper
{
    private static readonly HashSet<string> VoidHtmlTags = new(StringComparer.OrdinalIgnoreCase)
    {
        "area", "base", "br", "col", "embed", "hr", "img", "input",
        "link", "meta", "param", "source", "track", "wbr"
    };

    private static readonly HashSet<string> MarkupLanguageIds = new(StringComparer.OrdinalIgnoreCase)
    {
        "html", "xml", "xaml", "svg", "vue", "svelte", "astro", "jsx", "tsx", "php", "razor", "ejs", "handlebars", "twig"
    };

    public static bool IsMarkupLanguage(string? languageId) =>
        !string.IsNullOrWhiteSpace(languageId) && MarkupLanguageIds.Contains(languageId);

    /// <summary>
    /// Given text immediately before the caret right after '>' is typed, returns the closing tag
    /// (e.g. "&lt;/div&gt;") if auto-close applies, or null otherwise.
    /// </summary>
    public static string? TryGetHtmlAutoCloseTag(string textBeforeCaret)
    {
        if (string.IsNullOrEmpty(textBeforeCaret) || !textBeforeCaret.EndsWith('>'))
            return null;

        if (textBeforeCaret.EndsWith("/>", StringComparison.Ordinal) ||
            textBeforeCaret.EndsWith("-->", StringComparison.Ordinal) ||
            textBeforeCaret.EndsWith("?>", StringComparison.Ordinal))
            return null;

        int lt = textBeforeCaret.LastIndexOf('<');
        if (lt < 0)
            return null;

        string inside = textBeforeCaret[(lt + 1)..^1].Trim();
        if (string.IsNullOrEmpty(inside) || inside.StartsWith('/') || inside.StartsWith('!') || inside.StartsWith('?'))
            return null;

        int spaceIdx = inside.IndexOfAny(new[] { ' ', '\t', '\r', '\n' });
        string tagName = spaceIdx > 0 ? inside[..spaceIdx] : inside;
        if (!Regex.IsMatch(tagName, @"^[A-Za-z_][\w:.-]*$"))
            return null;

        if (VoidHtmlTags.Contains(tagName))
            return null;

        return $"</{tagName}>";
    }

    /// <summary>
    /// Builds a VS Code-style ranked completion list combining predefined functions, methods,
    /// keywords, type keywords, snippets, and in-document identifiers.
    /// </summary>
    public static IReadOnlyList<string> BuildCompletionList(
        LanguageDefinition? lang,
        string documentText,
        string prefix,
        string? qualifier = null)
    {
        var candidates = new HashSet<string>(StringComparer.Ordinal);
        if (lang is not null)
        {
            foreach (var fn in lang.Functions) AddIfValid(candidates, fn);
            foreach (var fn in LanguageAutoDetector.GetPredefinedFunctions(lang.Id)) AddIfValid(candidates, fn);
            foreach (var kw in lang.Keywords) AddIfValid(candidates, kw);
            foreach (var tk in lang.TypeKeywords) AddIfValid(candidates, tk);
            foreach (var sn in lang.Snippets) AddIfValid(candidates, sn.Trim());
        }

        if (!string.IsNullOrEmpty(documentText) && documentText.Length < 512_000)
        {
            foreach (Match m in Regex.Matches(documentText, @"\b[A-Za-z_][A-Za-z0-9_]{2,}\b"))
            {
                candidates.Add(m.Value);
            }
        }

        // If user typed "Console." or "document." or "std::", match qualified members first.
        if (!string.IsNullOrWhiteSpace(qualifier))
        {
            string qDot = qualifier + ".";
            string qColon = qualifier + "::";
            var qualified = candidates
                .Where(c => c.StartsWith(qDot, StringComparison.OrdinalIgnoreCase) ||
                            c.StartsWith(qColon, StringComparison.OrdinalIgnoreCase))
                .Select(c => c.StartsWith(qDot, StringComparison.OrdinalIgnoreCase) ? c[qDot.Length..] : c[qColon.Length..])
                .Where(c => string.IsNullOrEmpty(prefix) || c.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(c => c, StringComparer.OrdinalIgnoreCase)
                .ToList();
            if (qualified.Count > 0)
                return qualified;
        }

        if (string.IsNullOrEmpty(prefix))
        {
            return candidates.OrderBy(c => c, StringComparer.OrdinalIgnoreCase).Take(80).ToList();
        }

        // Prefix matches first, then substring matches (VS Code IntelliSense style).
        var startsWith = candidates
            .Where(c => c.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ||
                        c.TrimStart('<').StartsWith(prefix.TrimStart('<'), StringComparison.OrdinalIgnoreCase))
            .OrderBy(c => c, StringComparer.OrdinalIgnoreCase);

        var contains = candidates
            .Where(c => !c.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
                        c.Contains(prefix, StringComparison.OrdinalIgnoreCase))
            .OrderBy(c => c, StringComparer.OrdinalIgnoreCase);

        return startsWith.Concat(contains).Distinct(StringComparer.Ordinal).Take(80).ToList();
    }

    private static void AddIfValid(HashSet<string> set, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
            set.Add(value);
    }

    /// <summary>
    /// Detects whether text predominantly uses tabs or 2/4-space indentation.
    /// </summary>
    public static (bool UseTabs, int IndentSize) DetectIndentation(string text)
    {
        if (string.IsNullOrEmpty(text))
            return (false, 4);

        int tabLines = 0;
        int twoSpaceLines = 0;
        int fourSpaceLines = 0;
        int inspected = 0;

        foreach (string rawLine in text.Split('\n'))
        {
            if (inspected >= 250) break;
            if (rawLine.Length == 0) continue;

            if (rawLine[0] == '\t')
            {
                tabLines++;
                inspected++;
            }
            else if (rawLine[0] == ' ')
            {
                int spaces = 0;
                while (spaces < rawLine.Length && rawLine[spaces] == ' ')
                    spaces++;
                if (spaces == 2) twoSpaceLines++;
                else if (spaces >= 4 && spaces % 4 == 0) fourSpaceLines++;
                else if (spaces % 2 == 0) twoSpaceLines++;
                inspected++;
            }
        }

        if (tabLines > twoSpaceLines && tabLines > fourSpaceLines)
            return (true, 4);
        if (twoSpaceLines > fourSpaceLines)
            return (false, 2);
        return (false, 4);
    }
}
