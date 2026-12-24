# A portable mode without traces or a second copy

## Overview

Portable mode claims to leave no traces, but it doesn't. NetSparkle writes to `HKCU\Software\Oire Software\SIC!\NetSparkleUpdater` in every mode, because `UpdateService` sets no configuration and the default on Windows is the registry. Magick's temporary files go to `%TEMP%`, and the file and folder dialogs add what they pick to Windows' recent items.

Worse, portable updates don't work. The appcast lists only `setup.exe`, so "updating" a portable copy installs a second copy on the machine and leaves the portable folder on the old version.

This plan moves SIC!'s state into its own folder, and makes a portable copy say that there's a new version, show what's new, and open the download page. The user replaces `Sic.exe` and keeps `userdata`.

An earlier version of this plan replaced `Sic.exe` in place, with a check of the new file, a rollback, and recovery after an interruption. That was too much risky code for a small group: by December 2026, portable copies were 78 of the 853 downloads of 1.1.0.22 on GitHub. A published SIC! is one `Sic.exe`, so replacing it by hand is one step. If automatic updates are asked for later, the full design is in this file's Git history.

## Done when

- [ ] SIC! itself writes nothing to the registry, apart from an installed copy's one-time removal of its old key. Windows' own records are listed under Limits.
- [ ] A writable portable copy writes no SIC! files outside its own folder, including while checking for updates.
- [ ] A portable copy never downloads or runs an update. Its update window shows the release notes and opens the download page.
- [ ] Installed copies update exactly as before.
- [ ] A read-only portable copy still starts and converts.
- [ ] An installed copy removes the old `HKCU\Software\Oire Software\SIC!` key, and leaves sibling keys such as `PlanCake` alone. A portable copy never touches the registry, not even to remove that key.
- [ ] Uninstalling an installed copy removes what `Bundled` unpacked into `%LOCALAPPDATA%\Oire\Sic`.
- [ ] `build-installer.ps1 -Appcast` produces a signed `appcast-portable.xml` whose enclosure points at the portable ZIP, fails if it has none, and `-NoPortable` skips it.
- [ ] All new strings are translated into de, es, fr, he, ru and uk, and all 7 manuals are updated.
- [ ] all validation commands pass

## Validation commands

Run from the repository root.

- build: `dotnet build` (compiles the `Sic.po` catalogs with `msgfmt`, which must be on `PATH`)
- test: `dotnet test`
- format check: `dotnet format --verify-no-changes`
- publish, after Tasks 2 and 4: `dotnet publish src/Sic/Sic.csproj -c Release -o <scratch folder>`, with `%ProgramFiles(x86)%\Microsoft Visual Studio\Installer` on `PATH` for `vswhere.exe`. Code that only runs in a published SIC! (the embedded files, the read-only copy) is checked against that build, not only `dotnet build`.

There are no e2e tests. The real update flow is checked by hand; see Post-completion.

## Context

### Files involved

- Updater: `src/Sic/Services/UpdateService.cs`, `src/Sic/Services/SicUIFactory.cs`, `src/Sic/UpdateAvailableDialog.cs`
- Startup: `src/Sic/Program.cs`, `src/Sic/Utils/Constants/App.cs`, `src/Sic/Utils/Bundled.cs`
- Dialogs: `src/Sic/MainWindow.cs` (the file dialog in the Add Images handler), `src/Sic/AddFolderDialog.cs`, `src/Sic/SettingsDialog.cs`
- Magick: `src/Sic/Services/ImageConverter.cs`
- Release: `installer/build-installer.ps1`, `installer/sic.iss`
- Docs: `README.md`, `CHANGELOG.md`, `changelogs/1.2.0.0.md`, `CLAUDE.md`, `src/Sic/help/{en,de,es,fr,he,ru,uk}/manual.html`
- Translations: `src/Sic/locale/{de,es,fr,he,ru,uk}/Sic.po`, updated through `dotnet build src/Sic/Sic.csproj -t:WxKitUpdateCatalogs`

### What was checked

- The portable ZIP holds `Sic.exe` at its root and an empty `userdata/` directory entry, and nothing else: `build-installer.ps1` copies the publish folder, removes `*.pdb` and adds `userdata`. ImageMagick's library and the manual are embedded in `Sic.exe`, and `Bundled` unpacks them into `userdata\bundled\<build>`, keyed on the executable's last-write time, so a replaced `Sic.exe` gets a folder of its own and the old one is removed.
- WxKit 0.2.0-preview.6 has `FileDialogStyle.NoAddToRecent` and `DirDialogStyle.NoAddToRecent` (trypsynth/wxkit#67). Without them, Windows adds both a picked file and a picked folder to `%APPDATA%\Microsoft\Windows\Recent`; it never adds files under the Temp folder, so test files must be elsewhere.
- `Bundled.LoadImageMagick()` runs before the `try` in `Main`, and `Unpack` creates `userdata\bundled\<build>`. On a read-only portable copy that throws, so such a copy can't start at all today. See Task 2.
- The uninstaller removes `{userappdata}\Oire\Sic` on request, but nothing removes `%LOCALAPPDATA%\Oire\Sic\bundled`, where an installed copy unpacks ImageMagick (about 25 MB) and the manual. See Task 5.

### What NetSparkle offers

Checked against the 3.1.0 source:

- `SparkleUpdater.Configuration` is settable. Its default is `RegistryConfiguration` on Windows, under `HKCU\Software\<Company>\<Product>`, which for SIC! is `Oire Software` and `SIC!` in every released version.
- `JSONConfiguration(IAssemblyAccessor, string? savePath)` saves to a given path, and the folder must already exist. On .NET 10 it reads and writes through NetSparkle's source-generated `SourceGenerationContext`, so it works under Native AOT. `new AssemblyDiagnosticsAccessor(null)` builds the executable's path from `Environment.GetCommandLineArgs()[0]`, which is plain `sic` when SIC! is started from a console as `sic`, so the constructor throws `FileNotFoundException`. Pass `Environment.ProcessPath` instead: the same file, so `InstalledVersion` doesn't change. `JSONConfiguration` swallows its own write errors, so the real failures are creating the folder and the accessor.
- Only `UpdateAvailableResult.InstallUpdate` starts a download. `RemindMeLater` closes the update window and does nothing else, so a portable copy that has opened the download page answers with it, and the next check offers the update again until `Sic.exe` is replaced.

### Conventions and traps

- `HKCU\Software\Oire Software` also holds `PlanCake`. Never delete that parent while it holds anything else.
- `ImageMagick` stays inside `ImageConverter`; `using ImageMagick` appears nowhere else in the app.
- Windows: `.editorconfig` requires CRLF in `.cs` files, so run `dotnet format` on new ones before the format check. Warnings are errors, and security rules are errors too.
- Same-line braces, and `class X: Dialog` with no space before the colon. `_` is the gettext method, so `_ = ...` is not a discard.
- Every message box goes through `DialogHelper.Show`, never `MessageBox.Show`. NetSparkle calls in from its own threads, so anything that shows UI from an updater callback goes to the GUI thread first, as `SicUIFactory.OnGui` does.
- Tests: static state goes in `[Collection(StaticStateCollection.Name)]` deriving from `StaticStateTestBase`; never assert translated text.
- Never use `/dev/null`, `nul` or any other null device in a shell command.
- Tests never touch the real `HKCU\Software\Oire Software\SIC!` key; they use a throwaway one. After Task 1, a Debug run, which is the installed edition, deletes the real key by design.

## Development approach

- One task at a time; the validation commands pass before the next task starts.
- Code changes come with tests for the new and changed behavior, success and error paths.
- Keep backward compatibility: installed copies update exactly as before, apart from the change listed under Technical details.
- When scope changes, update this plan: new tasks get a "➕" prefix, blockers a "⚠️" prefix.

## Implementation steps

### Task 1: Move updater state out of the registry

#### Files

- Create: `src/Sic/Services/LegacyUpdaterStateRemover.cs`
- Create: `tests/Sic.Tests/LegacyUpdaterStateRemoverTests.cs`
- Modify: `src/Sic/Services/UpdateService.cs`
- Modify: `src/Sic/Utils/Constants/App.cs`
- Modify: `src/Sic/Program.cs`

#### Steps

- [ ] Add `App.UpdaterStateFileName = "updater.json"`.
- [ ] In `UpdateService`, create `App.DataFolder` if needed, then set `Configuration = new JSONConfiguration(new AssemblyDiagnosticsAccessor(Environment.ProcessPath), Path.Combine(App.DataFolder, App.UpdaterStateFileName))` in both editions. One code path also means the uninstaller's removal of user data removes this state. If that throws, log it and fall back to NetSparkle's `DefaultConfiguration`, which keeps nothing, with the same accessor, rather than the registry.
- [ ] Add `LegacyUpdaterStateRemover.Remove(parentKeyPath, appKeyName)`, deleting the app key with its subkeys, then the parent only if it is then empty. It only reads when the key doesn't exist, and a failure is logged and ignored.
- [ ] Call it from `Program.Main` in the GUI path, right after `SingleInstance.Claim` and wrapped so it can't stop startup, with `Software\Oire Software` and `SIC!`, only when `!App.IsPortable`: on a borrowed computer, deleting an installed copy's key would itself be a change to the machine.
- [ ] tests using a throwaway key under `HKCU\Software\Oire Software Tests`, removed after each test: removes the app key, keeps a sibling, removes an empty parent, and does nothing when the key is missing
- [ ] validation commands pass

### Task 2: Keep temporary files inside a portable copy, and start when it's read-only

#### Files

- Create: `src/Sic/Utils/PortableTempFolder.cs`
- Create: `tests/Sic.Tests/PortableTempFolderTests.cs`
- Create: `tests/Sic.Tests/BundledTests.cs`
- Modify: `src/Sic/Utils/Bundled.cs`
- Modify: `src/Sic/Services/ImageConverter.cs`
- Modify: `src/Sic/Program.cs`

#### Steps

- [ ] Add `ImageConverter.SetTempFolder(path)`, wrapping `MagickNET.SetTempDirectory`, so `ImageMagick` stays in Services. It's called after `Bundled.LoadImageMagick()` and before anything decodes an image.
- [ ] Add `PortableTempFolder.Prepare(dataFolder, now)`, which creates `userdata\temp`, deletes the files in it last written more than a day before `now`, and returns the folder, or null when it can't be created or written. Magick deletes its own files, so only a crash leaves any, and the day's margin keeps one process from deleting another's. A file that can't be deleted is skipped. It never throws.
- [ ] In `Program.Main`, in portable mode, call it for the GUI, after `SingleInstance.Claim`, and for the CLI, before `RunCli`, and pass the folder to `SetTempFolder`. When it returns null, log it and leave Magick on `%TEMP%`.
- [ ] Make `Bundled` survive a folder it can't write to: give the folder choice an internal seam that tests can call with a root, and when the portable `userdata\bundled` can't be created or written, fall back to the installed location, `%LOCALAPPDATA%\Oire\Sic\bundled`, with a logged warning. Wrap `Bundled.LoadImageMagick()` in `Main` so a failure is logged and SIC! still starts; conversions then fail with Magick's own error, which the existing error paths already report.
- [ ] tests for `PortableTempFolder`: the folder is created, an old file is deleted and a recent one kept, a locked old file is skipped, and an unwritable folder gives null
- [ ] tests for `Bundled`'s folder choice: a writable portable root is used, an unwritable one falls back, and the build folder name follows the executable's time stamp
- [ ] validation commands pass, and the published exe, copied into a scratch folder whose `userdata` denies writing (`icacls userdata /deny "%USERNAME%:(OI)(CI)W"`; the read-only attribute alone isn't enough on a folder), converts from the command line: `Sic.exe -i <scratch>\x.png -o <scratch>\out\x.jpg` exits with 0. Remove the denial with `icacls userdata /remove:d "%USERNAME%"` before deleting the folder.

### Task 3: Keep picked files out of Windows' recent items

#### Files

- Modify: `src/Sic/Sic.csproj`, if it's still on a WxKit older than 0.2.0-preview.6
- Modify: `src/Sic/MainWindow.cs`
- Modify: `src/Sic/AddFolderDialog.cs`
- Modify: `src/Sic/SettingsDialog.cs`

#### Steps

- [ ] When `App.IsPortable`, add `FileDialogStyle.NoAddToRecent` to the `FileDialog` in `MainWindow`, and `DirDialogStyle.NoAddToRecent` to the `DirDialog`s in `AddFolderDialog` and `SettingsDialog`.
- [ ] validation commands pass

### Task 4: Open the download page instead of installing

#### Files

- Modify: `src/Sic/Utils/Constants/App.cs`
- Modify: `src/Sic/Services/UpdateService.cs`
- Modify: `src/Sic/Services/SicUIFactory.cs`
- Modify: `src/Sic/UpdateAvailableDialog.cs`
- Modify: `tests/Sic.Tests/ReleaseNotesTests.cs`
- Create: `tests/Sic.Tests/PortableUpdateTests.cs`

#### Steps

- [ ] Add `App.PortableAppcastUrl = "https://sic.oire.dev/appcast-portable.xml"` and `App.DownloadPageUrl = "https://sic.oire.dev"`. `UpdateService` picks the appcast by `App.IsPortable`; the rest stays shared, `SecurityMode.Strict` included.
- [ ] In a portable copy, `UpdateAvailableDialog`'s first and default button is `&Open Download Page` in place of `&Install Update`, and the text says to download the portable version, close SIC!, and replace `Sic.exe`, keeping the `userdata` folder. Skip This Version, Remind Me Later, the release notes and the focus stay as they are. Pass the edition in, rather than reading `App.IsPortable` inside the dialog, and add the new label to `Labels`.
- [ ] The button opens `App.DownloadPageUrl` in the browser and answers `RemindMeLater`, also for a critical update. If the browser can't be started, log it and show the address in a message through `DialogHelper.Show`.
- [ ] As a safeguard, `SicUIFactory` never passes `InstallUpdate` to NetSparkle in a portable copy. Put that decision in an internal static method that tests can call.
- [ ] tests: a portable copy's appcast address and an installed copy's; `InstallUpdate` becomes `RemindMeLater` in a portable copy and stays as it is in an installed one, and the other answers don't change; the labels of both editions have no clashing mnemonics
- [ ] validation commands pass, and the publish command succeeds

### Task 5: Remove the unpacked files on uninstall

#### Files

- Modify: `installer/sic.iss`

#### Steps

- [ ] In `CurUninstallStepChanged`, at `usPostUninstall` and before the user data question, delete `{localappdata}\Oire\Sic\bundled` with `DelTree`, then remove `{localappdata}\Oire\Sic` and `{localappdata}\Oire` only if empty (`RemoveDir`). This is a cache, so it isn't asked about. Never touch other folders under `{localappdata}\Oire`.
- [ ] Compile the installer with `installer/build-installer.ps1 -NoSign -NoPortable` to check it builds, and delete the test installer from `installer/Output` afterwards.
- [ ] The install and uninstall check needs a UAC prompt, so it's in Post-completion for the owner.

### Task 6: Publish the portable appcast

#### Files

- Modify: `installer/build-installer.ps1`

#### Steps

- [ ] After the installer appcast, run `netsparkle-generate-appcast` again with the same arguments, except `--single-file $PortableZip` and `--output-file-name appcast-portable`, with no extension, producing `appcast-portable.xml` and `appcast-portable.xml.signature` in `$OutputDir`, and check `$LASTEXITCODE`. `--file-version` is mandatory, because a ZIP has no version resource; without it the tool writes and signs an empty appcast and exits 0.
- [ ] Fail the build unless `appcast-portable.xml` contains an `<enclosure`.
- [ ] Keep this step after the ZIP is built and after Authenticode signing, so the Ed25519 signature covers the final ZIP.
- [ ] Add the translated release notes and sign again with `Add-ReleaseNotes` and `Update-AppcastSignature` from `installer/AppcastNotes.psm1` (#117), as for `appcast.xml`. The second one also fails unless `--verify` says `Signature valid`, since the tool exits with 0 either way.
- [ ] With `-NoPortable`, skip the portable appcast, so existing portable copies aren't offered a ZIP that doesn't exist.
- [ ] Add both portable files to the `-Deploy` upload list and to the "files to upload" summary.
- [ ] Run the generator against a local test ZIP into a scratch folder, with throwaway keys rather than `keys/`, and confirm the enclosure points to the ZIP with `sparkle:os="windows"` and a signature, and `--verify` accepts the new `.signature`.

### Task 7: Translate the new strings

#### Files

- Modify: `src/Sic/locale/messages.pot`
- Modify: `src/Sic/locale/{de,es,fr,he,ru,uk}/Sic.po`

#### Steps

- [ ] Run `dotnet build src/Sic/Sic.csproj -t:WxKitUpdateCatalogs`.
- [ ] Translate every new entry in all six languages. New entries arrive with an empty `msgstr` and no fuzzy flag.
- [ ] validation commands pass, including `TranslationCatalogTests`

### Task 8: Update the manuals and documentation

#### Files

- Modify: `src/Sic/help/{en,de,es,fr,he,ru,uk}/manual.html`
- Modify: `README.md`
- Modify: `CHANGELOG.md`
- Modify: `changelogs/1.2.0.0.md`
- Modify: `CLAUDE.md`

#### Steps

- [ ] All seven manuals: rewrite the portable mode text, which now says it runs "without leaving traces on the system". Say instead that SIC! keeps everything in its own folder, and that Windows keeps its own records, such as a list of programs that have run, which no app controls. Any correction after the Process Monitor check goes in Post-completion.
- [ ] All seven manuals, in Software updates: a portable copy opens the download page. To update it, download the portable ZIP, close SIC!, replace `Sic.exe` with the one from the ZIP, and keep the `userdata` folder.
- [ ] All seven manuals, in the same place: a portable copy older than 1.2 offers the installer, which would add a second copy to the computer, so download the ZIP by hand.
- [ ] `README.md`, `CHANGELOG.md` and `changelogs/1.2.0.0.md`: describe the same.
- [ ] `CLAUDE.md`: state the rule that portable mode must not write outside its folder or to the registry, and document `updater.json`, the second appcast, the portable update window, `Bundled`'s fallback, and `build-installer.ps1`'s new output. The appcast names and addresses must stay once 1.2 is released.
- [ ] validation commands pass

## Technical details

### Why portable copies have their own appcast

One `appcast.xml` with an exe and a ZIP entry was considered and rejected. Installed 1.1 copies can't be changed, and they'd treat both entries as the same update: they'd show the release notes twice and depend on the exe coming first. A second file leaves what they see exactly as it is today.

A portable copy only reads the version and the notes from it. The enclosure, the portable ZIP, is for a website that lists the downloads from the appcasts, and for an automatic portable update, if one is ever added. A release built with `-NoPortable` leaves it alone, so portable copies aren't told about a version they can't get.

### Why updater state is a separate file

`updater.json` is written by NetSparkle's own `JSONConfiguration`, which saves it whenever it likes. Keeping it apart from `sic.json` means NetSparkle can never overwrite the user's settings. It holds no settings: only the last check time and any skipped version.

### Intended behavior change

Installed copies keep updater state in `updater.json`, so a version someone chose to skip is offered once more.

### Limits

- Copies older than 1.2 already point at the installer appcast. They can't be fixed from here, so those users need the new ZIP by hand once.
- Windows itself records that a program ran, for example in Prefetch and UserAssist. No app can prevent that.
- The common file dialogs may keep their own history in `HKCU\...\Explorer\ComDlg32` (`OpenSavePidlMRU`, `LastVisitedPidlMRU`), which `NoAddToRecent` may not cover. That is Windows' record, written by the shell inside SIC!'s process; the Process Monitor check settles which keys appear, and the manuals say so.
- The browser that opens the download page keeps its own history and downloads.
- A portable copy doesn't remove the registry key that copies before 1.2 left on a computer, because removing it would touch the machine too.
- A read-only copy has nowhere of its own for temporary files or ImageMagick's library, so Magick uses `%TEMP%`, and the library is unpacked into `%LOCALAPPDATA%\Oire\Sic\bundled`.

### Not part of this

- Installing a portable update in place. See the Overview.
- Asking about images still in the queue before an installed copy closes for an update. That was in the earlier plan because the in-place update needed it; it's worth an issue of its own.

## Post-completion

- Check that `https://sic.oire.dev` offers the portable ZIP of the newest version, since the update window leads there.
- Check portable traces with Process Monitor from the command line, so the results come out as CSV rather than through its interface: `Procmon /Quiet /Minimized /BackingFile trace.pml`, then `Procmon /Terminate`, then `Procmon /OpenLog trace.pml /SaveAs trace.csv`. Look for `Sic.exe` writes outside the portable folder across adding, converting, checking for updates and the update window.
- In that trace, look for `%LOCALAPPDATA%\ImageMagick`. If it appears, set Magick's OpenCL cache folder inside `ImageConverter.SetTempFolder`. Look also for anything wxWidgets writes, such as `HKCU\Software\SIC!` from a `wxConfig`.
- Run an installed build and confirm the old registry key is gone and `updater.json` exists in the data folder.
- With a test appcast, open a portable copy's update window with JAWS, in English and Hebrew: the text, the notes and the buttons are read, and the button opens the page. Then replace `Sic.exe` by hand and confirm the settings are kept.
- Update an installed copy, to confirm the installer path still works.
- Run a portable copy from a read-only folder, and confirm it starts and converts.
- Install a build with Task 5 on a test computer or account, start SIC! once, uninstall, and confirm `%LOCALAPPDATA%\Oire\Sic` is gone and other folders under `%LOCALAPPDATA%\Oire` remain.
