using Gondwana.Scenes.GSCN;
using Gondwana.Tooling.Scenes.Editing;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms.Dpi;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;
using Command = Gondwana.Tooling.Studio.Shared.WinForms.Dpi.ToolbarGlyphs.EditingCommand;

namespace Gondwana.Tooling.Studio.Scenes.WinForms;

/// <summary>Compares the same terrain across units. Rules live in the scene, never on the grid controls.</summary>
internal sealed class NavigationProfilesPane : UserControl
{
    private readonly SceneEditorControl _editor;
    private readonly SceneNavigationRules _rules;
    private readonly ToolStripButton _rename;
    private readonly ToolStripButton _remove;
    private readonly ToolStripButton _set;
    private readonly ToolStripButton _clear;

    private readonly DataGridView _matrix = new()
    {
        Name = "NavigationProfileMatrix",
        AccessibleName = "Navigation costs by terrain and profile",
        Dock = DockStyle.Fill,
        AllowUserToAddRows = false,
        AllowUserToDeleteRows = false,
        RowHeadersVisible = false,
        ReadOnly = true,
        MultiSelect = false,
        SelectionMode = DataGridViewSelectionMode.CellSelect
    };

    private SceneNavigationProfileDefinition? SelectedProfile =>
        _matrix.CurrentCell?.OwningColumn?.Tag as SceneNavigationProfileDefinition;

    private string? SelectedTerrain => _matrix.CurrentRow?.Tag as string;

    internal NavigationProfilesPane(SceneEditorControl editor, SceneNavigationRules rules)
    {
        Dock = DockStyle.Fill;
        _editor = editor;
        _rules = rules;
        var bar = new PaneToolStrip("GscnNavigationProfilesToolbar")
        {
            LayoutStyle = ToolStripLayoutStyle.Flow,
            CanOverflow = false
        };

        bar.AddCommand("Add profile…", Command.Add, (_, _) => AddProfile(), showText: true);
        _rename = bar.AddCommand("Rename…", Command.Rename, (_, _) => RenameProfile(), showText: true);
        _remove = bar.AddCommand("Remove", Command.Remove, (_, _) => RemoveProfile(), showText: true);
        _set = bar.AddCommand("Set rule…", Command.Properties, (_, _) => EditRule(), showText: true);
        _clear = bar.AddCommand("Clear rule", Command.Prune, (_, _) => ClearRule(), showText: true);
        ToolingAppearance.Apply(bar);
        bar.ShowItemToolTips = true;

        _matrix.CurrentCellChanged += (_, _) => UpdateCommands();
        _matrix.ColumnHeaderMouseClick += (_, e) =>
        {
            if (e.ColumnIndex > 0 && _matrix.Rows.Count > 0)
                _matrix.CurrentCell = _matrix[e.ColumnIndex, _matrix.CurrentRow?.Index ?? 0];
        };
        _matrix.CellDoubleClick += (_, e) =>
        {
            if (e.ColumnIndex > 0 && e.RowIndex >= 0)
                EditRule();
        };

        Controls.Add(_matrix);
        Controls.Add(new Label
        {
            AutoSize = true,
            Dock = DockStyle.Bottom,
            Text = "Double-click a profile cell to edit. Blank cells use the tile cost."
        });
        Controls.Add(bar);
        VisibleChanged += (_, _) => Reload();
    }

    private void UpdateCommands()
    {
        bool selected = SelectedProfile is not null;
        _rename.Enabled = selected;
        _remove.Enabled = selected;
        _set.Enabled = selected;
        _clear.Enabled = selected && _matrix.CurrentCell?.Value is not null;
    }

    internal void Reload(SceneNavigationProfileDefinition? selected = null, string? terrain = null)
    {
        // A hidden tab can wait. Build it from current data when the user opens it.
        if (!Visible || Disposing || IsDisposed)
            return;

        selected ??= SelectedProfile;
        terrain ??= SelectedTerrain;
        var profiles = _editor.Definition.NavigationProfiles;
        int columnIndex = selected is null ? 1 : Math.Max(1, profiles.IndexOf(selected) + 1);
        var rows = new Dictionary<string, DataGridViewRow>(StringComparer.OrdinalIgnoreCase);

        _matrix.SuspendLayout();

        try
        {
            _matrix.Rows.Clear();
            _matrix.Columns.Clear();
            AddColumn("Terrain", null);

            foreach (var profile in profiles)
                AddColumn(profile.Name, profile);

            // Cost and access are sparse. Reading the matrix must never add a rule.
            for (int i = 0; i < profiles.Count; i++)
            {
                foreach (var rule in profiles[i].Rules)
                {
                    string name = rule.Terrain ?? string.Empty;

                    if (!rows.TryGetValue(name, out var row))
                    {
                        row = _matrix.Rows[_matrix.Rows.Add(name)];
                        row.Tag = name;
                        rows.Add(name, row);
                    }

                    // Invalid duplicate rules are reported by Validation. Show the
                    // first, which is the one the edit and clear commands address.
                    row.Cells[i + 1].Value ??= rule.Blocked ? "Blocked" : rule.Cost.ToString();
                }
            }

            // A new profile still needs a selectable column before its first terrain is added.
            if (rows.Count == 0)
                _matrix.Rows.Add(profiles.Count == 0 ? "Add a profile to begin" : "Set a rule…");

            if (profiles.Count > 0)
            {
                int rowIndex = terrain is not null && rows.TryGetValue(terrain, out var match) ? match.Index : 0;
                _matrix.CurrentCell = _matrix[columnIndex, rowIndex];
            }

            // Measure once after filling the grid to avoid repeated layout on every row.
            _matrix.AutoResizeColumns(DataGridViewAutoSizeColumnsMode.AllCells);
            _matrix.AutoResizeRows(DataGridViewAutoSizeRowsMode.AllCells);
            UpdateCommands();
        }
        finally
        {
            _matrix.ResumeLayout();
        }
    }

    private void AddColumn(string name, SceneNavigationProfileDefinition? profile) =>
        _matrix.Columns.Add(new DataGridViewTextBoxColumn
        {
            HeaderText = name,
            MinimumWidth = ToolbarSizing.Pixels(94, DeviceDpi),
            Frozen = profile is null,
            SortMode = DataGridViewColumnSortMode.NotSortable,
            Tag = profile
        });

    private void AddProfile()
    {
        var scene = _editor.Definition;
        DefinitionRenameDialog.Show(FindForm(), "Add navigation profile", string.Empty, name =>
        {
            if (ReferenceEquals(scene, _editor.Definition))
                Reload(_rules.Add(name));
        });
    }

    private void RenameProfile()
    {
        if (SelectedProfile is { } profile)
            DefinitionRenameDialog.Show(FindForm(), "Rename navigation profile", profile.Name, name => _rules.Rename(profile, name));
    }

    private void RemoveProfile()
    {
        if (SelectedProfile is not { } profile)
            return;

        try
        {
            _rules.Remove(profile);
        }
        catch (InvalidOperationException ex)
        {
            ThemedMessageBox.Show(FindForm(), ex.Message, "Remove navigation profile", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void ClearRule()
    {
        if (SelectedProfile is { } profile && SelectedTerrain is { } terrain &&
            _editor.Definition.NavigationProfiles.Contains(profile))
            _rules.ClearRule(profile, terrain);
    }

    private void EditRule()
    {
        if (SelectedProfile is not { } profile)
            return;

        using var dialog = new NavigationRuleDialog(_rules, profile, _editor.TerrainNames(), SelectedTerrain);

        if (dialog.ShowDialog(FindForm()) == DialogResult.OK)
            Reload(profile, dialog.Terrain);
    }
}
