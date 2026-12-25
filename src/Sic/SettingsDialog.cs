using System.Globalization;
using Oire.Sic.Models;
using Oire.Sic.Utils;
using Oire.Sic.Utils.Enums;
using Serilog;
using WxKit;
using static Oire.Sic.Utils.Localization;
using App = Oire.Sic.Utils.Constants.App;
using ImageConverter = Oire.Sic.Services.ImageConverter;

namespace Oire.Sic;

/// <summary>
/// Settings, a page each in a notebook: General, with the language and updates, and Images, with
/// where converted images go, clipboard detection, and which formats the main window lists.
/// Ctrl+Tab and Ctrl+Shift+Tab switch pages, and focus lands on the page's first field.
/// </summary>
internal sealed class SettingsDialog: Dialog {
    private readonly List<string> _languageCodes = [];
    private readonly List<CheckBox> _formatCheckBoxes = [];
    private readonly Notebook _tabControl;
    private readonly Choice _languageComboBox;
    private readonly CheckBox _confirmExitCheckBox;
    private readonly CheckBox _checkUpdatesOnStartupCheckBox;
    private readonly Choice _updateIntervalComboBox;
    private readonly TextCtrl _outputFolderTextBox;
    private readonly Button _clearOutputFolderButton;
    private readonly CheckBox _saveToSourceFolderCheckBox;
    private readonly CheckBox _detectClipboardCheckBox;

    // In the order of UpdateCheckInterval's declaration, most frequent first, "Never" last.
    private static readonly UpdateCheckInterval[] UpdateIntervals = [
        UpdateCheckInterval.Daily, UpdateCheckInterval.EveryThreeDays, UpdateCheckInterval.Weekly,
        UpdateCheckInterval.Monthly, UpdateCheckInterval.Never,
    ];

    /// <summary>Set when the background update-frequency preference changed; MainWindow starts,
    /// stops, or re-times the background update loop to match without waiting for a restart. The
    /// "on startup" preference has no live effect — it's read only at the next launch.</summary>
    public bool UpdatePeriodicCheckChanged { get; private set; }

    public SettingsDialog(Window parent) : base(parent, _("Settings")) {
        TextDirection.Apply(this);
        _tabControl = new Notebook(this);

        // General: a label just before each field, so a screen reader names the field after it.
        var generalTab = new Panel(_tabControl);
        var languageLabel = new StaticText(generalTab, _("&Language:"));
        _languageComboBox = new Choice(generalTab);
        _confirmExitCheckBox = new CheckBox(generalTab, _("Confirm on exit with non-empty &queue"));
        _checkUpdatesOnStartupCheckBox = new CheckBox(generalTab, _("Check for &updates on startup"));
        var updateIntervalLabel = new StaticText(generalTab, _("Check for updates in the back&ground:"));
        _updateIntervalComboBox = new Choice(generalTab, [_("Once a day"), _("Every 3 days"), _("Once a week"), _("Once a month"), _("Never")]);
        var general = new GridBagSizer(new Size(8, 8));
        general.Add(languageLabel, new GridPosition(0, 0), flags: SizerFlags.Default.CenterVertical());
        general.Add(_languageComboBox, new GridPosition(0, 1), flags: SizerFlags.Default.Expand());
        general.Add(_confirmExitCheckBox, new GridPosition(1, 0), new GridSpan(1, 2));
        general.Add(_checkUpdatesOnStartupCheckBox, new GridPosition(2, 0), new GridSpan(1, 2));
        general.Add(updateIntervalLabel, new GridPosition(3, 0), flags: SizerFlags.Default.CenterVertical());
        general.Add(_updateIntervalComboBox, new GridPosition(3, 1), flags: SizerFlags.Default.Expand());
        general.AddGrowableColumn(1);
        generalTab.Sizer = Bordered(general);
        _tabControl.AddPage(generalTab, _("General"));

        // Images: the output folder, which only Browse and Reset change, then the check boxes.
        var imagesTab = new Panel(_tabControl);
        var outputFolderLabel = new StaticText(imagesTab, _("Output &Folder:"));
        _outputFolderTextBox = new TextCtrl(imagesTab, style: TextCtrlStyle.ReadOnly);
        var browseButton = new Button(imagesTab, _("&Browse..."));
        _clearOutputFolderButton = new Button(imagesTab, _("&Reset"));
        _saveToSourceFolderCheckBox = new CheckBox(imagesTab, _("&Save converted images in the same folder as the original"));
        _detectClipboardCheckBox = new CheckBox(imagesTab, _("&Detect images in clipboard"));
        // One real check box per format, rather than a checklist, whose toggles screen readers
        // don't reliably announce. The group's caption names the group for them.
        var formatsGroup = new StaticBoxSizer(Orientation.Vertical, imagesTab, _("&Target formats to show in the list"));
        var images = new GridBagSizer(new Size(8, 8));
        images.Add(outputFolderLabel, new GridPosition(0, 0), flags: SizerFlags.Default.CenterVertical());
        images.Add(_outputFolderTextBox, new GridPosition(0, 1), flags: SizerFlags.Default.Expand().CenterVertical());
        images.Add(browseButton, new GridPosition(0, 2));
        images.Add(_clearOutputFolderButton, new GridPosition(0, 3));
        images.Add(_saveToSourceFolderCheckBox, new GridPosition(1, 0), new GridSpan(1, 4));
        images.Add(_detectClipboardCheckBox, new GridPosition(2, 0), new GridSpan(1, 4));
        images.Add(formatsGroup, new GridPosition(3, 0), new GridSpan(1, 4), SizerFlags.Default.Expand());
        images.AddGrowableColumn(1);
        images.AddGrowableRow(3);
        imagesTab.Sizer = Bordered(images);
        _tabControl.AddPage(imagesTab, _("Images"));
        PopulateFormats(formatsGroup);

        var okButton = new Button(this, _("&OK"), StandardId.Ok);
        var cancelButton = new Button(this, _("&Cancel"), StandardId.Cancel);
        okButton.SetDefault();
        var buttons = new StdDialogButtonSizer();
        buttons.AddButton(okButton);
        buttons.AddButton(cancelButton);
        buttons.Realize();
        var layout = new BoxSizer(Orientation.Vertical);
        layout.Add(_tabControl, new SizerFlags(1).Expand().Border(Direction.All, 12));
        layout.Add(buttons, SizerFlags.Default.Expand().Border(Direction.Left | Direction.Right | Direction.Bottom, 12));
        Sizer = layout;

        LoadSettings();
        browseButton.Click += BrowseButton_Click;
        _clearOutputFolderButton.Click += (_, _) => _outputFolderTextBox.Value = App.DefaultOutputFolder;
        okButton.Click += OkButton_Click;
        _outputFolderTextBox.TextChanged += (_, _) => UpdateClearButtonState();
        UpdateClearButtonState();

        Fit();
        MinSize = new Size(Math.Max(Size.Width, 470), Size.Height);
        CenterOnParent();

        // Land on the first field of the first tab when the dialog opens.
        _languageComboBox.SetFocus();
    }

    /// <summary>A page's contents, with a border around them.</summary>
    private static BoxSizer Bordered(Sizer contents) {
        var border = new BoxSizer(Orientation.Vertical);
        border.Add(contents, new SizerFlags(1).Expand().Border(Direction.All, 8));
        return border;
    }

    private void LoadSettings() {
        _outputFolderTextBox.Value = Config.General.OutputFolder;
        _saveToSourceFolderCheckBox.IsChecked = Config.General.SaveToSourceFolder;
        _confirmExitCheckBox.IsChecked = Config.General.ConfirmExitWithQueue;
        _checkUpdatesOnStartupCheckBox.IsChecked = Config.General.CheckForUpdatesOnStartup;
        _detectClipboardCheckBox.IsChecked = Config.General.DetectClipboardData;
        var interval = Array.IndexOf(UpdateIntervals, Config.General.UpdateCheckInterval);
        _updateIntervalComboBox.SelectedIndex = interval >= 0 ? interval : 0;

        // "System" always first — uses the OS language
        AddLanguage(_("System"), App.SystemLanguageName);

        // English always available (it's the source language)
        var english = new CultureInfo("en-US");
        AddLanguage(english.TextInfo.ToTitleCase(english.NativeName), "en-US");

        // Then each language SIC! is translated into, named in itself, from its embedded catalogs.
        var translated = new SortedDictionary<string, string>(StringComparer.CurrentCulture);
        foreach (var code in Localization.AvailableLanguages) {
            try {
                var culture = new CultureInfo(code);
                translated[culture.TextInfo.ToTitleCase(culture.NativeName)] = code;
            } catch (CultureNotFoundException) {
                Log.Debug("Settings: Skipping a catalog with an invalid culture name: {Code}", code);
            }
        }

        foreach (var (displayName, code) in translated) {
            AddLanguage(displayName, code);
        }

        var index = _languageCodes.IndexOf(Config.General.Language);
        _languageComboBox.SelectedIndex = index >= 0 ? index : 0;
    }

    private void AddLanguage(string displayName, string code) {
        _languageComboBox.Append(displayName);
        _languageCodes.Add(code);
    }

    /// <summary>
    /// Adds one check box per supported target format, ticking the ones currently shown in the
    /// main window's dropdown (issue #47). An empty <see cref="GeneralSettings.EnabledFormats"/>
    /// means "all formats", so on first use every box starts checked.
    /// </summary>
    private void PopulateFormats(StaticBoxSizer group) {
        var enabled = new HashSet<string>(Config.General.GetEnabledFormatKeys(), StringComparer.OrdinalIgnoreCase);
        foreach (var format in ImageConverter.GetSupportedFormats()) {
            var checkBox = new CheckBox(group.StaticBox!, format) {
                IsChecked = enabled.Count == 0 || enabled.Contains(format),
            };
            _formatCheckBoxes.Add(checkBox);
            group.Add(checkBox, SizerFlags.Default.Border(Direction.Top | Direction.Bottom, 2));
        }
    }

    /// <summary>The format keys the user has ticked, in their canonical display order.</summary>
    private List<string> SelectedFormats() =>
        _formatCheckBoxes.Where(cb => cb.IsChecked).Select(cb => cb.LabelText).ToList();

    private void BrowseButton_Click(object? sender, CommandEventArgs e) {
        using var dialog = new DirDialog(this, _("Select output folder for converted images"), _outputFolderTextBox.Value, DirDialogStyle.DirectoryMustExist);

        if (dialog.ShowModal() == StandardId.Ok) {
            _outputFolderTextBox.Value = dialog.Path;
        }
    }

    private void UpdateClearButtonState() {
        _clearOutputFolderButton.IsEnabled = _outputFolderTextBox.Value != App.DefaultOutputFolder;
    }

    // Saves the settings and closes, or keeps the dialog open, and says why, when one can't be saved.
    private void OkButton_Click(object? sender, CommandEventArgs e) {
        var folder = _outputFolderTextBox.Value;

        if (!string.IsNullOrWhiteSpace(folder)
            && folder != App.DefaultOutputFolder
            && !Directory.Exists(folder)) {
            Log.Warning("Settings: Selected output folder does not exist: {Folder}", folder);
            DialogHelper.Show(
                _("The selected folder does not exist. Please choose an existing folder."),
                _("Folder Not Found"),
                MessageBoxButtons.OK, MessageBoxIcon.Warning, this);
            return;
        }

        var selectedFormats = SelectedFormats();
        if (selectedFormats.Count == 0) {
            Log.Warning("Settings: No target formats selected");
            DialogHelper.Show(
                _("Please show at least one target format."),
                _("No Formats Selected"),
                MessageBoxButtons.OK, MessageBoxIcon.Warning, this);
            _tabControl.SelectedIndex = 1;
            _formatCheckBoxes.FirstOrDefault()?.SetFocus();
            return;
        }

        var oldUpdateInterval = Config.General.UpdateCheckInterval;

        Config.General.OutputFolder = folder;
        Config.General.SaveToSourceFolder = _saveToSourceFolderCheckBox.IsChecked;
        Config.General.ConfirmExitWithQueue = _confirmExitCheckBox.IsChecked;
        Config.General.CheckForUpdatesOnStartup = _checkUpdatesOnStartupCheckBox.IsChecked;
        Config.General.DetectClipboardData = _detectClipboardCheckBox.IsChecked;
        Config.General.UpdateCheckInterval = UpdateIntervals[Math.Max(_updateIntervalComboBox.SelectedIndex, 0)];

        // Store empty when every format is ticked, so any format added in a future version is
        // shown automatically instead of being silently filtered out by a stale saved list.
        var allSelected = selectedFormats.Count == _formatCheckBoxes.Count;
        Config.General.EnabledFormats = allSelected ? [] : selectedFormats;
        var language = _languageComboBox.SelectedIndex;
        Config.General.Language = language >= 0 ? _languageCodes[language] : App.SystemLanguageName;

        UpdatePeriodicCheckChanged = Config.General.UpdateCheckInterval != oldUpdateInterval;

        Config.Save();
        Localization.SetLanguage(Config.General.Language);
        EndModal(StandardId.Ok);
    }
}
