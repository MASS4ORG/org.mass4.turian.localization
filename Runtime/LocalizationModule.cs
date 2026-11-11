namespace Turian.Engine.Localization;

/// <summary>Registers the game's <see cref="LocaleService"/>, also as its <see cref="ILocaleContext"/>.</summary>
public sealed class LocalizationModule : IEngineServiceModule
{
    /// <inheritdoc />
    public void ConfigureServices(IServiceCollection services)
    {
        services.AddSingleton<LocaleService>(static sp => LocalizationLoader.Create(
            sp.GetService<IAppSettings>(), sp.GetService<AssetDatabase>()));
        services.AddSingleton<ILocaleContext>(static sp => sp.GetRequiredService<LocaleService>());
    }
}
