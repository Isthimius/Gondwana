using System.ComponentModel;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms.Dpi;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;

namespace Gondwana.Tooling.Studio.WinForms;

/// <summary>Chooses which loose files may move before Studio prepares a review.</summary>
internal sealed class PackAllScopeDialog : Form
{
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal string WorkingDirectory { get; }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal CheckBox IncludeSubdirectories { get; } = new()
    {
        Text = "Include subdirectories",
        AutoSize = true,
        Checked = false
    };

    internal PackAllScopeDialog(string directory, int dpi)
    {
        int Px(int logical) => ToolbarSizing.Pixels(logical, dpi);

        WorkingDirectory = directory;
        Text = "Pack All";
        Icon = ToolingBranding.CreateIcon();
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoScaleMode = AutoScaleMode.None;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;

        var layout = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            Padding = new Padding(Px(14))
        };

        Label Description(string text) => new()
        {
            Text = text,
            AutoSize = true,
            UseMnemonic = false,
            MaximumSize = new Size(Px(480), 0),
            Margin = new Padding(Px(3), Px(3), Px(3), Px(10))
        };

        var buttons = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.RightToLeft,
            Anchor = AnchorStyles.Right,
            WrapContents = false
        };

        var choose = new Button { Text = "Choose GAF…", AutoSize = true, DialogResult = DialogResult.OK };
        var cancel = new Button { Text = "Cancel", AutoSize = true, DialogResult = DialogResult.Cancel };
        ToolbarGlyphs.SetEditingGlyph(cancel, ToolbarGlyphs.EditingCommand.Cancel);
        buttons.Controls.AddRange([cancel, choose]);
        layout.Controls.Add(Description($"Move loose assets from this Working Directory\n{directory}"));
        layout.Controls.Add(IncludeSubdirectories);
        layout.Controls.Add(Description(
            "Choose a GAF for files in the working directory. If you include subdirectories, each folder " +
            "with files to move gets its own GAF, such as art\\art.gaf. One password choice applies to all " +
            "new GAFs. Studio always checks nested references. Review changes before anything moves."));
        layout.Controls.Add(buttons);
        Controls.Add(layout);
        AcceptButton = choose;
        CancelButton = cancel;
        ToolingAppearance.Apply(this);
    }
}
