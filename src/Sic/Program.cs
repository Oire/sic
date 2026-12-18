using System.CommandLine;
using Oire.Sic.Models;
using Oire.Sic.Services;
using Oire.Sic.Utils;
using Oire.Sic.Utils.Enums;
using WxKit;
using static Oire.Sic.Utils.Localization;
using ImageConverter = Oire.Sic.Services.ImageConverter;
using Serilog;
using Serilog.Formatting.Compact;
using App = Oire.Sic.Utils.Constants.App;
using ExitCode = Oire.Sic.Utils.Constants.ExitCode;
using LogConstants = Oire.Sic.Utils.Constants.Logging;
using LogLevel = Serilog.Events.LogEventLevel;

namespace Oire.Sic;

internal static class Program {
    [STAThread]
    static int Main(string[] args) {
        ConfigureLogging();
        Bundled.LoadImageMagick();

        AppDomain.CurrentDomain.UnhandledException += (_, e) => {
            if (e.ExceptionObject is Exception ex) {
                Log.Fatal(ex, "Unhandled exception on background thread");
            }
        };

        TaskScheduler.UnobservedTaskException += (_, e) => {
            Log.Error(e.Exception, "Unobserved task exception");
            e.SetObserved();
        };

        // For UI-thread exceptions, log and keep the app alive with a non-fatal dialog rather
        // than killing the process. Handling them keeps Application.Run from rethrowing.
        WxKit.Application.UnhandledException += (sender, e) => {
            Log.Error(e.Exception, "Unhandled UI thread exception");
            e.Handled = true;
            DialogHelper.Show(
                _("An unexpected error occurred:\n{0}\n\nThe application will continue running.", e.Exception.Message),
                _("Error"),
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        };

        try {
            if (args.Length > 0) {
                return RunCli(args);
            }

            // One GUI per data folder: a second launch hands over to the running window, which
            // comes forward, and exits before it reads or writes the config.
            SingleInstance? instance;
            try {
                instance = SingleInstance.Claim(SingleInstanceGuard.GetName(App.DataFolder), []);
            } catch (IOException ex) {
                // Another copy is running but didn't answer, so say why nothing opens rather than
                // exit in silence.
                Log.Warning(ex, "App Startup: Another instance is running but did not answer");
                return WxKit.Application.Run(() => {
                    DialogHelper.Show(
                        _("SIC! is already running. Press Alt+Tab to switch to it."),
                        "SIC!",
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                    WxKit.Application.Post(WxKit.Application.Exit);
                });
            }

            if (instance is null) {
                return ExitCode.Success;
            }

            using (instance) {
                return WxKit.Application.Run(() => StartGui(instance));
            }
        } catch (Exception ex) {
            Log.Fatal("App Startup: Unable to initialize application: {0}", ex.Message);

            if (args.Length > 0) {
                Console.Error.WriteLine(_("Fatal error: {0}", ex.Message));
            }

            return ExitCode.Error;
        } finally {
            Log.CloseAndFlush();
        }
    }

    /// <summary>
    /// Loads the config, sets the language, and shows the main window, which comes forward when
    /// SIC! is launched again. Runs on the GUI thread, so the config's own messages can show.
    /// </summary>
    private static void StartGui(SingleInstance instance) {
        try {
            Config.Load();
            Localization.SetLanguage(Config.General.Language);
            EnsureOutputFolderExists(showGui: true);
#if DEBUG
            Log.Debug("App Startup: Config loaded");
#endif

            var window = new MainWindow();
            window.Show();
            instance.MessageReceived += (_, _) => window.BringToFront();
        } catch (Exception ex) {
            Log.Fatal("App Startup: Unable to initialize application: {0}", ex.Message);
            DialogHelper.Show(_("Unable to start the program up. Please contact the developer."), _("Error"), MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
            WxKit.Application.Post(WxKit.Application.Exit);
        }
    }

    private static void EnsureOutputFolderExists(bool showGui) {
        var outputFolder = Config.General.OutputFolder;

        if (string.IsNullOrWhiteSpace(outputFolder)) {
            return;
        }

        // Default folder: always create silently
        if (App.IsDefaultOutputFolder(outputFolder)) {
            try {
                Directory.CreateDirectory(outputFolder);
            } catch (Exception ex) {
                Log.Warning("Failed to create default output folder {Folder}: {Error}", outputFolder, ex.Message);
            }

            return;
        }

        // Custom folder exists — nothing to do
        if (Directory.Exists(outputFolder)) {
            return;
        }

        // Custom folder is gone: the GUI warns and resets it for good. The CLI only uses the
        // default for this run, because it runs beside the GUI without the single-instance guard,
        // and a drive that is merely unplugged shouldn't cost the custom folder.
        Log.Warning("Custom output folder no longer exists: {Folder}", outputFolder);

        if (showGui) {
            DialogHelper.Show(
                _("The output folder \"{0}\" no longer exists. The default folder will be used.", outputFolder),
                _("Output Folder Not Found"),
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            Config.General.OutputFolder = App.DefaultOutputFolder;
            Config.Save();
        } else {
            Console.Error.WriteLine(
                _("Warning! The output folder \"{0}\" no longer exists. Using default folder.", outputFolder));
            Config.General.OutputFolder = App.DefaultOutputFolder;
        }

        try {
            Directory.CreateDirectory(App.DefaultOutputFolder);
        } catch (Exception ex) {
            Log.Warning("Failed to create default output folder {Folder}: {Error}", App.DefaultOutputFolder, ex.Message);
        }
    }

    internal static int RunCli(string[] args) {
        Config.Load(isGui: false);
        Localization.SetLanguage(Config.General.Language);
        EnsureOutputFolderExists(showGui: false);

        var inputOption = new Option<string>("--input", "-i") { Required = true, Description = _("Path to the source image file or a URL") };
        var outputOption = new Option<string?>("--output", "-o") { Description = _("Path for the converted image (format inferred from extension)") };
        var formatOption = new Option<string?>("--format", "-f") { Description = _("Target format (e.g. jpg, png, webp). Used when --output is omitted.") };
        var resizeOption = new Option<string?>("--resize", "-r") { Description = _("Resize dimensions as WxH, Wx, or xH (e.g. 128x128, 128x, x128)") };
        var cropOption = new Option<bool>("--crop", "-c") { Description = _("Use crop mode (scale to cover, then center-crop to exact dimensions)") };
        var presetOption = new Option<string?>("--preset", "-p") { Description = _("Name of a saved preset to convert with. --output, --format, --resize and --crop override the matching part of it.") };

        var rootCommand = new RootCommand(_("SIC! — Simple Image Converter")) {
            inputOption,
            outputOption,
            formatOption,
            resizeOption,
            cropOption,
            presetOption,
        };

        rootCommand.SetAction((Func<ParseResult, int>)(parseResult => {
            var input = parseResult.GetValue(inputOption)!;
            var output = parseResult.GetValue(outputOption);
            var format = parseResult.GetValue(formatOption);
            var resize = parseResult.GetValue(resizeOption);
            var crop = parseResult.GetValue(cropOption);
            var presetName = parseResult.GetValue(presetOption);

            var isUrl = Uri.TryCreate(input, UriKind.Absolute, out var inputUri)
                && (inputUri.Scheme == Uri.UriSchemeHttp || inputUri.Scheme == Uri.UriSchemeHttps);

            if (!isUrl && !File.Exists(input)) {
                Log.Error("CLI: Input file not found: {Input}", input);
                Console.Error.WriteLine(_("File not found: {0}", input));
                return ExitCode.Error;
            }

            // Looked up before anything else needs it, so a mistyped name fails even when --output
            // or --format would have made the preset unnecessary.
            ConversionPreset? preset = null;
            if (presetName is not null) {
                preset = PresetResolver.Find(Config.Presets, presetName);
                if (preset is null) {
                    Log.Error("CLI: Unknown preset: {Preset}", presetName);
                    Console.Error.WriteLine(_("Unknown preset: {0}", presetName));
                    if (Config.Presets.Count == 0) {
                        Console.Error.WriteLine(_("There are no saved presets."));
                    } else {
                        // One name per line, because a name may itself contain a comma.
                        Console.Error.WriteLine(_("Available presets:"));
                        foreach (var available in Config.Presets) {
                            Console.Error.WriteLine("  " + available.Name);
                        }
                    }
                    return ExitCode.Error;
                }
            }

            string requestedFormat;
            if (!string.IsNullOrWhiteSpace(output)) {
                requestedFormat = Path.GetExtension(output).TrimStart('.').ToUpperInvariant();
                if (string.IsNullOrWhiteSpace(requestedFormat)) {
                    Log.Error("CLI: Output path has no file extension: {Output}", output);
                    Console.Error.WriteLine(_("Output path must have a file extension (e.g. .jpg, .png)"));
                    return ExitCode.Error;
                }
            } else if (!string.IsNullOrWhiteSpace(format)) {
                requestedFormat = format.TrimStart('.').ToUpperInvariant();
            } else if (preset is not null) {
                requestedFormat = preset.Format;
            } else {
                Log.Error("CLI: None of --output, --format or --preset specified");
                Console.Error.WriteLine(_("Either --output, --format or --preset must be specified."));
                return ExitCode.Error;
            }

            if (ImageConverter.NormalizeTargetFormat(requestedFormat) is not { } targetFormat) {
                Log.Error("CLI: Unsupported format: {Format}", requestedFormat);
                Console.Error.WriteLine(_("Unsupported format: {0}", requestedFormat));
                Console.Error.WriteLine(_("Supported formats: {0}", string.Join(", ", ImageConverter.GetSupportedFormats())));
                return ExitCode.Error;
            }

            // Only now, so -o is never overwritten and a bad --format never creates the folder.
            if (string.IsNullOrWhiteSpace(output)) {
                // A link is named exactly as LoadFromUrl names it: unescaped, cleaned of characters
                // a file name can't hold, never an empty ".jpg".
                var baseName = isUrl
                    ? Path.GetFileNameWithoutExtension(UrlHelper.GetDownloadFileName(inputUri!))
                    : Path.GetFileNameWithoutExtension(input);
                if (string.IsNullOrWhiteSpace(baseName)) {
                    baseName = UrlHelper.DefaultDownloadName;
                }
                var ext = ImageConverter.GetFileExtension(targetFormat);
                var outputFolder = Config.General.OutputFolder;
                if (string.IsNullOrWhiteSpace(outputFolder)) {
                    outputFolder = App.DefaultOutputFolder;
                }
                Directory.CreateDirectory(outputFolder);
                output = Path.Combine(outputFolder, baseName + ext);
            }

            int? width = null, height = null;

            if (!string.IsNullOrWhiteSpace(resize)) {
                if (!ResizeValidator.TryParseSpec(resize, out var widthText, out var heightText)) {
                    Log.Error("CLI: Invalid resize format: {Resize}", resize);
                    Console.Error.WriteLine(_("Invalid resize format: {0}. Use WxH, Wx, xH, or W (e.g. 128x128, 128x, x128, 128)", resize));
                    return ExitCode.Error;
                }

                switch (ResizeValidator.Validate(widthText, heightText, ResizeMode.KeepProportions, out width, out height)) {
                    case ResizeError.None:
                        break;
                    case ResizeError.InvalidWidth:
                        Log.Error("CLI: Invalid width value: {Width}", widthText);
                        Console.Error.WriteLine(_("Invalid width value: {0}", widthText));
                        return ExitCode.Error;
                    case ResizeError.InvalidHeight:
                        Log.Error("CLI: Invalid height value: {Height}", heightText);
                        Console.Error.WriteLine(_("Invalid height value: {0}", heightText));
                        return ExitCode.Error;
                    default:
                        Log.Error("CLI: Invalid resize format (no dimensions): {Resize}", resize);
                        Console.Error.WriteLine(_("Invalid resize format: {0}. At least one dimension is required.", resize));
                        return ExitCode.Error;
                }
            }

            // --resize replaces the preset's sizes and mode; --crop alone only changes the mode.
            ResizeMode resizeMode;
            (width, height, resizeMode) = PresetResolver.ResolveResize(preset, width, height, crop);

            // On the --crop flag, after the merge, so a preset with no sizes can't trigger it.
            if (crop && (!width.HasValue || !height.HasValue)) {
                Log.Error("CLI: Crop mode requires both width and height, got {Resize}", resize);
                Console.Error.WriteLine(_("Crop mode requires both width and height (e.g. --resize 128x128 --crop)"));
                return ExitCode.Error;
            }

            try {
                var item = isUrl
                    ? ImageConverter.LoadFromUrl(input).GetAwaiter().GetResult()
                    : ImageConverter.LoadFromFile(input);

                if (ImageConverter.ShouldSkipConversion(item, targetFormat, width, height)) {
                    Log.Information("CLI: Skipped {Input}: already in {Format} format", input, targetFormat);
                    Console.WriteLine(_("Skipped: {0} is already in {1} format.", input, targetFormat));
                    return ExitCode.Success;
                }

                // A bare file name, such as photo.webp, has no folder, and goes in the current one.
                var dir = Path.GetDirectoryName(output!);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) {
                    Directory.CreateDirectory(dir);
                }

                ImageConverter.Convert(item, targetFormat, output!, width, height, resizeMode);
                Console.WriteLine(_("Converted: {0}", output));
                return ExitCode.Success;
            } catch (Exception ex) {
                Log.Error("CLI: Conversion failed for {Input}: {Error}", input, ex.Message);
                Console.Error.WriteLine(_("Conversion failed: {0}", ex.Message));
                return ExitCode.Error;
            }
        }));

        return rootCommand.Parse(args).Invoke();
    }

    private static void ConfigureLogging() {
#if DEBUG
        Log.Logger = new LoggerConfiguration()
            .MinimumLevel.Debug()
            .WriteTo.File(
                LogConstants.GenericFile,
                rollOnFileSizeLimit: true
            )
            .WriteTo.File(
                LogConstants.GenericFileShort,
                rollOnFileSizeLimit: true,
                outputTemplate: LogConstants.OutputTemplateShort
            )
            .WriteTo.File(
                LogConstants.ErrorsFile,
                rollOnFileSizeLimit: true,
                restrictedToMinimumLevel: LogLevel.Warning
            )
            .WriteTo.File(
                LogConstants.ErrorsFileShort,
                rollOnFileSizeLimit: true,
                restrictedToMinimumLevel: LogLevel.Warning,
                outputTemplate: LogConstants.OutputTemplateShort
            )
            .WriteTo.File(
                new CompactJsonFormatter(),
                LogConstants.TelemetryFile,
                rollOnFileSizeLimit: true,
                restrictedToMinimumLevel: LogLevel.Information
            )
            .CreateLogger();
#else
        Log.Logger = new LoggerConfiguration()
            .MinimumLevel.Information()
            .WriteTo.File(
                LogConstants.GenericFile,
                rollOnFileSizeLimit: true
            )
            .WriteTo.File(
                LogConstants.GenericFileShort,
                rollOnFileSizeLimit: true,
                outputTemplate: LogConstants.OutputTemplateShort
            )
            .WriteTo.File(
                LogConstants.ErrorsFile,
                rollOnFileSizeLimit: true,
                restrictedToMinimumLevel: LogLevel.Warning
            )
            .WriteTo.File(
                LogConstants.ErrorsFileShort,
                rollOnFileSizeLimit: true,
                restrictedToMinimumLevel: LogLevel.Warning,
                outputTemplate: LogConstants.OutputTemplateShort
            )
            .CreateLogger();
#endif
    }
}
