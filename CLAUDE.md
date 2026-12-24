# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Project Overview

SIC! (Simple Image Converter) is a Windows desktop application (.NET 10.0, x64-only) by Oire Software, built with WxKit, a .NET binding for wxWidgets, and published with Native AOT as one executable. It converts images between formats (JPG, PNG, WEBP, ICO, BMP, TIFF, GIF, AVIF) with optional resizing, using Magick.NET as the image processing backend. HEIC/HEIF (iPhone photos) is supported as an **input** format only — the bundled Magick.NET build can decode HEIC but not encode it (no HEVC/x265 encoder), so HEIC is never offered as a conversion target (issue #30). The app has both a GUI mode and a headless CLI mode.

It uses structured logging (Serilog), a JSON configuration file (`System.Text.Json`, from the framework), and gettext-based localization (WxKit's gettext support, with the catalogs embedded in the executable). Versioning is handled automatically via GitVersion (GitVersion.MsBuild) from git history.

## Build Commands

```bash
dotnet build                                   # Build the solution (Debug|x64 by default)
dotnet build -c Release                        # Release build
dotnet test                                    # Run the tests (tests/Sic.Tests, xUnit + AwesomeAssertions)
dotnet format --verify-no-changes              # Format check, as CI runs it
dotnet publish src/Sic/Sic.csproj -c Release   # Publish one Native AOT Sic.exe
```

Publish the csproj, not the solution: the solution also holds the test project, which must never reach the published output.

Publishing compiles SIC! with Native AOT (`PublishAot`) into one `Sic.exe`, with WxKit and wxWidgets linked in. ImageMagick's native library and the user manual can't be linked in, so an AOT publish embeds them in the executable and leaves them out of the publish folder (`SicBundle` in the csproj; `-p:SicBundle=false` publishes them beside the executable instead), and `Utils/Bundled.cs` unpacks them at run time. `sic.json` stays AOT-safe through `ConfigJsonContext` (see `ConfigSerializer.cs`). On Windows, Native AOT needs `vswhere.exe`: if publishing fails with "'vswhere.exe' is not recognized", add `%ProgramFiles(x86)%\Microsoft Visual Studio\Installer` to `PATH`.

Every build compiles the `Sic.po` catalogs with gettext's `msgfmt` (`winget install mlocati.GetText`); without it, the build warns and SIC! stays in English.

### Tests

`tests/Sic.Tests` covers the conversion engine, fit to file size, output paths, utilities, resize validation, presets (validation, loading, the CLI merge, capture, descriptions and the menu), the CLI (through `Program.RunCli`, which is `internal` for that), release notes and the `Sic.po` catalogs. CI runs `dotnet test --no-build` after the build. A few rules keep the suite honest:

- **Isolation through `userdata`.** An after-build target creates `userdata` in the test output folder, and a `[ModuleInitializer]` (`TestAssemblySetup`) creates `userdata` again before any test runs, so `App.IsPortable` is true and `App.DataFolder` stays inside `bin` even under `dotnet test --no-build` after the folder was deleted. Tests never touch the real `%APPDATA%\Oire\Sic`: `TestDataFolder.Clear()`, which removes config files a test placed there, throws unless the data folder is inside the test output, and `TestIsolationTests` checks the same.
- **One non-parallel collection for static state.** `Config`, `Console` and `Localization` are static, and `Localization.SetLanguage` changes the culture of the whole process, so tests that touch them, or assert text returned by `_()`, go in `[Collection(StaticStateCollection.Name)]` and derive from `StaticStateTestBase`, which resets the language to `en-US`.
- **Never assert translated text.** The catalogs are embedded in `Sic.dll`, which `Localization` reads them from, so the tests see the same languages as the app. `StaticStateTestBase` sets `en-US`, where `_()` returns the English source text, which is safe to assert; translated text is not. Don't assert the text of `System.CommandLine`'s own errors either, since it follows `CurrentUICulture`.
- **No binary fixtures.** `TestImages` generates images with Magick in a temporary folder. Size budgets come from a measured encode, never from constants, because Magick noise isn't seeded.
- A test that exposes a real bug stays, with `Skip = "⚠️ ..."` naming the problem, rather than being weakened.

### Localization

UI strings are `_()`, `_n()`, `_p()` and `_pn()` calls (`Utils/Localization.cs`), and WxKit's build handles the catalogs, with gettext's tools on `PATH`:

```bash
# Extract the strings into locale/messages.pot and merge it into every Sic.po (needs msgmerge)
dotnet build src/Sic/Sic.csproj -t:WxKitUpdateCatalogs
```

Every build compiles each catalog listed as a `WxKitCatalog` item in `src/Sic/Sic.csproj` with `msgfmt --check-format` and embeds it in `Sic.dll`, with wxWidgets' own catalog for the same language, so there are no `.mo` files to compile or ship.

Window titles are translated like any other text: each dialog passes `_("...")` to its base constructor, as in `base(parent, _("Fit to File Size"))`. `MainWindow` is the exception: its title is the product name and stays untranslated.

`WxKitUpdateCatalogs` merges without fuzzy matching (WxKit's `WxKitFuzzyMatching` is false unless set), so new entries arrive untranslated, with an empty `msgstr`.

`dotnet test` fails until every merged entry is translated in every language and no `#, fuzzy` flag is left, the header's included; `TranslationCatalogTests` checks all catalogs on disk, and also fails on a catalog whose header declares no `Plural-Forms`.

**Menu mnemonics are tested per level.** `TranslationCatalogTests` keeps one string array per level of `MainWindow.BuildMenuBar` (`TopLevelMenu`, `FileMenu`, `EditMenu`, `ConvertMenu`, `HelpMenu`) and fails if two items on a level share a mnemonic in any language, because Alt and the letter would then reach the wrong item. When you add, rename or move a menu item, update the matching array too; `MenuLists_MatchBuildMenuBar` reads `BuildMenuBar` from `MainWindow.cs` (each menu's `Append(StandardId..., ...)` calls and the bar's `bar.Append(menu, _("..."))`) and fails until the arrays match it. The Presets submenu is built by `PresetMenuBuilder.AddTo`, not inline, so the test treats that call as the `&Presets` item of the Convert level, with its title from `PresetMenuBuilder.Title`, and reads the submenu's own items (`PresetsMenu`: "No presets yet", `&Add Preset...`, `&Manage Presets...`) from `PresetMenuBuilder.Items`; the saved presets above them are user text with their ampersands escaped, so they never take a mnemonic. Each item's shortcut follows its text after a tab (`Item(_("Add &Image..."), _("Ctrl+N"))`) and is translated display text too, so German shows `Strg+N`; wxWidgets reads that translated text as the item's key as well.

**Dialog mnemonics are tested too, for the preset dialogs.** `PresetDialog` and `ManagePresetsDialog` keep their control texts in string arrays of the same name, and `Dialog_HasNoDuplicateMnemonics` fails on a clash in any language, because Alt+letter would then reach the wrong control. `DialogLists_MatchDialogs` reads every `_("...")` text with a mnemonic from each dialog's `.cs` file and fails until the array matches it. Where a translation clashes, change the mnemonic of the new string, not of an existing one. To cover another dialog, add its array and an entry in `DialogLists` (keyed by the class name), then an `[InlineData("<Name>.cs", nameof(<Name>))]` row on `DialogLists_MatchDialogs`; `Dialog_HasNoDuplicateMnemonics` and `EnglishMenusAndDialogs_HaveNoDuplicateMnemonics` read every list in `DialogLists`, and `DialogLists_MatchDialogs` fails on a name missing from it. The update windows expose their labels as `UpdateAvailableDialog.Labels` and `DownloadProgressDialog.Labels`, which `ReleaseNotesTests` checks for clashes in English.

**Languages ship as three parallel pieces**, and a new one is only half-added if any is missing: `locale/<code>/Sic.po` with its `WxKitCatalog` item (`Language="<code>"`) in `src/Sic/Sic.csproj` (UI strings, which also brings in wxWidgets' own catalog for the language), `help/<code>/manual.html` (user manual, resolved by culture name then two-letter code, falling back to `en`), and `installer/Languages/Custom.<code>.isl` wired into the `[Languages]` section of `installer/sic.iss`. Add the code to `SatelliteResourceLanguages` in `src/Sic/Sic.csproj` as well (not the test project, which keeps only `en` on purpose), so dependencies that ship their own translations, such as System.CommandLine, keep them. The Settings language dropdown needs no code change — it lists every language in `Localization.AvailableLanguages`, the catalogs embedded in `Sic.dll`, named by the culture's native name.

Hebrew is right-to-left; see `Utils/TextDirection.cs` and `Localization.SetLanguage` below.

## Architecture

**Entry point:** `src/Sic/Program.cs` — Sets up Serilog logging and calls `Bundled.LoadImageMagick()` before anything uses ImageMagick. If CLI arguments are present, runs headless conversion via `System.CommandLine`; otherwise it claims the single instance with WxKit's `SingleInstance.Claim(SingleInstanceGuard.GetName(App.DataFolder), [])`. When that returns null, a running copy got the message and comes forward, so this one exits with `ExitCode.Success` before it reads or writes the config; when it throws `IOException`, a copy is running but didn't answer, so it shows "SIC! is already running. Press Alt+Tab to switch to it." and exits, so a second launch never ends in silence. Otherwise `WxKit.Application.Run` calls `StartGui`, which loads the config, calls `Localization.SetLanguage`, checks the output folder, shows `MainWindow`, and brings it forward on each `SingleInstance.MessageReceived`. The "already running" message, like `Config.Load`'s messages, comes before `SetLanguage`, so it is in English. The CLI never claims the instance, so it runs beside the GUI.

**Debugging beside an installed copy.** The Debug output has no `userdata` folder, so it shares `%APPDATA%\Oire\Sic` (and its single-instance name) with an installed SIC!. While the installed copy runs, a Debug launch exits after bringing the installed window forward, or after saying SIC! is already running. Close the installed copy first, or create `src/Sic/bin/x64/Debug/userdata` to give the Debug build its own data folder. A Debug run against a 1.1 install also migrates its `Sic.cfg` to `Sic.cfg.bak`; rename it back if you still use 1.1.

### Core modules

**`src/Sic/Models/ImageItem.cs`** — Data model for an image in the conversion queue. Properties: `FilePath`, `ImageData` (for clipboard/URL sources), `OriginalFormat`, `FileName`, `Width`, `Height`, `FileSize`. Display helpers for dimensions and human-readable file sizes.

**`src/Sic/Models/AppConfig.cs`, `GeneralSettings.cs`, `ConfigLoadResult.cs`** — The configuration models. `AppConfig` is the whole of `sic.json`, one property per section (`General` and `Presets`), which `ConfigSerializer.Save` writes without further changes. `GeneralSettings` is the `general` section, with its defaults as property initializers. `ConfigLoadResult` is what `ConfigSerializer.Load` returns: the config, a `LoadError` and a `SaveError` (complete, translated messages, shown unchanged), and `SavesBlocked`.

**`src/Sic/Models/ConversionPreset.cs`** — A named conversion preset (issue #23), one entry of the `presets` array: `Name`, `Format` (a SIC! format key), `ResizeMode`, and nullable `Width`/`Height`. `Resizes` (`[JsonIgnore]`) is true exactly when there is a size, so there is no separate flag that could disagree with the sizes. A preset with no sizes is always stored with `KeepProportions`, in `PresetValidator.Normalize`, `PresetDialog.Result` and `PresetCapturer.Capture` alike, because a leftover Crop would select the Crop radio button while Resize is off. `Format` stays a string until format keys become an enum (#94); the text in `sic.json` won't change then.

**`src/Sic/Models/SizeFitProposal.cs`** — Plain data record describing one viable "fit to file size" result (issue #24): target `Format`, output `Width`/`Height`, `Quality` (null for lossless), resulting `FileSize`, a `Resized` flag, and a `Recommended` flag set by ranking. Produced by `ImageConverter.FindSizeFitProposals` and consumed by `ConvertToProposal`. (It lives in `Models`, not `Services`, because it's data, not behavior.)

**`src/Sic/Services/ImageConverter.cs`** — Static conversion engine wrapping Magick.NET. Key methods:
- `LoadFromFile`, `LoadFromStream`, `LoadFromBytes`, `LoadFromUrl` — create `ImageItem` from various sources
- `Convert` — converts an `ImageItem` to a target format with optional resize, writes to disk
- `CreateMultiSizeIco` — one ICO holding several sizes of an image (Convert > Create Multi-size ICO…)
- Every ICO, from `Convert` too, is written by `WriteIco`: Magick's encoder switches to PNG only *above* 256 px, whatever the compression or format settings, so the 256 px frame Windows uses comes out as a ~260 KB uncompressed bitmap. `WriteIco` lets Magick write the file (keeping its 512 px limit and its encoding of the smaller frames), then swaps the bitmap of any frame with a side of 256 px or more for the same pixels as a 32-bit PNG, as Windows' own icons store it, and writes 0 (meaning 256 or more) for that side in the directory. It goes by the frame's own size, not the directory's: Magick writes a 300x200 frame as a bitmap with a directory width of 44 (300 mod 256). Magick checks the 512 px limit on the first frame only, so `WriteIco` checks every frame itself first and throws `ArgumentException` without writing anything when one is over 512 px.
- ICO has no signature Magick detects, so bytes with no file name to go by (a pasted or downloaded icon) fail with "no decode delegate". Every decode of in-memory bytes therefore goes through `ReadImage`, which recognizes the ICO header (`IsIcoData`: reserved 0, type 1, at least one image), reads it with `MagickFormat.Ico` and keeps the largest frame, as `LoadFromFile` does for an `.ico` file. Such items report `OriginalFormat` "Ico".
- `GeneratePreview` — the preview, fitted into a size, as the bytes of a BMP file, which `MainWindow.UpdatePreview` shows in its `StaticBitmap`
- `GenerateOutputPath`, `GetConflictRenamePath` — output path logic with conflict resolution
- `GetSupportedFormats` — all SIC! format keys in canonical order; `GetEnabledFormats(enabledKeys)` filters them to the user-selected subset (issue #47), preserving order and never returning an empty list
- `GetDropdownFormats(enabledKeys, sessionFormats)` — what the main window's format dropdown lists: `GetEnabledFormats(enabledKeys)` plus the session formats a preset brought in although Settings hides them, filtered from `GetSupportedFormats()` so the order stays canonical. Never pass the combined keys to `GetEnabledFormats`: an empty list there means every format, and so does a list holding nothing it knows, so the session formats on their own would show everything.
- `NormalizeTargetFormat(format)` — the SIC! key for a target format a user named (`jpeg`, `.tif`, `png`), built on the same alias list as format detection, or null when it isn't a target (HEIC included). The CLI's `-o` extension and `--format` and presets loaded from `sic.json` all go through it, so they accept the same spellings.
- `FindSizeFitProposals(item, formats, maxBytes, maxWidth, progress)` / `ConvertToProposal(item, proposal, outputPath)` — "fit to file size" (issue #24). Trial encodes go to a `MemoryStream`, never to disk, and every advertised size is a real measurement at the dimensions and quality that will actually be written, so `ConvertToProposal` reproduces a chosen proposal byte-for-byte. Each format is tried two ways: **keep quality, shrink** (`FitAtQuality` — proportions always kept, optional `maxWidth` applied first, never below `MinFitDimension` = 16 px on the smaller side) and, for lossy formats (`JPG`/`WEBP`/`AVIF`, the `LossyFormats` set) that had to give up pixels, **keep every pixel, drop quality** (`FitFullSizeByQuality`, never below `MinFitQuality` = 45). Ranking is **resolution first, then quality, then size** — a full-resolution result at quality 88 beats a downscaled one at 95, which is what someone facing an upload limit actually wants; `ranked[0]` gets `Recommended`. An impossible budget yields an empty list rather than a garbage thumbnail. `progress` (an `IProgress<string>`) is told each format key as its turn starts, which is what drives the determinate progress bar.
  - Both searches **extrapolate rather than bisect**: encoded size tracks pixel count closely, so one cheap `ReferenceProbeLongSide` (384 px) probe yields a bytes-per-pixel estimate that aims every probe after it (`MaxFitProbes` = 8 bounds the worst case). Convergence is tested in output pixels, not in scale — a scale-based test stops far too early on formats whose size tracks pixel count exactly, and silently returns a thumbnail where a usable size existed.
  - The quality search never brute-forces full-resolution encodes (a single full-size AVIF costs ~2 s). It picks a quality on a `QualityProbeLongSide` (768 px) proxy against a pixel-scaled budget, confirms at full size, then **calibrates the proxy from that one real measurement** (`proxyBudget = maxBytes * proxySize / realSize`) and lets the cheap search choose again. `MaxQualityConfirmations` = 2 full-resolution encodes is enough to land on the same quality an exhaustive search finds.
  - Trial encodes are memoized per format in a `(width, height, quality) -> bytes` dictionary shared by both searches; without it the two searches re-encode the same candidates repeatedly.
- `GetSizeFitFormats(formats)` — drops `SizeFitExcludedFormats` (**ICO** and **GIF**) from a format list. Both stay ordinary conversion targets but are never fit-to-size candidates: Magick's ICO encoder hard-throws above **512 px per side** (so probing any normal photo would fail the whole search) and its payload flips between BMP and PNG around 256 px, making encoded size non-monotonic in the scale factor — the exact assumption the binary search relies on; GIF quantizes to ≤256 colors (measured: ~750,000 colors → 76) while ignoring `Quality` entirely, so a badly degraded result would be advertised as "full quality", and it encodes larger than JPG/WEBP at equal dimensions anyway. `FindSizeFitProposals` applies the filter defensively too. Unlike `GetEnabledFormats` this **can** return an empty list (user enabled only ICO/GIF), which `MainWindow` reports with its own message.
- Files that use it import it as `using ImageConverter = Oire.Sic.Services.ImageConverter;`

**`src/Sic/Services/ResizeValidator.cs`** — Resize sizes, shared by the main window, the CLI, the preset dialog and `PresetCapturer`, so all of them accept the same input. Pure: no dialogs, no focus handling, no gettext; each caller maps the result to its own message. `MaxDimension` is 65535. `Validate(widthText, heightText, mode, out width, out height)` trims both texts, treats non-empty text that isn't an integer from 1 to 65535 as an error, checks the width before the height, and returns a `ResizeError`: in crop mode a blank box gives `CropNeedsWidth`/`CropNeedsHeight` and bad text `InvalidWidth`/`InvalidHeight`; in keep mode bad text gives `InvalidWidth`/`InvalidHeight` whatever the other box holds, and two blanks `MissingDimension`. `TryParseSpec` splits the CLI's `WxH`, `Wx`, `xH` and bare `W` (either case of `x`) and fails on more than one separator. `ScaleDimension(target, sourceFrom, sourceTo)` scales a size to the other side in `double` and clamps to 1..65535 before the cast, so a size SIC! fills in itself can never fail validation (a 4000x100 image at width 16 used to get height 0). `MainWindow.PopulateResizeFieldsFromSelection` clamps with `Math.Min(value, MaxDimension)` for the same reason.

**`src/Sic/Services/PresetValidator.cs`** — Preset names and loaded presets. `NameComparer` is `StringComparer.OrdinalIgnoreCase` and every comparison of names goes through it; `CleanName` trims and normalizes to form C, and every stored name goes through it, so a decomposed `é` matches a composed one. `string.Normalize` throws `ArgumentException` on an unpaired surrogate and on some noncharacters such as U+FFFE, which JSON accepts, so `CleanName` is only for names already validated; text a user typed, a `--preset` argument or a name read from `sic.json` goes through `TryCleanName`, which returns false instead. `ValidateName(name, takenNames)` never throws and returns a `PresetNameResult` (`Valid`, `Empty`, `TooLong` above `MaxNameLength` = 64, `InvalidCharacters` for control characters, U+2028 and U+2029, and text that can't be normalized, so any script is fine, and `Duplicate`). `Normalize(presets)` keeps the usable presets loaded from `sic.json`, in order, and counts the rest: an entry is dropped, with a logged warning, when it is null, has a null name or format, fails `ValidateName` (duplicates of an earlier entry included), has a format `ImageConverter.NormalizeTargetFormat` doesn't accept (so HEIC is refused), a size outside 1..65535, an undefined mode, or Crop with one size. `EscapeAmpersands` doubles `&` so a name such as `R&D` shows as it is in the menu and never takes a mnemonic; use it wherever user text reaches a menu or a label. `MainWindow.SetStatus` shows its text as it is, so status text, file names included, is never escaped.

**`src/Sic/Services/PresetResolver.cs`** — The CLI side of presets. `Find(presets, name)` matches through `CleanName` and `NameComparer`. `Find` treats a name that can't be normalized as unknown. `ResolveResize(preset, explicitWidth, explicitHeight, crop)` returns `(Width, Height, Mode)` and accepts a null preset, because every CLI run goes through it: an explicit resize is one with a size, which the CLI sets only for a valid `--resize`; with one, its sizes win and the mode comes only from `--crop`, ignoring the preset's resize settings entirely; without it, the sizes come from the preset and the mode is Crop if `--crop` is given, otherwise the preset's.

**`src/Sic/Services/PresetCapturer.cs`** — `Capture(format, resizeEnabled, mode, widthText, heightText, autoFilledBox)` turns the main window's controls into the preset that pre-fills Add Preset. Resize off gives no sizes; text that isn't a valid size is left out; Crop keeps both sizes; keep proportions leaves out only the boxes SIC! filled itself (`autoFilledBox`, a `[Flags]` `DimensionBox`: `None`, `Width`, `Height` or `Both` = `Width | Height`), because those were calculated for one image and would turn the preset into a fit-inside-a-box, and keeps everything the user typed.

**`src/Sic/Services/PresetDescriber.cs`** — `Describe(preset)` gives the summary shown in Manage Presets: "WEBP", "WEBP, width 300", "WEBP, height 200", "WEBP, fit inside 800x600" or "PNG, crop to 128x128". `DescribeWithName` puts the name in front ("Blog: WEBP, width 300").

**`src/Sic/Services/ResizeErrorDescriber.cs`** — `Describe(error, mode)` gives the message, caption and box to focus (`DimensionBox.Width` or `Height`) for a `ResizeError`, so the main window and the preset dialog say the same thing; the messages take the limit as `{0}` from `ResizeValidator.MaxDimension`. It throws for `ResizeError.None`. The main window and the preset dialog call it through `DialogHelper.ShowResizeError(error, mode, widthBox, heightBox)`, which shows the warning and focuses and selects the box; `FitToSizeDialog` uses `ResizeValidator.MaxDimension` too.

**`src/Sic/Services/UnsupportedImageException.cs`** — Domain exception thrown when content downloads/loads fine but isn't a decodable image (e.g. a link to an HTML page). `LoadFromUrl` translates Magick.NET's decode failure into this so the UI can show a friendly "not an image" message without referencing Magick.NET — keeps the image-library dependency inside the Services layer.

### UI

**`src/Sic/MainWindow.cs`** — Main application window, a WxKit `Frame` that makes its controls in code, in the order Tab reaches them; `ApplyTexts` sets every text, at start and again after a language change. Menu bar (File, Edit, Convert, Help), made by `BuildMenuBar`, + a `GridBagSizer` of four even columns (`LayOut`) with:
- `ListView` (batch queue) + `StaticBitmap` (image preview) in the top row
- Format dropdown (a `Choice`), resize checkbox + resize mode group (radio buttons in a `StaticBoxSizer`) / width / height fields in the rows below
- Convert Selected + Convert All buttons
- Convert menu also offers *Create Multi-size ICO…* and *Fit to File Size…* (issue #24), each acting on one image: the focused row when it is selected, otherwise the first selected one. *Fit to File Size* opens `FitToSizeDialog` (max size in KB + optional max width, both plain `TextCtrl`s like the resize fields), runs `ImageConverter.FindSizeFitProposals` on a background thread behind `ProgressDialog`, then shows `FitToSizeResultsDialog` (a `ListBox` of ranked proposals) and converts the chosen one through the standard output-path + conflict-resolution flow. The search reports each format as it starts, so the progress bar is determinate ("Checking AVIF (6/6)…") rather than pulsing — it can still take tens of seconds on a large photo, and AVIF is by far the slowest. Cancellation lands in about a quarter of a second. `ProgressDialog.UpdateMessage` and `UpdateProgress` check `IsDisposed` themselves: reports are posted to the GUI thread asynchronously, so one queued just before a cancel can arrive after `Finish` destroyed the dialog.
- Convert > Presets (issue #23), built by `PresetMenuBuilder.AddTo` at the end of the Convert menu in `BuildMenuBar`: the saved presets, then *Add Preset…* and *Manage Presets…*. It works on an empty queue, which is why `UpdateMenuState` never disables the Edit and Convert menus themselves, only the items it keeps in fields (`_removeMenuItem`, `_convertSelectedMenuItem` and the rest). After Add Preset, or Manage Presets reporting `Changed`, `RebuildMenuLater` posts `MenuBar = BuildMenuBar()` and `UpdateMenuState()`, so the menu bar is replaced only once the dialog has closed and the menu command that opened it has returned.
- `ApplyPreset` fills in the format and resize controls without converting and says "Preset applied: {0}" through `SetStatus(text, announce: true)`, which also speaks it through the window's `LiveRegion`, because the status bar is that action's only feedback and its text changing raises no event screen readers follow. When the preset doesn't resize and focus is in the resize mode group or a size box, it first moves focus to the Resize checkbox, since disabling the focused control would send focus on to an unrelated one. A flag and a tracker keep a preset's sizes in place, and future changes to the resize controls must respect them:
  - `_isApplyingPreset` is set around the whole write. `WidthTextBox_TextChanged`, `HeightTextBox_TextChanged` and `ResizeModeRadioButton_CheckedChanged` return at once while it's set, so nothing auto-fills; `ResizeCheckBox_CheckedChanged` still enables or disables the fields (returning early would leave the boxes disabled) but skips `PopulateResizeFieldsFromSelection` and the preview. It is separate from `_isAutoFilling`, which isn't re-entrant: `PopulateResizeFieldsFromSelection`, `AutoFillFromWidth` and `AutoFillFromHeight` all reset it in `finally`.
  - `_resizeFields`, a `ResizeFieldTracker` (`Utils/ResizeFieldTracker.cs`, tested on its own), holds the rest, and the form calls one method per event. `SizesPinned` is set by `PresetApplied` for a preset that resizes, and `OnSelectionChanged` skips `PopulateResizeFieldsFromSelection` while it's set (and while focus is in a size box), so adding, selecting and removing images doesn't overwrite the preset's sizes, and a height-only preset keeps its width box empty. `UserEdited(box)` (the size box handlers, when neither `_isApplyingPreset` nor `_isAutoFilling` is set) and `ResizeSettingsChanged()` (toggling Resize or switching the radio buttons, after the `_isApplyingPreset` return) clear it. `AutoFilledBox` records which size boxes SIC! filled from the selected image (`AutoFilled(Both)` from `PopulateResizeFieldsFromSelection`, one box from `AutoFillFromWidth`/`AutoFillFromHeight`), loses a box through `UserEdited`, and is `None` after `PresetApplied`. Add Preset passes it to `PresetCapturer.Capture`.
- A preset whose format is unticked in Settings adds it to `_sessionFormats` before selecting it; the format stays in the dropdown until SIC! closes. `PopulateFormatComboBox` lists `ImageConverter.GetDropdownFormats(enabledKeys, _sessionFormats)`, never `GetEnabledFormats` with the session formats mixed in.
- A mistyped size gets its own message from `TryGetConversionParams`, which maps `ResizeValidator.Validate` and focuses the bad box.
- Status bar at the bottom, set only through `SetStatus`
- Batch operations show a `ProgressDialog`, which doesn't block the window behind it: its bar pulses until the task reports progress, and Cancel, Escape and the close box all cancel. Background threads update it through the GUI thread.
- Supports drag & drop onto the list, Ctrl+V paste outside text boxes (files, bitmap data and links), Delete (Edit > Remove) to remove
- Clipboard auto-detection (issue #36, opt-in via `DetectClipboardData`): on `OnShown` (posted from the constructor, so it runs once the window is up) and every activation (`MainWindow_Activated` posts the check), `CheckClipboardForImport()` offers (Yes/No) to add image data, image files, or an image link from the clipboard. Two gates prevent nagging — the Win32 clipboard sequence number (`GetClipboardSequenceNumber`, P/Invoked) skips unchanged clipboards, and a content signature (hash of image bytes / sorted paths / URL) suppresses re-prompts when the same content is re-copied. The passive detector only offers image-extension URLs; manual Ctrl+V accepts any http(s) link.
- Second-launch activation: `Program.StartGui` calls `BringToFront` (restored if minimized, then raised) on each `SingleInstance.MessageReceived`.

**`src/Sic/SettingsDialog.cs`** — Settings dialog. A `Notebook` (OK/Cancel beneath) with two pages, each one flat `GridBagSizer`:
- **General** — language dropdown (System, English, then each language in `Localization.AvailableLanguages`, by native name), confirm-exit checkbox, "check for updates on startup" checkbox, background update-frequency dropdown.
- **Images** — output folder (read-only text box + browse + reset), a "save converted images in the same folder as the original" checkbox (issue #33), a "detect images in clipboard" checkbox (issue #36), and a target-formats group that selects which formats appear in the main window's dropdown (issue #47). Built as one `CheckBox` per format, added in `PopulateFormats()` to a `StaticBoxSizer` whose caption names the group for screen readers — *not* a checklist, whose toggles screen readers don't reliably announce. Each checkbox is its own tab stop. OK requires at least one format ticked (otherwise it switches to the Images page and focuses the first box); when all are ticked it saves `EnabledFormats` as empty so formats added in future versions show automatically.

Page titles have no mnemonics; Ctrl+Tab and Ctrl+Shift+Tab switch pages. `OkButton_Click` checks the folder and the formats, saves, calls `Localization.SetLanguage` and closes. Exposes `UpdatePeriodicCheckChanged` so `MainWindow` can re-arm the background update loop live (without a restart) when the frequency changes.

**`src/Sic/PresetDialog.cs`** — Adds or edits one preset: Name, Target Format (every supported format, not only the enabled ones), a Resize checkbox, Resize Mode, Width and Height, and a hint about one size versus both, wrapped to 400 pixels, in one flat `GridBagSizer` with OK and Cancel beneath. Resize Mode is a drop-down `Choice`, not radio buttons. `PresetDialog(parent, initial, takenNames, isEdit)`; when editing, callers leave the preset's own name out of `takenNames`, so a case-only rename works. Unlike the main window, typing one size never fills in the other. `OkButton_Click` keeps the dialog open until the name passes `PresetValidator.ValidateName` and, only when Resize is ticked (stale text in a disabled box must not block OK), the sizes pass `ResizeValidator.Validate`, with one message per error and focus on the field: the name is validated as typed, so text that can't be normalized gets the invalid-characters message, and size errors go through `DialogHelper.ShowResizeError`, as in the main window. The hint is a label no field points to, so the Width and Height boxes carry its text as their tooltip, which screen readers read after the field's name. `Result` holds the preset, its name cleaned.

**`src/Sic/ManagePresetsDialog.cs`** — Lists the presets with `PresetDescriber.DescribeWithName` (the `ListBox` has a horizontal scroll bar, since a 64-character name plus its summary is wider than the dialog), with Add, Edit, Remove (confirmed through `DialogHelper`) and Close, which Escape also chooses. Edit and Remove are disabled with nothing selected. In the list, Enter and double-click edit the selected preset and Delete removes it. Focus returns to the list after each action, or to Add when the list is empty, and the dialog opens on Add when there are no presets. It works on a copy of `Config.Presets`, and `Run()`, which shows it modally, writes the copy back however the dialog closes (Esc and Alt+F4 included), only if something changed, then calls `Config.Save()` and sets `Changed` for the caller. "Preset" already meant ICO presets (`IcoPresetDialog`), so translations reuse each language's word for it.

**`src/Sic/Services/LocalizedAppCastGenerator.cs`** — NetSparkle's appcast reader with release notes in the interface language (issue #117). Before `XMLAppCastGenerator` parses the appcast, it replaces each item's `<description>` with the item's `<oire:notes>` in the exact language, then the primary one (`de-AT` finds `de`), otherwise leaves the English description. The language is asked for on every read, so a change in Settings counts from the next check. A problem with the notes is logged and NetSparkle gets the appcast unchanged, so notes never stop an update check. `NotesNamespace` is shared by all Oire apps and must match `installer/AppcastNotes.psm1`; `LocalizedAppCastGeneratorTests` runs that module with `pwsh` and reads its output back.

**`src/Sic/Services/SicUIFactory.cs`, `UpdateAvailableDialog.cs`, `DownloadProgressDialog.cs`** — NetSparkle's windows, made with WxKit. NetSparkle finds, downloads, verifies and runs the update; `SicUIFactory`, its `IUIFactory`, sends each of its calls to the GUI thread and opens SIC!'s windows over the main window. `UpdateAvailableDialog` offers Install Update, Skip This Version and Remind Me Later (a critical update can only be installed, or put off by closing the window), with the release notes as plain text (`ReleaseNotes.Describe`) in a read-only text box. `DownloadProgressDialog` shows the download's progress, then Install once the file is verified, or why it can't be installed, and announces each change through a `LiveRegion`, since focus stays where it was. Neither blocks the main window. `ShowCheckingForUpdates` shows nothing, because `UpdateService` checks quietly and reports what it found itself, and `Shutdown` closes SIC! with `Close(force: true)` once the installer runs. The queue is asked about before that, when the user chooses Install: `UpdateService` answers NetSparkle's `PreparingToExit` with `MainWindow.ConfirmExit`, and after a No the installer doesn't start and Install can be chosen again.

### Utilities (`src/Sic/Utils/`)

- `Config.cs` — The static settings the app runs with: `Config.General` (a `GeneralSettings`), `Config.Presets` (the `List<ConversionPreset>`, in the user's order), `Load(isGui)` and `Save()`. Both live in one `AppConfig`, so `Save()` writes the presets along with the settings and saving Settings never loses them. It holds no file logic, only routing: `Load` calls `ConfigSerializer.Load(App.DataFolder, App.IsPortable)` and reports its `LoadError`/`SaveError` unchanged (never wrapped) through `DialogHelper` in the GUI or stderr in the CLI; `Save` calls `ConfigSerializer.TrySave`, which owns the save-failure message and logging, and follows the `isGui` given to `Load`, so a CLI save failure never opens a message box. When the load set `SavesBlocked`, `Save()` only logs, so a file that couldn't be read is never replaced with defaults. The settings are Language, OutputFolder, SaveToSourceFolder, LastInputFolder, ConfirmExitWithQueue, CheckForUpdatesOnStartup, UpdateCheckInterval, DetectClipboardData and EnabledFormats. `SaveToSourceFolder` (issue #33), when on, writes converted files next to each original instead of into `OutputFolder`; clipboard/URL items have no source folder and fall back to `OutputFolder`. `EnabledFormats` is a list of SIC! format keys shown in the target dropdown (empty = all); read it via `GetEnabledFormatKeys()` and filter with `ImageConverter.GetEnabledFormats(...)`. At runtime `OutputFolder` always holds a full path. Whether it is the default folder is decided in one place, `App.IsDefaultOutputFolder` (ignoring case and trailing separators), which the serializer, `Program.EnsureOutputFolderExists` and `MainWindow.ValidateOutputFolder` all use.
- `ConfigSerializer.cs` — Reads and writes `sic.json` (`App.ConfigFileName`) and shows no UI. Its `JsonSerializerOptions` are camelCase, indented, case-insensitive on read, tolerant of comments and trailing commas (comments aren't kept on save), write non-ASCII paths unescaped, and refuse integers for enums (`JsonStringEnumConverter<T>(allowIntegerValues: false)` for `UpdateCheckInterval` and `ResizeMode`), so `"updateCheckInterval": 99` can't silently turn update checks off. The converter still ORs a name list such as `"Weekly, Never"` into a value no member has, so `ReadGeneral` also counts any enum that isn't `Enum.IsDefined` as a bad value, and the clean-up resets one set in code; `TrySave` also catches `JsonException` and `NotSupportedException`, so a value the serializer can't write never takes down startup. The options take their type information from `ConfigJsonContext`, generated at build time, since Native AOT can't inspect types while SIC! runs; a new setting's type has to be added there, or `ConfigSerializerTests.Options_DescribeEverySettingsType` fails. Reading `sic.json` retries like the replacing move (5 tries, 100 ms apart) before it blocks saves, and a file deleted between `File.Exists` and the read counts as missing. The file is UTF-8 without a BOM; a BOM is accepted on read, and invalid UTF-8 counts as invalid JSON. `Load(folder, isPortable)`:
  - `sic.json` is parsed with `JsonDocument` and read one value at a time, matching names case-insensitively, so a bad value (wrong type, unknown enum name, invalid language) keeps only its own default. If any was bad, the file is first copied by `BackUpFile`, then rewritten, so the next start is silent. A file that isn't valid JSON, whose root isn't an object, or with a name `JsonProperty.Name` can't decode (an unpaired surrogate such as `"\uD800"`, which `JsonDocument` accepts but reading the name throws `InvalidOperationException` on), is kept the same way and replaced with defaults. If the backup fails, nothing is written and `SavesBlocked` is set. A file that can't be read at all (I/O or access error) is left untouched, with `SavesBlocked` set.
  - `presets` is read entry by entry: each element is deserialized to `ConversionPreset` on its own, so one that fails (`"width": "300"`, `"resizeMode": "Fit"`) counts as dropped instead of sending the whole file down the corrupt path, and a non-null `presets` that isn't an array counts as one dropped. The rest go through `PresetValidator.Normalize`. When the root holds `presets` more than once (in any case; `JsonDocument` accepts duplicate names), the last one wins and the presets read from the earlier ones count as dropped, so they are backed up and reported rather than lost at the next save. Dropped presets would vanish with the next save, so they are handled like bad settings: bad settings and dropped presets share one `BackUpFile` call, one repaired save and one complete translated `LoadError` naming both counts (`DescribeProblems`); if the backup fails, `SavesBlocked` is set and the message says changes won't be saved.
  - `BackUpFile` copies to `sic.json.bad`, first renaming an existing `.bad` to `.bad.<yyyyMMdd-HHmmss>` (with `-N` added on a clash), so no backup is ever overwritten.
  - With no `sic.json`, a legacy `Sic.cfg` (`App.LegacyConfigFileName`) is read by `LegacyConfigReader` and written as `sic.json`; only after that write succeeds is `Sic.cfg` renamed to `Sic.cfg.bak`. If it can't be read, defaults are used, `SavesBlocked` is set and `Sic.cfg` stays, so the next run tries again. In portable mode, a migrated `OutputFolder` ending in `\userdata\Converted` counts as the default, so a 1.1 `userdata` copied into a new folder stops pointing at the old copy.
  - With neither file, the data folder is created and defaults are written.
  - Migration and first run only ever *create* `sic.json` (the temporary file is moved without `overwrite`, which refuses an existing file in one step), never replace it: a CLI run and the GUI starting together could otherwise both find no `sic.json`, and the one that lost the race would write defaults over the other's migrated settings. The loser reads the winner's file instead and leaves `Sic.cfg` for the winner to rename; a `Sic.cfg` that vanished before it was read sends `Load` back to look again (at most 5 rounds, after which it uses defaults with `SavesBlocked` set). `CreateDefaults` and `MigrateLegacy` are `internal` so tests can call them with `sic.json` already present.
  - Every path ends with the same clean-up: null strings and a null `general` become defaults, `enabledFormats` loses null and blank entries, a blank `outputFolder` becomes `App.DefaultOutputFolder`, a `language` that isn't `System` or a valid culture name (`Localization.IsValidLanguageName`) becomes `System`, and a null `presets` becomes an empty list.
  - `Save(path, config)` serializes to a `JsonNode`, writes `general.outputFolder` as `""` when it equals `App.DefaultOutputFolder` (ignoring case and trailing separators) without touching the object it was given, so a moved portable copy keeps using its own `Converted` folder. It writes to a unique `sic.json.<guid>.tmp` in the same folder, flushes to disk, then `File.Move`s it over `sic.json` with a few short retries (a parallel CLI or an antivirus scanner may hold the file), deleting the temporary file on failure.
- `LegacyConfigReader.cs` — A small hand parser for the `Sic.cfg` INI files SharpConfig wrote up to 1.1 (`Read(path)`, `Parse(content)`). Only keys in `[General]` are read, case-insensitively; values have surrounding quotes stripped and backslashes kept literally; a comment starts at a `#` or `;` outside quotes and not after a backslash; bools take SharpConfig's spellings; `EnabledFormats` is split at commas. A malformed line or bad value is skipped with a logged warning, where SharpConfig discarded the whole file. The fixtures in `tests/Sic.Tests/Fixtures/LegacyConfig` were written by the real SharpConfig before it was removed; keep them, since the package is no longer there to regenerate them.
- `SingleInstanceGuard.cs` — One GUI per data folder, because two windows sharing one `sic.json` would overwrite each other's changes. It only names the instance: `GetName(dataFolder)` is `Oire.Sic.<key>`, where `GetInstanceKey(dataFolder)` is the first 16 hex digits of the SHA-256 of the upper-cased full path without a trailing backslash; keying on the data folder lets separate portable copies, or a portable and an installed copy, run side by side. WxKit's `SingleInstance` does the rest (see the entry point): the copies talk over a named pipe that only the same user's copies reach, and the second copy lets the first take the foreground, which Windows otherwise refuses to a process the user isn't using. Arguments mean CLI mode today, so a second launch sends an empty message; opening files passed to the exe in the running window (issue #35) will need to send the paths as the message `Claim` takes, before `Program.Main` treats them as a CLI run.
- `FileHelper.cs` — Cloud placeholder detection (OneDrive/SharePoint recall attributes) and image file enumeration with glob patterns.
- `PresetMenuBuilder.cs` — `Items(presets, onApply, onAdd, onManage)` gives the Presets submenu as data, `PresetMenuItem` records (text, or null for a separator, `IsEnabled` and `OnChoose`), which tests read without a GUI: each preset by name, through `PresetValidator.EscapeAmpersands` (an unescaped `R&D` would take `D` as a mnemonic and could clash with Add or Manage), or one disabled "No presets yet" row when there are none, so a screen reader says why the top of the menu is empty; then a separator, `&Add Preset...` and `&Manage Presets...`. `AddTo(convert, presets, onApply, onAdd, onManage)` appends a separator and the submenu, titled `Title` (`&Presets`), to the Convert `Menu`.
- `ResizeFieldTracker.cs` — The main window's resize state beyond the box texts: whether a preset's sizes are pinned (`SizesPinned`) and which boxes SIC! filled in itself (`AutoFilledBox`), changed through `PresetApplied`, `AutoFilled`, `UserEdited` and `ResizeSettingsChanged`; see `ApplyPreset` under `MainWindow`.
- `UrlHelper.cs` — Single source of truth for link validation: `IsValidHttpUrl(text, out url)` trims input and checks for an absolute http(s) URL. Used by the "Add by link" dialog, Ctrl+V paste, and clipboard auto-detection so all three validate links identically.
- `Localization.cs` — The UI language, and `_()`, `_n()`, `_p()`, `_pn()` over WxKit's `Gettext`. The catalogs are read from `Sic.dll`'s embedded resources through an `EmbeddedTranslationsLoader`, in the `Sic` domain (`Localization.Domain`), and `AvailableLanguages` lists the languages they cover. `SetLanguage(language)` sets the thread and default cultures, makes a `Translations` with wxWidgets' standard catalog and SIC!'s the current one, and sets `Application.LayoutDirection`, which a window with nothing to take its direction from, such as a message box with no window under it, follows. `GetCurrentCulture` falls back from the chosen culture to its parent, then to `en-US`, when SIC! isn't translated into it. `IsTranslatedInto` ignores an empty culture name: a neutral culture such as `pl` has the invariant culture as its parent, whose name is empty.
- `TextDirection.cs` — Right-to-left support (Hebrew). `Apply(window)` sets a `TopLevelWindow`'s `LayoutDirection` from the active culture, and the window's contents follow it, so every dialog calls it first in its constructor, before making its controls; so does the hand-built file-conflict dialog in `MainWindow.ResolveFileConflict`. `MainWindow.ApplyLocalization` calls it again, then `ApplyTexts` and `Layout()`, so a live language switch re-mirrors the window.
- `DialogHelper.cs` — `Show(text, caption, buttons, icon, parent)`, a wrapper over WxKit's `MessageBox.Show` with SIC!'s own `MessageBoxButtons` (`OK`, `YesNo`), `MessageBoxIcon` and `DialogResult` enums, and `ShowResizeError` (see `ResizeErrorDescriber`). The box is centered over the dialog or frame that holds `parent`, or the focused window when `parent` is null. Message boxes all look and read the same that way, so **every** message box in SIC! goes through here — never call `MessageBox.Show` directly.
- `Constants/App.cs` — Application metadata, data folder paths (`%APPDATA%/Oire/Sic/`, or `userdata` in portable mode), the config file names (`ConfigFileName` = `sic.json`, `LegacyConfigFileName` = `Sic.cfg`), and `HelpFolder`, the manual's folder: beside the executable, or, for a published SIC!, where `Bundled` unpacked it.
- `Bundled.cs` — The files a published SIC! carries inside it, embedded under `bundled/` by the csproj: ImageMagick's native library and the manual. `Unpack(name)` writes them once per build into `bundled\<build>` in the data folder when portable, and otherwise in `%LOCALAPPDATA%\Oire\Sic`, which isn't copied between computers; `<build>` is the executable's last-write time in hex ticks, and other builds' folders are removed unless a running copy still holds them. Each file is written under a temporary name and then moved, so a copy starting at the same time never reads half a file. `LoadImageMagick()`, which `Program.Main` calls right after logging is set up, loads the unpacked library with `NativeLibrary.Load`, unless the library is beside the executable, as in builds that aren't published; `App.HelpFolder` unpacks `help` the same way.
- `ReleaseNotes.cs` — Release notes as plain text, for `UpdateAvailableDialog`'s read-only text box: `Describe` gives each update's notes as the appcast has them, newest first under "SIC! <version>", and `Newest` picks the newest update by version.
- `Constants/ExitCode.cs` — CLI exit code constants (`Success`, `Error`, `Canceled`).
- `Constants/Logging.cs` — Log file paths and output templates. Logs go to `%APPDATA%/Oire/Sic/logs/`.
- `Enums/` — Public enums in the `Oire.Sic.Utils.Enums` namespace; `MainWindow.cs` and `Program.cs` import it. `ResizeError` (from `ResizeValidator.Validate`), `PresetNameResult` (from `PresetValidator.ValidateName`) and `DimensionBox` (which size boxes SIC! filled itself, a `[Flags]` enum, so a box is added with `|=` and removed with `&= ~`) join `UpdateCheckInterval`.
- `Enums/UpdateCheckInterval.cs` — Background update-check frequency (`Daily`, `EveryThreeDays`, `Weekly`, `Monthly`, `Never`). Declared most-frequent-first so `Daily` is the default zero value and the order matches the Settings combo box.

### Key dependencies

| Package | Purpose |
|---------|---------|
| WxKit | GUI (wxWidgets), gettext localization, single instance, screen reader announcements |
| Magick.NET-Q16-x64 | Image loading, conversion, resizing (16-bit per channel) |
| NetSparkleUpdater.SparkleUpdater | Signed automatic updates, with SIC!'s own windows (`SicUIFactory`) |
| System.CommandLine | CLI argument parsing |
| Serilog (+File, +Compact) | Structured logging |
| System.Text.Json (framework, no package) | `sic.json` config file |
| GitVersion.MsBuild | Automatic versioning from git |

## CLI Mode

When launched with arguments, the app runs headless (no UI). Format is inferred from the output file extension.

```bash
sic -i input.png -o output.jpg                    # Convert PNG to JPG
sic --input photo.bmp --output photo.webp          # Convert BMP to WebP
sic -i avatar.png -o avatar.ico --resize 128x128   # Convert + resize
sic -i photo.png --preset Blog                     # Convert with a saved preset
```

Options: `--input`/`-i` (required), `--output`/`-o`, `--format`/`-f` or `--preset`/`-p` (at least one required), `--resize`/`-r` (optional, WxH/Wx/xH/W format, each size 1 to 65535), `--crop`/`-c` (optional, requires both W and H, from `--resize` or the preset).

`--preset` names a saved preset (`PresetResolver.Find`, ignoring case). It is looked up before anything else needs it, so an unknown name fails with `ExitCode.Error`, the error and the available names (or "There are no saved presets.") on stderr, even when `--output` or `--format` would have made it unnecessary. The format comes from the `--output` extension, then `--format`, then the preset. Sizes and mode go through `PresetResolver.ResolveResize` (precedence above), and the crop check runs after that merge, on the `crop` flag, so a preset with no sizes can't trigger it. The default output path is built only after the supported-format check, under `if (string.IsNullOrWhiteSpace(output))`, so `-o` is never overwritten, a preset alone gets the default path, and a bad `--format` never creates the output folder.

## Product Spec (v1)

SIC! is an accessible image format converter primarily aimed at blind and low-confidence users, but designed to be visually appealing enough for sighted users too.

### Core workflow

1. **Main window** = a list of images (batch queue). Empty on launch.
2. **Adding images** via:
   - Drag & drop files onto the list
   - Ctrl+V paste (both clipboard files like Outlook attachments, and raw bitmap data like PrintScreen screenshots)
   - "Open file" button/dialog
   - Add by link (downloads the image and adds it to the queue)
3. **Pick target format** from a dropdown (JPG, PNG, WEBP, ICO, BMP, TIFF, GIF, AVIF).
4. **Optional resize** — checkbox that reveals width/height fields (critical for blind users who get told "upload a 128x128 photo").
5. **Hit Convert** — processes all items in the list to the chosen format.
6. **Output location** — by default, `%APPDATA%\Oire\Sic\Converted\` (or `userdata\Converted\` in portable mode), same name with new extension. Configurable in settings to use a custom output folder.
7. **Filename conflict** — always ask (overwrite / rename to `_1` suffix / skip). Never silently overwrite.

### UI guidelines

- **Lay out with sizers, never pixel positions** — the developer is blind and needs to adjust layouts without counting pixel coordinates. Each window or page is mostly one flat `GridBagSizer` with growable columns, with a label just before each field, so screen readers name the field after it.
- **Image preview panel** — sighted users should see a preview of the selected image. This is not a blind-only tool; it should look and feel like a proper app a sighted person would also choose to use.
- **Resize controls** — consider visual resize handles or interactive controls for sighted users in addition to the WxH text fields.
- **Accessibility first** — proper tab order, meaningful labels, keyboard accelerators (underlined letters via `&`) on all interactive controls. Do **not** call `SetAccessibleName` on controls that already have a meaningful label — it replaces what screen readers use. A control without text of its own gets one instead, as the queue's `ListView` gets the `Label` "Images list".
- **List selection events** — the queue's `ListView` raises `ItemSelected` and `ItemDeselected` for every row a selection change touches. `ImageListView_SelectedIndexChanged` only calls `UpdateMenuState()`, which only toggles `IsEnabled` flags, and posts one `OnSelectionChanged` for the whole batch, so a range selection decodes the preview once. **Never add or remove rows from the selection events.** Placeholder row management is split into `UpdatePlaceholderState()`, which is only called from the tail of user-initiated add/remove flows, and converted rows are removed with the selection cleared first (`ClearListSelection`), so no row the list is about to lose is selected.
- **Empty-list placeholder** — when `_imageItems` is empty, a placeholder row ("Add your images here", in the system's gray text color) is inserted, selected and focused (`SelectRow`) so screen readers announce the empty state. All handlers that index into `_imageItems` via `SelectedIndices` must guard on `_imageItems.Count > 0` so Delete/F5/Ctrl+Alt+F5 are no-ops when only the placeholder is present.
- **UI-thread exceptions** — `Program.cs` handles `WxKit.Application.UnhandledException`: it logs the exception, marks it handled so `Application.Run` doesn't rethrow it, and shows a non-fatal error message instead of killing the app.

### Settings (stored as JSON in `%APPDATA%/Oire/Sic/sic.json`, or `userdata\sic.json` in portable mode)

The file has a `general` object with camelCase keys and a `presets` array (an array rather than an object keyed by name, so the user's order is kept). A `Sic.cfg` from 1.1 or earlier migrates on first start and is kept as `Sic.cfg.bak`; renaming that back to `Sic.cfg` is how a downgrade to 1.1 gets the old settings.

```json
{
  "general": {
    "language": "System",
    "outputFolder": "",
    "saveToSourceFolder": false,
    "lastInputFolder": "",
    "confirmExitWithQueue": true,
    "checkForUpdatesOnStartup": true,
    "detectClipboardData": false,
    "enabledFormats": [],
    "updateCheckInterval": "Daily"
  },
  "presets": [
    { "name": "Blog", "format": "WEBP", "resizeMode": "KeepProportions", "width": 300 },
    { "name": "Avatar", "format": "PNG", "resizeMode": "Crop", "width": 128, "height": 128 }
  ]
}
```

- Output folder (default: `Converted` subfolder in the data directory, saved as `""` so a moved portable copy keeps its own). A missing custom folder is reset for good in the GUI, after a warning; the CLI uses the default for that run only and doesn't save, so an unplugged drive doesn't lose the setting.
- Save converted images in the same folder as the original (`SaveToSourceFolder`, default: off) — when on, each converted file is written next to its source file instead of into the output folder (issue #33). Clipboard captures and downloaded links have no source folder, so they still go to the output folder.
- Language
- Confirm exit when images are in the queue
- Check for updates on startup (default: enabled) — a single silent check shortly after launch
- Background update-check frequency (`UpdateCheckInterval`: Daily / EveryThreeDays / Weekly / Monthly / Never; default Daily)
- Detect data in clipboard (`DetectClipboardData`, default: off) — when on, SIC! offers (via a Yes/No prompt) to add usable clipboard content (raw image, image files, or an image link) when the window opens or regains focus. Deduplicated by the Win32 clipboard sequence number so the same payload is offered at most once.
- Target formats to show (`EnabledFormats`, default: empty = all) — a JSON array of format keys, such as `["JPG", "PNG"]` (the old `Sic.cfg` stored it comma-separated; migration splits it), to display in the target-format dropdown, letting users hide formats they never convert to (issue #47). Empty means every supported format; at least one must stay selected.
- Presets (`presets`, default: empty) — named conversion presets (issue #23), edited through Convert > Presets and used by `--preset`. Names are trimmed, at most 64 characters, in any script, and unique ignoring case. A preset that can't be used is dropped on load, after the file is backed up, and the user is told how many were dropped.

## Auto-Updates (NetSparkleUpdater)

The app uses [NetSparkleUpdater](https://github.com/NetSparkleUpdater/NetSparkle) with Ed25519 signature verification for automatic updates. Its windows are SIC!'s own, made with WxKit; see `SicUIFactory` under UI.

### Key setup

Updates are signed with an Ed25519 key pair. The public key is embedded in `src/Sic/Utils/Constants/App.cs` (`UpdatePublicKey`). The private key is **not** checked into the repo — it lives in a `keys/` directory at the repo root (gitignored).

To generate a new key pair (only needed once, or if forking the project):

```bash
# Install the appcast tool globally
dotnet tool install --global NetSparkleUpdater.Tools.AppCastGenerator

# Generate keys into the keys/ directory
netsparkle-generate-appcast --generate-keys --key-path keys
```

This creates `keys/NetSparkle_Ed25519.priv` and `keys/NetSparkle_Ed25519.pub`. After generating, update the `UpdatePublicKey` constant in `App.cs` with the contents of the `.pub` file, and update `AppcastUrl` if hosting elsewhere.

### Building a release

The `installer/Build-Installer.ps1` script handles the full release pipeline:

```powershell
.\installer\Build-Installer.ps1                        # Build app + installer only
.\installer\Build-Installer.ps1 -Appcast               # Also generate signed appcast
.\installer\Build-Installer.ps1 -Appcast -Deploy       # Build, appcast, and deploy via SCP
.\installer\Build-Installer.ps1 -Appcast -NoPortable   # Skip portable ZIP (e.g., for beta releases)
.\installer\Build-Installer.ps1 -SkipBuild             # Installer only (use existing binaries)
.\installer\Build-Installer.ps1 -NoSign                # Unsigned build, even if signing.json exists
```

### Code signing

Releases are Authenticode-signed with **Azure Artifact Signing** (issue #86). The script signs whenever `installer/signing.json` (gitignored; copy `signing.example.json`) exists: `sic.exe` right after publish — so the installer and the portable ZIP both carry the signed exe — then the installer and its uninstaller through Inno Setup's own signing (`sic.iss` enables `SignTool=azure` only under `/DSign`, which the script passes along with the `/Sazure=` command). Every signed file is checked with `Get-AuthenticodeSignature` and the build fails on anything but `Valid`. The appcast is generated afterwards, which matters: its Ed25519 signature covers the installer's bytes, and Authenticode signing changes them. Without `signing.json`, a plain build warns and continues unsigned, but `-Appcast`/`-Deploy` refuse to run unless `-NoSign` says so.

`signing.json` is the signtool plugin's own metadata file (`Endpoint`, `CodeSigningAccountName`, `CertificateProfileName`, `ExcludeCredentials`), passed as-is via `/dmdf`. Prerequisites on the build machine: `signtool.exe` from the Windows SDK, the Artifact Signing client tools (`winget install --id Microsoft.Azure.ArtifactSigningClientTools --exact`, which provide `Azure.CodeSigning.Dlib.dll` and need .NET 8+), and the signing service principal (below). Never drop the RFC 3161 timestamp (`/tr`): Artifact Signing certificates live about three days, and the timestamp is what keeps old signatures valid. `Magick.Native-Q16-x64.dll` already carries ImageMagick's signature and is left alone.

The build signs in as a **service principal**, never as a person, so it needs no browser and no second factor. The tenant's security defaults block device code sign-in outright (`AADSTS530035`, even for an existing session that came from one), and a person's session runs out. Each build machine has its own principal, `oire-signing-<COMPUTERNAME>`, shared by every Oire repository on that machine (PlanCake signs with the same one) and holding only the Artifact Signing Certificate Profile Signer role on the `oire-software` profile. Its certificate, private key included, lives in `%USERPROFILE%\.oire\signing\oire-signing-<COMPUTERNAME>.pem`, readable by that user only and never in a repository: it signs as Oire Software. Three user environment variables point to it: `AZURE_TENANT_ID`, `AZURE_CLIENT_ID` and `AZURE_CLIENT_CERTIFICATE_PATH`. With `AZURE_CLIENT_ID` set the script checks the certificate file and skips `az`; a program started before the variables were set (a running Claude Code session) does not see them.

The certificate is valid for two years (the one on ANDRE-ACCESSMIN until 2028-11-04). To renew it, or to set up a new machine, sign in once with `az config set core.enable_broker_on_windows=false` and `az login --tenant <tenant>` (the browser sign-in; the Windows account picker az shows by default is not screen-reader accessible), then `az ad sp create-for-rbac --name oire-signing-<COMPUTERNAME> --role "Artifact Signing Certificate Profile Signer" --scopes <profile id> --create-cert --years 2` — from PowerShell, not Git Bash, which rewrites the `/subscriptions/...` scope into a Windows path. It writes the certificate into the home folder; move it into `.oire\signing\`, set the three variables, and `az logout`.

The certificate subject is `Oire Software` — the company name exactly as registered, without the legal form. Keep the publisher name in `sic.iss`, the csproj and the About dialog identical to it.

The script produces in `installer/Output/`:
- `sic-v{version}-setup.exe` — Inno Setup installer
- `sic-v{version}-portable.zip` — portable archive (unless `-NoPortable`)
- `appcast.xml` and `appcast.xml.signature` (if `-Appcast`)

The portable ZIP is compressed with 7-Zip (ultra settings) if available, otherwise falls back to built-in `Compress-Archive` with a warning.

### Deploying

The `-Deploy` switch uploads release files to the hosting server via SCP. It reads SSH connection details from `installer/deploy.json` (gitignored). Copy `installer/deploy.example.json` to get started:

```json
{
    "SshHost": "your-ssh-host-alias",
    "RemotePath": "/path/to/your/remote/folder/"
}
```

`SshHost` should reference a host alias defined in your SSH config (`~/.ssh/config`).

### Release notes

Per-version changelogs go in a `changelogs/` directory at the repo root, named for the release without the build number: `changelogs/1.2.0.md` in English, and `changelogs/1.2.0/<language>.md` for each language under `src/Sic/locale`. The release script uses them for every build of 1.2.0, so nothing is renamed at release. Files named for a full version, such as `1.2.0.39.md` with its folder, win for that build only. An `-Appcast` build stops before signing anything if one is missing, empty or not plain text.

The notes are plain text, although the files end in `.md`. SIC! shows them as they are in a read-only text box, so they have no bold, code marks, links, headings or HTML, and no issue numbers or web addresses, which lead nowhere in plain text. The release script refuses all of these. Credit a contributor by the name on their GitHub profile, in Latin letters in every language, on the line about their work, and leave the maintainers out. Write for someone deciding whether to update: about ten bullets of one or two sentences under the numbered sections New, Improved and Fixed, with everything else in `CHANGELOG.md`. End with the line saying that the full list is on GitHub. Bullets (`- `) and numbered lines are fine: they read well as text, and 1.1, which renders Markdown, makes lists of them. `CHANGELOG.md` stays in Markdown, with its links, and credits contributors the same way.

`installer/AppcastNotes.psm1` puts the English notes in the item's `<description>`, since `netsparkle-generate-appcast` finds only files named for the full version, adds each translation as `<oire:notes xml:lang="de">`, then signs the appcast again, because the signature covers the file's bytes. `netsparkle-generate-appcast --verify` exits with 0 for an invalid signature too, so the module checks its text. The module must also run in Windows PowerShell 5.1, which `build-installer.bat` uses. Copies older than 1.2 read only `<description>`, so it must stay in English.

### Updating winget manifests

The app is published to winget as `Oire.Sic`. After a new GitHub release, update the manifest with `wingetcreate`. Because the app is x64-only but wingetcreate misdetects Inno Setup installers as x86, you **must** append `|x64` to the URL to override the architecture:

```bash
wingetcreate update -u 'https://github.com/Oire/sic/releases/download/v<VERSION>/sic-v<VERSION>-setup.exe|x64' -v <VERSION> --submit --token "$(gh auth token)" Oire.Sic
```

Without the `|x64` suffix the command fails with a "Multiple matches" error.

**Next update only:** the manifests already in `microsoft/winget-pkgs` still say `Oire Software SARL` (the local copies in `manifests/` were corrected), and `wingetcreate update` carries the previous version's locale files over. Run it once with `--out .` instead of `--submit`, set `Publisher: Oire Software` and `Copyright: Copyright © 2026 Oire Software.` in every locale file of the new `manifests/o/Oire/Sic/<VERSION>/` folder, then submit it with `wingetcreate submit --token "$(gh auth token)" manifests/o/Oire/Sic/<VERSION>`. Delete this paragraph afterwards.

## Code Conventions

- **Namespaces:** `Oire.Sic`, `Oire.Sic.Models`, `Oire.Sic.Services`, `Oire.Sic.Utils`, `Oire.Sic.Utils.Constants`, `Oire.Sic.Utils.Enums`, and `Oire.Sic.Tests` (tests/Sic.Tests)
- **Nullable reference types** are enabled; **all warnings are treated as errors** — code must compile cleanly
- **Implicit usings** are enabled (no explicit `using System;` etc.)
- **.NET analyzers** at latest analysis level are enforced
- Debug builds include full symbols and extra telemetry logging; Release builds are optimized with no symbols
- The `Sic.po` catalogs are compiled at build time and embedded in `Sic.dll` through the `WxKitCatalog` items in the csproj; nothing under `locale/` is copied to the output
- The project uses a code formatter/linter — expect same-line opening braces (no newline before `{`, `else`, `catch`, `finally`) in committed code
