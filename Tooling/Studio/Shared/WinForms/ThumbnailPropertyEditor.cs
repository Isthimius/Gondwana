using System.ComponentModel;
using System.Drawing.Design;
using System.Drawing.Drawing2D;
using System.Windows.Forms.Design;
using Gondwana.Tooling.Animations.Editing;
using Gondwana.Tooling.Studio.Shared.WinForms.Dpi;

namespace Gondwana.Tooling.Studio.Shared.WinForms;

/// <summary>Property adapters supply their own logical values and borrow already-loaded source artwork.</summary>
internal interface IThumbnailPropertySource
{
    bool ThumbnailContextIsCurrent { get; }
    ThumbnailChoices GetThumbnailChoices(string propertyName, object? current);
    FramePreview? GetThumbnailPreview(string propertyName, object? value);
}

internal readonly record struct ThumbnailChoice(object? Value, string Text, FramePreview? Preview, bool CanSelect = true);

/// <summary>Indexed choices avoid allocating thumbnails or model values for every source frame.</summary>
internal abstract class ThumbnailChoices
{
    // Native LVS_OWNERDATA lists reject larger item counts.
    internal const int MaximumCount = 100_000_000;
    internal abstract int Count { get; }
    internal abstract ThumbnailChoice this[int index] { get; }
    internal abstract int IndexOf(object? value);
}

/// <summary>Selection stays detached until a click or Enter; arrows, Escape, and dismissing the dropdown do not edit a document.</summary>
internal sealed class ThumbnailPropertyEditor : UITypeEditor
{
    public override bool IsDropDownResizable => true;

    // PropertyGrid caches these capabilities, even while an editor is refreshing its choices.
    public override UITypeEditorEditStyle GetEditStyle(ITypeDescriptorContext? context) =>
        context?.Instance is IThumbnailPropertySource
            ? UITypeEditorEditStyle.DropDown
            : UITypeEditorEditStyle.None;

    public override bool GetPaintValueSupported(ITypeDescriptorContext? context) =>
        context?.Instance is IThumbnailPropertySource;

    public override object? EditValue(ITypeDescriptorContext? context, IServiceProvider provider, object? value)
    {
        if (context?.Instance is not IThumbnailPropertySource { ThumbnailContextIsCurrent: true } source ||
            context.PropertyDescriptor is not { } property ||
            provider.GetService(typeof(IWindowsFormsEditorService)) is not IWindowsFormsEditorService service)
            return value;

        var choices = source.GetThumbnailChoices(property.Name, value);
        using var dropdown = new ThumbnailChoiceList(choices, choices.IndexOf(value), service.CloseDropDown);
        service.DropDownControl(dropdown);

        if (dropdown.AcceptedIndex is not { } index || !source.ThumbnailContextIsCurrent)
            return value;

        var choice = choices[index];

        if (!choice.CanSelect)
            return value;

        // PropertyGrid skips equal values, but an explicit choice can also change
        // the preview or clear an animation. Return the original reference so
        // the grid cannot commit this accepted choice a second time.
        if (Equals(choice.Value, value))
        {
            property.SetValue(context.Instance, choice.Value);
            return value;
        }

        return choice.Value;
    }

    public override void PaintValue(PaintValueEventArgs e)
    {
        if (e.Context?.Instance is IThumbnailPropertySource { ThumbnailContextIsCurrent: true } source &&
            e.Context.PropertyDescriptor is { } property)
            PaintThumbnail(e.Graphics, e.Bounds, source.GetThumbnailPreview(property.Name, e.Value));
    }

    internal static void PaintThumbnail(Graphics graphics, Rectangle bounds, FramePreview? preview)
    {
        if (bounds.Width <= 0 || bounds.Height <= 0)
            return;

        var palette = ToolingAppearance.Palette;
        using var light = new SolidBrush(palette.Surface);
        using var dark = new SolidBrush(palette.Hover);
        int cell = Math.Max(2, Math.Min(bounds.Width, bounds.Height) / 4);

        for (int y = 0; y < bounds.Height; y += cell)
        {
            for (int x = 0; x < bounds.Width; x += cell)
            {
                graphics.FillRectangle((x / cell + y / cell) % 2 == 0 ? light : dark,
                    bounds.X + x, bounds.Y + y, Math.Min(cell, bounds.Width - x), Math.Min(cell, bounds.Height - y));
            }
        }

        if (preview is not { } frame || frame.SourceBounds.Width <= 0 || frame.SourceBounds.Height <= 0)
            return;

        float scale = Math.Min((float)bounds.Width / frame.SourceBounds.Width, (float)bounds.Height / frame.SourceBounds.Height);
        var size = new Size(Math.Max(1, (int)Math.Round(frame.SourceBounds.Width * scale)),
            Math.Max(1, (int)Math.Round(frame.SourceBounds.Height * scale)));
        var destination = new Rectangle(bounds.X + (bounds.Width - size.Width) / 2,
            bounds.Y + (bounds.Height - size.Height) / 2, size.Width, size.Height);
        var state = graphics.Save();

        try
        {
            graphics.SetClip(bounds, CombineMode.Intersect);
            graphics.InterpolationMode = InterpolationMode.NearestNeighbor;
            graphics.PixelOffsetMode = PixelOffsetMode.Half;
            graphics.DrawImage(frame.Image, destination, frame.SourceBounds, GraphicsUnit.Pixel);
        }
        finally
        {
            graphics.Restore(state);
        }
    }
}

/// <summary>Virtual rows borrow source artwork only while drawing, including after source reloads or removal.</summary>
internal sealed class ThumbnailChoiceList : ListView
{
    private readonly ThumbnailChoices _choices;
    private readonly Action _close;
    private readonly ImageList _rowHeight;
    private readonly Bitmap _rowHeightImage;
    private readonly int _initialIndex;
    internal int? AcceptedIndex { get; private set; }
    internal ThumbnailChoices Choices => _choices;

    internal ThumbnailChoiceList(ThumbnailChoices choices, int selectedIndex, Action close)
    {
        _choices = choices;
        _initialIndex = selectedIndex;
        _close = close;
        View = View.Details;
        HeaderStyle = ColumnHeaderStyle.None;
        OwnerDraw = true;
        VirtualMode = true;
        MultiSelect = false;
        FullRowSelect = true;
        HideSelection = false;
        BorderStyle = BorderStyle.None;
        ShowItemToolTips = true;
        AccessibleName = "Source choices";
        int rowSize = ToolbarSizing.Pixels(44, DeviceDpi);
        _rowHeight = new ImageList { ImageSize = new(1, rowSize), ColorDepth = ColorDepth.Depth32Bit };
        _rowHeightImage = new Bitmap(1, rowSize);
        // ImageList reads the original bitmap when the native list handle is created.
        // Keep it alive with the dropdown instead of disposing it after Images.Add.
        _rowHeight.Images.Add(_rowHeightImage);

        SmallImageList = _rowHeight;
        Size = new(ToolbarSizing.Pixels(520, DeviceDpi), Math.Min(8, Math.Max(2, choices.Count)) * (rowSize + 2));
        Columns.Add(string.Empty, ClientSize.Width);
        VirtualListSize = choices.Count;
        ToolingAppearance.Apply(this);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);

        if (_initialIndex >= 0 && _initialIndex < VirtualListSize)
        {
            Items[_initialIndex].Selected = true;
            Items[_initialIndex].Focused = true;
            EnsureVisible(_initialIndex);
        }
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);

        if (Columns.Count > 0)
            Columns[0].Width = ClientSize.Width;
    }

    protected override void OnRetrieveVirtualItem(RetrieveVirtualItemEventArgs e)
    {
        var choice = _choices[e.ItemIndex];
        e.Item = new ListViewItem(choice.Text) { ImageIndex = 0, ToolTipText = choice.Text };
        base.OnRetrieveVirtualItem(e);
    }

    protected override void OnDrawSubItem(DrawListViewSubItemEventArgs e)
    {
        if (e.Item is not { } item)
            return;

        var choice = _choices[e.ItemIndex];
        var palette = ToolingAppearance.Palette;
        bool selected = item.Selected;
        using var background = new SolidBrush(selected ? palette.Selection : palette.Background);
        e.Graphics.FillRectangle(background, e.Bounds);
        int padding = ToolbarSizing.Pixels(4, DeviceDpi);
        int size = Math.Max(1, e.Bounds.Height - 2 * padding);
        var thumbnail = new Rectangle(e.Bounds.X + padding, e.Bounds.Y + padding, size, size);
        ThumbnailPropertyEditor.PaintThumbnail(e.Graphics, thumbnail, choice.Preview);
        var caption = Rectangle.FromLTRB(thumbnail.Right + 2 * padding, e.Bounds.Top,
            e.Bounds.Right - padding, e.Bounds.Bottom);

        TextRenderer.DrawText(e.Graphics, choice.Text, Font, caption,
            selected ? palette.SelectionForeground : palette.Foreground,
            TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

        if (item.Focused && Focused)
            ControlPaint.DrawFocusRectangle(e.Graphics, e.Bounds);

        base.OnDrawSubItem(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);

        if (e.Button == MouseButtons.Left && HitTest(e.Location).Item is { } item)
            Accept(item.Index);
    }

    protected override bool IsInputKey(Keys keyData) =>
        (keyData & Keys.KeyCode) is Keys.Enter or Keys.Escape || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape)
        {
            e.Handled = true;
            e.SuppressKeyPress = true;
            _close();
            return;
        }

        if (e.KeyCode == Keys.Enter && SelectedIndices.Count == 1)
        {
            e.Handled = true;
            e.SuppressKeyPress = true;
            Accept(SelectedIndices[0]);
            return;
        }

        base.OnKeyDown(e);
    }

    private void Accept(int index)
    {
        if (!_choices[index].CanSelect)
            return;

        AcceptedIndex = index;
        _close();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            SmallImageList = null;
            _rowHeight.Dispose();
            _rowHeightImage.Dispose();
        }

        base.Dispose(disposing);
    }
}
