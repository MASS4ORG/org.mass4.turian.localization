namespace Turian.Engine.Localization;

/// <summary>
/// Loads a project's string table assets and the source/startup locales from <see cref="LocalizationSettings"/>
/// into a <see cref="LocaleService"/>. The entry point hosts use when a project, play scope or game
/// boots, so every context gets the same behaviour: tables from the asset database, locale from settings.
/// </summary>
/// <remarks>
/// Runs after the project settings are loaded and the asset catalog is indexed. Loading is additive and
/// permissive: an unreadable table is skipped and an invalid message is dropped, each with a log entry, so a
/// project with one damaged <c>.l10n.json</c> file or entry still runs the rest localized. A dropped message
/// renders its source text.
/// </remarks>
public static class LocalizationLoader
{
    const string FallbackLocale = "en";

    /// <summary>Creates a service for a project and populates it.</summary>
    /// <param name="settings">The project settings to read locale defaults from, or <c>null</c>.</param>
    /// <param name="database">The catalog to load string table assets from, or <c>null</c>.</param>
    /// <returns>A ready-to-use service.</returns>
    public static LocaleService Create(IAppSettings? settings, AssetDatabase? database) =>
        Load(new LocaleService(new LocaleFallbackOptions(FallbackLocale), policies: Policies()), settings, database);

    /// <summary>
    /// Replaces the service's tables from the catalog and reselects the startup locale. Safe to call
    /// more than once: loading a project after switching reverts to the settings' startup locale.
    /// </summary>
    /// <param name="service">The service to populate in place.</param>
    /// <param name="settings">The project settings to read locale defaults from, or <c>null</c>.</param>
    /// <param name="database">The catalog to load string table assets from, or <c>null</c>.</param>
    /// <returns><paramref name="service"/>.</returns>
    public static LocaleService Load(LocaleService service, IAppSettings? settings, AssetDatabase? database)
    {
        ArgumentNullException.ThrowIfNull(service);

        var localization = settings?.Get<LocalizationSettings>();
        Configure(service, localization);
        service.ClearTables();
        if (database is not null)
        {
            AddTables(service, database);
        }

        SelectStartupLocale(service, localization);
        return service;
    }

    /// <summary>The fallback graph a project's settings describe: source locale, explicit edges and preset.</summary>
    /// <param name="settings">The localization settings, or <c>null</c> for an English-source project.</param>
    /// <returns>The options, with the startup locale as the initial locale.</returns>
    public static LocaleFallbackOptions FallbackOptions(LocalizationSettings? settings) =>
        new(string.IsNullOrWhiteSpace(settings?.DefaultLocale) ? FallbackLocale : settings.DefaultLocale)
        {
            InitialLocale = string.IsNullOrWhiteSpace(settings?.StartupLocale) ? null : settings.StartupLocale,
            Edges = settings?.Fallbacks.ToDictionary(static edge => edge.Key,
                static edge => (IReadOnlyList<string>)edge.Value) ?? [],
            Preset = settings?.FallbackPreset ?? LocaleFallbackPreset.Rfc4647,
        };

    /// <summary>The catalog policies of a game: an empty or untranslated entry shows its source text.</summary>
    /// <returns>The policies.</returns>
    public static CatalogPolicies Policies() => new()
    {
        Empty = EmptyTranslationPolicy.UseSource,
        Untranslated = UntranslatedEntryPolicy.UseSource,
    };

    // A bad graph must not stop the game starting: the English source applies instead.
    static void Configure(LocaleService service, LocalizationSettings? settings)
    {
        var options = FallbackOptions(settings) with { InitialLocale = null };
        try
        {
            service.ConfigureFallback(options, options.Preset == LocaleFallbackPreset.Cldr ? new CldrLocaleData() : null);
        }
        catch (ArgumentException ex)
        {
            Log.Logger.LogWarning(ex, "Ignoring the project's locale fallback policy; using the English source");
            service.ConfigureFallback(new LocaleFallbackOptions(FallbackLocale));
        }
    }

    static void AddTables(LocaleService service, AssetDatabase database)
    {
        var expectedType = typeof(StringTableAsset).FullName;
        foreach (var record in database.GetAssetsSnapshot())
        {
            if (!string.Equals(record.AssetTypeName, expectedType, StringComparison.Ordinal)
                || !database.TryGetAssetProvider(record.AssetId, out var provider) || provider is null)
            {
                continue;
            }

            try
            {
                using var reader = new StreamReader(provider.GetAssetStream());
                var table = StringTableJson.Load(reader.ReadToEnd());
                var valid = StringTableValidation.Check(table, record.SourceRelativePath, out var problems);
                foreach (var problem in problems)
                {
                    Log.Logger.LogError("{Problem}", problem);
                }

                service.AddTable(valid);
            }
            catch (Exception ex) when (ex is IOException or JsonException or ArgumentException)
            {
                Log.Logger.LogWarning(ex, "Skipping unreadable string table asset {Asset} ({RelativePath})",
                    record.AssetId, record.SourceRelativePath);
            }
        }
    }

    static void SelectStartupLocale(LocaleService service, LocalizationSettings? settings)
    {
        var startup = string.IsNullOrWhiteSpace(settings?.StartupLocale) ? service.DefaultLocale : settings.StartupLocale;
        try
        {
            service.SetLocale(startup);
        }
        catch (ArgumentException ex)
        {
            Log.Logger.LogWarning(ex, "Ignoring malformed startup locale {Locale}; using {Default}", startup,
                service.DefaultLocale);
            service.SetLocale(service.DefaultLocale);
        }
    }
}
