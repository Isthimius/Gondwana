using System.Runtime.InteropServices;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;

namespace Gondwana.Tooling.Studio.WinForms.Panels;

internal sealed class DependencyResultsTree : TreeView
{
    // TextBoxControl also breaks an unspaced path that is wider than the available line.
    private const TextFormatFlags Wrap = TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding |
                                         TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl;
    private bool _reflowQueued;

    internal sealed class DiagnosticNode(string prefix, string detail, string iconKey) : TreeNode($"{prefix} {detail}")
    {
        internal string Prefix { get; } = prefix;
        internal string Detail { get; } = detail;
        internal string IconKey { get; } = iconKey;
    }

    internal DependencyResultsTree()
    {
        DrawMode = TreeViewDrawMode.OwnerDrawText;
        ClientSizeChanged += (_, _) => QueueReflow();
        FontChanged += (_, _) => QueueReflow();
        DpiChangedAfterParent += (_, _) => QueueReflow();
        HandleCreated += (_, _) => QueueReflow();
        AfterExpand += (_, _) => QueueReflow();
        AfterCollapse += (_, _) => QueueReflow();
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var parameters = base.CreateParams;
            parameters.Style |= 0x8000; // TVS_NOHSCROLL keeps native vertical scrolling.
            return parameters;
        }
    }

    internal void QueueReflow()
    {
        if (_reflowQueued || !IsHandleCreated || Disposing || IsDisposed)
            return;

        _reflowQueued = true;
        BeginInvoke(() =>
        {
            _reflowQueued = false;

            if (!IsHandleCreated || Disposing || IsDisposed || ClientSize.Width <= 0)
                return;

            using var graphics = CreateGraphics();
            BeginUpdate();

            try
            {
                SizeRows(graphics, Nodes);
            }
            finally
            {
                EndUpdate();
            }
        });
    }

    private void SizeRows(Graphics graphics, TreeNodeCollection nodes)
    {
        foreach (TreeNode node in nodes)
        {
            var bounds = node.Bounds;
            var left = bounds.IsEmpty
                ? (node.Level + 1) * Indent + (ImageList?.ImageSize.Width ?? 0)
                : bounds.Left;
            var area = TextArea(node, left, 0, 0);
            var detail = DetailArea(graphics, node, area, out _);
            int height = detail.Top + MeasureDetail(graphics, node, detail.Width);
            int units = Math.Max(1, (height + ItemHeight - 1) / ItemHeight);

            if (bounds.Height != units * ItemHeight)
            {
                var item = new TreeItem { Mask = 0x0080, Handle = node.Handle, Integral = units }; // TVIF_INTEGRAL
                SendMessageW(Handle, 0x113F, 0, ref item); // TVM_SETITEMW
            }

            if (node.IsExpanded)
                SizeRows(graphics, node.Nodes);
        }
    }

    private Rectangle TextArea(TreeNode node, int left, int top, int bottom)
    {
        if (node is DiagnosticNode && ImageList is { } images)
            left -= images.ImageSize.Width;

        return Rectangle.FromLTRB(left, top, ClientSize.Width - LogicalToDeviceUnits(2), bottom);
    }

    private Rectangle DetailArea(Graphics graphics, TreeNode node, Rectangle area, out int iconX)
    {
        iconX = 0;

        if (node is not DiagnosticNode diagnostic || ImageList is not { } images)
            return area;

        int gap = LogicalToDeviceUnits(2);
        iconX = area.Left + TextRenderer.MeasureText(graphics, diagnostic.Prefix, Font, Size.Empty,
            TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width + gap;
        int left = iconX + images.ImageSize.Width + gap;

        // With very little room beside the icon, start the detail on the next line.
        return area.Right - left < Font.Height
            ? Rectangle.FromLTRB(area.Left, area.Top + ItemHeight, area.Right, area.Bottom)
            : Rectangle.FromLTRB(left, area.Top, area.Right, area.Bottom);
    }

    private int MeasureDetail(Graphics graphics, TreeNode node, int width) => width <= 0
        ? 0
        : TextRenderer.MeasureText(graphics, DetailText(node), Font, new Size(width, int.MaxValue), Wrap).Height;

    private static string DetailText(TreeNode node) => node is DiagnosticNode diagnostic ? diagnostic.Detail : node.Text;

    protected override void OnDrawNode(DrawTreeNodeEventArgs e)
    {
        if (e.Node is not { } node)
            return;

        var area = TextArea(node, node.Bounds.Left, e.Bounds.Top, e.Bounds.Bottom);

        if (area.Width <= 0)
            return;

        var detail = DetailArea(e.Graphics, node, area, out int iconX);
        var palette = ToolingAppearance.Palette;
        bool selected = node == SelectedNode && (Focused || !HideSelection);
        var foreground = selected ? palette.SelectionForeground :
            Enabled && !node.ForeColor.IsEmpty ? node.ForeColor : ForeColor;
        var background = selected ? palette.Selection : palette.Background;
        var highlight = Rectangle.FromLTRB(area.Left, area.Top, Math.Min(area.Right, e.Bounds.Right), area.Bottom);
        using var brush = new SolidBrush(background);
        e.Graphics.FillRectangle(brush, highlight);

        int offset = Math.Max(0, (detail.Height - MeasureDetail(e.Graphics, node, detail.Width)) / 2);

        if (ImageList is { } images)
        {
            int textTop = area.Top + (area.Top == detail.Top ? offset : 0);
            int iconTop = Math.Max(area.Top, textTop + (Font.Height - images.ImageSize.Height) / 2);

            if (node is DiagnosticNode diagnostic)
            {
                var prefix = new Rectangle(area.Left, textTop, iconX - area.Left, ItemHeight);
                TextRenderer.DrawText(e.Graphics, diagnostic.Prefix, Font, prefix, foreground,
                    TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
                images.Draw(e.Graphics, iconX, iconTop, images.Images.IndexOfKey(diagnostic.IconKey));
            }
            else if (area.Height > ItemHeight && node.ImageKey.Length > 0)
            {
                // The native tree centers its icon across the entire multiline row.
                int imageLeft = area.Left - images.ImageSize.Width;
                e.Graphics.FillRectangle(brush, imageLeft, area.Top, images.ImageSize.Width, area.Height);
                images.Draw(e.Graphics, imageLeft, iconTop, images.Images.IndexOfKey(node.ImageKey));
            }
        }

        detail = Rectangle.FromLTRB(detail.Left, detail.Top + offset, detail.Right, detail.Bottom);
        TextRenderer.DrawText(e.Graphics, DetailText(node), Font, detail, foreground, Wrap);

        if (selected && Focused)
            ControlPaint.DrawFocusRectangle(e.Graphics, highlight, foreground, background);
    }

    // WinForms exposes a single ItemHeight. The native TVITEMEXW.iIntegral field
    // reserves multiples of that height per node, including native hit testing.
    [StructLayout(LayoutKind.Sequential)]
    private struct TreeItem
    {
        public uint Mask;
        public nint Handle;
        public uint State;
        public uint StateMask;
        public nint Text;
        public int TextLength;
        public int Image;
        public int SelectedImage;
        public int Children;
        public nint Parameter;
        public int Integral;
        public uint ExtendedState;
        public nint Window;
        public int ExpandedImage;
        public int Reserved;
    }

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern nint SendMessageW(nint window, uint message, nuint wParam, ref TreeItem item);
}
