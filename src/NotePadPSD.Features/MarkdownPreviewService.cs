using System.Net;
using Markdig;

namespace NotePadPSD.Features;

/// <summary>
/// Supported built-in color themes for rendered Markdown previews.
/// </summary>
public enum MarkdownTheme
{
    Light,
    Dark
}

/// <summary>
/// Defines CSS palette values for rendered Markdown HTML documents.
/// </summary>
public sealed record MarkdownThemeColors(
    string Background,
    string Foreground,
    string MutedForeground,
    string Border,
    string CodeBackground,
    string LinkColor,
    string BlockquoteBackground,
    string TableHeaderBackground);

/// <summary>
/// Converts Markdown text to styled HTML using Markdig advanced extensions.
/// </summary>
public sealed class MarkdownPreviewService
{
    private static readonly MarkdownThemeColors LightPalette = new(
        Background: "#FFFFFF",
        Foreground: "#1F2328",
        MutedForeground: "#59636E",
        Border: "#D0D7DE",
        CodeBackground: "#F6F8FA",
        LinkColor: "#0969DA",
        BlockquoteBackground: "#F6F8FA",
        TableHeaderBackground: "#F6F8FA");

    private static readonly MarkdownThemeColors DarkPalette = new(
        Background: "#1E1E1E",
        Foreground: "#D4D4D4",
        MutedForeground: "#9DA5B4",
        Border: "#3C3C3C",
        CodeBackground: "#252526",
        LinkColor: "#4FC1FF",
        BlockquoteBackground: "#252526",
        TableHeaderBackground: "#2D2D30");

    private readonly MarkdownPipeline _pipeline;

    public MarkdownPreviewService()
    {
        _pipeline = new MarkdownPipelineBuilder()
            .UseAdvancedExtensions()
            .Build();
    }

    /// <summary>
    /// Converts Markdown text into an HTML fragment without a wrapping document shell.
    /// </summary>
    public string RenderBodyHtml(string? markdown)
    {
        return Markdown.ToHtml(markdown ?? string.Empty, _pipeline);
    }

    /// <summary>
    /// Converts Markdown text into a complete styled HTML document matching the specified theme.
    /// </summary>
    public string RenderDocumentHtml(string? markdown, bool isDarkTheme = true, string? title = null)
    {
        return RenderDocumentHtml(markdown, isDarkTheme ? MarkdownTheme.Dark : MarkdownTheme.Light, title);
    }

    /// <summary>
    /// Converts Markdown text into a complete styled HTML document matching the specified theme.
    /// </summary>
    public string RenderDocumentHtml(string? markdown, MarkdownTheme theme, string? title = null)
    {
        var colors = theme == MarkdownTheme.Dark ? DarkPalette : LightPalette;
        return RenderDocumentHtml(markdown, colors, title);
    }

    /// <summary>
    /// Converts Markdown text into a complete styled HTML document using custom theme colors.
    /// </summary>
    public string RenderDocumentHtml(string? markdown, MarkdownThemeColors colors, string? title = null)
    {
        ArgumentNullException.ThrowIfNull(colors);

        var bodyHtml = RenderBodyHtml(markdown);
        var encodedTitle = WebUtility.HtmlEncode(string.IsNullOrWhiteSpace(title) ? "Markdown Preview" : title);

        return $$"""
            <!DOCTYPE html>
            <html lang="en">
            <head>
            <meta charset="utf-8" />
            <meta name="viewport" content="width=device-width, initial-scale=1.0" />
            <title>{{encodedTitle}}</title>
            <style>
            :root {
              color-scheme: light dark;
            }
            body {
              margin: 0;
              padding: 24px 32px;
              background-color: {{colors.Background}};
              color: {{colors.Foreground}};
              font-family: -apple-system, BlinkMacSystemFont, "Segoe UI", Roboto, Oxygen, Ubuntu, Cantarell, sans-serif;
              font-size: 15px;
              line-height: 1.6;
              word-wrap: break-word;
            }
            h1, h2, h3, h4, h5, h6 {
              margin-top: 24px;
              margin-bottom: 12px;
              font-weight: 600;
              line-height: 1.25;
            }
            h1, h2 {
              padding-bottom: 0.3em;
              border-bottom: 1px solid {{colors.Border}};
            }
            a {
              color: {{colors.LinkColor}};
              text-decoration: none;
            }
            a:hover {
              text-decoration: underline;
            }
            code {
              font-family: "Cascadia Code", Consolas, "Courier New", monospace;
              font-size: 0.9em;
              background-color: {{colors.CodeBackground}};
              padding: 0.15em 0.4em;
              border-radius: 4px;
            }
            pre {
              background-color: {{colors.CodeBackground}};
              border: 1px solid {{colors.Border}};
              border-radius: 6px;
              padding: 12px 16px;
              overflow-x: auto;
            }
            pre code {
              background: transparent;
              padding: 0;
            }
            blockquote {
              margin: 16px 0;
              padding: 8px 16px;
              color: {{colors.MutedForeground}};
              background-color: {{colors.BlockquoteBackground}};
              border-left: 4px solid {{colors.Border}};
            }
            table {
              border-collapse: collapse;
              width: 100%;
              margin: 16px 0;
            }
            th, td {
              border: 1px solid {{colors.Border}};
              padding: 8px 12px;
              text-align: left;
            }
            th {
              background-color: {{colors.TableHeaderBackground}};
              font-weight: 600;
            }
            hr {
              border: 0;
              border-top: 1px solid {{colors.Border}};
              margin: 24px 0;
            }
            img {
              max-width: 100%;
              height: auto;
            }
            </style>
            </head>
            <body>
            {{bodyHtml}}
            </body>
            </html>
            """;
    }
}
