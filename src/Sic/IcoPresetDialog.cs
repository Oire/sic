using Oire.Sic.Utils;
using Serilog;
using WxKit;
using static Oire.Sic.Utils.Localization;

namespace Oire.Sic;

/// <summary>The sizes a multi-size ICO holds: a favicon's, an application icon's, or the user's own.</summary>
internal sealed class IcoPresetDialog: Dialog {
    private static readonly uint[] FaviconSizes = [16, 32, 48, 64];
    private static readonly uint[] AppIconSizes = [16, 20, 24, 32, 40, 48, 64, 256];

    private readonly List<uint> _customSizes = [];
    private readonly RadioButton _faviconRadioButton;
    private readonly RadioButton _appIconRadioButton;
    private readonly RadioButton _customRadioButton;
    private readonly StaticText _sizesLabel;
    private readonly ListBox _sizesListBox;
    private readonly Button _addSizeButton;
    private readonly Button _removeSizeButton;

    public uint[] SelectedSizes {
        get {
            if (_faviconRadioButton.IsChecked) {
                return FaviconSizes;
            }

            if (_appIconRadioButton.IsChecked) {
                return AppIconSizes;
            }

            return [.. _customSizes.Order()];
        }
    }

    public IcoPresetDialog(Window parent) : base(parent, _("Create Multi-size ICO")) {
        TextDirection.Apply(this);

        var presetGroup = new StaticBoxSizer(Orientation.Horizontal, this, _("Pre&set:"));
        _faviconRadioButton = new RadioButton(presetGroup.StaticBox!, _("&Favicon"), style: RadioButtonStyle.Group) {
            IsChecked = true,
        };
        _appIconRadioButton = new RadioButton(presetGroup.StaticBox!, _("Application &Icon"));
        _customRadioButton = new RadioButton(presetGroup.StaticBox!, _("C&ustom"));
        presetGroup.Add(_faviconRadioButton, SizerFlags.Default.Border(Direction.Right));
        presetGroup.Add(_appIconRadioButton, SizerFlags.Default.Border(Direction.Right));
        presetGroup.Add(_customRadioButton);
        // The label just before the list, so a screen reader names the list after it.
        _sizesLabel = new StaticText(this, _("Si&zes:"));
        _sizesListBox = new ListBox(this, size: new Size(-1, 140));
        _addSizeButton = new Button(this, _("&Add..."));
        _removeSizeButton = new Button(this, _("&Remove"));
        var okButton = new Button(this, _("&OK"), StandardId.Ok);
        var cancelButton = new Button(this, _("&Cancel"), StandardId.Cancel);
        okButton.SetDefault();

        var sizeButtons = new BoxSizer(Orientation.Vertical);
        sizeButtons.Add(_addSizeButton, SizerFlags.Default.Expand().Border(Direction.Bottom));
        sizeButtons.Add(_removeSizeButton, SizerFlags.Default.Expand());
        var sizes = new BoxSizer(Orientation.Horizontal);
        sizes.Add(_sizesLabel, SizerFlags.Default.Border(Direction.Right));
        sizes.Add(_sizesListBox, new SizerFlags(1).Expand().Border(Direction.Right));
        sizes.Add(sizeButtons);
        var buttons = new StdDialogButtonSizer();
        buttons.AddButton(okButton);
        buttons.AddButton(cancelButton);
        buttons.Realize();
        var layout = new BoxSizer(Orientation.Vertical);
        layout.Add(presetGroup, SizerFlags.Default.Expand().Border(Direction.All, 12));
        layout.Add(sizes, new SizerFlags(1).Expand().Border(Direction.Left | Direction.Right | Direction.Bottom, 12));
        layout.Add(buttons, SizerFlags.Default.Expand().Border(Direction.Left | Direction.Right | Direction.Bottom, 12));
        Sizer = layout;
        Fit();
        CenterOnParent();

        _faviconRadioButton.Selected += PresetRadioButton_Selected;
        _appIconRadioButton.Selected += PresetRadioButton_Selected;
        _customRadioButton.Selected += PresetRadioButton_Selected;
        _addSizeButton.Click += AddSizeButton_Click;
        _removeSizeButton.Click += RemoveSizeButton_Click;
        _sizesListBox.SelectionChanged += (_, _) => UpdateRemoveButton();
        okButton.Click += OkButton_Click;

        PopulateSizesList(FaviconSizes);
        UpdateCustomControls();
        _faviconRadioButton.SetFocus();
    }

    private void UpdateCustomControls() {
        var isCustom = _customRadioButton.IsChecked;
        _sizesLabel.IsEnabled = isCustom;
        _sizesListBox.IsEnabled = isCustom;
        _addSizeButton.IsEnabled = isCustom;
        UpdateRemoveButton();
    }

    private void UpdateRemoveButton() => _removeSizeButton.IsEnabled = _customRadioButton.IsChecked && _sizesListBox.SelectedIndex >= 0;

    private void PresetRadioButton_Selected(object? sender, CommandEventArgs e) {
        if (_faviconRadioButton.IsChecked) {
            PopulateSizesList(FaviconSizes);
        } else if (_appIconRadioButton.IsChecked) {
            PopulateSizesList(AppIconSizes);
        } else {
            // When switching to Custom, populate with the previously selected preset as a starting point
            _customSizes.Clear();

            foreach (var item in _sizesListBox.Items) {
                if (uint.TryParse(item, out var size)) {
                    _customSizes.Add(size);
                }
            }

            if (_customSizes.Count == 0) {
                _customSizes.AddRange(FaviconSizes);
            }

            RefreshSizesList();
        }

        UpdateCustomControls();
    }

    private void AddSizeButton_Click(object? sender, CommandEventArgs e) {
        uint size;
        using (var addDialog = new AddSizeDialog(this)) {
            if (addDialog.ShowModal() != StandardId.Ok) {
                return;
            }

            size = addDialog.EnteredSize;
        }

        if (_customSizes.Contains(size)) {
            Log.Debug("IcoPresetDialog: Duplicate size {Size} rejected", size);
            DialogHelper.Show(
                _("Size {0} is already in the list.", size),
                _("Existing size"),
                MessageBoxButtons.OK,
                MessageBoxIcon.Information, this);
            return;
        }

        _customSizes.Add(size);
        RefreshSizesList();

        var index = _sizesListBox.FindString(size.ToString(), caseSensitive: true);
        if (index >= 0) {
            _sizesListBox.SelectedIndex = index;
        }

        UpdateRemoveButton();
    }

    private void RemoveSizeButton_Click(object? sender, CommandEventArgs e) {
        var index = _sizesListBox.SelectedIndex;
        if (index < 0) {
            return;
        }

        if (uint.TryParse(_sizesListBox.Items[index], out var size)) {
            _customSizes.Remove(size);
        }

        RefreshSizesList();
        if (_sizesListBox.Items.Count > 0) {
            _sizesListBox.SelectedIndex = Math.Min(index, _sizesListBox.Items.Count - 1);
        }

        UpdateRemoveButton();
        _sizesListBox.SetFocus();
    }

    // Keeps the dialog open, and says why, while a custom ICO has no sizes.
    private void OkButton_Click(object? sender, CommandEventArgs e) {
        if (_customRadioButton.IsChecked && _customSizes.Count == 0) {
            Log.Debug("IcoPresetDialog: No custom sizes added");
            DialogHelper.Show(
                _("Please add at least one size to the list."),
                _("No Sizes"),
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning, this);
            return;
        }

        EndModal(StandardId.Ok);
    }

    private void PopulateSizesList(uint[] sizes) {
        _sizesListBox.Clear();
        _sizesListBox.Append(sizes.Select(size => size.ToString()));
    }

    private void RefreshSizesList() {
        _customSizes.Sort();
        PopulateSizesList([.. _customSizes]);
    }
}
