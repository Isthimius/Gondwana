using System.Globalization;
using Gondwana.Scenes.GSCN;
using Gondwana.Tooling.Scenes.Editing;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;

namespace Gondwana.Tooling.Studio.Scenes.WinForms;

/// <summary>Stage a single cost or block until the user confirms, so Cancel never alters history.</summary>
internal sealed class NavigationRuleDialog : Form
{
    private readonly ComboBox _terrain = new() { AccessibleName = "Terrain", Dock = DockStyle.Fill };
    private readonly TextBox _cost = new() { AccessibleName = "Cost", Dock = DockStyle.Fill };
    private readonly CheckBox _blocked = new() { Text = "Blocked", AutoSize = true };

    // Keep imported terrain names intact. Only trim free text for a new name.
    internal string Terrain => _terrain.Items.Contains(_terrain.Text) ? _terrain.Text : _terrain.Text.Trim();

    internal NavigationRuleDialog(
        SceneNavigationRules rules,
        SceneNavigationProfileDefinition profile,
        IEnumerable<string> suggestions,
        string? terrain)
    {
        Text = $"Set rule for {profile.Name}";
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        ShowInTaskbar = false;
        MaximizeBox = false;
        MinimizeBox = false;
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;

        var layout = new TableLayoutPanel
        {
            AutoSize = true,
            ColumnCount = 2,
            Padding = new Padding(12)
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 260));
        layout.Controls.Add(new Label { AutoSize = true, Text = "Terrain", Anchor = AnchorStyles.Left }, 0, 0);
        layout.Controls.Add(_terrain, 1, 0);
        layout.Controls.Add(_blocked, 1, 1);
        layout.Controls.Add(new Label { AutoSize = true, Text = "Cost", Anchor = AnchorStyles.Left }, 0, 2);
        layout.Controls.Add(_cost, 1, 2);
        var buttons = new FlowLayoutPanel { AutoSize = true, Anchor = AnchorStyles.Right };
        var save = new Button { AutoSize = true, Text = "Save" };
        var cancel = new Button { AutoSize = true, Text = "Cancel", DialogResult = DialogResult.Cancel };
        buttons.Controls.AddRange([save, cancel]);
        layout.Controls.Add(buttons, 1, 3);
        Controls.Add(layout);
        AcceptButton = save;
        CancelButton = cancel;

        _terrain.Items.AddRange(suggestions.ToArray());
        _terrain.Text = terrain ?? string.Empty;
        _terrain.TextChanged += (_, _) => ShowRule();
        _blocked.CheckedChanged += (_, _) => _cost.Enabled = !_blocked.Checked;
        ShowRule();

        void ShowRule()
        {
            var rule = SceneNavigationRules.FindRule(profile, Terrain);
            _blocked.Checked = rule?.Blocked == true;
            _cost.Text = (rule?.Cost ?? 1).ToString();
        }

        save.Click += (_, _) =>
        {
            try
            {
                double cost = 1;

                if (!_blocked.Checked && !double.TryParse(_cost.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out cost))
                    throw new ArgumentException("Enter a numeric cost of at least one.");

                rules.SetRule(profile, Terrain, _blocked.Checked, cost);
                DialogResult = DialogResult.OK;
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
            {
                ThemedMessageBox.Show(this, ex.Message, "Navigation rule", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        };

        ToolingAppearance.Apply(this);
    }
}
