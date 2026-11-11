namespace Turian.Localization.Tests;

/// <summary>Tests that <c>.l10n.json</c> sources import into normalized cache artifacts.</summary>
public sealed class StringTableAssetImporterTests
{
    readonly StringTableAssetImporter importer = new();

    /// <summary>Only <c>.l10n.json</c> and XLIFF files are claimed.</summary>
    [Theory]
    [InlineData("Assets/pt-BR.l10n.json", true)]
    [InlineData("Assets/PT-BR.L10N.JSON", true)]
    [InlineData("Assets/pt-BR.xliff", true)]
    [InlineData("Assets/pt-BR.XLF", true)]
    [InlineData("Assets/notes.txt", false)]
    [InlineData("Assets/pt-BR.strings", false)]
    [InlineData("Assets/en.json", false)]
    [InlineData("Assets/en.l10n.json.bak", false)]
    [InlineData("", false)]
    public void IsValid_ClaimsStringTableFiles(string path, bool expected) =>
        Assert.Equal(expected, importer.IsValid(path));

    /// <summary>The created asset is a string table at the source path.</summary>
    [Fact]
    public void CreateAsset_ProducesAStringTableAsset()
    {
        var asset = Assert.IsType<StringTableAsset>(importer.CreateAsset("Assets/en.l10n.json"));

        Assert.Equal("Assets/en.l10n.json", asset.RelativePath);
    }

    /// <summary>Import rewrites the source as the primary artifact and keeps its entries.</summary>
    [Fact]
    public void ImportToCache_WritesTheNormalizedTableAsThePrimaryArtifact()
    {
        using var catalog = new TableCatalog();
        var directory = Directory.CreateTempSubdirectory("turian-localization-import");
        var source = Path.Combine(directory.FullName, "en.l10n.json");
        File.WriteAllText(source, TableCatalog.Table("en", "Play"));
        try
        {
            var artifacts = importer.ImportToCache(new StringTableAsset(), source, directory.FullName);

            var artifact = Assert.Single(artifacts);
            Assert.Equal("primary.l10n.json", artifact);
            var entry = Assert.Single(StringTableAsset.LoadContent(Path.Combine(directory.FullName, artifact)).Entries);
            Assert.Equal("Play", entry.Translation);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>A malformed source fails at import rather than at runtime.</summary>
    [Fact]
    public void ImportToCache_RejectsMalformedJson()
    {
        var directory = Directory.CreateTempSubdirectory("turian-localization-import");
        var source = Path.Combine(directory.FullName, "broken.l10n.json");
        File.WriteAllText(source, "{ not json");
        try
        {
            Assert.ThrowsAny<System.Text.Json.JsonException>(() =>
                importer.ImportToCache(new StringTableAsset(), source, directory.FullName));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>ICU plural patterns and translator metadata survive an import.</summary>
    [Fact]
    public void ImportToCache_PreservesIcuPluralsAndMetadata()
    {
        var directory = Directory.CreateTempSubdirectory("turian-localization-import");
        var source = Path.Combine(directory.FullName, "en.l10n.json");
        File.WriteAllText(source, """
            {"locale":"en","entries":[{"key":"items","source":"Items","translation":"{count, plural, one {# item} other {# items}}",
            "note":"Inventory count","state":"translated"}]}
            """);
        try
        {
            var artifact = Assert.Single(importer.ImportToCache(new StringTableAsset(), source, directory.FullName));
            var table = StringTableAsset.LoadContent(Path.Combine(directory.FullName, artifact));
            var entry = Assert.Single(table.Entries);
            Assert.Equal("Inventory count", entry.Note);
            Assert.Equal("translated", entry.State);
            Assert.Equal("{count, plural, one {# item} other {# items}}", entry.Translation);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>An XLIFF source imports as the same JSON artifact a <c>.l10n.json</c> source does.</summary>
    [Fact]
    public void ImportToCache_ConvertsXliffToTheJsonArtifact()
    {
        var directory = Directory.CreateTempSubdirectory("turian-localization-import");
        var source = Path.Combine(directory.FullName, "pt-BR.xliff");
        File.WriteAllText(source, """
            <xliff xmlns="urn:oasis:names:tc:xliff:document:2.2" version="2.2" srcLang="en" trgLang="pt-BR">
              <file id="f1">
                <unit id="u1" name="play"><notes><note>Button</note></notes>
                  <segment state="final"><source>Play</source><target>Jogar</target></segment></unit>
                <unit id="u2" name="quit"><segment><source>Quit</source></segment></unit>
              </file>
            </xliff>
            """);
        try
        {
            var artifact = Assert.Single(importer.ImportToCache(new StringTableAsset(), source, directory.FullName));

            Assert.Equal("primary.l10n.json", artifact);
            var table = StringTableAsset.LoadContent(Path.Combine(directory.FullName, artifact));
            Assert.Equal("pt-BR", table.Locale);
            Assert.Equal(
            [
                new StringTableEntry { Key = "play", Source = "Play", Translation = "Jogar", Note = "Button", State = "final" },
                new StringTableEntry { Key = "quit", Source = "Quit" },
            ], table.Entries);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>A malformed or XLIFF 1.2 source fails the import, naming the file, instead of baking an empty table.</summary>
    [Theory]
    [InlineData("<xliff")]
    [InlineData("""<xliff xmlns="urn:oasis:names:tc:xliff:document:1.2" version="1.2"><file source-language="en"><body/></file></xliff>""")]
    public void ImportToCache_RejectsUnreadableXliff(string xml)
    {
        var directory = Directory.CreateTempSubdirectory("turian-localization-import");
        var source = Path.Combine(directory.FullName, "fr.xliff");
        File.WriteAllText(source, xml);
        try
        {
            var error = Assert.Throws<InvalidDataException>(() =>
                importer.ImportToCache(new StringTableAsset(), source, directory.FullName));
            Assert.Contains(source, error.Message);
            Assert.Equal([source], Directory.GetFiles(directory.FullName));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>The removed plural dictionary fails the import with a message naming the file and the fix.</summary>
    [Fact]
    public void ImportToCache_RejectsLegacyPlurals()
    {
        var directory = Directory.CreateTempSubdirectory("turian-localization-import");
        var source = Path.Combine(directory.FullName, "en.l10n.json");
        File.WriteAllText(source, """
            {"locale":"en","entries":[{"key":"items","source":"Items","translation":"Items",
            "plurals":{"one":"# item","other":"# items"}}]}
            """);
        try
        {
            var error = Assert.ThrowsAny<System.Text.Json.JsonException>(() =>
                importer.ImportToCache(new StringTableAsset(), source, directory.FullName));
            Assert.Contains(source, error.Message);
            Assert.Contains("plurals", error.Message);
            Assert.Contains("ICU plural pattern", error.Message);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>Import rejects invalid message patterns before publishing an artifact.</summary>
    [Fact]
    public void ImportToCache_RejectsInvalidMessage()
    {
        var directory = Directory.CreateTempSubdirectory("turian-localization-import");
        var source = Path.Combine(directory.FullName, "en.l10n.json");
        File.WriteAllText(source, TableCatalog.Table("en", "{count, plural, one {item}}"));
        try
        {
            var error = Assert.Throws<InvalidDataException>(() =>
                importer.ImportToCache(new StringTableAsset(), source, directory.FullName));
            Assert.Contains("'play'", error.Message);
            Assert.Contains("en", error.Message);
            Assert.Contains("other", error.Message);
            Assert.Equal([source], Directory.GetFiles(directory.FullName));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }
}
