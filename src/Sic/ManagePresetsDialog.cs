using Oire.Sic.Models;
using Oire.Sic.Services;
using Oire.Sic.Utils;
using Serilog;
using WxKit;
using static Oire.Sic.Utils.Localization;

namespace Oire.Sic;

/// <summary>
/// Lists the saved conversion presets (issue #23) and adds, edits and removes them. It works on a
/// copy of <see cref="Config.Presets"/> and writes it back when it closes, however it closes, so
/// Esc and Alt+F4 keep the edits too.
/// </summary>
internal sealed class ManagePresetsDialog: Dialog {
    private readonly List<ConversionPreset> _presets;
    private readonly ListBox _presetsListBox;
    private readonly Button _addButton;
    private readonly Button _editButton;
    private readonly Button _removeButton;
    private bool _modified;

    /// <summary>Whether the presets were changed and saved, so the caller can rebuild its menu.</summary>
    public bool Changed { get; private set; }

    public ManagePresetsDialog(Window parent) : base(parent, _("Manage Presets"), style: DialogStyle.Default | DialogStyle.ResizeBorder) {
        _presets = [.. Config.Presets];
        TextDirection.Apply(this);

        // The label just before the list, so a screen reader names the list after it. A long name
        // with its summary is wider than the dialog, so the list scrolls sideways.
        var presetsLabel = new StaticText(this, _("Pre&sets:"));
        _presetsListBox = new ListBox(this, [], size: new Size(-1, 180), style: ListBoxStyle.HorizontalScrollBar);
        _addButton = new Button(this, _("&Add..."));
        _editButton = new Button(this, _("&Edit..."));
        _removeButton = new Button(this, _("&Remove"));
        var closeButton = new Button(this, _("&Close"), StandardId.Cancel);
        EscapeId = StandardId.Cancel;

        var buttons = new BoxSizer(Orientation.Horizontal);
        buttons.Add(_addButton, SizerFlags.Default.Border(Direction.Right));
        buttons.Add(_editButton, SizerFlags.Default.Border(Direction.Right));
        buttons.Add(_removeButton, SizerFlags.Default.Border(Direction.Right));
        buttons.AddStretchSpacer();
        buttons.Add(closeButton);
        var layout = new BoxSizer(Orientation.Vertical);
        layout.Add(presetsLabel, SizerFlags.Default.Border(Direction.Left | Direction.Right | Direction.Top, 12));
        layout.Add(_presetsListBox, new SizerFlags(1).Expand().Border(Direction.All, 12));
        layout.Add(buttons, SizerFlags.Default.Expand().Border(Direction.Left | Direction.Right | Direction.Bottom, 12));
        Sizer = layout;
        MinClientSize = new Size(440, -1);
        Fit();
        CenterOnParent();

        _addButton.Click += (_, _) => AddPreset();
        _editButton.Click += (_, _) => EditPreset();
        _removeButton.Click += (_, _) => RemovePreset();
        _presetsListBox.SelectionChanged += (_, _) => UpdateButtonState();
        _presetsListBox.ItemDoubleClicked += (_, _) => EditPreset();
        CharHook += PresetsListBox_KeyDown;

        RefreshList(0);
        FocusList();
    }

    /// <summary>Shows the dialog, and saves the presets when they changed, however it closed.</summary>
    public int Run() {
        var result = ShowModal();

        if (_modified) {
            Config.Presets = [.. _presets];
            Config.Save();
            _modified = false;
            Changed = true;
        }

        return result;
    }

    /// <summary>Enter edits the selected preset and Delete removes it, as in other Windows lists.</summary>
    private void PresetsListBox_KeyDown(object? sender, KeyEventArgs e) {
        if (Window.FindFocus() != _presetsListBox || _presetsListBox.SelectedIndex < 0 || e.HasAnyModifiers) {
            e.Skip();
            return;
        }

        switch (e.KeyCode) {
            case KeyCode.Return or KeyCode.NumpadEnter:
                EditPreset();
                break;
            case KeyCode.Delete:
                RemovePreset();
                break;
            default:
                e.Skip();
                break;
        }
    }

    private void AddPreset() {
        using (var dialog = new PresetDialog(this, null, _presets.Select(preset => preset.Name), isEdit: false)) {
            if (dialog.ShowModal() == StandardId.Ok && dialog.Result is { } preset) {
                _presets.Add(preset);
                _modified = true;
                Log.Information("ManagePresetsDialog: Added preset {Name}", preset.Name);
                RefreshList(_presets.Count - 1);
            }
        }

        FocusList();
    }

    private void EditPreset() {
        var index = _presetsListBox.SelectedIndex;

        if (index < 0 || index >= _presets.Count) {
            return;
        }

        // The preset's own name is left out, so a rename that only changes case works.
        var takenNames = _presets.Where((_, i) => i != index).Select(preset => preset.Name);
        using (var dialog = new PresetDialog(this, _presets[index], takenNames, isEdit: true)) {
            if (dialog.ShowModal() == StandardId.Ok && dialog.Result is { } preset) {
                _presets[index] = preset;
                _modified = true;
                Log.Information("ManagePresetsDialog: Edited preset {Name}", preset.Name);
                RefreshList(index);
            }
        }

        FocusList();
    }

    private void RemovePreset() {
        var index = _presetsListBox.SelectedIndex;

        if (index < 0 || index >= _presets.Count) {
            return;
        }

        var name = _presets[index].Name;
        var answer = DialogHelper.Show(
            _("Remove the preset \"{0}\"?", name),
            _("Remove Preset"),
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Question, this);

        if (answer == DialogResult.Yes) {
            _presets.RemoveAt(index);
            _modified = true;
            Log.Information("ManagePresetsDialog: Removed preset {Name}", name);

            // The preset that took its place, or the new last one.
            RefreshList(Math.Min(index, _presets.Count - 1));
        }

        FocusList();
    }

    /// <summary>Refills the list and selects <paramref name="selectIndex"/> when it's valid.</summary>
    private void RefreshList(int selectIndex) {
        _presetsListBox.Clear();
        _presetsListBox.Append(_presets.Select(PresetDescriber.DescribeWithName));

        if (selectIndex >= 0 && selectIndex < _presetsListBox.Items.Count) {
            _presetsListBox.SelectedIndex = selectIndex;
        }

        UpdateButtonState();
    }

    private void UpdateButtonState() {
        var hasSelection = _presetsListBox.SelectedIndex >= 0;
        _editButton.IsEnabled = hasSelection;
        _removeButton.IsEnabled = hasSelection;
    }

    /// <summary>
    /// Puts focus back on the list after an action, or on Add when no presets are left, since an
    /// empty list has nothing to land on.
    /// </summary>
    private void FocusList() {
        if (_presetsListBox.Items.Count > 0) {
            _presetsListBox.SetFocus();
        } else {
            _addButton.SetFocus();
        }
    }
}
