using System.Runtime.InteropServices;
using Serilog;
using App = Oire.Sic.Utils.Constants.App;

namespace Oire.Sic.Utils;

/// <summary>
/// The files a published SIC! carries inside it, which have to be files to be used: ImageMagick's
/// native library and the manual. Each is unpacked once for each build of SIC!, where SIC! keeps
/// its data: beside the executable when it is portable, and otherwise in the user's local
/// application data, which, unlike the roaming folder, isn't copied between computers. Builds that
/// aren't published keep the files beside the executable, and carry none.
/// </summary>
internal static class Bundled {
    private const string Prefix = "bundled/";
    private const string MagickLibrary = "Magick.Native-Q16-x64.dll";

    private static readonly Lazy<string> BuildFolder = new(() => {
        var root = App.IsPortable
            ? Path.Combine(App.DataFolder, "bundled")
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), App.ManufacturerNameShort, App.Name, "bundled");
        // The executable's time stamp tells one build from another, so a new SIC! never uses an
        // older one's files.
        var executable = Environment.ProcessPath ?? AppContext.BaseDirectory;
        var build = File.GetLastWriteTimeUtc(executable).Ticks.ToString("x", System.Globalization.CultureInfo.InvariantCulture);
        RemoveOtherBuilds(root, build);
        return Path.Combine(root, build);
    });

    /// <summary>
    /// Loads ImageMagick's native library from where it was unpacked, so ImageMagick finds it
    /// loaded. Call it before anything uses ImageMagick. Does nothing when the library is beside
    /// the executable.
    /// </summary>
    public static void LoadImageMagick() {
        if (File.Exists(Path.Combine(AppContext.BaseDirectory, MagickLibrary))) {
            return;
        }

        if (Unpack("native") is { } folder) {
            NativeLibrary.Load(Path.Combine(folder, MagickLibrary));
        }
    }

    /// <summary>
    /// The folder the files embedded under <paramref name="name"/>, such as <c>help</c>, are
    /// unpacked into, or null when SIC! carries none.
    /// </summary>
    public static string? Unpack(string name) {
        var assembly = typeof(Bundled).Assembly;
        var prefix = $"{Prefix}{name}/";
        // The build names a file in a folder with the folder's separator, which on Windows is \.
        var resources = assembly.GetManifestResourceNames().Where(resource => resource.Replace('\\', '/').StartsWith(prefix, StringComparison.Ordinal)).ToArray();
        if (resources.Length == 0) {
            return null;
        }

        var folder = Path.GetFullPath(Path.Combine(BuildFolder.Value, name));
        foreach (var resource in resources) {
            var target = Path.GetFullPath(Path.Combine(folder, resource.Replace('\\', '/')[prefix.Length..]));
            if (!target.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) {
                continue;
            }

            using var stream = assembly.GetManifestResourceStream(resource)!;
            if (File.Exists(target) && new FileInfo(target).Length == stream.Length) {
                continue;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            // Written beside it first and then moved, so a copy of SIC! starting at the same time
            // never sees half a file.
            var temporary = $"{target}.{Guid.NewGuid():N}.tmp";
            using (var file = File.Create(temporary)) {
                stream.CopyTo(file);
            }

            try {
                File.Move(temporary, target, overwrite: true);
            } catch (IOException) when (File.Exists(target)) {
                // Another copy of SIC! unpacked it and has it open.
                File.Delete(temporary);
            }
        }

        Log.Debug("Bundled: {Name} is in {Folder}", name, folder);
        return folder;
    }

    // Older builds' files, unless a copy of one is still running and has them open.
    private static void RemoveOtherBuilds(string root, string build) {
        if (!Directory.Exists(root)) {
            return;
        }

        foreach (var other in Directory.EnumerateDirectories(root)) {
            if (Path.GetFileName(other) == build) {
                continue;
            }

            try {
                Directory.Delete(other, recursive: true);
            } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
                Log.Debug("Bundled: {Folder} is still in use", other);
            }
        }
    }
}
