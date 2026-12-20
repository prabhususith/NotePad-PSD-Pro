using System.Text;
using System.Text.Json;

namespace NotePadPSD.Features;

public sealed record CsvTable(
    char Delimiter,
    IReadOnlyList<string> Headers,
    IReadOnlyList<IReadOnlyList<string>> Rows);

/// <summary>
/// RFC-4180 compliant CSV/TSV parser and converter to JSON, Markdown Table, and SQL INSERTs.
/// </summary>
public sealed class CsvTableService
{
    private static readonly char[] CandidateDelimiters = { ',', '\t', ';', '|' };

    public char DetectDelimiter(string text)
    {
        if (string.IsNullOrEmpty(text))
            return ',';

        string firstLine = text.Split('\n', 2)[0];
        char best = ',';
        int bestCount = 0;
        foreach (char d in CandidateDelimiters)
        {
            int count = firstLine.Count(c => c == d);
            if (count > bestCount)
            {
                bestCount = count;
                best = d;
            }
        }
        return best;
    }

    public CsvTable Parse(string text, char? delimiter = null)
    {
        char delim = delimiter ?? DetectDelimiter(text);
        if (string.IsNullOrWhiteSpace(text))
            return new CsvTable(delim, Array.Empty<string>(), Array.Empty<IReadOnlyList<string>>());

        var parsedRows = new List<List<string>>();
        var currentRow = new List<string>();
        var field = new StringBuilder();
        bool inQuotes = false;

        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (inQuotes)
            {
                if (c == '"')
                {
                    if (i + 1 < text.Length && text[i + 1] == '"')
                    {
                        field.Append('"');
                        i++;
                    }
                    else
                    {
                        inQuotes = false;
                    }
                }
                else
                {
                    field.Append(c);
                }
            }
            else
            {
                if (c == '"')
                {
                    inQuotes = true;
                }
                else if (c == delim)
                {
                    currentRow.Add(field.ToString());
                    field.Clear();
                }
                else if (c == '\r' || c == '\n')
                {
                    if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
                        i++;
                    currentRow.Add(field.ToString());
                    field.Clear();
                    if (currentRow.Any(x => x.Length > 0) || currentRow.Count > 1)
                        parsedRows.Add(currentRow);
                    currentRow = new List<string>();
                }
                else
                {
                    field.Append(c);
                }
            }
        }

        if (field.Length > 0 || currentRow.Count > 0)
        {
            currentRow.Add(field.ToString());
            parsedRows.Add(currentRow);
        }

        if (parsedRows.Count == 0)
            return new CsvTable(delim, Array.Empty<string>(), Array.Empty<IReadOnlyList<string>>());

        var headers = parsedRows[0];
        var rows = parsedRows.Skip(1).Select(r => (IReadOnlyList<string>)r).ToList();
        return new CsvTable(delim, headers, rows);
    }

    public string ToJson(CsvTable table)
    {
        var list = new List<Dictionary<string, string>>(table.Rows.Count);
        foreach (var row in table.Rows)
        {
            var obj = new Dictionary<string, string>();
            for (int c = 0; c < table.Headers.Count; c++)
            {
                string key = string.IsNullOrWhiteSpace(table.Headers[c]) ? $"Column{c + 1}" : table.Headers[c];
                obj[key] = c < row.Count ? row[c] : string.Empty;
            }
            list.Add(obj);
        }
        return JsonSerializer.Serialize(list, new JsonSerializerOptions { WriteIndented = true });
    }

    public string ToMarkdownTable(CsvTable table)
    {
        if (table.Headers.Count == 0)
            return string.Empty;

        var sb = new StringBuilder();
        sb.AppendLine("| " + string.Join(" | ", table.Headers) + " |");
        sb.AppendLine("| " + string.Join(" | ", table.Headers.Select(_ => "---")) + " |");
        foreach (var row in table.Rows)
        {
            var cells = Enumerable.Range(0, table.Headers.Count)
                .Select(i => i < row.Count ? row[i].Replace("|", "\\|") : string.Empty);
            sb.AppendLine("| " + string.Join(" | ", cells) + " |");
        }
        return sb.ToString();
    }

    public string ToSqlInserts(CsvTable table, string tableName = "records")
    {
        if (table.Headers.Count == 0 || table.Rows.Count == 0)
            return string.Empty;

        string cols = string.Join(", ", table.Headers.Select(h => $"[{h.Replace("]", "]]")}]"));
        var sb = new StringBuilder();
        foreach (var row in table.Rows)
        {
            var vals = Enumerable.Range(0, table.Headers.Count).Select(i =>
            {
                string v = i < row.Count ? row[i] : string.Empty;
                return double.TryParse(v, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out _)
                    ? v
                    : $"'{v.Replace("'", "''")}'";
            });
            sb.AppendLine($"INSERT INTO [{tableName}] ({cols}) VALUES ({string.Join(", ", vals)});");
        }
        return sb.ToString();
    }
}
