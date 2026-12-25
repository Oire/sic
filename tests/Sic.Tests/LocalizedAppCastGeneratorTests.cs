using System.Diagnostics;
using AwesomeAssertions;
using NetSparkleUpdater;
using NetSparkleUpdater.AppCastHandlers;
using Oire.Sic.Services;
using Xunit;

namespace Oire.Sic.Tests;

public sealed class LocalizedAppCastGeneratorTests: IDisposable {
    private readonly string _folder = Directory.CreateTempSubdirectory("sic-appcast-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Theory]
    [InlineData("de", "- Deutsch")]
    [InlineData("DE", "- Deutsch")]
    [InlineData("de-AT", "- Deutsch")]
    [InlineData("pt-BR", "- Brasil")]
    [InlineData("pt-PT", "- English")]
    [InlineData("en-US", "- English")]
    [InlineData("pl", "- English")]
    [InlineData("fr", "- English")]
    public async Task Notes_FollowTheLanguageOrStayEnglish(string language, string expected) {
        var appCast = AppCastWith("""
            <oire:notes xml:lang="de"><![CDATA[- Deutsch]]></oire:notes>
            <oire:notes xml:lang="pt-BR">- Brasil</oire:notes>
            <oire:notes xml:lang="fr">   </oire:notes>
            <oire:notes>- No language</oire:notes>
            """);
        var generator = new LocalizedAppCastGenerator(() => language);
        var file = Path.Combine(_folder, "appcast.xml");
        await File.WriteAllTextAsync(file, appCast);

        Only(generator.DeserializeAppCast(appCast)).Description.Should().Be(expected);
        Only(await generator.DeserializeAppCastAsync(appCast)).Description.Should().Be(expected);
        Only(generator.DeserializeAppCastFromFile(file)).Description.Should().Be(expected);
        Only(await generator.DeserializeAppCastFromFileAsync(file)).Description.Should().Be(expected);
    }

    [Fact]
    public void Notes_FollowALanguageChange() {
        var language = "en-US";
        var generator = new LocalizedAppCastGenerator(() => language);
        var appCast = AppCastWith("""<oire:notes xml:lang="de">- Deutsch</oire:notes>""");
        Only(generator.DeserializeAppCast(appCast)).Description.Should().Be("- English");

        language = "de";

        Only(generator.DeserializeAppCast(appCast)).Description.Should().Be("- Deutsch");
    }

    [Fact]
    public void ProblemWithTheNotes_LeavesTheEnglishOnes() {
        var generator = new LocalizedAppCastGenerator(() => throw new InvalidOperationException("No language"));

        var item = Only(generator.DeserializeAppCast(AppCastWith("""<oire:notes xml:lang="de">- Deutsch</oire:notes>""")));

        item.Description.Should().Be("- English");
        item.Version.Should().Be("1.2.0.0");
    }

    /// <summary>
    /// The release script's notes, read by SIC!, and by NetSparkle's own reader, which 1.1 uses.
    /// </summary>
    [Fact]
    public void NotesFromTheReleaseScript_AreRead() {
        var file = Path.Combine(_folder, "appcast.xml");
        File.WriteAllText(file, AppCastWith(""));
        const string german = "1. Größe & 1 < 2 ]]> Ende\n   - Zwei\n   - my_file_name, *.png";
        WriteNotes("1.2.0.md", "- English notes\r\n");
        WriteNotes("1.2.0/de.md", german.Replace("\n", "\r\n") + "\r\n");
        WriteNotes("1.2.0/he.md", "- עברית");

        var (exitCode, output) = RunNotesScript(file);

        exitCode.Should().Be(0, output);
        File.ReadAllBytes(file)[0].Should().Be((byte)'<', "the file has no BOM");
        var plain = Only(new XMLAppCastGenerator().DeserializeAppCastFromFile(file));
        plain.Description.Should().Be("- English notes");
        foreach (var (language, notes) in new[] { ("de", german), ("he", "- עברית") }) {
            var item = Only(new LocalizedAppCastGenerator(() => language).DeserializeAppCastFromFile(file));
            item.Description.Should().Be(notes);
            item.Version.Should().Be(plain.Version);
            item.DownloadLink.Should().Be(plain.DownloadLink);
            item.DownloadSignature.Should().Be(plain.DownloadSignature).And.Be("c2ln");
        }
    }

    [Fact]
    public void ReleaseScript_PrefersTheNotesOfTheFullVersion() {
        var file = Path.Combine(_folder, "appcast.xml");
        File.WriteAllText(file, AppCastWith("").Replace("<description>- English</description>", "", StringComparison.Ordinal));
        foreach (var (name, text) in new[] { ("1.2.0", "- Release"), ("1.2.0.39", "- Build") }) {
            WriteNotes($"{name}.md", text);
            WriteNotes($"{name}/de.md", text);
            WriteNotes($"{name}/he.md", text);
        }

        var (exitCode, output) = RunNotesScript(file);

        exitCode.Should().Be(0, output);
        Only(new LocalizedAppCastGenerator(() => "en-US").DeserializeAppCastFromFile(file)).Description.Should().Be("- Build");
        Only(new LocalizedAppCastGenerator(() => "de").DeserializeAppCastFromFile(file)).Description.Should().Be("- Build");
    }

    [Fact]
    public void ReleaseScript_RefusesMissingOrEmptyNotes() {
        var file = Path.Combine(_folder, "appcast.xml");
        var original = AppCastWith("");
        File.WriteAllText(file, original);
        WriteNotes("1.2.0.md", "- English");
        WriteNotes("1.2.0/de.md", " \n");

        var (exitCode, output) = RunNotesScript(file);

        exitCode.Should().NotBe(0);
        output.Should().Contain("de.md").And.Contain("he.md");
        File.ReadAllText(file).Should().Be(original);
    }

    [Theory]
    [InlineData("- **Fett**")]
    [InlineData("- __Fett__")]
    [InlineData("- `sic.exe`")]
    [InlineData("- [#24](https://github.com/Oire/sic/issues/24)")]
    [InlineData("- Eins\n\n## Neu")]
    [InlineData("- <b>Fett</b>")]
    [InlineData("- Neu (#24)")]
    [InlineData("- Siehe https://oire.org")]
    public void ReleaseScript_RefusesMarkup(string german) {
        var file = Path.Combine(_folder, "appcast.xml");
        var original = AppCastWith("");
        File.WriteAllText(file, original);
        WriteNotes("1.2.0.md", "- English");
        WriteNotes("1.2.0/de.md", german);
        WriteNotes("1.2.0/he.md", "- עברית");

        var (exitCode, output) = RunNotesScript(file);

        exitCode.Should().NotBe(0);
        output.Should().Contain("de.md").And.NotContain("he.md");
        File.ReadAllText(file).Should().Be(original);
    }

    private static AppCastItem Only(AppCast appCast) => appCast.Items.Should().ContainSingle().Subject;

    private static string AppCastWith(string notes) => $"""
        <?xml version="1.0" encoding="utf-8"?>
        <rss version="2.0" xmlns:sparkle="http://www.andymatuschak.org/xml-namespaces/sparkle" xmlns:oire="{LocalizedAppCastGenerator.NotesNamespace}">
          <channel>
            <title>SIC!</title>
            <item>
              <title>SIC! 1.2.0.0</title>
              <description>- English</description>
              <sparkle:version>1.2.0.0</sparkle:version>
              <enclosure url="https://example.com/setup.exe" sparkle:version="1.2.0.0" length="8" sparkle:os="windows" type="application/octet-stream" sparkle:signature="c2ln" />
              {notes}
            </item>
          </channel>
        </rss>
        """;

    private void WriteNotes(string name, string text) {
        var path = Path.Combine(_folder, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    private (int ExitCode, string Output) RunNotesScript(string appCastFile) {
        var module = Path.Combine(PoCatalog.RepositoryRoot, "installer", "AppcastNotes.psm1");
        var script = Path.Combine(_folder, "run.ps1");
        File.WriteAllText(script, """
            param([string]$Module, [string]$Folder, [string]$Appcast)
            $ErrorActionPreference = "Stop"
            try {
                Import-Module $Module
                $Notes = Get-ReleaseNotes -ChangeLogPath $Folder -Version "1.2.0.39" -Languages "de", "he"
                Add-ReleaseNotes -AppcastPath $Appcast -Notes $Notes
            } catch {
                [Console]::Out.WriteLine("$_")
                exit 1
            }
            """);
        var start = new ProcessStartInfo("pwsh") { RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true };
        foreach (var argument in new[] { "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", script, module, _folder, appCastFile }) {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return (process.ExitCode, output);
    }
}
