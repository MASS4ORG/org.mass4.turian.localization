namespace Turian.Localization.Tests;

/// <summary>Tests that the brick's engine module gives a game its locale service.</summary>
public sealed class LocalizationModuleTests
{
    /// <summary>The module registers one service loaded from the game's settings and catalog.</summary>
    [Fact]
    public void ConfigureServices_RegistersOneLoadedLocaleService()
    {
        using var catalog = new TableCatalog();
        catalog.Add("pt-BR.l10n.json", TableCatalog.Table("pt-BR", "Jogar"));
        var settings = new AppSettings();
        settings.Loaded.Use(new LocalizationSettings { DefaultLocale = "pt-BR" });
        var services = new ServiceCollection()
            .AddSingleton<IAppSettings>(settings)
            .AddSingleton(catalog.Database);

        new LocalizationModule().ConfigureServices(services);
        using var provider = services.BuildServiceProvider();

        var locale = provider.GetRequiredService<LocaleService>();
        Assert.Same(locale, provider.GetRequiredService<LocaleService>());
        Assert.Same(locale, provider.GetRequiredService<ILocaleContext>());
        Assert.Equal("Jogar", locale.Translate("play"));
    }

    /// <summary>UI text is looked up by key or by its source text, and follows the active locale.</summary>
    [Fact]
    public void ConfigureServices_LocalizesUiTextByKeyOrSource()
    {
        using var catalog = new TableCatalog();
        catalog.Add("fr.l10n.json", """
            {"locale":"fr","entries":[
            {"key":"menu.play","source":"Play","translation":"Jouer"},
            {"key":"Quit","source":"Quit","translation":"Quitter"},
            {"key":"OK","source":"OK","translation":"OK"},
            {"key":"items","source":"{count, plural, one {# item} other {# items}}",
            "translation":"{count, plural, one {# objet} other {# objets}}"}]}
            """);
        var services = new ServiceCollection().AddSingleton(catalog.Database);
        new LocalizationModule().ConfigureServices(services);
        using var provider = services.BuildServiceProvider();
        var text = provider.GetRequiredService<ITextLocalizer>();

        Assert.Equal("Quit", text.Localize(null, "Quit"));
        Assert.True(provider.GetRequiredService<ILocaleContext>().SetLocale("fr"));

        Assert.Equal("Jouer", text.Localize("menu.play", "Start"));
        Assert.Equal("Quitter", text.Localize(null, "Quit"));
        Assert.Equal("Quitter", text.Localize("", "Quit"));
        Assert.Equal("OK", text.Localize("OK", "Okay"));
        Assert.Equal("Start", text.Localize("menu.unknown", "Start"));
        Assert.Equal("menu.unknown", text.Localize("menu.unknown", null));
        Assert.Equal("1234", text.Localize(null, "1234"));
        Assert.Equal("{broken", text.Localize(null, "{broken"));
        Assert.Equal("{count, plural, one {# objet} other {# objets}}", text.Localize("items", null));
        Assert.Equal(string.Empty, text.Localize(null, null));
        Assert.Equal(" ", text.Localize(null, " "));
    }

    /// <summary>A host that supplies neither settings nor a catalog still gets an English service.</summary>
    [Fact]
    public void ConfigureServices_ToleratesAMissingCatalog()
    {
        var services = new ServiceCollection();

        new LocalizationModule().ConfigureServices(services);
        using var provider = services.BuildServiceProvider();

        Assert.Equal("en", provider.GetRequiredService<ILocaleContext>().ActiveLocale);
    }

    /// <summary>Game code switches locale and formats an ICU plural through the registered context.</summary>
    [Fact]
    public void ConfigureServices_ServesLocaleChangesAndIcuPlurals()
    {
        using var catalog = new TableCatalog();
        catalog.Add("en.l10n.json", """
            {"locale":"en","entries":[{"key":"items","source":"{count, plural, one {# item} other {# items}}",
            "translation":"{count, plural, one {# item} other {# items}}"}]}
            """);
        catalog.Add("fr.l10n.json", """
            {"locale":"fr","entries":[{"key":"items","source":"{count, plural, one {# item} other {# items}}",
            "translation":"{count, plural, one {# objet} other {# objets}}"}]}
            """);
        var services = new ServiceCollection().AddSingleton(catalog.Database);
        new LocalizationModule().ConfigureServices(services);
        using var provider = services.BuildServiceProvider();

        var context = provider.GetRequiredService<ILocaleContext>();
        var generation = context.Generation;
        string? changed = null;
        context.LocaleChanged += locale => changed = locale;

        Assert.Equal("1 item", context.Translate("items", count: 1));
        Assert.Equal("2 items", provider.GetRequiredService<LocaleService>()
            .Format("items", new Dictionary<string, object?> { ["count"] = 2 }));
        Assert.True(context.SetLocale("fr"));
        Assert.Equal("fr", changed);
        Assert.NotEqual(generation, context.Generation);
        Assert.Equal("2 objets", context.Translate("items", count: 2));
    }
}
