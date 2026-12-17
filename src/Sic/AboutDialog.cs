using System.Globalization;
using System.Reflection;
using Microsoft.Win32;
using Oire.Sic.Utils;
using Oire.Sic.Utils.Constants;
using Serilog;
using WxKit;
using static Oire.Sic.Utils.Localization;

namespace Oire.Sic;

/// <summary>The version, the copyright, a link to the repository, and the details to copy into a bug report.</summary>
internal sealed class AboutDialog: Dialog {
    private readonly StaticText _copyInfoStatusLabel;
    private readonly Timer _copyInfoStatusTimer = new();

    /// <summary>The version GitVersion gives the build, as WinForms' ProductVersion read it.</summary>
    public static string ProductVersion =>
        typeof(AboutDialog).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
        ?? typeof(AboutDialog).Assembly.GetName().Version?.ToString()
        ?? "";

    public AboutDialog(Window parent) : base(parent, _("About SIC!")) {
        TextDirection.Apply(this);

        var appNameLabel = new StaticText(this, "SIC! — Simple Image Converter");
        using (var font = new Font(14, FontFamily.Default, FontStyle.Normal, FontWeight.Bold)) {
            appNameLabel.Font = font;
        }

        var versionLabel = new StaticText(this, _("Version {0}", ProductVersion));
        var copyrightLabel = new StaticText(this, _("© {0} Oire Software", DateTime.Now.Year));
        var repoLink = new HyperlinkCtrl(this, _("GitHub Repository"), App.RepoUrl);
        var copyInfoButton = new Button(this, _("&Copy Info"));
        _copyInfoStatusLabel = new StaticText(this, string.Empty);
        var okButton = new Button(this, _("&OK"), StandardId.Ok);
        okButton.SetDefault();
        EscapeId = StandardId.Ok;

        var layout = new BoxSizer(Orientation.Vertical);
        layout.Add(appNameLabel, SizerFlags.Default.Border(Direction.Bottom, 8));
        layout.Add(versionLabel, SizerFlags.Default.Border(Direction.Bottom, 4));
        layout.Add(copyrightLabel, SizerFlags.Default.Border(Direction.Bottom, 8));
        layout.Add(repoLink, SizerFlags.Default.Border(Direction.Bottom, 8));
        layout.Add(copyInfoButton);
        layout.Add(_copyInfoStatusLabel, SizerFlags.Default.Expand().Border(Direction.Top | Direction.Bottom, 8));
        layout.Add(okButton);
        var border = new BoxSizer(Orientation.Vertical);
        border.Add(layout, new SizerFlags(1).Expand().Border(Direction.All, 16));
        Sizer = border;
        MinClientSize = new Size(380, -1);
        Fit();
        CenterOnParent();

        copyInfoButton.Click += CopyInfoButton_Click;
        _copyInfoStatusTimer.Tick += (_, _) => _copyInfoStatusLabel.Label = "";
        Closing += (_, e) => {
            _copyInfoStatusTimer.Dispose();
            e.Skip();
        };
        okButton.SetFocus();
    }

    private void CopyInfoButton_Click(object? sender, CommandEventArgs e) {
        var info = string.Join(Environment.NewLine,
            "SIC! — Simple Image Converter",
            $"Version: {ProductVersion}",
            $"OS: {GetFriendlyOsVersion()}",
            $".NET: {Environment.Version}",
            $"OS locale: {CultureInfo.InstalledUICulture.DisplayName}",
            $"App locale: {Localization.GetCurrentCulture().EnglishName}"
        );
        WxKit.Clipboard.SetText(info);
        _copyInfoStatusLabel.Label = _("Copied!");
        _copyInfoStatusTimer.Start(TimeSpan.FromSeconds(3), oneShot: true);
    }

    private static string GetFriendlyOsVersion() {
        if (!OperatingSystem.IsWindows()) {
            return Environment.OSVersion.ToString();
        }

        try {
            using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
            if (key != null) {
                var productName = key.GetValue("ProductName") as string;
                var displayVersion = key.GetValue("DisplayVersion") as string;
                var buildNumber = key.GetValue("CurrentBuildNumber") as string;
                if (productName != null) {
                    // Registry ProductName is stuck at "Windows 10" on many Windows 11 machines.
                    // Windows 11 starts at build 22000.
                    if (int.TryParse(buildNumber, out var build) && build >= 22000) {
                        productName = productName.Replace("Windows 10", "Windows 11");
                    }
                    var parts = productName;
                    if (displayVersion != null) {
                        parts += $" {displayVersion}";
                    }
                    if (buildNumber != null) {
                        parts += $" (Build {buildNumber})";
                    }
                    return parts;
                }
            }
        } catch (Exception ex) {
            Log.Warning("Failed to read OS version from registry: {Error}", ex.Message);
        }
        return Environment.OSVersion.ToString();
    }
}
