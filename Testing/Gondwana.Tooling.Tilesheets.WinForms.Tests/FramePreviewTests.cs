using Gondwana.Drawing;
using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Physics.Collisions;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.Tilesheets.WinForms.Editing;

namespace Gondwana.Tooling.Studio.Tilesheets.WinForms.Tests;

public sealed partial class EditorInteractionTests
{
    [Fact]
    public void FramePreview_DrawsOnlySelectedPixelsWithMarginsAndPadding() => RunSta(() =>
    {
        using var image = new Bitmap(80, 40);
        using var graphics = Graphics.FromImage(image);
        graphics.Clear(Color.Red);
        graphics.FillRectangle(Brushes.Blue, 27, 7, 10, 10);
        image.SetPixel(32, 12, Color.Transparent);

        var region = new TilesheetRegionDefinition
        {
            Area = new Rectangle(10, 2, 60, 30),
            RegionMargin = new Spacing(2, 3, 2, 3),
            TilePadding = new Spacing(1, 2, 3, 1),
            TileSize = new Size(10, 10)
        };

        using var preview = new ImageViewport(selectedFrameOnly: true)
        {
            Image = image,
            SelectedRegion = region,
            SelectedFrame = new Point(1, 0),
            Size = new Size(160, 160)
        };

        preview.Overlays.Clear();
        preview.SetZoom(4);
        Assert.Equal(new Rectangle(27, 7, 10, 10), preview.SelectedFrameBounds);
        using var rendered = RenderPreview(preview);
        Assert.Equal(40 * 40 - 4 * 4, CountPixels(rendered, Color.Blue));
        Assert.Equal(0, CountPixels(rendered, Color.Red));

        preview.SelectedFrame = null;
        preview.UpdateExtent();
        using var empty = RenderPreview(preview);
        Assert.Equal(0, CountPixels(empty, Color.Blue));
        Assert.Equal(Size.Empty, preview.AutoScrollMinSize);

        preview.SelectedFrame = new Point(int.MaxValue, 0);
        preview.UpdateExtent();
        Assert.Null(preview.SelectedFrameBounds);
        Assert.Empty(region.Frames);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Overhang_OutlinesTowerFootprintInsideFullFrame(bool selectedFrameOnly) => RunSta(() =>
    {
        using var image = new Bitmap(128, 256);
        var region = new TilesheetRegionDefinition
        {
            Area = new Rectangle(Point.Empty, image.Size),
            TileSize = new Size(128, 200),
            RegionMargin = new Spacing(0, 32, 0, 24),
            Overhang = new Spacing(0, 72, 0, 0)
        };

        using var preview = new ImageViewport(selectedFrameOnly)
        {
            Image = image,
            Definition = new TilesheetDefinition { Regions = [region] },
            SelectedRegion = region,
            SelectedFrame = Point.Empty,
            Size = new Size(256, 320)
        };

        var frame = new Rectangle(0, 32, 128, 200);
        Assert.Equal(frame, preview.SelectedFrameBounds);
        var geometry = FrameOverlayGeometry.Create(region, frame, null);
        Assert.Equal(new RectangleF(0, 104, 128, 128), geometry.Overhang);
        Assert.Equal((RectangleF)frame, geometry.VisibleBounds(_ => true));

        preview.SetZoom(1);
        using var rendered = RenderPreview(preview);
        int frameTop = selectedFrameOnly ? (preview.ClientSize.Height - frame.Height) / 2 : frame.Top;
        var footprintEdge = new Rectangle(0, frameTop + 72 - 1, rendered.Width, 3);
        using var strip = rendered.Clone(footprintEdge, rendered.PixelFormat);
        Assert.True(CountPixels(strip, preview.Colors[OverlayKind.Overhang]) > 0);

        preview.Fit();
        float zoom = preview.Zoom;
        preview.Overlays.Remove("Overhang");
        preview.Fit();
        Assert.Equal(zoom, preview.Zoom);
    });

    [Fact]
    public void FramePreview_FitsOutwardOverlaysAndUsesFrameCollisionOverrides() => RunSta(() =>
    {
        using var image = new Bitmap(40, 20);
        var region = new TilesheetRegionDefinition
        {
            Area = new Rectangle(0, 0, 40, 20),
            TileSize = new Size(20, 20),
            CollisionAdjust = new CollisionAdjust(-10, -10, -10, -10),
            Frames = [new() { XTile = 1, YTile = 0, CollisionAdjust = new CollisionAdjust(2, 2, 2, 2) }]
        };

        using var preview = new ImageViewport(selectedFrameOnly: true)
        {
            Image = image,
            SelectedRegion = region,
            SelectedFrame = Point.Empty,
            Size = new Size(200, 200)
        };

        preview.Overlays.Clear();
        preview.Overlays.Add("Collision");
        preview.Fit();
        float inheritedZoom = preview.Zoom;
        var collisionColor = preview.Colors[OverlayKind.Collision];
        using var inherited = RenderPreview(preview);
        Assert.True(CountPixels(inherited, collisionColor) > 0);
        Assert.True(preview.AutoScrollMinSize.Width < preview.ClientSize.Width);
        Assert.True(preview.AutoScrollMinSize.Height < preview.ClientSize.Height);

        preview.SelectedFrame = new Point(1, 0);
        preview.UpdateExtent();
        Assert.True(preview.Zoom > inheritedZoom);
        float overrideZoom = preview.Zoom;
        preview.Size = new Size(300, 300);
        Assert.True(preview.Zoom > overrideZoom);
        Assert.True(preview.IsFit);

        preview.SetZoom(2);
        preview.Size = new Size(250, 250);
        Assert.Equal(2, preview.Zoom);
        preview.Overlays.Clear();
        preview.UpdateExtent();
        using var hidden = RenderPreview(preview);
        Assert.Equal(0, CountPixels(hidden, collisionColor));
        Assert.Single(region.Frames);
    });

    [Fact]
    public void FramePreview_FollowsSelectionAndReloadWithIndependentViewControls() => RunSta(() =>
    {
        var document = TilesheetDocument.Open(Path.Combine(AppContext.BaseDirectory, "assets", "forest.gts"));
        string before = TilesheetDefinitionSerializer.Instance.ToJson(document.Definition);
        using var host = Show(document);
        var editor = host.Editor;
        var image = Field<ImageViewport>(editor, "_viewport");
        var preview = Field<ImageViewport>(editor, "_framePreview");
        var tools = Descendants(host).OfType<ToolStrip>().Single(strip => strip.Name == "GtsPreviewToolbar");
        var zoom = tools.Items.OfType<ToolStripComboBox>().Single();
        Assert.True(editor.IsPaneVisible("Preview"));
        Assert.Equal("Fit", zoom.Text);
        Assert.Same(image.Image, preview.Image);

        image.Fit();
        var region = document.Definition.Regions.Last();
        var bounds = FrameGeometry.Bounds(region, 0, 0);
        Click(image, new PointF(bounds.X + bounds.Width / 2f, bounds.Y + bounds.Height / 2f));
        Assert.Same(region, preview.SelectedRegion);
        Assert.Equal(bounds, preview.SelectedFrameBounds);

        document.Edit(region, "Subdivide frame", () => region.TileSize = new Size(7, 7));
        Application.DoEvents();
        var column = Field<NumericUpDown>(editor, "_column");
        var row = Field<NumericUpDown>(editor, "_row");
        column.Value = column.Maximum;
        row.Value = row.Maximum;
        Assert.Equal(new Point(2, 2), preview.SelectedFrame);
        Assert.Equal(new Rectangle(bounds.X + 14, bounds.Y + 14, 7, 7), preview.SelectedFrameBounds);
        document.History.Undo();
        Application.DoEvents();
        region = preview.SelectedRegion!;

        float imageZoom = image.Zoom;
        zoom.SelectedItem = "200%";
        tools.Items.Cast<ToolStripItem>().Single(item => item.Name == "ZoomIn").PerformClick();
        Assert.Equal(2.5f, preview.Zoom);
        Assert.Equal("250%", zoom.Text);
        Assert.True(preview.ZoomWithMouseWheel(new Point(20, 20), -120, true));
        Assert.Equal("200%", zoom.Text);
        Assert.Equal(imageZoom, image.Zoom);

        var overlays = tools.Items.OfType<ToolStripDropDownButton>().Single();
        Assert.Equal(5, overlays.DropDownItems.Count);
        var collision = overlays.DropDownItems.OfType<ToolStripControlHost>()
            .SelectMany(item => Descendants(item.Control).OfType<CheckBox>())
            .Single(toggle => toggle.Text.StartsWith("Collision:"));

        collision.Checked = false;
        Assert.DoesNotContain("Collision", preview.Overlays);
        Assert.Contains("Collision", image.Overlays);
        Assert.False(document.IsDirty);
        Assert.Equal(before, TilesheetDefinitionSerializer.Instance.ToJson(document.Definition));

        var previousImage = preview.Image;
        editor.ReloadImage();
        Assert.NotSame(previousImage, preview.Image);
        Assert.Same(image.Image, preview.Image);
        Assert.Equal(2, preview.Zoom);
        Assert.False(document.IsDirty);

        // Geometry edits and undo replace model instances; the preview must rebind.
        document.Edit(region, "Empty grid", () => region.TileSize = Size.Empty);
        Application.DoEvents();
        Assert.Null(preview.SelectedFrame);
        Assert.Equal(Size.Empty, preview.AutoScrollMinSize);
        document.History.Undo();
        Application.DoEvents();
        Assert.NotNull(preview.SelectedFrameBounds);
        Assert.False(document.IsDirty);

        var other = document.AddDefinition();
        editor.SelectDefinition(other);
        editor.RefreshView();
        Assert.Null(preview.Image);
        Assert.Null(preview.SelectedFrame);
        Assert.Equal(Size.Empty, preview.AutoScrollMinSize);
    });

    private static Bitmap RenderPreview(ImageViewport preview)
    {
        preview.CreateControl();
        var rendered = new Bitmap(preview.Width, preview.Height);
        preview.DrawToBitmap(rendered, new Rectangle(Point.Empty, rendered.Size));
        return rendered;
    }

    private static int CountPixels(Bitmap image, Color color)
    {
        int count = 0;

        for (int y = 0; y < image.Height; y++)
        {
            for (int x = 0; x < image.Width; x++)
            {
                if (image.GetPixel(x, y).ToArgb() == color.ToArgb())
                    count++;
            }
        }

        return count;
    }
}
