using Gondwana.Navigation;
using Gondwana.Scenes.GSCN;

namespace Gondwana.Tooling.Studio.Scenes.WinForms;

public sealed partial class SceneEditorControl
{
    private const string Block = "Block";
    private const string Allow = "Allow";
    private const string SetCost = "Set cost";
    private const string Inherit = "Inherit defaults";

    private readonly CheckBox _showNavigation = new() { AutoSize = true, Text = "Show navigation overlay" };
    private readonly CheckBox _showReachable = new() { AutoSize = true, Text = "Show reachability", Checked = true };
    private readonly ComboBox _previewProfile = new()
    {
        DropDownStyle = ComboBoxStyle.DropDownList,
        AccessibleName = "Navigation preview profile",
        Width = 170
    };
    private readonly ComboBox _navigationBrush = new()
    {
        DropDownStyle = ComboBoxStyle.DropDownList,
        AccessibleName = "Navigation brush",
        Width = 136
    };
    private readonly NumericUpDown _navigationCost = new()
    {
        AccessibleName = "Traversal cost",
        Minimum = 1,
        Maximum = 1000000,
        Value = 2,
        DecimalPlaces = 2,
        Width = 96,
        Enabled = false
    };
    private readonly Label _navigationCell = new() { AutoSize = true };
    private readonly Label _navigationResult = new() { AutoSize = true };
    private Point? _navigationStart;
    private Point? _navigationGoal;

    private Control BuildNavigationPane()
    {
        var content = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            Padding = new Padding(4)
        };
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        _navigationBrush.Items.AddRange([Block, Allow, SetCost, Inherit]);
        _navigationBrush.SelectedIndex = 0;
        _navigationBrush.SelectedIndexChanged += (_, _) => _navigationCost.Enabled = _navigationBrush.SelectedItem is SetCost;

        _showNavigation.CheckedChanged += (_, _) =>
        {
            if (!_showNavigation.Checked && ActiveTool == SceneEditorTool.Navigation)
                _toolButtons[SceneEditorTool.Select].PerformClick();

            RefreshNavigation();
        };
        _showReachable.CheckedChanged += (_, _) => RefreshNavigation();

        _previewProfile.SelectedIndexChanged += PreviewProfileChanged;
        content.Controls.Add(NavigationRow(
            new Label { Text = "Profile", AutoSize = true, Anchor = AnchorStyles.Left },
            _previewProfile));
        content.Controls.Add(NavigationRow(_showNavigation, _showReachable));
        content.Controls.Add(_navigationCell);
        content.Controls.Add(NavigationRow(
            NavigationCommand("Set start", () => SetRouteEndpoint(start: true)),
            NavigationCommand("Set goal", () => SetRouteEndpoint(start: false)),
            NavigationCommand("Clear route", ClearRoute)));
        content.Controls.Add(_navigationResult);
        content.Controls.Add(NavigationRow(_navigationBrush, _navigationCost));
        content.Controls.Add(NavigationRow(
            NavigationCommand("Use brush", () => _toolButtons[SceneEditorTool.Navigation].PerformClick()),
            NavigationCommand("Apply to selection", ApplyNavigationToSelection)));
        content.Controls.Add(new Label
        {
            AutoSize = true,
            Text = "Red × blocked   •   Amber cost\nGreen reachable   •   Purple isolated"
        });

        var panel = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
        panel.Controls.Add(content);
        return panel;
    }

    private static FlowLayoutPanel NavigationRow(params Control[] controls)
    {
        var row = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Dock = DockStyle.Fill,
            Margin = Padding.Empty
        };
        row.Controls.AddRange(controls);
        return row;
    }

    private static Button NavigationCommand(string text, Action action)
    {
        var button = new Button { Text = text, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink };
        button.Click += (_, _) => action();
        return button;
    }

    private Point NavigationCell => new((int)_tileX.Value, (int)_tileY.Value);

    private void SetRouteEndpoint(bool start)
    {
        if (_selectedLayer is not { Columns: > 0, Rows: > 0 } layer || !IsLayerVisibleInPreview(layer))
            return;

        if (start)
            _navigationStart = NavigationCell;
        else
            _navigationGoal = NavigationCell;

        if (_showNavigation.Checked)
            RefreshNavigation();
        else
            _showNavigation.Checked = true;
    }

    private void ClearRoute()
    {
        _navigationStart = null;
        _navigationGoal = null;
        RefreshNavigation();
    }

    private sealed record ProfileChoice(string Label, SceneNavigationProfileDefinition? Profile)
    {
        public override string ToString() => Label;
    }

    private void PreviewProfileChanged(object? sender, EventArgs e)
    {
        if (_showNavigation.Checked)
            RefreshNavigation();
        else
            _showNavigation.Checked = true;
    }

    private void RefreshProfileChoices()
    {
        var choices = new List<ProfileChoice> { new(SceneNavigationProfileConverter.DisplayName(null), null) };

        foreach (var profile in Definition.NavigationProfiles)
        {
            if (!string.IsNullOrWhiteSpace(profile.Name))
                choices.Add(new ProfileChoice(SceneNavigationProfileConverter.DisplayName(profile.Name), profile));
        }

        if (_previewProfile.Items.Cast<ProfileChoice>().SequenceEqual(choices))
            return;

        // A renamed profile remains selected by identity. A removed profile or
        // a switch to another scene falls back to the grid's own rules.
        var selected = (_previewProfile.SelectedItem as ProfileChoice)?.Profile;
        _previewProfile.SelectedIndexChanged -= PreviewProfileChanged;
        _previewProfile.BeginUpdate();

        try
        {
            _previewProfile.Items.Clear();
            _previewProfile.Items.AddRange(choices.ToArray());
            int index = choices.FindIndex(choice => choice.Profile == selected);
            _previewProfile.SelectedIndex = Math.Max(0, index);
        }
        finally
        {
            _previewProfile.EndUpdate();
            _previewProfile.SelectedIndexChanged += PreviewProfileChanged;
        }
    }

    private void RefreshNavigation()
    {
        RefreshProfileChoices();
        _preview.ClearNavigation();

        if (!_showNavigation.Checked)
        {
            _navigationCell.Text = "Select a cell to set a route endpoint.";
            _navigationResult.Text = string.Empty;
            return;
        }

        if (_selectedLayer is not { Columns: > 0, Rows: > 0 } layer ||
            !Definition.Layers.Contains(layer) || !IsLayerVisibleInPreview(layer))
        {
            _navigationCell.Text = "Select a visible layer.";
            _navigationResult.Text = string.Empty;
            return;
        }

        var bounds = new Rectangle(0, 0, layer.Columns, layer.Rows);

        if (_navigationStart is { } start && !bounds.Contains(start))
            _navigationStart = null;

        if (_navigationGoal is { } goal && !bounds.Contains(goal))
            _navigationGoal = null;

        try
        {
            var choice = _previewProfile.SelectedItem as ProfileChoice;
            var preview = _preview.ShowNavigation(
                layer,
                _navigationStart,
                _navigationGoal,
                _showReachable.Checked,
                choice?.Profile?.ToProfile());
            _navigationResult.Text = preview.Report;
            UpdateNavigationCell();
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            // Invalid metadata and invalid wrap geometry must remain editable.
            _navigationCell.Text = "Check layer and profile settings.";
            _navigationResult.Text = ex.Message;
        }
    }

    private void UpdateNavigationCell()
    {
        if (_preview.Navigation is { } preview && ReferenceEquals(preview.Layer, _selectedLayer))
            _navigationCell.Text = preview.Describe(NavigationCell);
    }

    private Action<SceneLayerTileDefinition> CaptureNavigationBrush()
    {
        // Freeze the brush for the whole stroke. Editing cost preserves walkability and vice versa.
        var mode = _navigationBrush.SelectedItem;
        double cost = (double)_navigationCost.Value;
        return tile =>
        {
            var settings = tile.Navigation ?? new NavigationSettings();
            tile.Navigation = mode switch
            {
                Block => settings with { Walkable = false },
                Allow => settings with { Walkable = true },
                SetCost => settings with { TraversalCost = cost },
                Inherit => null,
                _ => tile.Navigation
            };
        };
    }

    private void ApplyNavigationToSelection()
    {
        _preview.CancelGesture();

        if (_selectedLayer is not { } layer || !IsLayerVisibleInPreview(layer))
            return;

        _showNavigation.Checked = true;
        ApplyCells(
            layer,
            RectangleCells(_selectedCells),
            (long)_selectedCells.Width * _selectedCells.Height,
            false,
            CaptureNavigationBrush(),
            "Paint navigation");
    }
}
