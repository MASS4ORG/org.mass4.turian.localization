namespace Turian.Engine.Localization;

/// <summary>
/// The project's source locale, startup locale and fallback policy.
/// </summary>
[CreateAssetMenu(fileName: "LocalizationSettings", path: "Settings/Localization Settings")]
[TypeId("ea552db5-cfca-5aeb-850d-e9ca1a4892e2")]
public class LocalizationSettings : ProjectSettingsAsset
{
    /// <summary>The project's source and default fallback locale.</summary>
    public string DefaultLocale { get; set; } = "en";

    /// <summary>The locale the game starts in; null uses <see cref="DefaultLocale"/>.</summary>
    public string? StartupLocale { get; set; }

    /// <summary>The BCP-47 locales the game ships and offers in its language picker.</summary>
    public List<string> AvailableLocales { get; set; } = ["en"];

    /// <summary>Ordered explicit fallback edges, visited before the selected standard preset.</summary>
    public Dictionary<string, List<string>> Fallbacks { get; set; } = [];

    /// <summary>The standard fallback rule set used after explicit edges.</summary>
    public LocaleFallbackPreset FallbackPreset { get; set; } = LocaleFallbackPreset.Rfc4647;
}
