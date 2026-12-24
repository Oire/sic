using AwesomeAssertions;
using NetSparkleUpdater;
using Oire.Sic.Utils;
using Xunit;

namespace Oire.Sic.Tests;

public class ReleaseNotesTests {
    [Fact]
    public void Describe_ShowsTheNotesAsTheyAre() {
        const string notes = "1. Fixes\r\n   - Convert > Fit to File Size & 1.5 < 2\r\n   - my_file_name, C:\\*.png\r\n";

        ReleaseNotes.Describe([new AppCastItem { Version = "1.2.0", Description = notes }]).Should()
            .Be("SIC! 1.2.0\n1. Fixes\n   - Convert > Fit to File Size & 1.5 < 2\n   - my_file_name, C:\\*.png");
    }

    [Fact]
    public void Describe_PutsTheNewestFirstUnderItsTitle() {
        var updates = new List<AppCastItem> {
            new() { Version = "1.9.0", Description = "- Older" },
            new() { Version = "1.10.0", Description = "- Newer" },
            new() { Version = "1.8.0", Description = "" },
        };

        ReleaseNotes.Describe(updates).Should().Be("SIC! 1.10.0\n- Newer\n\nSIC! 1.9.0\n- Older");
        ReleaseNotes.Newest(updates)!.Version.Should().Be("1.10.0");
    }

    [Fact]
    public void Describe_SaysSoWhenThereAreNone() {
        ReleaseNotes.Describe([new AppCastItem { Version = "2.0" }]).Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public void UpdateWindows_HaveNoClashingMnemonics() {
        Mnemonics.Duplicates(UpdateAvailableDialog.Labels).Should().BeEmpty();
        Mnemonics.Duplicates(DownloadProgressDialog.Labels).Should().BeEmpty();
    }

    [Theory]
    [InlineData(512, "1 KB")]
    [InlineData(1536, "2 KB")]
    [InlineData(5 * 1024 * 1024 + 300 * 1024, "5.3 MB")]
    public void FormatSize_RoundsToKilobytesOrMegabytes(long bytes, string text) {
        using var culture = new CultureScope("en-US");
        DownloadProgressDialog.FormatSize(bytes).Should().Be(text);
    }

    private sealed class CultureScope: IDisposable {
        private readonly System.Globalization.CultureInfo _previous = System.Globalization.CultureInfo.CurrentCulture;

        public CultureScope(string name) => System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo(name);

        public void Dispose() => System.Globalization.CultureInfo.CurrentCulture = _previous;
    }
}
