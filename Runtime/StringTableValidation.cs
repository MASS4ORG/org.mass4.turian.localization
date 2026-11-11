namespace Turian.Engine.Localization;

/// <summary>Checks every message pattern of a string table, entry by entry.</summary>
public static class StringTableValidation
{
    /// <summary>Splits a table into its valid entries and a report for each invalid one.</summary>
    /// <param name="table">The table to check.</param>
    /// <param name="origin">The asset or file the table came from, named in each report.</param>
    /// <param name="problems">One report per invalid entry, naming its key, locale and messages.</param>
    /// <returns>A table holding only the valid entries.</returns>
    public static StringTable Check(StringTable table, string origin, out IReadOnlyList<string> problems)
    {
        ArgumentNullException.ThrowIfNull(table);

        var formatter = new MessageFormatter();
        var valid = new StringTable(table.Locale);
        var reports = new List<string>();
        foreach (var entry in table.Entries)
        {
            var messages = new[] { entry.Source, entry.Translation }
                .OfType<string>()
                .SelectMany(formatter.Validate)
                .Select(static diagnostic => diagnostic.Message)
                .ToArray();
            if (messages.Length == 0)
            {
                valid.Add(entry);
            }
            else
            {
                reports.Add($"Invalid string '{entry.Key}' in {table.Locale} ({origin}): {string.Join("; ", messages)}");
            }
        }

        problems = reports;
        return valid;
    }
}
