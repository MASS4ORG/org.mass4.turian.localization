namespace Turian.Localization.Tests;

/// <summary>A temporary project folder whose registered string tables are served by an asset database.</summary>
sealed class TableCatalog : IDisposable
{
    readonly string root = Directory.CreateTempSubdirectory("turian-localization-tests").FullName;

    /// <summary>The catalog the registered tables are indexed in.</summary>
    public AssetDatabase Database { get; } = new();

    /// <summary>Writes <paramref name="json"/> as <paramref name="name"/> and registers it as a string table asset.</summary>
    /// <param name="name">The file name.</param>
    /// <param name="json">The table's file content.</param>
    /// <returns>The registered asset.</returns>
    public StringTableAsset Add(string name, string json)
    {
        var path = Path.Combine(Directory.CreateDirectory(Path.Combine(root, "Assets")).FullName, name);
        File.WriteAllText(path, json);
        var asset = new StringTableAsset { RelativePath = path };
        Assert.True(Database.RegisterAsset(asset, path));
        return asset;
    }

    /// <summary>The JSON of a one-entry table.</summary>
    /// <param name="locale">The table's locale.</param>
    /// <param name="translation">The translation of the <c>play</c> key.</param>
    /// <returns>The table text.</returns>
    public static string Table(string locale, string translation) =>
        $$"""{"locale":"{{locale}}","entries":[{"key":"play","source":"Play","translation":"{{translation}}"}]}""";

    /// <inheritdoc/>
    public void Dispose() => Directory.Delete(root, recursive: true);
}
