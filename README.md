# Turian Localization

Project string tables for Turian games: `.l10n.json` or XLIFF 2.x (`.xliff`, `.xlf`) assets, the localization settings asset and the game's `LocaleService`, loaded from the project's tables when the game starts.

## Screenshots

![Assets panel with per-locale tables and LocalizationSettings open in the Inspector: default and startup locale, available locales, fallback preset](Brick~/Presentation/screenshot-1.png)
![Game tab in Play Mode after switching the language to Português (Brasil): menu text read from the pt-BR table](Brick~/Presentation/screenshot-2.png)

Licensed under MPL-2.0. See `package.json` for version and engine compatibility.

## Install

```sh
turian-cli brick add org.mass4.turian.localization
```

Or enable `org.mass4.turian.localization` from the Bricks panel.

## Use

Create a `LocalizationSettings` asset to choose the source locale, a separate startup locale, explicit fallback edges and a fallback preset (`None`, `Rfc4647` or `Cldr`). Add one table per locale, as `.l10n.json` or as XLIFF 2.x (`.xliff`, `.xlf`), which the importer converts to the same runtime JSON. Messages are ICU MessageFormat patterns, so plurals are written in the pattern itself (`{count, plural, one {# item} other {# items}}`). The importer rejects invalid patterns and the removed `plurals` dictionary, naming the file, key and locale. At load, an invalid message is logged and dropped (it shows its source text) rather than failing the table, and a malformed startup locale falls back to the source locale with a warning.

The brick registers the game's `MASS4.Localization.LocaleService` and its `ILocaleContext`:

```csharp
var locale = services.GetRequiredService<ILocaleContext>();
var title = locale.Translate("menu.title");
var items = locale.Translate("inventory.items", count: 3);

var text = services.GetRequiredService<LocaleService>()
    .Format("inventory.items", new Dictionary<string, object?> { ["count"] = 3 });

var seen = locale.Generation;
locale.LocaleChanged += newLocale => Refresh(); // or redraw retained text when Generation differs from seen
```

## UI text

With this brick installed, text in `.ui` documents is translated without game code (needs a UI brick that calls the engine's `ITextLocalizer`):

- A text with an explicit key is looked up by that key; without one, the authored text is the key, so write it in English and add it to each table as `"key": "Play"`.
- A missing entry shows the authored text, or the key when no text was authored. A locale change applies on the next frame.
- No arguments are passed: argument and plural blocks (`{0}`, `{count, plural, ...}`) show as written. Format those in code with `LocaleService.Format` and bind the result.

Code can resolve the same service:

```csharp
var ui = services.GetRequiredService<ITextLocalizer>();
var label = ui.Localize("menu.play", "Play"); // or ui.Localize(null, "Play")
```

## XLIFF

The brick reads XLIFF 2.0, 2.1 and 2.2 and writes 2.2 (`StringTableXliff`); XLIFF 1.2 is not supported and fails the import. CSV (`StringTableCsv`) is available for exchange too. Each `unit` is one entry:

- the key is the unit `name`, else its `id`;
- the text is its segments and ignorables joined in order; the translation is absent when a segment has no `target`;
- notes become the entry note, joined by newlines;
- the segment `state` (`initial`, `translated`, `reviewed`, `final`) is the entry state, `initial` being the table's `new`; the least advanced segment wins, and other states round-trip through a `turian:` `subState`;
- the locale is `trgLang`, else `srcLang`.

Inline codes (`ph`, `pc`, `sc`, `ec`) read as their `originalData` or `equiv` text, `mrk` as its content and `cp` as its character; a code with neither fails the import, so a placeholder such as `{name}` is never lost silently. Other modules (metadata, matches, glossary) are ignored. The plural/gender/select module is not supported: write one ICU plural pattern in the unit instead, which stays plain text in XLIFF.

To use the locale from a service, inject it:

```csharp
[InjectService, JsonIgnore] public ILocaleContext? Locale { get; private set; }
```

## Source and baked packages

The regular brick contains editable code under `Runtime/` and `Editor/`; build and test projects live under the opaque `Brick~/` roles. Keep committed `.meta` identities when editing or publishing.

`turian-cli brick pack . --precast --twin --out .bricks` compiles the code, imports the assets and writes the regular brick plus its `.bake` twin.
