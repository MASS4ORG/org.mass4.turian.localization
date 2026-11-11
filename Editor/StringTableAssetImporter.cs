namespace Turian.Editor.Localization;

/// <summary>Validates <c>.l10n.json</c> and XLIFF 2.x locale tables and converts them into cache artifacts.</summary>
/// <remarks>
/// Both sources bake to the runtime JSON shape as the primary artifact, so games never read XLIFF. Malformed
/// files, unsupported fields such as the removed <c>plurals</c> dictionary, and invalid ICU message patterns
/// fail the import, naming the file, key and locale, rather than surfacing at runtime.
/// </remarks>
public sealed class StringTableAssetImporter : IAssetImporter
{
    /// <inheritdoc/>
    public bool IsValid(string filePath) =>
        !string.IsNullOrWhiteSpace(filePath)
        && (filePath.EndsWith(".l10n.json", StringComparison.OrdinalIgnoreCase)
            || StringTableXliff.IsFile(filePath));

    /// <inheritdoc/>
    public Asset CreateAsset(string filePath) =>
        new StringTableAsset { RelativePath = filePath };

    /// <inheritdoc/>
    public IReadOnlyList<string> ImportToCache(Asset asset, string sourcePath, string importDirectory)
    {
        ArgumentNullException.ThrowIfNull(asset);
        var table = Read(sourcePath);
        StringTableValidation.Check(table, sourcePath, out var problems);
        if (problems.Count > 0)
        {
            throw new InvalidDataException(string.Join(Environment.NewLine, problems));
        }

        var artifact = $"{IAssetImporter.PrimaryArtifactName}.l10n.json";
        File.WriteAllText(Path.Combine(importDirectory, artifact), StringTableJson.Save(table));
        return [artifact];
    }

    static StringTable Read(string sourcePath)
    {
        var text = File.ReadAllText(sourcePath);
        try
        {
            return StringTableXliff.IsFile(sourcePath)
                ? StringTableXliff.Read(text)
                : StringTableJson.Load(text);
        }
        catch (Exception ex) when (ex is XmlException or InvalidDataException or ArgumentException or FormatException)
        {
            throw new InvalidDataException($"Invalid string table {sourcePath}: {ex.Message}", ex);
        }
        catch (JsonException ex)
        {
            var hint = ex.Message.Contains("plurals", StringComparison.OrdinalIgnoreCase)
                ? " The 'plurals' dictionary is no longer supported: write one ICU plural pattern in 'translation'."
                : string.Empty;
            throw new JsonException($"Invalid string table {sourcePath}: {ex.Message}{hint}", ex);
        }
    }
}
