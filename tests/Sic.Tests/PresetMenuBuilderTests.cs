using AwesomeAssertions;
using Oire.Sic.Models;
using Oire.Sic.Utils;
using Xunit;

namespace Oire.Sic.Tests;

// The menu labels come from _(), so these tests run in the static-state collection, in en-US.
// They read the submenu as PresetMenuBuilder.Items gives it, which AddTo makes a menu from.
[Collection(StaticStateCollection.Name)]
public sealed class PresetMenuBuilderTests: StaticStateTestBase {
    // Unescaped, R&D and &Drafts both take D, and Web &Avatar takes A beside &Add Preset...
    private static readonly string[] ClashingNames = ["R&D", "&Drafts", "Web &Avatar"];

    [Fact]
    public void Items_PresetsWithAmpersands_HaveNoDuplicateMnemonics() {
        var items = BuildItems([.. ClashingNames.Select(Preset)]);

        Mnemonics.Duplicates(Labels(items)).Should().BeEmpty();
    }

    [Fact]
    public void Mnemonics_TheSameNamesUnescaped_Clash() {
        // The control for the test above: without the escaping, these names do clash.
        string[] labels = [.. ClashingNames, "&Add Preset...", "&Manage Presets..."];

        Mnemonics.Duplicates(labels).Should().NotBeEmpty();
    }

    [Fact]
    public void Items_Presets_ListsEachByEscapedNameThenAddAndManage() {
        var items = BuildItems([Preset("R&D"), Preset("Blog")]);

        PresetMenuBuilder.Title.Should().Be("&Presets");
        items.Select(item => item.IsSeparator ? "-" : item.Text)
            .Should().Equal("R&&D", "Blog", "-", "&Add Preset...", "&Manage Presets...");
        items.Where(item => !item.IsSeparator).Should().OnlyContain(item => item.IsEnabled);
    }

    [Fact]
    public void Items_NoPresets_ShowsOneDisabledRow() {
        var items = BuildItems([]);

        var placeholder = items[0];
        placeholder.Text.Should().Be("No presets yet");
        placeholder.IsEnabled.Should().BeFalse();
        placeholder.OnChoose.Should().BeNull();
        items.Where(item => !item.IsSeparator && !item.IsEnabled).Should().ContainSingle();
        items.Select(item => item.IsSeparator ? "-" : item.Text)
            .Should().Equal("No presets yet", "-", "&Add Preset...", "&Manage Presets...");
        Mnemonics.Duplicates(Labels(items)).Should().BeEmpty();
    }

    [Fact]
    public void Items_TwoHundredPresets_HaveNoDuplicateMnemonics() {
        var items = BuildItems([.. Enumerable.Range(1, 200).Select(i => Preset($"Preset & {i}"))]);

        Mnemonics.Duplicates(Labels(items)).Should().BeEmpty();
        items.Should().HaveCount(203);
    }

    [Fact]
    public void Items_ChoosingItems_CallsTheMatchingCallbacks() {
        var blog = Preset("Blog");
        var banner = Preset("Banner");
        ConversionPreset? applied = null;
        var added = 0;
        var managed = 0;

        var items = PresetMenuBuilder.Items([blog, banner], preset => applied = preset, () => added++, () => managed++);

        items[1].OnChoose!();
        items[3].OnChoose!();
        items[4].OnChoose!();

        applied.Should().BeSameAs(banner);
        added.Should().Be(1);
        managed.Should().Be(1);
    }

    private static IReadOnlyList<PresetMenuItem> BuildItems(List<ConversionPreset> presets) =>
        PresetMenuBuilder.Items(presets, _ => { }, () => { }, () => { });

    private static IEnumerable<string> Labels(IReadOnlyList<PresetMenuItem> items) =>
        items.Where(item => !item.IsSeparator).Select(item => item.Text!);

    private static ConversionPreset Preset(string name) => new() { Name = name, Format = "WEBP" };
}
