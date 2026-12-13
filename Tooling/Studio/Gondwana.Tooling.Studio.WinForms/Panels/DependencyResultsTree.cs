using Gondwana.Tooling.Studio.Shared.WinForms.Theming;

namespace Gondwana.Tooling.Studio.WinForms.Panels;

internal sealed class DependencyResultsTree : TreeView
{
    internal sealed class DiagnosticNode(string prefix, string detail, string iconKey) : TreeNode($"{prefix} {detail}")
    {
        internal string Prefix { get; } = prefix;
        internal string Detail { get; } = detail;
        internal string IconKey { get; } = iconKey;
    }

    protected override void OnDrawNode(DrawTreeNodeEventArgs e)
    {
        if (e.Node is not DiagnosticNode node || ImageList is not { } images)
        {
            base.OnDrawNode(e);
            return;
        }

        // The native item already reserves an image slot before the text. Move the
        // prefix into that space so scrolling, hit testing and the accessible label
        // still use the full, unmodified node text.
        var iconSize = images.ImageSize;
        var bounds = Rectangle.FromLTRB(e.Bounds.Left - iconSize.Width, e.Bounds.Top, e.Bounds.Right, e.Bounds.Bottom);
        var palette = ToolingAppearance.Palette;
        bool selected = node == SelectedNode && (Focused || !HideSelection);
        var foreground = selected ? palette.SelectionForeground : ForeColor;
        var background = selected ? palette.Selection : palette.Background;
        using var brush = new SolidBrush(background);
        e.Graphics.FillRectangle(brush, bounds);

        const TextFormatFlags flags = TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding |
                                      TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter;
        var prefixWidth = TextRenderer.MeasureText(e.Graphics, node.Prefix, Font, Size.Empty, flags).Width;
        int gap = LogicalToDeviceUnits(2);
        int iconX = bounds.Left + prefixWidth + gap;
        TextRenderer.DrawText(e.Graphics, node.Prefix, Font, bounds, foreground, flags);
        int iconY = bounds.Top + (bounds.Height - iconSize.Height) / 2;
        images.Draw(e.Graphics, iconX, iconY, images.Images.IndexOfKey(node.IconKey));

        var detailBounds = Rectangle.FromLTRB(iconX + iconSize.Width + gap, bounds.Top, bounds.Right, bounds.Bottom);
        TextRenderer.DrawText(e.Graphics, node.Detail, Font, detailBounds, foreground, flags);

        if (selected && Focused)
            ControlPaint.DrawFocusRectangle(e.Graphics, bounds, foreground, background);
    }
}
