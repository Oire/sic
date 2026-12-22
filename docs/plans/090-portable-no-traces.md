# A trace-free portable mode with working updates

## Overview

Portable mode claims to leave no traces, but it doesn't. NetSparkle writes to `HKCU\Software\Oire Software\SIC!\NetSparkleUpdater` in every mode, because `UpdateService` sets no configuration and the default on Windows is the registry. Update downloads, NetSparkle's `.cmd` file and Magick's temporary files go to `%TEMP%`, and the file and folder dialogs add what they pick to Windows' recent items.

Worse, portable updates don't work. The appcast lists only `setup.exe`, so "updating" a portable copy installs a second copy on the machine and leaves the portable folder on the old version.

This plan keeps NetSparkle, which already has the hooks needed, moves all of SIC!'s state into its own folder, and gives portable copies their own appcast and an in-place update.

It was first written before #115 moved SIC! to WxKit and Native AOT, and rewritten afterwards. Two things from #115 make it smaller than it was:

- A published SIC! is one `Sic.exe`. ImageMagick's library and the manual are embedded in it, and `Bundled` unpacks them into `userdata\bundled\<build>` per build, so a portable copy is `Sic.exe` beside `userdata`, and a portable update replaces one file. The multi-file swap with a journal that the first version of this plan needed is gone.
- SIC!'s own update window (`UpdateAvailableDialog`) already shows the release notes as plain text, made by `ReleaseNotes.Describe`. What's left of that part, notes in the interface language, is #117, outside this plan.

## Done when

- [ ] SIC! itself writes nothing to the registry, apart from an installed copy's one-time removal of its old key. Windows' own records, such as the common dialogs' history, are listed under Limits.
- [ ] A writable portable copy writes no SIC! files outside its own folder, including while checking for and installing updates. The exceptions are a read-only copy and Windows' recent items, both under Limits.
- [ ] Updating a portable copy replaces `Sic.exe` in its own folder, keeps `userdata` untouched, restarts the new version with the keyboard focus in its window, and installs nothing on the machine.
- [ ] A downloaded update whose `Sic.exe` doesn't run, or reports a version other than the one offered, is refused before any file changes.
- [ ] A failed portable update leaves the old version working, and tells the user.
- [ ] SIC! can't be closed while a portable update replaces `Sic.exe`. A crash or a pulled drive in the one moment with no `Sic.exe` is recovered through a rename the manual describes, and any other interruption leaves a working copy.
- [ ] A read-only portable copy still starts.
- [ ] `userdata\temp` is gone after SIC! closes, and anything a crash left there is removed on the next start.
- [ ] Parallel CLI runs in a portable copy can't delete each other's temporary files.
- [ ] An installed copy removes the old `HKCU\Software\Oire Software\SIC!` key, and leaves sibling keys such as `PlanCake` alone. A portable copy never touches the registry, not even to remove that key.
- [ ] Uninstalling an installed copy removes what `Bundled` unpacked into `%LOCALAPPDATA%\Oire\Sic`.
- [ ] Answering No to the queue question cancels an update before any file changes, in both editions.
- [ ] After a failed update, closing SIC! still asks about the queue.
- [ ] `build-installer.ps1 -Appcast` produces a signed `appcast-portable.xml` whose enclosure points at the portable ZIP, fails if it has none, and `-NoPortable` skips it.
- [ ] All new strings are translated into de, es, fr, he, ru and uk, and all 7 manuals are updated.
- [ ] all validation commands pass

## Validation commands

Run from the repository root.

- build: `dotnet build` (compiles the `Sic.po` catalogs with `msgfmt`, which must be on `PATH`)
- test: `dotnet test`
- format check: `dotnet format --verify-no-changes`
- publish, after Tasks 3 and 8: `dotnet publish src/Sic/Sic.csproj -c Release -o <scratch folder>`, with `%ProgramFiles(x86)%\Microsoft Visual Studio\Installer` on `PATH` for `vswhere.exe`. Code that only runs in a published SIC! (the embedded files, `--version` from a staged exe, the restart) is checked against that build, not only `dotnet build`.

There are no e2e tests. The real update flow is checked by hand; see Post-completion.

## Context

### Files involved

- Updater: `src/Sic/Services/UpdateService.cs`, `src/Sic/Services/SicUIFactory.cs`
- Main window: `src/Sic/MainWindow.cs` (`MainWindow_FormClosing`, subscribed to `Closing`; the file dialog in the Add Images handler)
- Startup: `src/Sic/Program.cs`, `src/Sic/Utils/Constants/App.cs`, `src/Sic/Utils/Bundled.cs`
- Progress UI: `src/Sic/ProgressDialog.cs`
- Folder dialogs: `src/Sic/AddFolderDialog.cs`, `src/Sic/SettingsDialog.cs`
- Magick: `src/Sic/Services/ImageConverter.cs`
- Release: `installer/build-installer.ps1`, `installer/sic.iss`
- Docs: `README.md`, `CHANGELOG.md`, `changelogs/1.2.0.0.md`, `CLAUDE.md`, `src/Sic/help/{en,de,es,fr,he,ru,uk}/manual.html`
- Translations: `src/Sic/locale/{de,es,fr,he,ru,uk}/Sic.po`, updated through `dotnet build src/Sic/Sic.csproj -t:WxKitUpdateCatalogs`

### What was checked before this rewrite

- A published `Sic.exe` imports only DLLs that ship with Windows 10 and later, and needs no .NET runtime (checked for #116). A staged update can't fail for want of a runtime, so there's no runtime check.
- `Sic.exe --version`, run from a folder with an empty `userdata` beside it, prints the version (`1.2.0.39` for the build tested) and exits with 0, despite the required `--input`. It also creates `userdata\sic.json`, `userdata\Converted` and `userdata\bundled\<build>\native\Magick.Native-Q16-x64.dll`, because `Main` loads ImageMagick and `RunCli` loads the config before parsing. All of that stays in the staging folder.
- On NTFS, a running `Sic.exe` can be renamed to `Sic.exe.sic-old` and a new `Sic.exe` put in its place, and the old process keeps running. Deleting `Sic.exe.sic-old` while that process runs fails with `UnauthorizedAccessException`, not `IOException`, so code that deletes it must catch both.
- The portable ZIP holds `Sic.exe` at its root and an empty `userdata/` directory entry, and nothing else: `build-installer.ps1` copies the publish folder, removes `*.pdb` and adds `userdata`.
- wxWidgets' Windows file and folder dialogs (`src/msw/filedlg.cpp`, `src/msw/dirdlg.cpp`) never set `FOS_DONTADDTORECENT`, and wxWidgets has no style for it, so SIC! can't keep picked files out of Windows' recent items today. `filedlg.cpp` lists it among the flags it never sets, adding "We might want to add wxFD_XXX equivalents for some of them in the future." WxKit generates its styles from wxWidgets' documentation and builds wxWidgets 3.4.0, so it only needs a wxWidgets version with the style. Tested with the wxWidgets dialogs sample: without the flag, Windows adds both a picked file and a picked folder to `%APPDATA%\Microsoft\Windows\Recent`; it never adds files under the Temp folder, so test files must be elsewhere. See Task 4.
- `Bundled.LoadImageMagick()` runs before the `try` in `Main`, and `Unpack` creates `userdata\bundled\<build>`. On a read-only portable copy that throws, so such a copy can't start at all today. See Task 3.
- The uninstaller removes `{userappdata}\Oire\Sic` on request, but nothing removes `%LOCALAPPDATA%\Oire\Sic\bundled`, where an installed copy unpacks ImageMagick (about 25 MB) and the manual. See Task 7.

### What NetSparkle offers

Checked against the 3.1.0 package and the source in `C:\repos\Oire\NetSparkle`:

- `SparkleUpdater.Configuration` is settable. Its default is `RegistryConfiguration` on Windows, under `HKCU\Software\<Company>\<Product>`, which for SIC! is `Oire Software` and `SIC!` in every released version.
- `JSONConfiguration(IAssemblyAccessor, string? savePath)` saves to a given path, and the folder must already exist. On .NET 10 it reads and writes through NetSparkle's source-generated `SourceGenerationContext`, so it works under Native AOT. `new AssemblyDiagnosticsAccessor(null)` builds the executable's path from `Environment.GetCommandLineArgs()[0]`, which is plain `sic` when SIC! is started from a console as `sic`, so the constructor throws `FileNotFoundException`. Pass `Environment.ProcessPath` instead: the same file, so `InstalledVersion` doesn't change. `JSONConfiguration` swallows its own write errors, so the real failures are creating the folder and the accessor.
- `TmpDownloadFilePath` sets the download folder, created at download time, and `TmpDownloadFileNameWithExtension` the file name. `GetDownloadPathForAppCastItem(AppCastItem)` is `public virtual`, is called for every download and for an update already downloaded, and a null result ends the download quietly.
- `RunDownloadedInstaller(string)` is `protected virtual`. NetSparkle checks the Ed25519 signature when the download finishes. It leaves a file that fails in place, deleting a download only when it's canceled or fails; `CleanUp` removes such leftovers. A file already downloaded is offered again without a new download (`SparkleUpdater.cs` 991-1019), so `Apply` deletes the ZIP on every result. An override must not call base, which writes the `.cmd` to `%TEMP%`.
- Before running the installer, NetSparkle raises `PreparingToExitAsync` (or `PreparingToExit`) with a `CancelEventArgs`. Setting `Cancel` stops the install and enables the download window's Install button again. A handler that throws counts as permission to continue.
- `InstallUpdateFailed` fires when an installed update can't start.
- `QuitApplication()` is public and swallows exceptions. With no close events set, it calls `UIFactory.Shutdown()`, which `SicUIFactory` implements as `owner.Close(force: true)` on the GUI thread. A forced close can't be vetoed, and `MainWindow_FormClosing` asks about the queue only when `e.CanVeto`.
- `SparkleUpdater.AppCastGenerator` is settable, and an `IAppCastGenerator` can wrap the standard `XMLAppCastGenerator`, whose own methods aren't virtual. It keeps only `<description>`, and ignores elements it doesn't know.

### Conventions and traps

- The published file is `Sic.exe` with a capital S. Every comparison of file names and paths uses `StringComparison.OrdinalIgnoreCase`, and fixtures use the real casing.
- `HKCU\Software\Oire Software` also holds `PlanCake`. Never delete that parent while it holds anything else.
- `ImageMagick` stays inside `ImageConverter`; `using ImageMagick` appears nowhere else in the app.
- `Bundled` keys each build's folder on the executable's last-write time. `Apply` extracts `Sic.exe` by hand, to flush it, so it gets the extraction time; set it to the entry's `LastWriteTime` afterwards, so the folder name follows the build. Either way a new version gets its own folder, and the old one is removed once nothing holds it.
- Windows: `.editorconfig` requires CRLF in `.cs` files, so run `dotnet format` on new ones before the format check. Warnings are errors, and security rules are errors too.
- Same-line braces, and `class X: Dialog` with no space before the colon. `_` is the gettext method, so `_ = ...` is not a discard.
- Every message box goes through `DialogHelper.Show`, never `MessageBox.Show`. NetSparkle calls in from its own threads, so anything that shows UI from an updater callback goes to the GUI thread first, as `SicUIFactory.OnGui` does.
- Dialogs lay out with one flat `GridBagSizer`, call `TextDirection.Apply(this)` first, and translate their title.
- Services are named `...Service`, `-or` or `-er`; data records go in `Models`.
- Tests: static state goes in `[Collection(StaticStateCollection.Name)]` deriving from `StaticStateTestBase`; never assert translated text; no binary fixtures, so test ZIPs are built in a temporary folder.
- Never use `/dev/null`, `nul` or any other null device in a shell command.
- Tests never touch the real `HKCU\Software\Oire Software\SIC!` key; they use a throwaway one. After Task 2, a Debug run, which is the installed edition, deletes the real key by design.

## Development approach

- One task at a time; the validation commands pass before the next task starts.
- Code changes come with tests for the new and changed behavior, success and error paths. Keep logic in plain classes that take folders and delegates as arguments, so tests run on temporary folders without UI or processes.
- A bad updater can't repair itself once it's in users' hands, so prefer failing safely, with the old version intact, over anything clever.
- Keep backward compatibility: installed copies update exactly as before, apart from the intended changes listed under Technical details.
- When scope changes, update this plan: new tasks get a "➕" prefix, blockers a "⚠️" prefix.

## Implementation steps

### Task 1: Check the rename on exFAT

#### Files

- Modify: this plan, with what was found

#### Steps

- [ ] The owner publishes `Sic.exe` onto an exFAT USB drive with `userdata` beside it, starts it, converts one image, renames `Sic.exe` to `Sic.exe.sic-old` from PowerShell while it runs, copies a new `Sic.exe` in, and checks that the old process keeps working. If the rename fails, stop: Tasks 5 and 8 depend on it.
- [ ] Record the result under "What was checked before this rewrite". An executor stops here and hands the steps to the owner, then continues once the result is recorded.

### Task 2: Move updater state out of the registry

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
- [ ] Call it from `Program.Main` at the place given under Technical details, with `Software\Oire Software` and `SIC!`, only when `!App.IsPortable`: on a borrowed computer, deleting an installed copy's key would itself be a change to the machine.
- [ ] tests using a throwaway key under `HKCU\Software\Oire Software Tests`, removed after each test: removes the app key, keeps a sibling, removes an empty parent, and does nothing when the key is missing
- [ ] validation commands pass

### Task 3: Keep temporary files inside a portable copy, and start when it's read-only

#### Files

- Create: `src/Sic/Utils/PortableTempFolder.cs`
- Create: `tests/Sic.Tests/PortableTempFolderTests.cs`
- Create: `tests/Sic.Tests/BundledTests.cs`
- Modify: `src/Sic/Utils/Bundled.cs`
- Modify: `src/Sic/Services/ImageConverter.cs`
- Modify: `src/Sic/Services/UpdateService.cs`
- Modify: `src/Sic/Utils/Constants/App.cs`
- Modify: `src/Sic/Program.cs`

#### Steps

- [ ] Add `App.UpdatesFolder = Path.Combine(DataFolder, "updates")`, and use it everywhere this plan names `userdata\updates`.
- [ ] Add `ImageConverter.SetTempFolder(path)`, wrapping `MagickNET.SetTempDirectory`, so `ImageMagick` stays in Services. It's called after `Bundled.LoadImageMagick()` and before anything decodes an image.
- [ ] Add `PortableTempFolder` with `TryCreate(dataFolder, processId)` returning `userdata\temp\<pid>`, retrying briefly because another process may be removing `temp` at that moment, or null if it still can't be created; `Delete(folder)`, which then removes `userdata\temp` with a non-recursive `Directory.Delete`, ignoring the failure when it isn't empty; and `RemoveStale(dataFolder, isProcessRunning)`, which deletes folders with numeric names whose process has gone, and leaves other names alone. None of them throws.
- [ ] Add the real `isProcessRunning`, in which only "no such process" (`ArgumentException` from `Process.GetProcessById`) counts as gone. Any other exception, such as access denied for an elevated copy, counts as running. Dispose the `Process`.
- [ ] In `Program.Main`, in portable mode, follow the order under Technical details for the GUI and the CLI. If `TryCreate` returns null, log it and skip `SetTempFolder`, so a read-only copy still starts. Keep the folder in a `string?` declared before the `try`, and delete it in the existing `finally`, before `Log.CloseAndFlush`, so a failure can still be logged.
- [ ] In portable mode, set `TmpDownloadFilePath` to `App.UpdatesFolder`.
- [ ] Make `Bundled` survive a folder it can't write to: give the folder choice an internal seam that tests can call with a root, and when the portable `userdata\bundled` can't be created or written, fall back to the installed location, `%LOCALAPPDATA%\Oire\Sic\bundled`, with a logged warning. Wrap `Bundled.LoadImageMagick()` in `Main` so a failure is logged and SIC! still starts; conversions then fail with Magick's own error, which the existing error paths already report.
- [ ] tests for `PortableTempFolder`: two process IDs get separate folders, an unwritable folder gives null, `Delete` removes an empty `temp` but keeps one holding another process's folder, `RemoveStale` keeps a running process's folder and removes a dead one's, a locked file is skipped without failing, and parallel `TryCreate` and `Delete` calls on one parent never lose a live folder or return null
- [ ] tests for `Bundled`'s folder choice: a writable portable root is used, an unwritable one falls back, and the build folder name follows the executable's time stamp
- [ ] validation commands pass, and the published exe, copied into a scratch folder whose `userdata` denies writing (`icacls userdata /deny "%USERNAME%:(OI)(CI)W"`; the read-only attribute alone isn't enough on a folder), converts from the command line: `Sic.exe -i <scratch>\x.png -o <scratch>\out\x.jpg` exits with 0. Remove the denial with `icacls userdata /remove:d "%USERNAME%"` before deleting the folder.

### Task 4: ⚠️ Keep picked files out of Windows' recent items

This is a wxWidgets limitation: it has no style for `FOS_DONTADDTORECENT`. wxWidgets/wxWidgets#27589 adds `wxFD_NO_ADD_TO_RECENT` and `wxDD_NO_ADD_TO_RECENT` (both 0x4000), and trypsynth/wxkit#67 carries it as a patch until a wxWidgets release has it, binding the styles as `FileDialogStyle.NoAddToRecent` and `DirDialogStyle.NoAddToRecent`. It is meant for WxKit 0.2.0-preview.6, so this task waits for that release, not for wxWidgets.

#### Files

- Modify: `src/Sic/MainWindow.cs`
- Modify: `src/Sic/AddFolderDialog.cs`
- Modify: `src/Sic/SettingsDialog.cs`
- Modify: `src/Sic/Sic.csproj`, moving to the WxKit release with trypsynth/wxkit#67

#### Steps

- [ ] An executor skips this task and reports it as waiting on WxKit, until a WxKit release includes trypsynth/wxkit#67.
- [ ] When a WxKit version offers the styles (`FileDialogStyle` and `DirDialogStyle` members wrapping `wxFD_NO_ADD_TO_RECENT` and `wxDD_NO_ADD_TO_RECENT`), update the package and set it on the `FileDialog` in `MainWindow` and the `DirDialog`s in `AddFolderDialog` and `SettingsDialog`, when `App.IsPortable`.
- [ ] If no such version exists when the rest of this plan is done, leave this task open, and the manuals' wording in Task 11 says Windows lists files opened through the Open dialog among its recent items.
- [ ] validation commands pass

### Task 5: Install a portable update in place

#### Files

- Create: `src/Sic/Services/PortableUpdateInstaller.cs`
- Create: `src/Sic/Utils/Enums/PortableUpdateResult.cs`
- Create: `tests/Sic.Tests/PortableUpdateInstallerTests.cs`
- Modify: `src/Sic/Utils/Constants/App.cs`

#### Steps

- [ ] Add `App.ExecutableName = "Sic.exe"`, and the `PortableUpdateResult` enum: `Installed`, `Refused`, `RolledBack`, `RollbackFailed`.
- [ ] Add `PortableUpdateInstaller.Apply(zipPath, appFolder, updatesFolder, expectedVersion, runStagedExe)`, `CleanUp(appFolder, updatesFolder)`, `RestoreIfMissing(appFolder)`, `IsFolderWritable(folder)` and `internal static bool VersionsMatch(string? printed, string? expected)`, following the flow under Technical details. `runStagedExe` takes the staged exe's path and returns what it printed, or null when it failed. The class shows no UI and starts no process itself.
- [ ] Give `Apply` an internal overload that also takes `Action<string, string> move`, used for the renames and the move in steps 4 and 5 and in the restore, so a test can make any one of them fail. The public `Apply` passes `File.Move`. Don't add a file-system abstraction beyond that.
- [ ] tests for success, with fixtures using the real `Sic.exe` casing and a ZIP built in the test: the new `Sic.exe` is in place, the old one is `Sic.exe.sic-old`, the ZIP and the staging folder are gone, and `userdata` is untouched
- [ ] tests for the ZIP: only the root `Sic.exe` entry is used, ignoring case, with `userdata/` and other entries ignored; a ZIP whose `Sic.exe` is only in a subfolder, a ZIP with two root entries that match ignoring case, a ZIP with none, and a corrupt ZIP each give `Refused` with the app folder unchanged
- [ ] tests for the staged exe: `runStagedExe` returning null, or a version other than `expectedVersion`, gives `Refused`; a null `expectedVersion` gives `Refused`; a `runStagedExe` that writes into the staged `userdata` leaves the real `userdata` unchanged
- [ ] tests for `VersionsMatch`: `1.2.0.39` matches `1.2.0.39\r\n`; `1.2.0` matches `1.2.0.0`; `1.2.0.39` doesn't match `1.2.0.40`; a five-part string, text that isn't a version, and null don't match
- [ ] tests for the swap, through the `move` overload: a failing rename of `Sic.exe` gives `Refused` unchanged; a failing move of the new file restores the old exe and gives `RolledBack`; a failing move followed by a failing restore gives `RollbackFailed`, after which `RestoreIfMissing` puts `Sic.exe.sic-old` back. One test also holds `staging\Sic.exe` open without delete sharing from inside `runStagedExe`, to check `RolledBack` with the real `File.Move`.
- [ ] tests for leftovers: `Apply` deletes an old `Sic.exe.sic-old` first and gives `Refused` unchanged if it can't; stale staging is wiped before extracting; the ZIP is deleted on `Refused` and `RolledBack` too; a failure deleting the ZIP after a good swap still gives `Installed`
- [ ] tests for `CleanUp`: deletes `Sic.exe.sic-old` when `Sic.exe` exists, clearing the read-only attribute; keeps it when `Sic.exe` is missing; retries a locked one and gives up without throwing; deletes `updatesFolder`; leaves a user's own `Sic.exe.old` alone
- [ ] tests for `IsFolderWritable`: a normal folder, and a missing one
- [ ] validation commands pass

### Task 6: Ask about the queue before an update starts

#### Files

- Create: `tests/Sic.Tests/UpdateExitTests.cs`
- Modify: `src/Sic/Services/UpdateService.cs`
- Modify: `src/Sic/MainWindow.cs`

#### Steps

- [ ] Move the question from `MainWindow_FormClosing` into an `internal bool ConfirmExitWithQueue()` that returns true when there's nothing to ask, keeping its strings.
- [ ] Add `public Func<bool>? ConfirmExit { get; set; }` to `UpdateService`, and subscribe to `PreparingToExitAsync`. The handler runs `ConfirmExit` on the GUI thread, posting it and awaiting the answer when NetSparkle calls from another thread, and sets `Cancel` when it returns false or throws. Put the decision in an internal static method that tests can call with a delegate.
- [ ] `MainWindow` sets `ConfirmExit = ConfirmExitWithQueue`. `SicUIFactory.Shutdown` keeps closing with `force: true`, so the question isn't asked twice, and a failed update closes nothing, so closing SIC! afterwards still asks.
- [ ] tests for the decision: true continues, false cancels, a throwing `ConfirmExit` cancels, a null `ConfirmExit` continues
- [ ] validation commands pass

### Task 7: Remove the unpacked files on uninstall

#### Files

- Modify: `installer/sic.iss`

#### Steps

- [ ] In `CurUninstallStepChanged`, at `usPostUninstall` and before the user data question, delete `{localappdata}\Oire\Sic\bundled` with `DelTree`, then remove `{localappdata}\Oire\Sic` and `{localappdata}\Oire` only if empty (`RemoveDir`). This is a cache, so it isn't asked about. Never touch other folders under `{localappdata}\Oire`.
- [ ] Compile the installer with `installer/build-installer.ps1 -NoSign -NoPortable` to check it builds, and delete the test installer from `installer/Output` afterwards.
- [ ] The install and uninstall check needs a UAC prompt, so it's in Post-completion for the owner.

### Task 8: Use the portable updater in portable mode

#### Files

- Create: `src/Sic/Services/PortableSparkleUpdater.cs`
- Create: `tests/Sic.Tests/PortableUpdateFlowTests.cs`
- Modify: `src/Sic/Services/UpdateService.cs`
- Modify: `src/Sic/ProgressDialog.cs`
- Modify: `src/Sic/Utils/Constants/App.cs`
- Modify: `src/Sic/Program.cs`

#### Steps

- [ ] Add `App.PortableAppcastUrl = "https://sic.oire.dev/appcast-portable.xml"`, and `Program.RestartAfterExit`.
- [ ] Add `PortableSparkleUpdater: SparkleUpdater`, constructed with the main window as owner, which `ProgressDialog` and the messages need. Override `GetDownloadPathForAppCastItem` to remember the item, which gives the expected version, then check `IsFolderWritable` for both `App.DataFolder` and `AppContext.BaseDirectory`, because the swap renames files in the app folder. If either isn't writable, for example `userdata` was added to an installed copy in Program Files, say so on the GUI thread, point to the portable ZIP, and return null; NetSparkle's own folder creation would otherwise fail first with a generic error.
- [ ] Give `ProgressDialog` a way to be created with no Cancel button, whose Escape and close box do nothing, because a swap can't be canceled.
- [ ] Override `RunDownloadedInstaller`, without calling base. NetSparkle may call it off the GUI thread, so create, show and finish the dialog on the GUI thread. Run `Apply` on a background thread behind that dialog, so a screen reader user hears progress. NetSparkle calls this from `async void`, so wrap the whole override: any exception shows the failure message and leaves SIC! open.
- [ ] `ProgressDialog` doesn't block the main window, so keep SIC! from closing during `Apply`: add `Program.IsApplyingUpdate`, set around `Apply`; `MainWindow_FormClosing` vetoes while it's set and `e.CanVeto`, and the main window is disabled (`IsEnabled = false`) for the same time, so Escape, Alt+F4 and File > Exit can't close it. Clear both, and call the dialog's `Finish()`, before anything else happens on any result.
- [ ] `runStagedExe` starts the staged `Sic.exe --version` with redirected output, `CreateNoWindow` and a 60-second timeout (it unpacks ImageMagick on its first run), requires exit code 0, and returns the output. On timeout it kills the process tree and calls `WaitForExit` before staging is wiped. Put it in an internal method that takes the file name and arguments, so a test can drive it with `cmd.exe /c echo 1.2.0.39`, `cmd.exe /c exit 3` and a command that outlasts a short timeout. The staging folder has an empty `userdata` beside the exe, so the run stays portable.
- [ ] On `Installed`, while SIC! is still the foreground process, call `AllowSetForegroundWindow(ASFW_ANY)` (P/Invoked from `user32`, as `GetClipboardSequenceNumber` is), so Windows lets the new copy's window take the focus. Then set `Program.RestartAfterExit` and call `await QuitApplication()`. In `Main`, keep `Application.Run`'s exit code in a local so the code leaves the `using (instance)` block before returning; after it, so the single-instance claim is released, delete the temp folder, call `Log.CloseAndFlush` (so the new copy doesn't find the log files open and roll to new ones), then start `Path.Combine(AppContext.BaseDirectory, App.ExecutableName)`. If that start fails, it can't be logged any more, so show a message saying to start SIC! again.
- [ ] On any other result, log it, and show a message through `DialogHelper.Show` on the GUI thread: for `Refused` and `RolledBack`, that the current version still works and where to download the new one; for `RollbackFailed`, that SIC! will try again when it closes, and to rename `Sic.exe.sic-old` to `Sic.exe` if `Sic.exe` is missing afterwards.
- [ ] In the GUI path only, `Main`'s `finally` calls `RestoreIfMissing` whenever `Program.IsApplyingUpdate` is clear, so a failed restore, or any other way the old process ends with only `Sic.exe.sic-old` present, is repaired on the way out. The CLI never calls it: a CLI run ending between steps 4 and 5 of a GUI's swap would put the old exe back under the new one's name.
- [ ] In `UpdateService`, pick the class, appcast URL and a `.zip` value for `TmpDownloadFileNameWithExtension` from `App.IsPortable`, sharing everything else. Both keep `SecurityMode.Strict`.
- [ ] Move the mapping from `PortableUpdateResult` to its message and action into a small internal method.
- [ ] tests for that method: each result gives the right message and action
- [ ] tests for the writability check: a writable data folder in a read-only app folder, and the reverse, both refuse before downloading
- [ ] Follow the `Program.Main` order under Technical details for `CleanUp`, wrapped so it can't stop startup.
- [ ] validation commands pass, and the publish command succeeds

### Task 9: Publish the portable appcast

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

### Task 10: Translate the new strings

#### Files

- Modify: `src/Sic/locale/messages.pot`
- Modify: `src/Sic/locale/{de,es,fr,he,ru,uk}/Sic.po`

#### Steps

- [ ] Run `dotnet build src/Sic/Sic.csproj -t:WxKitUpdateCatalogs`.
- [ ] Translate every new entry in all six languages. New entries arrive with an empty `msgstr` and no fuzzy flag.
- [ ] validation commands pass, including `TranslationCatalogTests`

### Task 11: Update the manuals and documentation

#### Files

- Modify: `src/Sic/help/{en,de,es,fr,he,ru,uk}/manual.html`
- Modify: `README.md`
- Modify: `CHANGELOG.md`
- Modify: `changelogs/1.2.0.0.md`
- Modify: `CLAUDE.md`

#### Steps

- [ ] All seven manuals: rewrite the portable mode text, which now says it runs "without leaving traces on the system". Say instead that SIC! keeps everything in its own folder, and that Windows keeps its own records, such as a list of programs that have run, which no app controls. If Task 4 is still open, add that files opened through the Open dialog appear among Windows' recent items. Any correction after the Process Monitor check goes in Post-completion.
- [ ] All seven manuals, in Software updates: a portable copy updates its own folder, and copies older than 1.2 need the new ZIP downloaded by hand once.
- [ ] All seven manuals: if a portable update is cut off and `Sic.exe` is missing, rename `Sic.exe.sic-old` back to `Sic.exe` and start it.
- [ ] `README.md`, `CHANGELOG.md` and `changelogs/1.2.0.0.md`: describe portable updates, and tell existing portable users to download the 1.2 ZIP by hand once, because older copies still point at the installer.
- [ ] `CLAUDE.md`: state the rule that portable mode must not write outside its folder or to the registry, and document `updater.json`, the second appcast, `PortableUpdateInstaller`, the `Program.Main` order, `Bundled`'s fallback, and `build-installer.ps1`'s new output.
- [ ] `CLAUDE.md`: add what the 1.2 updater freezes. Every later release must keep `Sic.exe` at the root of the portable ZIP, keep `Sic.exe --version` printing the version and exiting 0 from a folder with an empty `userdata`, and keep the appcast names and URLs.
- [ ] validation commands pass

## Technical details

### Program.Main order

Unchanged at the top: `ConfigureLogging`, then `Bundled.LoadImageMagick()`, now wrapped (Task 3).

GUI path, inside the `try`:

1. `SingleInstance.Claim`; return if another copy has it. This comes first, so a second launch can't touch files during a running update.
2. In portable mode: `PortableUpdateInstaller.CleanUp`, then temp folder setup with `SetTempFolder`, then `RemoveStale`.
3. Installed edition only: `LegacyUpdaterStateRemover.Remove`.
4. `Application.Run(StartGui)`, which loads the config and the rest as today.
5. After the `using (instance)` block, with `Application.Run`'s exit code kept in a local: if `Program.RestartAfterExit`, delete the temp folder, flush the log and start the new `Sic.exe` (Task 8).

CLI path, in portable mode, in `Main` before `RunCli`, so tests that call `RunCli` directly skip it: temp folder setup, then `RemoveStale`. The CLI never runs `CleanUp`, which deletes `userdata\updates` and could remove a download the GUI has in progress.

`finally`: delete the temp folder; in the GUI path, call `RestoreIfMissing` unless `Program.IsApplyingUpdate` is set; then `Log.CloseAndFlush`, which does nothing when the restart already flushed it.

Nothing in these steps may stop startup. Each is wrapped, and a failure is logged and skipped.

### Temporary files

A portable copy keeps Magick's temporary files in `userdata\temp\<pid>`, not in `%TEMP%`. That way a crash on a borrowed computer leaves nothing on it: the leftovers stay on the portable copy, which can still clean them up.

Each process deletes its own folder on every exit, GUI or CLI, and `userdata\temp` with it if nothing else is there. A crash skips that, so every start removes folders whose process has gone.

### Portable update flow

`PortableUpdateInstaller.Apply(zipPath, appFolder, updatesFolder, expectedVersion, runStagedExe)`:

1. Delete a leftover `Sic.exe.sic-old`, clearing its read-only attribute, and return `Refused` unchanged if it can't be deleted (an old copy, such as a CLI run, still holds it). Wipe `updatesFolder\staging`.
2. Open the ZIP and find the entries whose full name, with `\` read as `/`, is `Sic.exe` ignoring case. Exactly one must match, or return `Refused`. Every other entry is ignored, so there's no path from the archive to check: the target path is always `staging\Sic.exe`.
3. Extract it into `updatesFolder\staging\Sic.exe`, on the same volume as the app, so the moves below are renames. Flush with `FileStream.Flush(true)` and compare the length with the entry. Create an empty `staging\userdata`, call `runStagedExe`, and return `Refused` unless it returns a version equal to `expectedVersion`, compared with `Version.TryParse` so `1.2.0.39` and `1.2.0.39.0` match.
4. Rename `Sic.exe` to `Sic.exe.sic-old`. If that fails, return `Refused`; nothing has changed.
5. Move `staging\Sic.exe` to `Sic.exe`, with a short retry on sharing violations, because antivirus often touches new files. If that fails, rename `Sic.exe.sic-old` back and return `RolledBack`; if the rename back fails too, return `RollbackFailed`.
6. Delete the ZIP and the staging folder, best effort, and return `Installed`. A failure here can't undo a good update. `Sic.exe.sic-old` can't be deleted while the old process runs; the next start's `CleanUp` deletes it.

Any exception before step 4 gives `Refused`, with the app folder unchanged. Every result other than `Installed` also deletes the ZIP and staging, best effort, so NetSparkle doesn't offer the same refused download again.

Windows allows renaming a running exe but not overwriting or deleting it, which is why no helper process or script is needed. No journal is needed either, because the two file names describe every state:

- `Sic.exe` and `Sic.exe.sic-old` both present: the update finished. `CleanUp` deletes `Sic.exe.sic-old`, retrying for a few seconds because the old process may still be closing.
- Only `Sic.exe`: nothing to do.
- Only `Sic.exe.sic-old`: the one moment between steps 4 and 5, or a failed restore. SIC! can't be started this way, and can't be closed during the swap, so the old process's `RestoreIfMissing` on exit covers a failed restore, and the manual's rename covers a crash or a pulled USB drive.

`.sic-old` is distinctive so a user's own `.old` files are never touched.

### Exit order after a portable update

1. `Apply` returns `Installed`; `Program.IsApplyingUpdate` is cleared, the main window enabled again and the dialog finished.
2. `AllowSetForegroundWindow(ASFW_ANY)` is called, `Program.RestartAfterExit` is set, and `QuitApplication` calls `SicUIFactory.Shutdown`, which closes the window with `force: true`. The queue was already asked about in `PreparingToExitAsync`, before any file changed.
3. `Application.Run` returns, and the `using` block releases the single-instance claim.
4. The temp folder is deleted and the log flushed, which leaves `finally` nothing to do.
5. The new `Sic.exe` starts, takes the foreground, and claims the single instance itself. Its `Bundled` tries to remove the old build's folder, which fails while the old process still holds ImageMagick's library, and succeeds on a later start.

Starting the new version only after the old one has left `Application.Run` means two versions can't run windows together, even though `QuitApplication` swallows exceptions.

### Why portable copies have their own appcast

One `appcast.xml` with an exe and a ZIP entry was considered and rejected. Installed 1.1 copies can't be changed, and they'd treat both entries as the same update: they'd show the release notes twice and depend on the exe coming first. A second file leaves what they see exactly as it is today.

The portable enclosure is the existing ZIP rather than a bare `Sic.exe`, because the ZIP is about a third of the size (the exe is about 47 MB), and it's the file people already download by hand.

### Why updater state is a separate file

`updater.json` is written by NetSparkle's own `JSONConfiguration`, which saves it whenever it likes. Keeping it apart from `sic.json` means NetSparkle can never overwrite the user's settings. It holds no settings: only the last check time and any skipped version.

### Intended behavior changes

- Installed copies keep updater state in `updater.json`, so a version someone chose to skip is offered once more.
- The queue question for an update now comes before the installer starts, in both editions. Today an installed copy closes without asking once the installer runs.

### Limits

- Copies older than 1.2 already point at the installer appcast. They can't be fixed from here, so those users need the new ZIP by hand once.
- Windows itself records that a program ran, for example in Prefetch and UserAssist. No app can prevent that.
- Until a WxKit release carries trypsynth/wxkit#67 (Task 4), files picked in the Open dialog appear among Windows' recent items.
- The common file dialogs may keep their own history in `HKCU\...\Explorer\ComDlg32` (`OpenSavePidlMRU`, `LastVisitedPidlMRU`), which `FOS_DONTADDTORECENT` may not cover. That is Windows' record, written by the shell inside SIC!'s process; the Process Monitor check settles which keys appear, and the manuals say so.
- A portable copy doesn't remove the registry key that copies before 1.2 left on a computer, because removing it would touch the machine too.
- A read-only copy has nowhere of its own for temporary files or ImageMagick's library, so Magick uses `%TEMP%`, and the library is unpacked into `%LOCALAPPDATA%\Oire\Sic\bundled`.

## Post-completion

- Check portable traces with Process Monitor from the command line, so the results come out as CSV rather than through its interface: `Procmon /Quiet /Minimized /BackingFile trace.pml`, then `Procmon /Terminate`, then `Procmon /OpenLog trace.pml /SaveAs trace.csv`. Look for `Sic.exe` writes outside the portable folder across adding, converting, checking for updates, the update window and updating.
- In that trace, look for `%LOCALAPPDATA%\ImageMagick`. If it appears, set Magick's OpenCL cache folder inside `ImageConverter.SetTempFolder`. Look also for anything wxWidgets writes, such as `HKCU\Software\SIC!` from a `wxConfig`.
- Run a portable build and confirm the old registry key is gone and `userdata\updater.json` exists.
- Update a real 1.2 portable copy from a test appcast, on NTFS and exFAT, to confirm the new version starts.
- Kill the process during the swap, and confirm the next start recovers. Pull a USB drive during an update, and try the manual's recovery step.
- With images in the queue, answer No to the update's queue question, and confirm nothing changed. Then make an update fail, and confirm closing SIC! still asks about the queue. Repeat with an installed copy.
- Run a portable copy from a read-only folder, and confirm it starts and converts.
- Update an installed copy, to confirm the installer path still works.
- Install a build with Task 7 on a test computer or account, start SIC! once, uninstall, and confirm `%LOCALAPPDATA%\Oire\Sic` is gone and other folders under `%LOCALAPPDATA%\Oire` remain.
- After a portable update, with JAWS, then NVDA, confirm the keyboard focus lands in the new version's window.
- During a portable update, press Escape, Alt+F4 and File > Exit, and confirm SIC! stays open until the swap ends.
- With JAWS, then NVDA, check the no-Cancel progress dialog in English and Hebrew.
