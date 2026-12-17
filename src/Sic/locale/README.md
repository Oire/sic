# Localization

This directory holds SIC!'s translations: `messages.pot`, the template of every translatable string, and one `Sic.po` per language, in a folder named for its code, such as `de/Sic.po`.

## Prerequisites

Install gettext's tools, which the build uses to compile the catalogs and to merge new strings into them:

```powershell
winget install mlocati.GetText
```

## Updating the catalogs

After adding or changing text wrapped in `_()`, `_n()`, `_p()` or `_pn()`, extract the strings into `messages.pot` and merge them into every `Sic.po`:

```powershell
dotnet build src/Sic/Sic.csproj -t:WxKitUpdateCatalogs
```

New strings arrive untranslated, with an empty `msgstr`. Translate them in each `Sic.po`.

Every build compiles each catalog and embeds it in `Sic.dll`, so there are no `.mo` files to compile or ship.

## Adding a language

1. Copy `messages.pot` to `<code>/Sic.po`, such as `uk/Sic.po`, and fill in its header's `Language` and `Plural-Forms`.
2. Add a `WxKitCatalog` item for it in `src/Sic/Sic.csproj`, such as `<WxKitCatalog Include="locale/uk/Sic.po" Language="uk" />`, and the code to `SatelliteResourceLanguages` there.
3. Add the manual, `help/<code>/manual.html`, and the installer's messages, `installer/Languages/Custom.<code>.isl`, in the `[Languages]` section of `installer/sic.iss`.

The Settings language list shows every embedded catalog, so it needs no change.

## Checks

`dotnet test`, from the repository root, fails on any `#, fuzzy` flag (the header's included), a header with no `Plural-Forms`, an empty `msgstr`, a missing plural form, a `{0}`-style placeholder that differs from the source, or two items on one menu level sharing a mnemonic. CI runs the same checks.
