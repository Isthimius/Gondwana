using Gondwana.Assets;
using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Tooling.Studio.Tilesheets.WinForms.Editing;

namespace Gondwana.Tooling.Studio.Tilesheets.WinForms.Tests;

public sealed partial class EditorInteractionTests
{
    /// <summary>The dropper samples original pixels through a masked, centered frame preview as one undoable edit.</summary>
    /// <param name="packed">Whether both the GTS and its image are packed in a GAF.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MaskDropperSamplesOriginalRgbaFromPreviewAndUndoesTogether(bool packed) => RunSta(() =>
        WithMaskPickingEditor(packed, host =>
        {
            var document = host.Document;
            var mask = document.Definition.Mask!;
            var viewport = Field<ImageViewport>(host.Editor, "_viewport");
            var preview = Field<ImageViewport>(host.Editor, "_framePreview");
            Field<NumericUpDown>(host.Editor, "_column").Value = 3;
            preview.SetZoom(8f);
            Application.DoEvents();
            Assert.Equal((byte)0, viewport.Image!.GetPixel(1, 0).A);
            Assert.False(document.IsDirty);

            StartMaskDropper(host);
            Assert.True(viewport.IsPickingColor);
            Assert.True(preview.IsPickingColor);
            Assert.NotSame(viewport.Image, preview.Image);
            Assert.Equal((byte)0, viewport.Image.GetPixel(3, 0).A);
            Assert.Equal((byte)1, preview.Image!.GetPixel(1, 0).A);
            AssertMaskPreviewCenterColor(preview, Color.FromArgb(19, 83, 167));
            Assert.False(document.IsDirty);
            Assert.False(document.History.CanUndo);

            var unmaskedPreview = preview.Image;
            Field<NumericUpDown>(host.Editor, "_column").Value = 1;
            Application.DoEvents();
            Assert.Same(unmaskedPreview, preview.Image);

            PressMaskViewport(preview, Point.Empty);
            Assert.True(preview.IsPickingColor);
            Assert.False(document.History.CanUndo);

            var center = new Point(preview.ClientSize.Width / 2, preview.ClientSize.Height / 2);
            Assert.True(preview.TryGetSourcePixel(center, out var pixel));
            Assert.Equal(new Point(1, 0), pixel);
            PressMaskViewport(preview, center);

            Assert.Equal(((byte)23, (byte)109, (byte)241, (byte)1), MaskComponents(mask));
            Assert.Equal((byte)255, mask.Tolerance);
            Assert.False(viewport.IsPickingColor);
            Assert.False(preview.IsPickingColor);
            Assert.Same(viewport.Image, preview.Image);
            Assert.Equal((byte)0, preview.Image!.GetPixel(3, 0).A);
            Assert.True(document.IsDirty);

            document.History.Undo();
            Application.DoEvents();
            Assert.Equal(((byte)1, (byte)2, (byte)3, (byte)117), MaskComponents(mask));
            Assert.Equal((byte)255, mask.Tolerance);
            Assert.False(document.History.CanUndo);
            Assert.False(document.IsDirty);

            AssertOrdinaryFrameClick(host);
        }));

    /// <summary>Escape and right click cancel without changing the mask or consuming later frame clicks.</summary>
    /// <param name="escape">Whether cancellation is through Escape instead of right click.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MaskDropperCancellationLeavesDocumentAndFrameSelectionIntact(bool escape) => RunSta(() =>
        WithMaskPickingEditor(false, host =>
        {
            var before = host.Document.SerializePacked();
            var viewport = Field<ImageViewport>(host.Editor, "_viewport");
            var preview = Field<ImageViewport>(host.Editor, "_framePreview");
            var maskedPreview = viewport.Image;
            StartMaskDropper(host);
            Assert.True(preview.IsPickingColor);
            Assert.NotSame(maskedPreview, preview.Image);
            Assert.Equal((byte)255, preview.Image!.GetPixel(3, 0).A);
            Assert.False(host.Document.IsDirty);

            if (escape)
            {
                object[] arguments = [default(Message), Keys.Escape];

                Assert.True((bool)typeof(ImageViewport).GetMethod("ProcessCmdKey", PrivateInstance)!
                    .Invoke(preview, arguments)!);
            }
            else
                PressMaskViewport(preview, new Point(10, 10), MouseButtons.Right);

            Application.DoEvents();
            Assert.False(preview.IsPickingColor);
            Assert.False(viewport.IsPickingColor);
            Assert.Same(maskedPreview, preview.Image);
            Assert.Equal((byte)0, preview.Image!.GetPixel(3, 0).A);
            Assert.Equal(before, host.Document.SerializePacked());
            Assert.False(host.Document.History.CanUndo);
            Assert.False(host.Document.IsDirty);
            AssertOrdinaryFrameClick(host);
        }));

    /// <summary>Switching definitions cancels the active sample so a later click cannot edit either member.</summary>
    [Fact]
    public void MaskDropperCancelsWhenDefinitionChanges() => RunSta(() =>
        WithMaskPickingEditor(false, host =>
        {
            var before = host.Document.SerializePacked();
            var preview = Field<ImageViewport>(host.Editor, "_framePreview");
            StartMaskDropper(host);
            Field<ComboBox>(host.Editor, "_paneDefinitions").SelectedItem = host.Document.Definitions[1];
            Application.DoEvents();
            Assert.Same(host.Document.Definitions[1], host.Document.Definition);
            Assert.False(preview.IsPickingColor);
            Assert.False(Field<ImageViewport>(host.Editor, "_viewport").IsPickingColor);
            Assert.Same(Field<ImageViewport>(host.Editor, "_viewport").Image, preview.Image);
            Assert.Equal((byte)0, preview.Image!.GetPixel(3, 0).A);

            PressMaskViewport(
                preview,
                new Point(preview.ClientSize.Width / 2, preview.ClientSize.Height / 2));

            Assert.Equal(before, host.Document.SerializePacked());
            Assert.False(host.Document.History.CanUndo);
            Assert.False(host.Document.IsDirty);
            AssertOrdinaryFrameClick(host);
        }));

    /// <summary>Source picking follows centered and scrolled frame geometry and rejects padding outside the frame.</summary>
    [Fact]
    public void MaskPixelMappingHonorsFrameOriginZoomAndScrolling() => RunSta(() =>
    {
        using var image = new Bitmap(160, 120);

        var region = new TilesheetRegionDefinition
        {
            Area = new Rectangle(40, 24, 64, 32),
            TileSize = new Size(32, 32)
        };

        using var viewport = new ImageViewport(selectedFrameOnly: true)
        {
            Image = image,
            SelectedRegion = region,
            SelectedFrame = new Point(1, 0)
        };

        viewport.Overlays.Clear();
        using var form = new Form { ClientSize = new Size(220, 180), Opacity = 0, ShowInTaskbar = false };
        form.Controls.Add(viewport);
        form.Show();
        viewport.SetZoom(1.5f);
        Application.DoEvents();
        Assert.Equal(new Rectangle(72, 24, 32, 32), viewport.SelectedFrameBounds);

        var center = new Point(viewport.ClientSize.Width / 2, viewport.ClientSize.Height / 2);
        Assert.True(viewport.TryGetSourcePixel(center, out var centeredPixel));
        Assert.Equal(new Point(88, 40), centeredPixel);

        var outsideFrame = new Point((int)((viewport.ClientSize.Width - 32 * viewport.Zoom) / 2) - 1, center.Y);
        Assert.False(viewport.TryGetSourcePixel(outsideFrame, out _));
        Assert.False(viewport.TryGetSourcePixel(new Point(-1, center.Y), out _));

        form.ClientSize = new Size(110, 95);
        viewport.SetZoom(5f);
        viewport.AutoScrollPosition = new Point(35, 45);
        Application.DoEvents();
        Assert.Equal(new Point(-35, -45), viewport.AutoScrollPosition);
        Assert.True(viewport.TryGetSourcePixel(new Point(27, 27), out var scrolledPixel));
        Assert.Equal(new Point(80, 34), scrolledPixel);
    });

    private static void StartMaskDropper(EditorDocument host)
    {
        host.ShowPane("Definition");
        host.ShowPane("Preview");
        var grid = Field<MaskColorPropertyGrid>(host.Editor, "_definitionProperties");
        grid.SelectedGridItem = Items(grid).Single(item => item.PropertyDescriptor?.Name == "Color");
        Application.DoEvents();
        grid.RefreshPickButton();
        Assert.True(grid.PickButton.Visible);
        Assert.True(grid.PickButton.Enabled);
        grid.PickButton.PerformClick();
        Application.DoEvents();
    }

    private static void PressMaskViewport(
        ImageViewport viewport,
        Point position,
        MouseButtons button = MouseButtons.Left)
    {
        typeof(ImageViewport).GetMethod("OnMouseDown", PrivateInstance)!.Invoke(
            viewport,
            [new MouseEventArgs(button, 1, position.X, position.Y, 0)]);

        Application.DoEvents();
    }

    private static void AssertMaskPreviewCenterColor(ImageViewport preview, Color expected)
    {
        using var rendered = new Bitmap(preview.ClientSize.Width, preview.ClientSize.Height);
        preview.DrawToBitmap(rendered, new Rectangle(Point.Empty, preview.ClientSize));

        Assert.Equal(
            expected.ToArgb(),
            rendered.GetPixel(rendered.Width / 2, rendered.Height / 2).ToArgb());
    }

    private static void AssertOrdinaryFrameClick(EditorDocument host)
    {
        host.ShowPane("Image");
        var viewport = Field<ImageViewport>(host.Editor, "_viewport");
        viewport.SetZoom(8f);
        viewport.AutoScrollPosition = Point.Empty;
        Application.DoEvents();
        Click(viewport, new PointF(2.5f, .5f));
        Assert.Equal(new Point(2, 0), viewport.SelectedFrame);
        Assert.False(host.Document.IsDirty);
    }

    private static (byte Red, byte Green, byte Blue, byte Alpha) MaskComponents(TilesheetMaskDefinition mask) =>
        (mask.Red, mask.Green, mask.Blue, mask.Alpha);

    private static void WithMaskPickingEditor(bool packed, Action<EditorDocument> action)
    {
        string root = Path.Combine(Path.GetTempPath(), "gts-mask-picking-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);

        try
        {
            string imagePath = Path.Combine(root, "source.png");

            // The second pixel is stored as (23, 109, 241, 1), independently of
            // display premultiplication and the enabled mask applied by Preview.
            File.WriteAllBytes(imagePath, Convert.FromBase64String(
                "iVBORw0KGgoAAAANSUhEUgAAAAQAAAABCAYAAAD5PA/NAAAAGUlEQVR4nGNQTb/MIJ77kTF1+skG4eDl/wE1OwcnISYp8wAAAABJRU5ErkJggg=="));

            TilesheetDefinition Definition(string name) => new()
            {
                Name = name,
                Image = packed
                    ? new() { AssetEntryName = "images/source.png" }
                    : new() { FilePath = "source.png" },
                Mask = new() { Red = 1, Green = 2, Blue = 3, Alpha = 117, Tolerance = 255 },
                Regions = [new() { Name = "pixels", Area = new Rectangle(0, 0, 4, 1), TileSize = new Size(1, 1) }]
            };

            string definitionPath = Path.Combine(root, "source.gts");
            TilesheetDefinitionSerializer.Instance.SaveAll(definitionPath, [Definition("first"), Definition("second")]);
            TilesheetDocument document;

            if (packed)
            {
                using var archive = AssetsFile.LoadOrCreate(
                    Path.Combine(root, "source.gaf"),
                    null,
                    false,
                    register: false);

                archive.Add(AssetTypes.Image, imagePath, "images/source.png");
                archive.Add(AssetTypes.TilesheetDefinition, definitionPath, "definitions/source.gts");
                archive.Save();
                document = TilesheetDocument.Open(archive, "definitions/source.gts");
                File.Delete(imagePath);
                File.Delete(definitionPath);
            }
            else
                document = TilesheetDocument.Open(definitionPath);

            using var host = Show(document);
            action(host);
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }
}
