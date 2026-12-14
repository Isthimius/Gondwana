using System.Collections;
using System.ComponentModel;
using System.Drawing.Design;
using System.Windows.Forms.Design;
using Gondwana.Scenes.GSCN;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;

namespace Gondwana.Tooling.Studio.Scenes.WinForms;

/// <summary>Inspects source associations without entering an edit transaction.</summary>
internal sealed class SceneSourceCollectionViewer(string title) : UITypeEditor
{
    public override UITypeEditorEditStyle GetEditStyle(ITypeDescriptorContext? context) => UITypeEditorEditStyle.Modal;

    public override object? EditValue(ITypeDescriptorContext? context, IServiceProvider provider, object? value)
    {
        if (value is not IList sources ||
            provider.GetService(typeof(IWindowsFormsEditorService)) is not IWindowsFormsEditorService service)
            return value;

        using var dialog = new Form
        {
            Text = title,
            StartPosition = FormStartPosition.CenterParent,
            MinimizeBox = false,
            ShowInTaskbar = false
        };
        dialog.ClientSize = dialog.LogicalToDeviceUnits(new Size(820, 540));
        dialog.MinimumSize = dialog.LogicalToDeviceUnits(new Size(480, 320));
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(10),
            ColumnCount = 2,
            RowCount = 4
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 36));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 64));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var members = new ListBox { Dock = DockStyle.Fill, IntegralHeight = false, HorizontalScrollbar = true };
        var heading = new Label { Name = "propertiesLabel", Dock = DockStyle.Fill, AutoEllipsis = true, UseMnemonic = false };
        var grid = new PropertyGrid { Dock = DockStyle.Fill, HelpVisible = true, PropertySort = PropertySort.Categorized };
        var selectedValue = new TextBox { Dock = DockStyle.Fill, ReadOnly = true, AccessibleName = "Selected property value" };
        var close = new Button { Text = "Close", AutoSize = true, Anchor = AnchorStyles.Right, DialogResult = DialogResult.OK };

        layout.Controls.Add(new Label { Text = "Members", AutoSize = true }, 0, 0);
        layout.Controls.Add(heading, 1, 0);
        layout.Controls.Add(members, 0, 1);
        layout.SetRowSpan(members, 2);
        layout.Controls.Add(grid, 1, 1);
        layout.Controls.Add(selectedValue, 1, 2);
        layout.Controls.Add(close, 1, 3);
        dialog.Controls.Add(layout);
        dialog.AcceptButton = close;
        dialog.CancelButton = close;

        // PropertyGrid can truncate long paths. Expose the full value for text selection and Ctrl+C.
        void ShowValue() => selectedValue.Text = grid.SelectedGridItem?.PropertyDescriptor is null
            ? string.Empty
            : grid.SelectedGridItem.Value?.ToString() ?? string.Empty;

        grid.SelectedGridItemChanged += (_, _) => ShowValue();
        members.SelectedIndexChanged += (_, _) =>
        {
            var source = members.SelectedItem;
            heading.Text = source is null ? string.Empty : $"{source} properties";
            grid.SelectedObject = source;
            ShowValue();
        };

        members.Items.AddRange(sources.Cast<object>().Select(source => new SourceView(source)).ToArray());

        if (members.Items.Count > 0)
            members.SelectedIndex = 0;
        else
            heading.Text = "No sources";

        ToolingAppearance.Apply(dialog);
        service.ShowDialog(dialog);
        return value;
    }

    private sealed class SourceView(object source) : CustomTypeDescriptor
    {
        public override object GetPropertyOwner(PropertyDescriptor? pd) => source;
        public override PropertyDescriptorCollection GetProperties() => GetProperties(null);

        public override PropertyDescriptorCollection GetProperties(Attribute[]? attributes) => new(
            TypeDescriptor.GetProperties(source, attributes).Cast<PropertyDescriptor>()
                .Select(field => TypeDescriptor.CreateProperty(source.GetType(), field, ReadOnlyAttribute.Yes))
                .ToArray(), readOnly: true);

        public override string ToString() => source switch
        {
            SceneTilesheetSourceDefinition sheet => string.IsNullOrWhiteSpace(sheet.Tilesheet) ? "(unnamed tilesheet)" : sheet.Tilesheet,
            SceneAnimationSourceDefinition cycle => string.IsNullOrWhiteSpace(cycle.AnimationKey) ? "(unnamed animation)" : cycle.AnimationKey,
            SceneSpriteSourceDefinition sprite => string.IsNullOrWhiteSpace(sprite.TemplateKey) ? "(unnamed template)" : sprite.TemplateKey,
            _ => "(unknown source)"
        };
    }
}
