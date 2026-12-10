using Gondwana.Assets;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms.Dpi;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;

namespace Gondwana.Tooling.Studio.Tilesheets.WinForms;

public sealed partial class TilesheetEditorControl
{
    internal ResourceDragData<TilesheetFrameDrag>? CreateTilesheetDrag()
    {
        if (Document.IsDirty || string.IsNullOrWhiteSpace(Document.Definition.Name))
            return null;

        var location = Document.PackedLocation;

        if (location is null && Document.FilePath is { } path)
            location = new AssetLocation(AssetTypes.TilesheetDefinition, path);

        if (location is null)
            return null;

        if (SelectedRegion is { } region && _viewport.SelectedFrame is { } coordinates &&
            _framePreview.SelectedFrameBounds is not null && CreateFrameDrag(region, coordinates) is { } frame)
        {
            return new(frame);
        }

        // A saved definition can have no frame regions yet. Source browsers only
        // need its logical member; assignment targets must not invent a frame.
        return ResourceDragData.CreateTilesheetSource(new ResourceAddress(location, Document.Definition.Name));
    }

    private ToolStripControlHost CreateTilesheetDragHandle()
    {
        var label = new Label
        {
            Text = "Drag tilesheet",
            AccessibleName = "Drag tilesheet",
            AutoSize = true,
            Cursor = Cursors.Hand,
            TextAlign = ContentAlignment.MiddleRight,
            ImageAlign = ContentAlignment.MiddleLeft
        };

        var image = ToolingIconResources.TryCreateBitmap(
            IconProvider.Icons8,
            "icons8-small-icons.png",
            ToolbarSizing.Pixels(16, label.DeviceDpi));

        if (image is not null)
        {
            Size textSize = label.GetPreferredSize(Size.Empty);
            label.AutoSize = false;

            label.Size = new Size(
                textSize.Width + image.Width + ToolbarSizing.Pixels(6, label.DeviceDpi),
                Math.Max(textSize.Height, image.Height));

            label.Image = image;
            label.Disposed += (_, _) => image.Dispose();
        }

        var handle = new ToolStripControlHost(label)
        {
            Name = "DragTilesheet",
            AccessibleName = "Drag tilesheet",
            ControlAlign = ContentAlignment.MiddleCenter,
            ToolTipText = "Save the GTS, then drag its selected tilesheet to a source list. Frame targets use the selected frame."
        };

        if (image is not null)
        {
            handle.AutoSize = false;
            handle.Size = label.Size;
        }

        Rectangle threshold = Rectangle.Empty;
        ResourceDragData<TilesheetFrameDrag>? pending = null;

        label.MouseDown += (_, e) =>
        {
            pending = e.Button == MouseButtons.Left ? CreateTilesheetDrag() : null;

            if (pending is null)
                return;

            var size = SystemInformation.DragSize;

            threshold = new Rectangle(
                e.X - size.Width / 2,
                e.Y - size.Height / 2,
                size.Width,
                size.Height);

            label.Capture = true;
        };

        label.MouseMove += (_, e) =>
        {
            if (pending is not { } candidate || e.Button != MouseButtons.Left || threshold.Contains(e.Location))
                return;

            pending = null;
            label.Capture = false;

            if (!CommitEdits())
                return;

            var drag = CreateTilesheetDrag();

            if (drag is null || drag.Address != candidate.Address || drag.Payload != candidate.Payload)
                return;

            label.DoDragDrop(drag, DragDropEffects.Copy);
        };

        label.MouseUp += (_, _) => pending = null;

        label.MouseCaptureChanged += (_, _) =>
        {
            if (!label.Capture)
                pending = null;
        };

        return handle;
    }
}
