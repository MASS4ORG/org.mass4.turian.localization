namespace Turian.Engine.Localization;

/// <summary>
/// Registers the game's <see cref="LocaleService"/>, also as its <see cref="ILocaleContext"/>, and the
/// <see cref="ITextLocalizer"/> that translates UI text over it.
/// </summary>
public sealed class LocalizationModule : IEngineServiceModule
{
    /// <inheritdoc />
    public void ConfigureServices(IServiceCollection services)
    {
        services.AddSingleton<LocaleService>(static sp => LocalizationLoader.Create(
            sp.GetService<IAppSettings>(), sp.GetService<AssetDatabase>()));
        services.AddSingleton<ILocaleContext>(static sp => sp.GetRequiredService<LocaleService>());
        services.AddSingleton<ITextLocalizer>(static sp => new TextLocalizer(sp.GetRequiredService<LocaleService>()));
    }
}

// Runs every frame for every visible text, so results are cached until the locale or the tables change.
sealed class TextLocalizer(LocaleService locale) : ITextLocalizer
{
    // Bound values (timers, scores) keep adding keys, so the cache is dropped rather than left to grow.
    const int CacheLimit = 1024;
    // A control character no table translates to: tells a missing entry apart from a translation equal to its key.
    const string Missing = "\u0001";
    readonly ConcurrentDictionary<string, string?> _cache = new(StringComparer.Ordinal);
    uint _generation;

    public string Localize(string? key, string? source)
    {
        var lookup = string.IsNullOrWhiteSpace(key) ? source : key;
        if (string.IsNullOrWhiteSpace(lookup))
        {
            return source ?? key ?? string.Empty;
        }

        if (_generation != locale.Generation)
        {
            _generation = locale.Generation;
            _cache.Clear();
        }

        if (!_cache.TryGetValue(lookup, out var text))
        {
            if (_cache.Count >= CacheLimit)
            {
                _cache.Clear();
            }

            var found = locale.Translate(lookup, Missing);
            _cache[lookup] = text = found == Missing ? null : found;
        }

        return text ?? source ?? lookup;
    }
}
