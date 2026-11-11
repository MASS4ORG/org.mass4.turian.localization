using System.Linq;
using System.Text;

namespace Turian.Editor.Localization;

/// <summary>RFC-4180 CSV interchange for string tables.</summary>
/// <remarks>
/// Key, source, translation, note and state round-trip, and an absent translation stays distinct from an
/// intentionally empty one: CSV leaves the field unquoted rather than writing <c>""</c>.
/// </remarks>
public static class StringTableCsv
{
    /// <summary>Parses an RFC-4180 CSV document (key,source,translation,note,state) into a table.</summary>
    /// <param name="csv">The CSV text.</param>
    /// <param name="locale">The locale the rows belong to.</param>
    /// <returns>The parsed table.</returns>
    /// <exception cref="InvalidDataException">Raised when the CSV is empty.</exception>
    public static StringTable Read(string csv, string locale)
    {
        ArgumentNullException.ThrowIfNull(csv);

        var rows = Parse(csv);
        if (rows.Count == 0)
        {
            throw new InvalidDataException("CSV is empty.");
        }

        var header = rows[0]
            .Select(static (value, index) => (value, index))
            .Where(static pair => pair.value is not null)
            .ToDictionary(static pair => pair.value!, static pair => pair.index, StringComparer.OrdinalIgnoreCase);
        var table = new StringTable(locale);

        if (header.TryGetValue("key", out var keyIndex))
        {
            foreach (var row in rows.Skip(1).Where(row => keyIndex < row.Count))
            {
                table.Add(ReadEntry(row, header, keyIndex));
            }
        }

        return table;
    }

    static StringTableEntry ReadEntry(IReadOnlyList<string?> row, Dictionary<string, int> header, int keyIndex) =>
        new()
        {
            Key = row[keyIndex] ?? string.Empty,
            Source = Value(row, header, "source") ?? string.Empty,
            Translation = Value(row, header, "translation"),
            Note = Value(row, header, "note"),
            State = Value(row, header, "state") is { Length: > 0 } state ? state : "new",
        };

    // An unquoted empty field is null; a quoted "" field is an empty string.
    static string? Value(IReadOnlyList<string?> row, Dictionary<string, int> header, string name) =>
        header.TryGetValue(name, out var index) && index < row.Count ? row[index] : null;

    /// <summary>Serializes a table as RFC-4180 CSV with a header row.</summary>
    /// <param name="table">The table to export.</param>
    /// <returns>The CSV text.</returns>
    public static string Write(StringTable table)
    {
        ArgumentNullException.ThrowIfNull(table);

        var builder = new StringBuilder("key,source,translation,note,state\n");
        foreach (var entry in table.Entries)
        {
            builder.AppendJoin(',', new[] { entry.Key, entry.Source, entry.Translation, entry.Note, entry.State }
                .Select(Escape)).Append('\n');
        }

        return builder.ToString();
    }

    static string Escape(string? value) => value switch
    {
        null => string.Empty,
        "" => "\"\"",
        _ when value.AsSpan().ContainsAny(",\"\r\n") => $"\"{value.Replace("\"", "\"\"", StringComparison.Ordinal)}\"",
        _ => value,
    };

    static List<IReadOnlyList<string?>> Parse(string csv)
    {
        var rows = new List<IReadOnlyList<string?>>();
        var fields = new List<string?>();
        var value = new StringBuilder();
        var inQuotes = false;
        var wasQuoted = false;

        for (var i = 0; i < csv.Length; i++)
        {
            var ch = csv[i];
            if (ch == '"')
            {
                if (inQuotes && i + 1 < csv.Length && csv[i + 1] == '"')
                {
                    value.Append('"');
                    i++;
                }
                else
                {
                    inQuotes = !inQuotes;
                    wasQuoted = true;
                }
            }
            else if (!inQuotes && ch == ',')
            {
                EndField();
            }
            else if (!inQuotes && ch is '\n' or '\r')
            {
                i += ch == '\r' && i + 1 < csv.Length && csv[i + 1] == '\n' ? 1 : 0;
                EndField();
                EndRow();
            }
            else
            {
                value.Append(ch);
            }
        }

        if (value.Length > 0 || fields.Count > 0 || wasQuoted)
        {
            EndField();
            EndRow();
        }

        return rows;

        void EndField()
        {
            fields.Add(value.Length > 0 || wasQuoted ? value.ToString() : null);
            value.Clear();
            wasQuoted = false;
        }

        // Blank lines are skipped.
        void EndRow()
        {
            if (fields.Any(static field => field is not null))
            {
                rows.Add(fields.ToArray());
            }

            fields.Clear();
        }
    }
}
