using System.Text;
using Gondwana.Assets;
using Gondwana.Drawing;
using Gondwana.Drawing.Animation;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Physics.Collisions;
using Gondwana.Tooling.Animations.Editing;
using Gondwana.Tooling.Studio.Shared.WinForms;

namespace Gondwana.Tooling.Studio.Animations.WinForms.Tests;

public sealed partial class AnimationEditorTests
{
    [Fact]
    public void PreviewZoomButtonsStepFromFitAndKeepTheSelectorInSync() =>
        WithAnimationSources(false, (editor, document) =>
        {
            var preview = Field<AnimationPreviewControl>(editor, "_preview");
            var bar = Descendants<ToolStrip>(editor).Single(strip => strip.Name == "GaniPreviewToolbar");
            var selector = Assert.Single(bar.Items.OfType<ToolStripComboBox>());
            int index = bar.Items.IndexOf(selector);
            var zoomOut = Assert.IsType<ToolStripButton>(bar.Items[index - 1]);
            var zoomIn = Assert.IsType<ToolStripButton>(bar.Items[index + 1]);
            Assert.Equal("Zoom out", zoomOut.AccessibleName);
            Assert.Equal("Zoom in", zoomIn.AccessibleName);
            Assert.NotNull(zoomOut.Image);
            Assert.NotNull(zoomIn.Image);
            Assert.Equal("Fit", selector.Text);

            using var image = new Bitmap(8, 8);
            preview.ShowSourceFrame(new FramePreview(image, new Rectangle(0, 0, 8, 8)), "Source frame");
            float fit = Math.Min((preview.ClientSize.Width - 40f) / 8, (preview.ClientSize.Height - 60f) / 8);
            zoomIn.PerformClick();
            Assert.Equal(fit * 1.25f, Field<float?>(preview, "_zoom"));
            Assert.True(preview.IsShowingSourceFrame);

            selector.SelectedItem = "100%";
            document.Definition.ThrottleTime = 10;
            preview.Play();
            zoomOut.PerformClick();
            Assert.Equal("80%", selector.Text);
            Assert.Equal(.8f, Field<float?>(preview, "_zoom"));
            zoomIn.PerformClick();
            Assert.Equal("100%", selector.Text);
            Assert.True(preview.IsPlaying);
            selector.SelectedItem = "Fit";
            Assert.Null(Field<float?>(preview, "_zoom"));
            Assert.False(document.IsDirty);
        });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PreviewOverlaysFollowExactSourceFramesPlaybackAndReloadWithoutEditing(bool packed) => RunSta(() =>
    {
        string directory = CreateTempDirectory();

        try
        {
            using var document = CreateOverlayDocument(directory, packed);
            using var editor = new AnimationEditorControl(document);
            using var host = new Form { Opacity = 0, ShowInTaskbar = false, Size = new Size(1200, 800) };
            host.Controls.Add(editor);
            host.Show();
            Application.DoEvents();
            var preview = Field<AnimationPreviewControl>(editor, "_preview");
            var sourceFrames = Field<ListView>(editor, "_sourceFrames");
            var tools = Descendants<ToolStrip>(editor).Single(strip => strip.Name == "GaniPreviewToolbar");
            var menu = tools.Items.OfType<ToolStripDropDownButton>().Single(item => item.Name == "Overlays");
            var toggles = menu.DropDownItems.OfType<ToolStripControlHost>()
                .Select(item => Assert.Single(Descendants<CheckBox>(item.Control))).ToArray();
            Assert.Equal(5, toggles.Length);
            Assert.NotNull(menu.Image);
            Assert.All(toggles, toggle => Assert.True(toggle.Enabled && toggle.Checked));
            Assert.DoesNotContain(toggles, toggle => toggle.Text.Contains("region", StringComparison.OrdinalIgnoreCase));

            foreach (var toggle in toggles)
                toggle.Checked = toggle.Text.StartsWith("Collision", StringComparison.Ordinal);

            Assert.Equal(OverlayKind.Collision, Assert.Single(preview.Overlays));
            sourceFrames.Items[1].Selected = true;
            Application.DoEvents();
            Assert.True(preview.IsShowingSourceFrame);
            var selected = Field<FramePreview?>(preview, "_sourcePreview")!.Value;
            Assert.Equal(new Rectangle(27, 7, 10, 10), selected.SourceBounds);
            var geometry = selected.Overlays!.Value;
            Assert.Equal(new RectangleF(26, 5, 14, 13), geometry.Padding);
            Assert.Equal(new RectangleF(21, 0, 24, 26), geometry.Overhang);
            Assert.Equal(new Rectangle(28, 9, 5, 5), geometry.Collision);
            var source = Assert.Single(Field<List<TilesheetSource>>(editor, "_sources"));
            Assert.Equal("test-sheet", source.Definition.Name);
            Assert.Equal(packed ? "sources/atlas.gts" : null, source.Resource.EntryName);
            Assert.Same(source.Image, selected.Image);
            Assert.Equal(Color.Blue.ToArgb(), selected.Image.GetPixel(30, 10).ToArgb());

            preview.Restart();
            preview.Play();
            Assert.True(preview.IsPlaying);
            Assert.False(preview.IsShowingSourceFrame);
            Assert.Equal(new Rectangle(8, 4, 21, 17), CurrentPreview().Overlays!.Value.Collision);
            typeof(AnimationPreviewControl).GetMethod("Advance", PrivateInstance)!.Invoke(preview, null);
            Assert.True(preview.IsPlaying);
            Assert.Equal(geometry, CurrentPreview().Overlays!.Value);
            preview.Step();
            Assert.False(preview.IsPlaying);
            Assert.Equal(0, preview.CurrentFrameIndex);

            editor.ReloadSources();
            Application.DoEvents();
            Assert.Null(source.Image);
            Assert.Equal(OverlayKind.Collision, Assert.Single(preview.Overlays));
            sourceFrames.Items[1].Selected = true;
            var reloaded = Field<FramePreview?>(preview, "_sourcePreview")!.Value;
            Assert.NotSame(selected.Image, reloaded.Image);
            Assert.Equal(geometry, reloaded.Overlays!.Value);
            Assert.False(document.IsDirty);
            Assert.False(document.History.CanUndo);

            FramePreview CurrentPreview() =>
                Field<Func<AnimationFrameDefinition, FramePreview?>>(preview, "_resolver")(
                    document.Definition.Frames[preview.CurrentFrameIndex])!.Value;
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    });

    [Fact]
    public void PreviewOverlayRenderingFitsVisibleGeometryAndKeepsAssetPreviewsAndBorrowedImagesUnchanged() => RunSta(() =>
    {
        string directory = CreateTempDirectory();

        try
        {
            using var image = new Bitmap(60, 60);

            using (var graphics = Graphics.FromImage(image))
                graphics.FillRectangle(Brushes.Red, 20, 20, 20, 20);

            var region = new TilesheetRegionDefinition
            {
                TilePadding = new Spacing(2, 3, 4, 5),
                Overhang = new Spacing(7, 8, 9, 10),
                CollisionAdjust = new CollisionAdjust(-12, -13, -14, -15)
            };
            var frame = new FramePreview(image, new Rectangle(20, 20, 20, 20))
            {
                Overlays = FrameOverlayGeometry.Create(region, new Rectangle(20, 20, 20, 20), null)
            };
            var settings = OverlaySettings.Load(Path.Combine(directory, "overlays.json"));
            settings.SetColor(OverlayKind.SelectedFrame, Color.Blue);
            settings.SetColor(OverlayKind.Collision, Color.Lime);
            using var preview = new AnimationPreviewControl { Size = new Size(320, 260) };
            using var menu = preview.CreateAuthoringOverlayMenu(settings);
            preview.ShowSourceFrame(frame, "Source frame");
            preview.Overlays.Clear();
            preview.SetOverlayVisible(OverlayKind.SelectedFrame, true);
            preview.SetOverlayVisible(OverlayKind.Collision, true);
            using var expanded = RenderOverlayPreview(preview);
            var collision = OverlayColorBounds(expanded, Color.Lime);
            var fittedFrame = OverlayColorBounds(expanded, Color.Blue);
            Assert.True(collision.Width > fittedFrame.Width);
            Assert.True(collision.Left > 0 && collision.Top > 0);
            Assert.True(collision.Right < preview.Width && collision.Bottom < preview.Height - 28);

            preview.SetOverlayVisible(OverlayKind.Collision, false);
            using var compact = RenderOverlayPreview(preview);
            Assert.Equal(Rectangle.Empty, OverlayColorBounds(compact, Color.Lime));
            Assert.True(OverlayColorBounds(compact, Color.Blue).Width > fittedFrame.Width);
            settings.SetColor(OverlayKind.SelectedFrame, Color.Aqua);
            using var recolored = RenderOverlayPreview(preview);
            Assert.Equal(Rectangle.Empty, OverlayColorBounds(recolored, Color.Blue));
            Assert.NotEqual(Rectangle.Empty, OverlayColorBounds(recolored, Color.Aqua));

            preview.SetOverlayVisible(OverlayKind.SelectedFrame, false);
            using var hidden = RenderOverlayPreview(preview);
            Assert.Equal(Rectangle.Empty, OverlayColorBounds(hidden, Color.Aqua));
            using var asset = new AnimationPreviewControl { Size = preview.Size };
            asset.ShowSourceFrame(frame, "Asset preview");
            using var assetImage = RenderOverlayPreview(asset);
            Assert.Equal(Rectangle.Empty, OverlayColorBounds(assetImage, Color.Lime));
            Assert.Equal(Rectangle.Empty, OverlayColorBounds(assetImage, Color.Aqua));

            preview.Dispose();
            var handlers = Field<EventHandler?>(settings, "Changed")?.GetInvocationList() ?? [];
            Assert.DoesNotContain(handlers, handler => ReferenceEquals(handler.Target, preview));
            Assert.Equal(Color.Red.ToArgb(), image.GetPixel(25, 25).ToArgb());
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    });

    private static AnimationDocument CreateOverlayDocument(string directory, bool packed)
    {
        using var image = new Bitmap(80, 40);

        using (var graphics = Graphics.FromImage(image))
        {
            graphics.FillRectangle(Brushes.Red, 13, 7, 10, 10);
            graphics.FillRectangle(Brushes.Blue, 27, 7, 10, 10);
        }

        using var pixels = new MemoryStream();
        image.Save(pixels, System.Drawing.Imaging.ImageFormat.Png);
        var sheet = new TilesheetDefinition
        {
            Name = "test-sheet",
            Image = packed ? new() { AssetEntryName = "images/sheet.png" } : new() { FilePath = "sheet.png" },
            Regions =
            [
                new()
                {
                    Name = "walk",
                    Area = new Rectangle(10, 2, 60, 30),
                    TileSize = new Size(10, 10),
                    RegionMargin = new Spacing(2, 3, 2, 3),
                    TilePadding = new Spacing(1, 2, 3, 1),
                    Overhang = new Spacing(6, 7, 8, 9),
                    CollisionAdjust = new CollisionAdjust(-3, -4, -5, -6),
                    Frames = [new() { XTile = 1, CollisionAdjust = new CollisionAdjust(2, 3, 1, 4) }]
                }
            ]
        };
        var other = new TilesheetDefinition
        {
            Name = "other-sheet",
            Image = sheet.Image,
            Regions = [new() { Name = "walk", Area = new(0, 0, 80, 40), TileSize = new(40, 40) }]
        };
        var definition = new AnimationDefinition
        {
            Key = "walk",
            ThrottleTime = 10,
            CycleType = CycleType.Repeating,
            Frames =
            [
                new() { Tilesheet = "test-sheet", RegionName = "walk" },
                new() { Tilesheet = "test-sheet", RegionName = "walk", XTile = 1 }
            ],
            TilesheetSources =
            [
                packed
                    ? AnimationTilesheetSourceDefinition.Packed("test-sheet", "sources.gaf", "sources/atlas.gts")
                    : AnimationTilesheetSourceDefinition.Loose("test-sheet", "atlas.gts")
            ]
        };

        if (!packed)
        {
            File.WriteAllBytes(Path.Combine(directory, "sheet.png"), pixels.ToArray());
            TilesheetDefinitionSerializer.Instance.SaveAll(Path.Combine(directory, "atlas.gts"), [other, sheet]);
            string path = Path.Combine(directory, "walk.gani");
            AnimationDefinitionSerializer.Instance.Save(path, definition);
            return AnimationDocument.Open(path);
        }

        using var archive = AssetsFile.LoadOrCreate(Path.Combine(directory, "sources.gaf"),
            password: null, encrypt: false, register: false);
        pixels.Position = 0;
        archive.Add(AssetTypes.Image, "images/sheet.png", pixels);
        using var sheets = new MemoryStream(Encoding.UTF8.GetBytes(
            TilesheetDefinitionSerializer.Instance.ToDocumentJson(new() { Definitions = [other, sheet] })));
        archive.Add(AssetTypes.TilesheetDefinition, "sources/atlas.gts", sheets);
        using var data = new MemoryStream(Encoding.UTF8.GetBytes(AnimationDefinitionSerializer.Instance.ToJson(definition)));
        archive.Add(AssetTypes.AnimationDefinition, "animations/walk.gani", data);
        archive.Save();
        return AnimationDocument.Open(archive, "animations/walk.gani");
    }

    private static Bitmap RenderOverlayPreview(Control preview)
    {
        var image = new Bitmap(preview.Width, preview.Height);
        preview.DrawToBitmap(image, preview.ClientRectangle);
        return image;
    }

    private static Rectangle OverlayColorBounds(Bitmap image, Color color)
    {
        int left = image.Width;
        int top = image.Height;
        int right = -1;
        int bottom = -1;

        for (int y = 0; y < image.Height; y++)
        {
            for (int x = 0; x < image.Width; x++)
            {
                if (image.GetPixel(x, y).ToArgb() != color.ToArgb())
                    continue;

                left = Math.Min(left, x);
                top = Math.Min(top, y);
                right = Math.Max(right, x);
                bottom = Math.Max(bottom, y);
            }
        }

        return right < left ? Rectangle.Empty : Rectangle.FromLTRB(left, top, right + 1, bottom + 1);
    }
}
