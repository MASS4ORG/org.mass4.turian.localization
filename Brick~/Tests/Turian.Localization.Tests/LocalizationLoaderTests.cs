namespace Turian.Localization.Tests;

/// <summary>Tests that a project's tables and default locale reach the locale service.</summary>
public sealed class LocalizationLoaderTests
{
    /// <summary>Existing serialized settings retain their original startup behavior.</summary>
    [Fact]
    public void Create_LoadsLegacySerializedSettings()
    {
        var saved = System.Text.Json.JsonSerializer.Deserialize<LocalizationSettings>(
            """{"DefaultLocale":"fr","AvailableLocales":["en","fr"]}""");
        Assert.NotNull(saved);
        var settings = new AppSettings();
        settings.Loaded.Use(saved);

        var locale = LocalizationLoader.Create(settings, null);
        Assert.Equal("fr", locale.DefaultLocale);
        Assert.Equal("fr", locale.ActiveLocale);
        Assert.Equal(["en", "fr"], saved.AvailableLocales);
    }

    /// <summary>A table still using the removed plural dictionary is skipped, not the rest of the project.</summary>
    [Fact]
    public void Load_SkipsATableWithLegacyPlurals()
    {
        using var catalog = new TableCatalog();
        catalog.Add("en.l10n.json", """
            {"locale":"en","entries":[{"key":"items","source":"Items","translation":"Items",
            "plurals":{"one":"# item","other":"# items"}}]}
            """);
        catalog.Add("fr.l10n.json", TableCatalog.Table("fr", "Jouer"));

        var service = LocalizationLoader.Create(SettingsWith("fr"), catalog.Database);

        Assert.Equal(["fr"], service.AvailableLocales);
    }

    /// <summary>A message with a syntax error is dropped alone and renders as its key.</summary>
    [Fact]
    public void Load_DropsOnlyTheInvalidEntry()
    {
        using var catalog = new TableCatalog();
        catalog.Add("en.l10n.json", """
            {"locale":"en","entries":[
              {"key":"play","source":"Play","translation":"Play"},
              {"key":"items","source":"Items","translation":"{count, plural, one {item}}"}]}
            """);

        var service = LocalizationLoader.Create(null, catalog.Database);

        Assert.Equal("Play", service.Translate("play"));
        Assert.Equal("items", service.Translate("items", count: 2));
    }

    /// <summary>A malformed startup locale is ignored with a warning and the source locale starts.</summary>
    [Fact]
    public void Load_IgnoresAMalformedStartupLocale()
    {
        using var catalog = new TableCatalog();
        catalog.Add("fr.l10n.json", TableCatalog.Table("fr", "Jouer"));
        var settings = new AppSettings();
        settings.Loaded.Use(new LocalizationSettings { DefaultLocale = "fr", StartupLocale = "not a locale!" });

        var service = LocalizationLoader.Create(settings, catalog.Database);

        Assert.Equal("fr", service.ActiveLocale);
        Assert.Equal("Jouer", service.Translate("play"));
    }

    /// <summary>A malformed fallback graph is ignored with a warning and the project still loads.</summary>
    [Fact]
    public void Load_IgnoresAMalformedFallbackGraph()
    {
        using var catalog = new TableCatalog();
        catalog.Add("en.l10n.json", TableCatalog.Table("en", "Play"));
        var settings = new AppSettings();
        settings.Loaded.Use(new LocalizationSettings { Fallbacks = new() { ["bad locale"] = ["en"] } });

        Assert.Equal("Play", LocalizationLoader.Create(settings, catalog.Database).Translate("play"));
    }

    /// <summary>The fallback options carry the source locale, startup locale, explicit edges and preset.</summary>
    [Fact]
    public void FallbackOptions_ReadsTheSettings()
    {
        var options = LocalizationLoader.FallbackOptions(new LocalizationSettings
        {
            DefaultLocale = "en",
            StartupLocale = "pt-BR",
            Fallbacks = new() { ["pt-BR"] = ["fr"] },
            FallbackPreset = LocaleFallbackPreset.Cldr,
        });

        Assert.Equal("en", options.DefaultLocale);
        Assert.Equal("pt-BR", options.InitialLocale);
        Assert.Equal(["fr"], options.Edges["pt-BR"]);
        Assert.Equal(LocaleFallbackPreset.Cldr, options.Preset);
    }

    /// <summary>Without settings the options use an English source and standard truncation.</summary>
    [Fact]
    public void FallbackOptions_DefaultsWithoutSettings()
    {
        var options = LocalizationLoader.FallbackOptions(null);

        Assert.Equal("en", options.DefaultLocale);
        Assert.Null(options.InitialLocale);
        Assert.Equal(LocaleFallbackPreset.Rfc4647, options.Preset);
    }

    /// <summary>The configured startup locale is distinct from the source locale.</summary>
    [Fact]
    public void Create_UsesSeparateStartupAndDefaultLocales()
    {
        using var catalog = new TableCatalog();
        catalog.Add("en.l10n.json", TableCatalog.Table("en", "Play"));
        catalog.Add("fr.l10n.json", TableCatalog.Table("fr", "Jouer"));
        var settings = new AppSettings();
        settings.Loaded.Use(new LocalizationSettings { DefaultLocale = "en", StartupLocale = "fr" });
        var services = new ServiceCollection().AddSingleton<IAppSettings>(settings).AddSingleton(catalog.Database);
        new LocalizationModule().ConfigureServices(services);
        using var provider = services.BuildServiceProvider();

        var locale = provider.GetRequiredService<LocaleService>();
        Assert.Equal("en", locale.DefaultLocale);
        Assert.Equal("fr", locale.ActiveLocale);
        Assert.Equal("Jouer", locale.Translate("play"));
    }

    /// <summary>Explicit fallbacks take priority over the standard locale preset in authored order.</summary>
    [Fact]
    public void Create_UsesOrderedFallbacksBeforePreset()
    {
        using var catalog = new TableCatalog();
        catalog.Add("fr.l10n.json", TableCatalog.Table("fr", "Jouer"));
        catalog.Add("de.l10n.json", TableCatalog.Table("de", "Spielen"));
        catalog.Add("pt.l10n.json", TableCatalog.Table("pt", "Jogar"));
        var settings = new AppSettings();
        settings.Loaded.Use(new LocalizationSettings
        {
            DefaultLocale = "en",
            StartupLocale = "pt-BR",
            Fallbacks = new() { ["pt-BR"] = ["fr", "de"] },
        });
        var services = new ServiceCollection().AddSingleton<IAppSettings>(settings).AddSingleton(catalog.Database);
        new LocalizationModule().ConfigureServices(services);
        using var provider = services.BuildServiceProvider();

        Assert.Equal("Jouer", provider.GetRequiredService<LocaleService>().Translate("play"));
    }

    /// <summary>The selected preset controls the parent used for regional fallback.</summary>
    [Theory]
    [InlineData(LocaleFallbackPreset.Rfc4647, "Português")]
    [InlineData(LocaleFallbackPreset.Cldr, "Português europeu")]
    public void Create_UsesSelectedFallbackPreset(LocaleFallbackPreset preset, string expected)
    {
        using var catalog = new TableCatalog();
        catalog.Add("pt.l10n.json", TableCatalog.Table("pt", "Português"));
        catalog.Add("pt-PT.l10n.json", TableCatalog.Table("pt-PT", "Português europeu"));
        var settings = new AppSettings();
        settings.Loaded.Use(new LocalizationSettings
        {
            DefaultLocale = "en",
            StartupLocale = "pt-AO",
            FallbackPreset = preset,
        });
        var locale = LocalizationLoader.Create(settings, catalog.Database);
        Assert.Equal(expected, locale.Translate("play"));
    }

    /// <summary>CLDR settings use the world-English parent for British English.</summary>
    [Fact]
    public void Create_UsesCldrWorldEnglishParent()
    {
        using var catalog = new TableCatalog();
        catalog.Add("en-001.l10n.json", TableCatalog.Table("en-001", "World English"));
        var settings = new AppSettings();
        settings.Loaded.Use(new LocalizationSettings
        {
            DefaultLocale = "fr",
            StartupLocale = "en-GB",
            FallbackPreset = LocaleFallbackPreset.Cldr,
        });
        Assert.Equal("World English", LocalizationLoader.Create(settings, catalog.Database).Translate("play"));
    }

    static AppSettings SettingsWith(string defaultLocale)
    {
        var settings = new AppSettings();
        settings.Loaded.Use(new LocalizationSettings { DefaultLocale = defaultLocale });
        return settings;
    }

    /// <summary>Every table in the catalog is added and the settings' locale is active.</summary>
    [Fact]
    public void Create_LoadsCatalogTablesAndSelectsTheDefaultLocale()
    {
        using var catalog = new TableCatalog();
        catalog.Add("en.l10n.json", TableCatalog.Table("en", "Play"));
        catalog.Add("pt-BR.l10n.json", TableCatalog.Table("pt-BR", "Jogar"));

        var service = LocalizationLoader.Create(SettingsWith("pt-BR"), catalog.Database);

        Assert.Equal("pt-BR", service.ActiveLocale);
        Assert.Equal(["en", "pt-BR"], service.AvailableLocales.Order());
        Assert.Equal("Jogar", service.Translate("play"));
    }

    /// <summary>A project without settings or a catalog still resolves authored text in English.</summary>
    [Fact]
    public void Create_WithoutSettingsOrCatalogFallsBackToEnglishSource()
    {
        var service = LocalizationLoader.Create(null, null);

        Assert.Equal("en", service.ActiveLocale);
        Assert.False(service.HasTables);
        Assert.Equal("Play", service.TranslateSource("Play"));
    }

    /// <summary>A damaged table is skipped so the rest of the project stays localized.</summary>
    [Fact]
    public void Load_SkipsAnUnreadableTable()
    {
        using var catalog = new TableCatalog();
        catalog.Add("broken.l10n.json", "{ not json");
        catalog.Add("fr.l10n.json", TableCatalog.Table("fr", "Jouer"));

        var service = LocalizationLoader.Create(SettingsWith("fr"), catalog.Database);

        Assert.Equal(["fr"], service.AvailableLocales);
        Assert.Equal("Jouer", service.Translate("play"));
    }

    /// <summary>Loading again replaces the tables and returns to the settings' locale.</summary>
    [Fact]
    public void Load_ReplacesTablesAndReselectsTheSettingsLocale()
    {
        using var first = new TableCatalog();
        first.Add("de.l10n.json", TableCatalog.Table("de", "Spielen"));
        using var second = new TableCatalog();
        second.Add("es.l10n.json", TableCatalog.Table("es", "Jugar"));
        var settings = SettingsWith("es");
        var service = LocalizationLoader.Create(settings, first.Database);
        service.SetLocale("de");

        LocalizationLoader.Load(service, settings, second.Database);

        Assert.Equal(["es"], service.AvailableLocales);
        Assert.Equal("es", service.ActiveLocale);
    }

    /// <summary>The service refuses to load into nothing.</summary>
    [Fact]
    public void Load_RejectsANullService() =>
        Assert.Throws<ArgumentNullException>(static () => LocalizationLoader.Load(null!, null, null));
}
