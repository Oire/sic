using System.Globalization;
using Oire.Sic.Models;
using Oire.Sic.Services;
using Oire.Sic.Utils;
using Oire.Sic.Utils.Enums;
using Serilog;
using WxKit;
using static Oire.Sic.Utils.Localization;
using ImageConverter = Oire.Sic.Services.ImageConverter;
using ResizeMode = Oire.Sic.Models.ResizeMode;

namespace Oire.Sic;

/// <summary>
/// Adds or edits a conversion preset (issue #23): its name, target format and resize settings.
/// Unlike the main window, typing one size never fills in the other, because a preset applies
/// to images of any proportions.
/// </summary>
internal sealed class PresetDialog: Dialog {
    private const int KeepProportionsIndex = 0;
    private const int CropIndex = 1;

    private readonly List<string> _takenNames;
    private readonly TextCtrl _nameTextBox;
    private readonly Choice _formatComboBox;
    private readonly CheckBox _resizeCheckBox;
    private readonly StaticText _resizeModeLabel;
    private readonly Choice _resizeModeComboBox;
    private readonly StaticText _widthLabel;
    private readonly TextCtrl _widthTextBox;
    private readonly StaticText _heightLabel;
    private readonly TextCtrl _heightTextBox;

    /// <summary>The preset as entered, set when the dialog closes with OK.</summary>
    public ConversionPreset? Result { get; private set; }

    /// <param name="parent">The window the dialog belongs to.</param>
    /// <param name="initial">The preset to show, or <see langword="null"/> to start empty.</param>
    /// <param name="takenNames">The names of the other presets. When editing, leave the edited
    /// preset's own name out, so a rename that only changes case works.</param>
    /// <param name="isEdit">Whether the title says Edit Preset rather than Add Preset.</param>
    public PresetDialog(Window parent, ConversionPreset? initial, IEnumerable<string> takenNames, bool isEdit)
        : base(parent, isEdit ? _("Edit Preset") : _("Add Preset")) {
        ArgumentNullException.ThrowIfNull(takenNames);
        _takenNames = [.. takenNames];
        TextDirection.Apply(this);

        // A label just before each field, so a screen reader names the field after it.
        var nameLabel = new StaticText(this, _("&Name:"));
        _nameTextBox = new TextCtrl(this);
        var formatLabel = new StaticText(this, _("Target &Format:"));
        _formatComboBox = new Choice(this, ImageConverter.GetSupportedFormats());
        _resizeCheckBox = new CheckBox(this, _("Resi&ze"));
        _resizeModeLabel = new StaticText(this, _("Resize &Mode:"));
        _resizeModeComboBox = new Choice(this, [_("Keep proportions"), _("Crop")]);
        _widthLabel = new StaticText(this, _("&Width:"));
        _widthTextBox = new TextCtrl(this);
        _heightLabel = new StaticText(this, _("&Height:"));
        _heightTextBox = new TextCtrl(this);
        var hint = _("With Keep proportions, fill in one size to scale every image to it, or both to fit images inside that box.");
        var hintLabel = new StaticText(this, hint);
        var okButton = new Button(this, _("&OK"), StandardId.Ok);
        var cancelButton = new Button(this, _("&Cancel"), StandardId.Cancel);
        okButton.SetDefault();

        // Tabbing never reaches the hint, a label no field points to, so the size boxes carry it
        // as their tooltip, which screen readers read after the field's name, as its description.
        _widthTextBox.ToolTipText = hint;
        _heightTextBox.ToolTipText = hint;

        var grid = new GridBagSizer(new Size(8, 8));
        grid.Add(nameLabel, new GridPosition(0, 0), flags: SizerFlags.Default.CenterVertical());
        grid.Add(_nameTextBox, new GridPosition(0, 1), flags: SizerFlags.Default.Expand());
        grid.Add(formatLabel, new GridPosition(1, 0), flags: SizerFlags.Default.CenterVertical());
        grid.Add(_formatComboBox, new GridPosition(1, 1), flags: SizerFlags.Default.Expand());
        grid.Add(_resizeCheckBox, new GridPosition(2, 0), new GridSpan(1, 2));
        grid.Add(_resizeModeLabel, new GridPosition(3, 0), flags: SizerFlags.Default.CenterVertical());
        grid.Add(_resizeModeComboBox, new GridPosition(3, 1), flags: SizerFlags.Default.Expand());
        grid.Add(_widthLabel, new GridPosition(4, 0), flags: SizerFlags.Default.CenterVertical());
        grid.Add(_widthTextBox, new GridPosition(4, 1), flags: SizerFlags.Default.Expand());
        grid.Add(_heightLabel, new GridPosition(5, 0), flags: SizerFlags.Default.CenterVertical());
        grid.Add(_heightTextBox, new GridPosition(5, 1), flags: SizerFlags.Default.Expand());
        grid.Add(hintLabel, new GridPosition(6, 0), new GridSpan(1, 2), SizerFlags.Default.Expand());
        grid.AddGrowableColumn(1);
        var buttons = new StdDialogButtonSizer();
        buttons.AddButton(okButton);
        buttons.AddButton(cancelButton);
        buttons.Realize();
        var layout = new BoxSizer(Orientation.Vertical);
        layout.Add(grid, SizerFlags.Default.Expand().Border(Direction.All, 12));
        layout.Add(buttons, SizerFlags.Default.Expand().Border(Direction.Left | Direction.Right | Direction.Bottom, 12));
        Sizer = layout;
        hintLabel.Wrap(400);
        MinClientSize = new Size(440, -1);
        Fit();
        CenterOnParent();

        LoadPreset(initial);

        _resizeCheckBox.CheckedChanged += (_, _) => UpdateResizeFieldsEnabled();
        foreach (var box in new[] { _nameTextBox, _widthTextBox, _heightTextBox }) {
            box.GotFocus += (_, e) => {
                WxKit.Application.Post(box.SelectAll);
                e.Skip();
            };
        }

        okButton.Click += OkButton_Click;
        _nameTextBox.SetFocus();
    }

    private void LoadPreset(ConversionPreset? initial) {
        var formatIndex = initial is null ? -1 : _formatComboBox.FindString(initial.Format, caseSensitive: true);
        _formatComboBox.SelectedIndex = formatIndex >= 0 ? formatIndex : 0;

        _nameTextBox.Value = initial?.Name ?? "";
        _resizeCheckBox.IsChecked = initial?.Resizes ?? false;
        _resizeModeComboBox.SelectedIndex = initial?.ResizeMode == ResizeMode.Crop ? CropIndex : KeepProportionsIndex;
        _widthTextBox.Value = initial?.Width?.ToString(CultureInfo.InvariantCulture) ?? "";
        _heightTextBox.Value = initial?.Height?.ToString(CultureInfo.InvariantCulture) ?? "";

        // Setting the value raises no event, so sync the fields here.
        UpdateResizeFieldsEnabled();
    }

    /// <summary>
    /// Enables the resize mode, width and height fields while Resize is ticked. Focus stays on the
    /// check box, so tabbing on reaches the mode first.
    /// </summary>
    private void UpdateResizeFieldsEnabled() {
        var enabled = _resizeCheckBox.IsChecked;
        _resizeModeLabel.IsEnabled = enabled;
        _resizeModeComboBox.IsEnabled = enabled;
        _widthLabel.IsEnabled = enabled;
        _widthTextBox.IsEnabled = enabled;
        _heightLabel.IsEnabled = enabled;
        _heightTextBox.IsEnabled = enabled;
    }

    // Keeps the dialog open, and says why, until the name and the sizes are valid.
    private void OkButton_Click(object? sender, CommandEventArgs e) {
        if (!TryGetName(out var name) || !TryGetResize(out var mode, out var width, out var height)) {
            return;
        }

        var preset = new ConversionPreset {
            Name = name,
            Format = _formatComboBox.SelectedIndex >= 0 ? _formatComboBox.SelectedItem : ImageConverter.GetSupportedFormats()[0],
            Width = width,
            Height = height,
        };

        preset.ResizeMode = preset.Resizes ? mode : ResizeMode.KeepProportions;
        Result = preset;
        EndModal(StandardId.Ok);
    }

    private bool TryGetName(out string name) {
        // Validated as typed: a pasted name that can't be normalized gives InvalidCharacters,
        // and only a valid name is cleaned.
        var text = _nameTextBox.Value;
        var result = PresetValidator.ValidateName(text, _takenNames);
        name = PresetValidator.TryCleanName(text, out var cleaned) ? cleaned : text;

        var message = result switch {
            PresetNameResult.Valid => null,
            PresetNameResult.Empty => _("Please enter a name for the preset."),
            PresetNameResult.TooLong => _("A preset name can be at most {0} characters long.", PresetValidator.MaxNameLength),
            PresetNameResult.InvalidCharacters => _("A preset name can't contain tabs, line breaks or other control characters."),
            PresetNameResult.Duplicate => _("A preset named \"{0}\" already exists.", name),
            _ => _("Please enter a name for the preset."),
        };

        if (message is null) {
            return true;
        }

        Log.Debug("PresetDialog: Invalid preset name entered: {Input}", text);
        DialogHelper.Show(message, _("Invalid name"), MessageBoxButtons.OK, MessageBoxIcon.Warning, this);
        _nameTextBox.SetFocus();
        _nameTextBox.SelectAll();
        return false;
    }

    private bool TryGetResize(out ResizeMode mode, out int? width, out int? height) {
        mode = ResizeMode.KeepProportions;
        width = null;
        height = null;

        // Stale text in a disabled box must not block OK.
        if (!_resizeCheckBox.IsChecked) {
            return true;
        }

        mode = _resizeModeComboBox.SelectedIndex == CropIndex ? ResizeMode.Crop : ResizeMode.KeepProportions;
        var error = ResizeValidator.Validate(_widthTextBox.Value, _heightTextBox.Value, mode, out width, out height);

        if (error == ResizeError.None) {
            return true;
        }

        Log.Debug("PresetDialog: Invalid resize sizes ({Error}): {Width} x {Height}", error, _widthTextBox.Value, _heightTextBox.Value);
        DialogHelper.ShowResizeError(error, mode, _widthTextBox, _heightTextBox);
        width = null;
        height = null;
        return false;
    }
}
