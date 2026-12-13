using System.ComponentModel;
using Gondwana.Scenes.GSCN;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms.Dpi;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;

namespace Gondwana.Tooling.Studio.Scenes.WinForms;

/// <summary>Detached values; no document edits occur until the user confirms checked properties.</summary>
internal sealed class BulkTilePropertiesDialog : Form
{
    internal static readonly PropertyDescriptor[] EditableProperties = TypeDescriptor
        .GetProperties(typeof(TilePropertyAdapter))
        .Cast<PropertyDescriptor>().Where(p => !p.IsReadOnly && p.Name is not "Id" and not "Nickname" and not "Frame").ToArray();

    private readonly CheckedListBox _apply = new()
    {
        Dock = DockStyle.Fill,
        CheckOnClick = true,
        IntegralHeight = false,
        HorizontalScrollbar = true
    };
    private readonly PropertyGrid _grid = new() { Dock = DockStyle.Fill, ToolbarVisible = false };
    private readonly SplitContainer _columns = new()
    {
        Dock = DockStyle.Fill,
        Size = new Size(1076, 600),
        SplitterDistance = 340,
        SplitterWidth = 8,
        Panel1MinSize = 220,
        Panel2MinSize = 400,
        FixedPanel = FixedPanel.Panel1,
        Margin = Padding.Empty
    };
    private readonly Values _values;

    internal IReadOnlyDictionary<string, object?> Changes => _apply.CheckedItems.Cast<string>()
        .ToDictionary(name => name, name => _values.Edits[name]);

    internal BulkTilePropertiesDialog(IReadOnlyList<SceneLayerTileDefinition> tiles, IEnumerable<string>? animationKeys = null,
        SceneDefinition? scene = null, SceneLayerDefinition? layer = null)
    {
        Text = $"Bulk Update — {tiles.Count} authored tiles";
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new(1100, 740);
        MinimumSize = new(900, 620);
        StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = false;
        MaximizeBox = true;
        ShowInTaskbar = false;
        _values = new Values(tiles, animationKeys) { ProfileContext = (scene, layer) };
        _grid.SelectedObject = _values;

        foreach (var property in EditableProperties)
            _apply.Items.Add(property.Name);

        var instruction = new Label
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            Margin = new Padding(0, 0, 0, 12),
            Text =
                "Check the properties to apply and enter their values. Blank mixed values must be set explicitly.\nEmpty cells are skipped; unchecked properties and tile identities remain unchanged."
        };

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false,
            Margin = new Padding(0, 12, 0, 0)
        };

        var cancel = new Button
        {
            Text = "Cancel",
            DialogResult = DialogResult.Cancel,
            AutoSize = true,
            MinimumSize = new Size(110, 38),
            Padding = new Padding(8, 5, 8, 5),
            Margin = new Padding(8, 0, 0, 0)
        };
        var ok = new Button
        {
            Text = "Apply",
            AutoSize = true,
            MinimumSize = new Size(110, 38),
            Padding = new Padding(8, 5, 8, 5),
            Margin = new Padding(8, 0, 0, 0)
        };

        ToolbarGlyphs.SetEditingGlyph(cancel, ToolbarGlyphs.EditingCommand.Cancel);
        ToolbarGlyphs.SetEditingGlyph(ok, ToolbarGlyphs.EditingCommand.Apply);

        ok.Click += (_, _) =>
        {
            _grid.Focus();

            foreach (string name in _apply.CheckedItems)
            {
                if (_values.Edits.ContainsKey(name))
                    continue;

                if (_values.Mixed.Contains(name))
                {
                    MessageBox.Show(this, $"Enter a value for {name}, or uncheck it.", "Mixed property");
                    return;
                }

                _values.Edits[name] = _values.Initial[name];
            }

            DialogResult = DialogResult.OK;
        };

        buttons.Controls.Add(cancel);
        buttons.Controls.Add(ok);
        _columns.Panel1.Controls.Add(_apply);
        _columns.Panel2.Controls.Add(_grid);

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(12),
            ColumnCount = 1,
            RowCount = 3
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.Controls.Add(instruction, 0, 0);
        layout.Controls.Add(_columns, 0, 1);
        layout.Controls.Add(buttons, 0, 2);
        Controls.Add(layout);
        CancelButton = cancel;
        AcceptButton = ok;
        ToolingAppearance.Apply(this);
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        var workingArea = Screen.FromControl(Owner ?? this).WorkingArea;
        int padding = ToolbarSizing.Pixels(24, DeviceDpi);
        var available = new Size(workingArea.Width - padding, workingArea.Height - padding);
        MinimumSize = new Size(Math.Min(MinimumSize.Width, available.Width), Math.Min(MinimumSize.Height, available.Height));
        Size = new Size(Math.Min(Width, available.Width), Math.Min(Height, available.Height));
        _columns.Panel1MinSize = Math.Min(_columns.Panel1MinSize, _columns.Width / 3);
        _columns.Panel2MinSize = Math.Min(_columns.Panel2MinSize, _columns.Width / 2);
        int namesWidth = EditableProperties.Max(property => TextRenderer.MeasureText(property.Name, _apply.Font).Width) +
                         ToolbarSizing.Pixels(40, DeviceDpi);
        _apply.HorizontalExtent = namesWidth - ToolbarSizing.Pixels(16, DeviceDpi);
        _columns.SplitterDistance = Math.Clamp(namesWidth, _columns.Panel1MinSize,
            _columns.Width - _columns.Panel2MinSize - _columns.SplitterWidth);
    }

    internal sealed class Values : CustomTypeDescriptor, IAnimationKeySource
    {
        internal (SceneDefinition?, SceneLayerDefinition?) ProfileContext { get; init; }
        internal readonly Dictionary<string, object?> Initial = [];
        internal readonly Dictionary<string, object?> Edits = [];
        internal readonly HashSet<string> Mixed = [];
        internal IReadOnlyList<string> AnimationKeys { get; }
        IEnumerable<string> IAnimationKeySource.AnimationKeys => AnimationKeys;

        internal Values(IReadOnlyList<SceneLayerTileDefinition> tiles, IEnumerable<string>? animationKeys = null)
        {
            AnimationKeys = animationKeys?.ToArray() ?? [];

            foreach (var property in EditableProperties)
            {
                var model = typeof(SceneLayerTileDefinition).GetProperty(property.Name)!;
                var value = model.GetValue(tiles[0]);
                Initial[property.Name] = value;

                if (tiles.Skip(1).Any(t => !Equals(value, model.GetValue(t))))
                    Mixed.Add(property.Name);
            }
        }

        public override PropertyDescriptorCollection GetProperties() => GetProperties(null);

        public override PropertyDescriptorCollection GetProperties(Attribute[]? attributes) =>
            new(EditableProperties.Select(p => new ValueProperty(p, this)).ToArray());

        public override object GetPropertyOwner(PropertyDescriptor? pd) => this;
    }

    private sealed class ValueProperty(PropertyDescriptor source, Values values) : PropertyDescriptor(source)
    {
        public override Type ComponentType => typeof(Values);
        public override Type PropertyType => source.PropertyType;
        public override bool IsReadOnly => false;

        public override string DisplayName => source.DisplayName +
                                              (values.Mixed.Contains(Name) && !values.Edits.ContainsKey(Name)
                                                  ? " (mixed)"
                                                  : "");

        public override object? GetValue(object? component) => values.Edits.TryGetValue(Name, out var edit) ? edit :
            values.Mixed.Contains(Name) ? null : values.Initial[Name];

        public override void SetValue(object? component, object? value)
        {
            values.Edits[Name] = value;
            OnValueChanged(component, EventArgs.Empty);
        }

        public override bool CanResetValue(object component) => false;
        public override void ResetValue(object component) { }
        public override bool ShouldSerializeValue(object component) => false;
    }
}
