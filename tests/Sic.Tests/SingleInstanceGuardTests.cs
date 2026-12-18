using AwesomeAssertions;
using Oire.Sic.Utils;
using Xunit;

namespace Oire.Sic.Tests;

/// <summary>
/// <see cref="SingleInstanceGuard"/>'s key and name for a data folder, with folders unique to each
/// test. The folders are never created: the guard only uses their paths. Keeping to one copy, and
/// handing a second launch over to the first, is WxKit's <c>SingleInstance</c>, which WxKit's own
/// tests cover with real second processes.
/// </summary>
public sealed class SingleInstanceGuardTests {
    private static string NewFolder() =>
        Path.Combine(Path.GetTempPath(), "SicGuardTests", Guid.NewGuid().ToString("N"));

    [Fact]
    public void GetInstanceKey_IsStableAndSixteenHexDigits() {
        var folder = NewFolder();

        var key = SingleInstanceGuard.GetInstanceKey(folder);

        key.Should().HaveLength(16);
        key.Should().MatchRegex("^[0-9A-F]{16}$");
        SingleInstanceGuard.GetInstanceKey(folder).Should().Be(key);
    }

    [Fact]
    public void GetInstanceKey_IgnoresCaseAndTrailingBackslash() {
        var folder = NewFolder();

        var key = SingleInstanceGuard.GetInstanceKey(folder);

        SingleInstanceGuard.GetInstanceKey(folder.ToUpperInvariant()).Should().Be(key);
        SingleInstanceGuard.GetInstanceKey(folder.ToLowerInvariant() + @"\").Should().Be(key);
    }

    [Fact]
    public void GetInstanceKey_DifferentFolders_Differ() {
        SingleInstanceGuard.GetInstanceKey(NewFolder())
            .Should().NotBe(SingleInstanceGuard.GetInstanceKey(NewFolder()));
    }

    /// <summary>
    /// The name WxKit's <c>SingleInstance.Claim</c> takes, which allows only letters, digits,
    /// periods, hyphens and underscores, and which two launches with the same folder share.
    /// </summary>
    [Fact]
    public void GetName_IsTheSameForTheSameFolderAndValidForSingleInstance() {
        var folder = NewFolder();

        var name = SingleInstanceGuard.GetName(folder);

        name.Should().MatchRegex(@"^Oire\.Sic\.[0-9A-F]{16}$");
        SingleInstanceGuard.GetName(folder.ToUpperInvariant() + @"\").Should().Be(name);
        SingleInstanceGuard.GetName(NewFolder()).Should().NotBe(name);
    }
}
