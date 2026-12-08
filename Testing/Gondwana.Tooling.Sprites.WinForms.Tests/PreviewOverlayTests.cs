using System.Reflection;
using Gondwana.Drawing.Sprites;
using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Physics.Collisions;
using Gondwana.Scenes;
using Gondwana.Scenes.GSCN;
using Gondwana.Tooling.Sprites.Editing;
using Gondwana.Tooling.Studio.Shared.WinForms;

namespace Gondwana.Tooling.Studio.Sprites.WinForms.Tests;

public sealed partial class InteractionTests
{
    [Fact]
    public void OverlayTogglesArePreferencesAndAtlasOptionsExplainTheirLimits() => Sta(root =>
    {
        using var document = SpriteDocument.Create(root);
        document.History.ResetSaved();
        using var editor = new SpriteEditorControl(document);
        using var host = ShowSpriteDropHost(editor);
        var preview = Descendants(editor).OfType<SpritePreviewControl>().Single();
        var menu = preview.Toolbar.Items.OfType<ToolStripDropDownButton>().Single(item => item.Name == "Overlays");
        var rows = menu.DropDownItems.OfType<ToolStripControlHost>().Select(item => item.Control).ToArray();
        Assert.Equal(10, rows.Length);
        Assert.Equal(5, rows.Count(row => row.Enabled));

        foreach (var row in rows)
        {
            var checkbox = Descendants(row).OfType<CheckBox>().Single();

            if (!row.Enabled)
            {
                Assert.Contains("not applicable", checkbox.Text);
                Assert.False(checkbox.Checked);
                continue;
            }

            Assert.True(checkbox.Checked);
            checkbox.Checked = false;
        }

        Assert.Empty(preview.Overlays);
        Assert.False(document.IsDirty);
        Assert.False(document.History.CanUndo);
    });

    [Fact]
    public void OverlayColorsPersistAndAssetPreviewsKeepTheirPresentation() => Sta(root =>
    {
        var settings = OverlaySettings.Load(Path.Combine(root, "colors.json"));
        settings.SetColor(OverlayKind.SelectedFrame, Color.Magenta);
        settings.SetColor(OverlayKind.Anchor, Color.Cyan);
        var loaded = OverlaySettings.Load(settings.FilePath);
        Assert.Equal(Color.Magenta.ToArgb(), loaded[OverlayKind.SelectedFrame].ToArgb());
        Assert.Equal(Color.Cyan.ToArgb(), loaded[OverlayKind.Anchor].ToArgb());
        using var preview = new SpritePreviewControl();
        preview.EnableAuthoringOverlays(loaded);
        using var host = new Form { Size = new Size(600, 500), Opacity = 0, ShowInTaskbar = false };
        host.Controls.Add(preview);
        host.Show();
        Application.DoEvents();
        var definition = new SpriteDefinition { RenderSize = new(60, 40), NudgeX = 20, NudgeY = 20, Rotation = 30 };
        preview.SetSelection(definition, null, null);
        Assert.True(HasColor(preview.DropSurface, Color.Magenta));
        preview.SetOverlayVisible(OverlayKind.SelectedFrame, false);
        Assert.False(HasColor(preview.DropSurface, Color.Magenta));
        preview.SetOverlayVisible(OverlayKind.SelectedFrame, true);
        loaded.SetColor(OverlayKind.SelectedFrame, Color.Blue);
        Assert.False(HasColor(preview.DropSurface, Color.Magenta));
        Assert.True(HasColor(preview.DropSurface, Color.Blue));

        using var asset = new SpritePreviewControl();
        Assert.Empty(asset.Toolbar.Items.OfType<ToolStripDropDownButton>());
        Assert.DoesNotContain(asset.Toolbar.Items.Cast<ToolStripItem>(), item => item.Name == "DragTemplate");
    });

    [Fact]
    public void PreviewUsesRenderedBoundsFrameMetadataAndAxisAlignedRuntimeCollision() => Sta(root =>
    {
        using (var bitmap = new Bitmap(32, 24))
            bitmap.Save(Path.Combine(root, "actor.png"));

        var path = Path.Combine(root, "actor.gts");
        TilesheetDefinitionSerializer.Instance.Save(path, new()
        {
            Name = "actor",
            Image = new() { FilePath = "actor.png" },
            Regions =
            [
                new()
                {
                    Name = "body",
                    Area = new(0, 0, 32, 24),
                    TileSize = new(32, 24),
                    Overhang = new(3, 4, 5, 6),
                    CollisionType = TileCollisionType.Blocking,
                    CollisionAdjust = new() { Top = 2, Right = 3, Bottom = 4, Left = 5 },
                    Frames = [new() { XTile = 0, YTile = 0, CollisionAdjust = new() { Top = -20, Left = 7 } }]
                }
            ]
        });
        using var source = SpriteTilesheetSource.LoadMember(path, "actor");
        var entry = new SpriteDefinition
        {
            Frame = new() { Tilesheet = "actor", RegionName = "body" },
            Visible = true,
            RenderSize = new(80, 50),
            Rotation = 45,
            HorizAlign = Gondwana.Drawing.Sprites.HorizontalAlignment.Right,
            VertAlign = VerticalAlignment.Bottom,
            NudgeX = 9,
            NudgeY = -7,
            CollisionsEnabled = true,
            AdjustCollisionAreaByFrame = true
        };
        var layer = new SceneLayerDefinition { TileWidth = 48, TileHeight = 32, OriginPx = new(11, -13) };
        using var preview = new SpritePreviewControl();
        preview.EnableAuthoringOverlays(OverlaySettings.Load(Path.Combine(root, "colors.json")));
        preview.SetSelection(entry, source, layer);
        var canvas = preview.DropSurface;
        var bounds = CanvasValue<Rectangle>(canvas, "_bounds");
        var projection = CanvasValue<SceneLayer>(canvas, "_projection");
        Assert.Equal(Sprite.GetPlacementBounds(projection, PointF.Empty, entry.RenderSize, entry.HorizAlign,
            entry.VertAlign, new(entry.NudgeX, entry.NudgeY)), bounds);
        var adjustment = CanvasValue<CollisionAdjust>(canvas, "_collision");
        Assert.Equal(-42, adjustment.Top);
        Assert.Equal(18, adjustment.Left);
        var footprint = CanvasValue<Rectangle>(canvas, "_footprint");
        Assert.Equal(Rectangle.FromLTRB(bounds.Left + 3, bounds.Top + 4, bounds.Right - 5, bounds.Bottom - 6), footprint);
        var extent = CanvasValue<RectangleF>(canvas, "_extent");
        Assert.True(extent.Contains(adjustment.ApplyTo(bounds)));
        entry.Rotation = 90;
        preview.SetSelection(entry, source, layer);
        Assert.Equal(bounds, CanvasValue<Rectangle>(canvas, "_bounds"));
        Assert.Equal(adjustment, CanvasValue<CollisionAdjust>(canvas, "_collision"));
        entry.AdjustCollisionAreaByFrame = false;
        entry.AdjustCollisionArea = new() { Left = 12 };
        preview.SetSelection(entry, source, layer);
        Assert.Equal(30, CanvasValue<CollisionAdjust>(canvas, "_collision").Left);
        entry.CollisionsEnabled = false;
        preview.SetSelection(entry, source, layer);
        Assert.Null(canvas.GetType().GetField("_collision", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(canvas));
        Assert.True(CanvasValue<RectangleF>(canvas, "_extent").Contains(footprint));
    });

    [Theory]
    [InlineData(10, 3)]
    [InlineData(-25, -8)]
    public void CollisionOutlineAndExtentScaleFromSourceFramePixels(int inset, int scaledInset) => Sta(root =>
    {
        using (var bitmap = new Bitmap(50, 50))
            bitmap.Save(Path.Combine(root, "actor.png"));

        var path = Path.Combine(root, "actor.gts");
        var adjustment = new CollisionAdjust(inset, inset, 0, 0);
        TilesheetDefinitionSerializer.Instance.Save(path, new()
        {
            Name = "actor",
            Image = new() { FilePath = "actor.png" },
            Regions =
            [
                new()
                {
                    Name = "body",
                    Area = new(0, 0, 50, 50),
                    TileSize = new(50, 50),
                    CollisionType = TileCollisionType.Blocking,
                    CollisionAdjust = adjustment
                }
            ]
        });
        using var source = SpriteTilesheetSource.LoadMember(path, "actor");
        using var preview = new SpritePreviewControl();
        var settings = OverlaySettings.Load(Path.Combine(root, "colors.json"));
        settings.SetColor(OverlayKind.Collision, Color.LimeGreen);
        preview.EnableAuthoringOverlays(settings);
        preview.Overlays.Clear();
        preview.Overlays.Add(OverlayKind.Collision);
        using var host = new Form { Size = new Size(400, 300), Opacity = 0, ShowInTaskbar = false };
        host.Controls.Add(preview);
        host.Show();
        Application.DoEvents();
        var entry = new SpriteDefinition
        {
            Frame = new() { Tilesheet = "actor", RegionName = "body" },
            RenderSize = new(16, 16),
            Rotation = 0
        };
        preview.SetSelection(entry, source, new SceneLayerDefinition { TileWidth = 16, TileHeight = 16 });
        var canvas = preview.DropSurface;
        var bounds = CanvasValue<Rectangle>(canvas, "_bounds");
        var collision = new Rectangle(bounds.X, bounds.Y + scaledInset, 16, 16 - 2 * scaledInset);
        Assert.Equal(collision, CanvasValue<CollisionAdjust>(canvas, "_collision").ApplyTo(bounds));
        var extent = RectangleF.Union(bounds, collision);
        extent.Inflate(8, 8);
        Assert.Equal(extent, CanvasValue<RectangleF>(canvas, "_extent"));
        Assert.True(HasColor(canvas, Color.LimeGreen));
        Assert.Null(entry.AdjustCollisionArea);
        Assert.True(source.TryResolve(entry.Frame, out var region, out _));
        Assert.Equal(adjustment, region!.CollisionAdjust);
    });

    private static T CanvasValue<T>(Control canvas, string name) =>
        (T)canvas.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(canvas)!;

    private static bool HasColor(Control canvas, Color color)
    {
        using var bitmap = new Bitmap(canvas.Width, canvas.Height);
        canvas.DrawToBitmap(bitmap, canvas.ClientRectangle);

        for (int y = 0; y < bitmap.Height; y++)
        {
            for (int x = 0; x < bitmap.Width; x++)
            {
                if (bitmap.GetPixel(x, y).ToArgb() == color.ToArgb())
                    return true;
            }
        }

        return false;
    }
}
