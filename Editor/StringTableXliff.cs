using System.Linq;
using System.Text;
using System.Xml.Linq;

namespace Turian.Editor.Localization;

/// <summary>XLIFF 2.x interchange for string tables: reads 2.0, 2.1 and 2.2, writes 2.2.</summary>
/// <remarks>
/// A unit maps to one entry: its <c>name</c> (else its <c>id</c>) is the key, its segments and ignorables are the
/// text, its notes are the note and the lowest segment state is the state. Inline codes read as their original
/// data or equivalent text; a code with neither is rejected because dropping it would lose a placeholder. The
/// plural/gender/select module is not supported: write one ICU pattern instead. Key, source, translation, note and
/// state round-trip, and an absent translation (no <c>target</c>) stays distinct from an empty one.
/// </remarks>
public static class StringTableXliff
{
    const string Namespace20 = "urn:oasis:names:tc:xliff:document:2.0";
    const string Namespace22 = "urn:oasis:names:tc:xliff:document:2.2";
    const string PgsNamespace = "urn:oasis:names:tc:xliff:pgs:1.0";
    const string SubStatePrefix = "turian:";

    // Least to most advanced; the table's "new" is XLIFF's "initial".
    static readonly string[] States = ["initial", "translated", "reviewed", "final"];

    /// <summary>Whether <paramref name="path"/> names an XLIFF file (<c>.xliff</c> or <c>.xlf</c>).</summary>
    /// <param name="path">The file path.</param>
    public static bool IsFile(string path) =>
        path.EndsWith(".xliff", StringComparison.OrdinalIgnoreCase)
        || path.EndsWith(".xlf", StringComparison.OrdinalIgnoreCase);

    /// <summary>Parses an XLIFF 2.0, 2.1 or 2.2 document into a table for its target (else source) language.</summary>
    /// <param name="xml">The XLIFF document text.</param>
    /// <returns>The parsed table.</returns>
    /// <exception cref="InvalidDataException">Raised for another XLIFF version, a unit without a usable text, or a repeated key.</exception>
    public static StringTable Read(string xml)
    {
        ArgumentNullException.ThrowIfNull(xml);

        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
        using var reader = XmlReader.Create(new StringReader(xml), settings);
        var root = XDocument.Load(reader, LoadOptions.PreserveWhitespace).Root!;
        var version = (string?)root.Attribute("version");
        var space = root.Name.Namespace;
        var supported = root.Name.LocalName == "xliff"
            && (space == Namespace20 && version is "2.0" or "2.1" || space == Namespace22 && version == "2.2");
        if (!supported)
        {
            throw new InvalidDataException(
                $"Unsupported XLIFF document (root '{root.Name}', version '{version ?? "none"}'): XLIFF 2.x (2.0, 2.1 or 2.2) is required.");
        }

        var source = (string?)root.Attribute("srcLang") ?? throw new InvalidDataException("XLIFF has no srcLang.");
        var targetLocale = (string?)root.Attribute("trgLang");
        var files = root.Elements(space + "file").ToList();
        if (files.Count == 0 || files.Any(static file => file.Attribute("id") is null))
        {
            throw new InvalidDataException("XLIFF needs at least one file element, each with an id.");
        }

        var table = new StringTable(targetLocale ?? source);
        var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var unit in files.SelectMany(Units))
        {
            var entry = ReadUnit(unit, space);
            if (!keys.Add(entry.Key))
            {
                throw new InvalidDataException($"XLIFF key '{entry.Key}' appears more than once.");
            }

            if (entry.Translation is not null && targetLocale is null)
            {
                throw new InvalidDataException("XLIFF has a target but no trgLang.");
            }

            table.Add(entry);
        }

        return table;
    }

    // Groups nest; elements of other namespaces (modules) are never units, so they are skipped with their content.
    static IEnumerable<XElement> Units(XElement parent)
    {
        foreach (var child in parent.Elements().Where(child => child.Name.Namespace == parent.Name.Namespace))
        {
            if (child.Name.LocalName == "unit")
            {
                yield return child;
            }
            else if (child.Name.LocalName == "group")
            {
                foreach (var unit in Units(child))
                {
                    yield return unit;
                }
            }
        }
    }

    static StringTableEntry ReadUnit(XElement unit, XNamespace space)
    {
        var id = (string?)unit.Attribute("id") ?? throw new InvalidDataException("XLIFF unit has no id.");
        var key = (string?)unit.Attribute("name") ?? id;
        if (unit.Attribute(XNamespace.Get(PgsNamespace) + "switch") is not null)
        {
            throw new InvalidDataException(
                $"XLIFF unit '{key}' uses the plural/gender/select module, which is not supported: write one ICU plural pattern instead.");
        }

        var data = unit.Element(space + "originalData")?.Elements(space + "data")
            .ToDictionary(static d => (string?)d.Attribute("id") ?? string.Empty, d => Text(d, key, space, []))
            ?? [];
        var parts = unit.Elements().Where(e => e.Name == space + "segment" || e.Name == space + "ignorable").ToList();
        var segments = parts.Where(static p => p.Name.LocalName == "segment").ToList();
        if (parts.Count == 0)
        {
            throw new InvalidDataException($"XLIFF unit '{key}' has no segment.");
        }

        var sourceText = new StringBuilder();
        var targetText = new StringBuilder();
        var translated = segments.Count > 0;
        foreach (var part in parts)
        {
            var src = part.Element(space + "source")
                      ?? throw new InvalidDataException($"XLIFF unit '{key}' has a segment without source.");
            var trg = part.Element(space + "target");
            var srcText = Text(src, key, space, data);
            sourceText.Append(srcText);
            targetText.Append(trg is null ? srcText : Text(trg, key, space, data));
            translated &= trg is not null || part.Name.LocalName == "ignorable";
        }

        var notes = unit.Element(space + "notes")?.Elements(space + "note").Select(static n => n.Value).ToList();
        return new StringTableEntry
        {
            Key = key,
            Source = sourceText.ToString(),
            Translation = translated ? targetText.ToString() : null,
            Note = notes is { Count: > 0 } ? string.Join('\n', notes) : null,
            State = segments.Count == 0 ? "new" : segments.Select(s => ReadState(s, key)).MinBy(static s => s.Rank).Name,
        };
    }

    static (int Rank, string Name) ReadState(XElement segment, string key)
    {
        var state = (string?)segment.Attribute("state");
        var subState = (string?)segment.Attribute("subState");
        if (state is null && subState is not null)
        {
            throw new InvalidDataException($"XLIFF unit '{key}' has a subState without a state.");
        }

        var rank = state is null ? 0 : Array.IndexOf(States, state);
        return rank < 0
            ? throw new InvalidDataException($"XLIFF unit '{key}' has the unknown state '{state}'.")
            : (rank, subState is not null && subState.StartsWith(SubStatePrefix, StringComparison.Ordinal)
                ? subState[SubStatePrefix.Length..]
                : rank == 0 ? "new" : States[rank]);
    }

    // The text of a source, target or data element, with inline codes replaced by their original data or equivalent.
    static string Text(XElement element, string key, XNamespace space, Dictionary<string, string> data)
    {
        var text = new StringBuilder();
        foreach (var node in element.Nodes())
        {
            if (node is XText literal)
            {
                text.Append(literal.Value);
            }
            else if (node is XElement { Name.Namespace: var ns } code && ns == space)
            {
                text.Append(code.Name.LocalName switch
                {
                    "ph" or "sc" or "ec" => Code(code, "dataRef", "equiv"),
                    "pc" => Code(code, "dataRefStart", "equivStart") + Text(code, key, space, data) + Code(code, "dataRefEnd", "equivEnd"),
                    "mrk" => Text(code, key, space, data),
                    "sm" or "em" => string.Empty,
                    "cp" => ((char)Convert.ToInt32((string?)code.Attribute("hex"), 16)).ToString(),
                    _ => throw new InvalidDataException($"XLIFF unit '{key}' has the unsupported element '{code.Name.LocalName}'."),
                });
            }
        }

        return text.ToString();

        string Code(XElement code, string dataRef, string equiv) =>
            (string?)code.Attribute(dataRef) is { } id && data.TryGetValue(id, out var original) ? original
            : (string?)code.Attribute(equiv) is { Length: > 0 } alternative ? alternative
            : throw new InvalidDataException(
                $"XLIFF unit '{key}': <{code.Name.LocalName}> has neither original data nor equivalent text, so a placeholder would be lost.");
    }

    /// <summary>Serializes a table as an XLIFF 2.2 document targeting its locale.</summary>
    /// <param name="table">The table to export.</param>
    /// <param name="sourceLocale">The locale the source texts are written in.</param>
    /// <returns>The XLIFF document text, without an XML declaration.</returns>
    public static string Write(StringTable table, string sourceLocale = "en")
    {
        ArgumentNullException.ThrowIfNull(table);

        XNamespace space = Namespace22;
        var number = 0;
        var file = new XElement(space + "file",
            new XAttribute("id", "f1"),
            new XAttribute(XNamespace.Xml + "space", "preserve"),
            table.Entries.Select(entry =>
            {
                var (state, subState) = WriteState(entry);
                return new XElement(space + "unit",
                    new XAttribute("id", $"u{++number}"),
                    new XAttribute("name", entry.Key),
                    entry.Note is null ? null : new XElement(space + "notes", new XElement(space + "note", entry.Note)),
                    new XElement(space + "segment",
                        new XAttribute("state", state),
                        subState is null ? null : new XAttribute("subState", subState),
                        new XElement(space + "source", Content(entry.Source, space)),
                        entry.Translation is null ? null : new XElement(space + "target", Content(entry.Translation, space))));
            }));
        var document = new XElement(space + "xliff",
            new XAttribute("version", "2.2"),
            new XAttribute("srcLang", sourceLocale),
            new XAttribute("trgLang", table.Locale),
            file);

        var output = new StringBuilder();
        // Entitize keeps carriage returns; no indentation, which would add whitespace next to a leading <cp>.
        using (var writer = XmlWriter.Create(output, new XmlWriterSettings
               { OmitXmlDeclaration = true, NewLineHandling = NewLineHandling.Entitize }))
        {
            document.WriteTo(writer);
        }

        return output.ToString();
    }

    // XLIFF has four states and no segment state without a target but "initial"; anything else rides in a subState.
    static (string State, string? SubState) WriteState(StringTableEntry entry)
    {
        if (entry.State is "translated" or "reviewed" or "final" || entry.State == "new")
        {
            return (entry.Translation is null ? "initial" : entry.State == "new" ? "initial" : entry.State, null);
        }

        var valid = entry.State.Length > 0 && !entry.State.Any(char.IsWhiteSpace);
        return (entry.Translation is null ? "initial" : "translated", valid ? SubStatePrefix + entry.State : null);
    }

    // Characters that XML cannot carry become <cp>. Notes are plain text, so an invalid character there fails the write.
    static IEnumerable<object> Content(string text, XNamespace space)
    {
        var run = new StringBuilder();
        for (var i = 0; i < text.Length; i++)
        {
            if (XmlConvert.IsXmlChar(text[i]))
            {
                run.Append(text[i]);
                continue;
            }

            if (i + 1 < text.Length && XmlConvert.IsXmlSurrogatePair(text[i + 1], text[i]))
            {
                run.Append(text[i]).Append(text[++i]);
                continue;
            }

            if (run.Length > 0)
            {
                yield return run.ToString();
                run.Clear();
            }

            yield return new XElement(space + "cp", new XAttribute("hex", ((int)text[i]).ToString("X4")));
        }

        if (run.Length > 0)
        {
            yield return run.ToString();
        }
    }
}
