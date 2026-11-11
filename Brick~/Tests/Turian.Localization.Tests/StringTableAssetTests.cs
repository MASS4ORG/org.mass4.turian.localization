namespace Turian.Localization.Tests;

/// <summary>Tests that a string table asset reads, caches and invalidates its table.</summary>
public sealed class StringTableAssetTests
{
    /// <summary>The asset parses its baked table through the catalog and serves it from cache afterwards.</summary>
    [Fact]
    public void GetContent_ReadsTheTableOnceAndCachesIt()
    {
        using var catalog = new TableCatalog();
        var asset = catalog.Add("en.l10n.json", TableCatalog.Table("en", "Play"));

        var first = asset.GetContent(catalog.Database);

        Assert.Equal("en", first!.Locale);
        Assert.Same(first, asset.GetContent(catalog.Database));

        StringTableAsset.InvalidateCacheEntry(asset.Id);
        Assert.NotSame(first, asset.GetContent(catalog.Database));
        StringTableAsset.ClearCache();
    }

    /// <summary>A table that is not indexed or cannot be parsed yields nothing instead of throwing.</summary>
    [Fact]
    public void GetContent_ReturnsNullForMissingOrDamagedTables()
    {
        using var catalog = new TableCatalog();
        var damaged = catalog.Add("broken.l10n.json", "{ not json");

        Assert.Null(damaged.GetContent(catalog.Database));
        Assert.Null(new StringTableAsset().GetContent(catalog.Database));
    }

    /// <summary>A file on disk loads without a catalog.</summary>
    [Fact]
    public void LoadContent_ReadsAFileDirectly()
    {
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, TableCatalog.Table("ja", "遊ぶ"));

            Assert.Equal("ja", StringTableAsset.LoadContent(path).Locale);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
