using System.Reflection;
using System.Text;
using Gondwana.Assets;
using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Scenes;
using Gondwana.Scenes.GSCN;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Studio.Scenes.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.Sprites.WinForms;

namespace Gondwana.Tooling.Studio.WinForms.Tests;

public sealed partial class CompositionTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RepeatedDropsEditOnlyTheSceneAndReplayThroughItsHistory(bool packed) => RunSta(root =>
    {
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        const string spriteEntry = "actors/nested/heroes.gspr";
        const string sceneEntry = "maps/nested/city.gscn";
        string gspr = Path.Combine(root, "actors.gspr");
        string gscn = Path.Combine(root, "city.gscn");
        string archivePath = Path.Combine(root, "world.gaf");

        using (var bitmap = new Bitmap(16, 16))
            bitmap.Save(Path.Combine(root, "atlas.png"));

        TilesheetDefinitionSerializer.Instance.Save(
            Path.Combine(root, "atlas.gts"),
            new()
            {
                Name = "atlas",
                Image = new() { FilePath = "atlas.png" },
                Regions =
                [
                    new()
                    {
                        Name = "actors", Area = new(
                            0,
                            0,
                            16,
                            16),
                        TileSize = new(16, 16)
                    }
                ]
            });

        var actor = new SpriteDefinition
        {
            Key = "heroes",
            Visible = true,
            Frame = new() { Tilesheet = "atlas", RegionName = "actors" },
            CollisionsEnabled = true,
            TilesheetSources = [SpriteTilesheetSourceDefinition.Loose("atlas", "atlas.gts")]
        };
        SpriteDefinition[] definitions = [new() { Key = "decoy" }, actor];

        SceneDefinition[] scenes =
        [
            new()
            {
                ID = "city", Layers =
                [
                    new() { ID = "back", Columns = 12, Rows = 12, TileWidth = 40, TileHeight = 24 },
                    new()
                    {
                        ID = "front", ZOrder = 3, Columns = 12, Rows = 12, TileWidth = 40, TileHeight = 24,
                        OriginPx = new(13, -9)
                    }
                ]
            }
        ];

        if (packed)
        {
            using var archive = AssetsFile.LoadOrCreate(
                archivePath,
                password: null,
                encrypt: false,
                register: false);

            using var sprites = new MemoryStream(
                Encoding.UTF8.GetBytes(
                    SpriteDefinitionSerializer.Instance.ToDocumentJson(new() { Definitions = definitions.ToList() })));

            using var scene = new MemoryStream(
                Encoding.UTF8.GetBytes(
                    SceneDefinitionSerializer.Instance.ToDocumentJson(new() { Definitions = scenes.ToList() })));

            archive.Add(AssetTypes.SpriteDefinition, spriteEntry, sprites);
            archive.Add(AssetTypes.SceneDefinition, sceneEntry, scene);
            archive.Save();
        }
        else
        {
            SpriteDefinitionSerializer.Instance.SaveAll(gspr, definitions);
            SceneDefinitionSerializer.Instance.SaveAll(gscn, scenes);
        }

        using var studio = Host(root);
        studio.Size = new(1500, 950);

        var spriteTab = packed
            ? studio.OpenDocument(new AssetLocation(AssetTypes.SpriteDefinition, archivePath, spriteEntry))
            : studio.OpenDocument(gspr);

        Assert.True(spriteTab.Document.SelectMember("heroes"));
        var spriteEditor = Assert.IsType<SpriteEditorControl>(spriteTab.Document.Editor);
        var template = Assert.IsType<SpriteDefinition>(spriteEditor.SelectedTemplate);
        var templatePreview = (SpritePreviewControl)typeof(SpriteEditorControl).GetField("_preview", Private)!.GetValue(spriteEditor)!;
        var handle = templatePreview.Toolbar.Items.OfType<ToolStripControlHost>().Single(item => item.Name == "DragTemplate");
        Assert.Equal("Drag template", handle.Control.Text);
        Assert.DoesNotContain("Templates", SpriteEditorControl.PaneNames);

        var sceneTab = packed
            ? studio.OpenDocument(new AssetLocation(AssetTypes.SceneDefinition, archivePath, sceneEntry))
            : studio.OpenDocument(gscn);

        var editor = Assert.IsType<SceneEditorControl>(sceneTab.Document.Editor);
        Application.DoEvents();

        var preview = Descendants(editor).Single(control => control.GetType().Name == "ScenePreviewControl");

        var structure = Descendants(editor).OfType<TreeView>()
            .Single(tree => tree.Nodes.Count > 0 && tree.Nodes[0].Tag is SceneDefinition);

        var layer = editor.Document.Definition.Layers[1];

        structure.SelectedNode =
            structure.Nodes[0].Nodes.Cast<TreeNode>().Single(node => ReferenceEquals(node.Tag, layer));

        var controls = Descendants(editor).OfType<ToolStrip>().SelectMany(bar => bar.Items.Cast<ToolStripItem>())
            .ToArray();

        controls.Single(item => item.Text == "Fill").PerformClick();
        Application.DoEvents();

        var previewType = preview.GetType();
        previewType.GetMethod("SetZoom")!.Invoke(preview, [1f]);
        var projection = (SceneLayer)previewType.GetMethod("GetProjection", Private)!.Invoke(preview, [layer])!;

        Point Client(PointF world)
        {
            previewType.GetMethod("UpdateOffset", Private)!.Invoke(preview, []);
            var offset = (PointF)previewType.GetField("_offset", Private)!.GetValue(preview)!;
            return Point.Round(new PointF(world.X + offset.X, world.Y + offset.Y));
        }

        DragEventArgs Drag(SpriteTemplateDrag payload, PointF grid)
        {
            var point = Client(projection.GridToWorldPx(grid));
            Assert.True(preview.ClientRectangle.Contains(point));
            var screen = preview.PointToScreen(point);

            return new(
                new ResourceDragData<SpriteTemplateDrag>(payload),
                32,
                screen.X,
                screen.Y,
                DragDropEffects.Copy,
                DragDropEffects.None);
        }

        void RaiseDrag(string phase, EventArgs e) =>
            typeof(Control).GetMethod("OnDrag" + phase, Private)!.Invoke(preview, [e]);

        void Mouse(string phase, Point point) => previewType.GetMethod("OnMouse" + phase, Private)!
            .Invoke(
                preview,
                [
                    new MouseEventArgs(
                        MouseButtons.Left,
                        1,
                        point.X,
                        point.Y,
                        0)
                ]);

        bool Shortcut(Keys key) => (bool)typeof(SceneEditorControl).GetMethod("ProcessCmdKey", Private)!
            .Invoke(editor, [new Message(), key])!;

        object? Hit(Point point) => previewType.GetMethod("HitSprite", Private)!.Invoke(preview, [point]);

        var stale = Drag(spriteEditor.CreateTemplateDrag(template)!, new(1.25f, 1.5f));
        RaiseDrag("Enter", stale);
        Assert.Equal(DragDropEffects.Copy, stale.Effect);
        spriteEditor.Document.Edit(template, "Change template nudge", () => template.NudgeY = 2);
        RaiseDrag("Drop", stale);
        Assert.Equal(DragDropEffects.None, stale.Effect);
        Assert.Empty(layer.Sprites);

        var drop = Drag(spriteEditor.CreateTemplateDrag(template)!, new(1.25f, 1.5f));
        RaiseDrag("Enter", drop);
        RaiseDrag("Over", drop);
        Assert.Equal(DragDropEffects.Copy, drop.Effect);
        Assert.Empty(layer.Sprites);
        RaiseDrag("Leave", EventArgs.Empty);
        RaiseDrag("Drop", drop);
        Assert.Equal(DragDropEffects.None, drop.Effect);
        RaiseDrag("Enter", drop);
        RaiseDrag("Drop", drop);
        Application.DoEvents();
        Assert.Equal(DragDropEffects.Copy, drop.Effect);

        var sprite = Assert.Single(layer.Sprites);
        Assert.Equal("heroes", sprite.TemplateKey);
        Assert.Equal(new PointF(1.25f, 1.5f), sprite.Position);
        Assert.NotEqual(Guid.Empty, sprite.Id);
        var source = Assert.Single(editor.Document.Definition.SpriteSources);
        Assert.Equal(packed ? spriteEntry : null, source.AssetEntryName);
        Assert.True(editor.Document.IsDirty);
        Assert.Same(template, spriteEditor.SelectedTemplate);
        Assert.True(AwaitUi(studio.SaveDocument(spriteTab)));
        Assert.False(spriteEditor.Document.IsDirty);

        var anchor = projection.GridToWorldPx(sprite.Position);
        var hitWorld = new PointF(anchor.X + 20, anchor.Y + 14);
        var delta = new Point(65, 26);
        var center = Client(hitWorld);
        var viewport = Assert.IsAssignableFrom<ScrollableControl>(preview);
        var scroll = viewport.AutoScrollPosition;

        // Nested dock panes vary in size; center the complete gesture by panning the viewport.
        viewport.AutoScrollPosition = new(
            Math.Max(0, center.X - scroll.X - (preview.ClientSize.Width - delta.X) / 2),
            Math.Max(0, center.Y - scroll.Y - (preview.ClientSize.Height - delta.Y) / 2));

        center = Client(hitWorld);
        var hit = Hit(center);
        Assert.NotNull(hit);
        Assert.NotNull(hit.GetType().GetProperty("Artwork")!.GetValue(hit));
        var toggle = Assert.IsType<ToolStripButton>(controls.Single(item => item.Text == "Show Sprites"));
        toggle.PerformClick();
        Assert.Null(Hit(center));
        Assert.True(editor.Document.IsDirty);
        toggle.PerformClick();
        Assert.NotNull(Hit(center));

        var destination = new Point(center.X + delta.X, center.Y + delta.Y);

        bool HasSpriteGesture() => (bool)previewType.GetProperty("HasSpriteGesture", Private)!.GetValue(preview)!;
        bool HasMoveGuard() => typeof(SceneEditorControl).GetField("_spriteMove", Private)!.GetValue(editor) is not null;

        PointF? GhostPosition() => previewType.GetField("_spriteGhost", Private)!.GetValue(preview) is
            ValueTuple<SceneSpriteVisual, PointF> ghost ? ghost.Item2 : null;

        string GestureState(string phase) =>
            $"{phase}: owner active={ReferenceEquals(Form.ActiveForm, studio)}, scene active={ReferenceEquals(studio.ActiveDocument, sceneTab)}, " +
            $"enabled={studio.Enabled}/{preview.Enabled}, visible={preview.Visible}, focused={preview.Focused}, capture={preview.Capture}, " +
            $"gesture={HasSpriteGesture()}, move guard={HasMoveGuard()}, ghost={GhostPosition()?.ToString() ?? "none"}, " +
            $"bounds={preview.ClientRectangle}, start={center}, destination={destination}.";

        void BeginSpriteMove(string phase)
        {
            Mouse("Down", center);
            Assert.True(preview.Capture && HasSpriteGesture() && HasMoveGuard(), GestureState(phase));
        }

        void MoveSprite(string phase)
        {
            Mouse("Move", destination);
            Assert.True(preview.Capture && HasSpriteGesture() && HasMoveGuard(), GestureState(phase));
            Assert.True(GhostPosition() is { } ghost && ghost != sprite.Position, GestureState(phase));
        }

        Assert.True(ReferenceEquals(studio.ActiveDocument, sceneTab), GestureState("Before mouse input"));
        Assert.True(preview.ClientRectangle.Contains(center) && preview.ClientRectangle.Contains(destination),
            GestureState("Pointer bounds"));
        BeginSpriteMove("Click start");
        Mouse("Up", center);
        Assert.Equal(new PointF(1.25f, 1.5f), sprite.Position);
        BeginSpriteMove("Canceled move start");
        MoveSprite("Canceled move preview");
        Assert.Equal(new PointF(1.25f, 1.5f), sprite.Position);
        Assert.True(Shortcut(Keys.Escape));
        Assert.False(HasSpriteGesture(), GestureState("After Escape"));
        Mouse("Up", destination);
        Assert.Equal(new PointF(1.25f, 1.5f), sprite.Position);

        BeginSpriteMove("Committed move start");
        MoveSprite("Committed move preview");
        Mouse("Up", destination);
        Assert.Equal(new PointF(3, 3), sprite.Position);
        Assert.Empty(layer.Tiles);
        Assert.True(Assert.IsType<ToolStripButton>(controls.Single(item => item.Text == "Fill")).Checked);
        Assert.True(Shortcut(Keys.Control | Keys.Z));
        Assert.Equal(new PointF(1.25f, 1.5f), sprite.Position);
        Assert.True(Shortcut(Keys.Control | Keys.Z));
        Application.DoEvents();

        Assert.Empty(layer.Sprites);
        Assert.Empty(editor.Document.Definition.SpriteSources);
        Assert.True(Shortcut(Keys.Control | Keys.Y));
        Assert.True(Shortcut(Keys.Control | Keys.Y));
        Application.DoEvents();
        Assert.Equal(new PointF(3, 3), sprite.Position);

        var repeated = Drag(spriteEditor.CreateTemplateDrag(template)!, new(1.25f, 1.5f));
        RaiseDrag("Enter", repeated);
        RaiseDrag("Drop", repeated);
        Assert.Equal(2, layer.Sprites.Count);
        Assert.NotEqual(sprite.Id, layer.Sprites[1].Id);
        Assert.Single(editor.Document.Definition.SpriteSources);
        Assert.False(spriteEditor.Document.IsDirty);
        editor.Document.Edit(sprite, "Set explicit nudge", () => sprite.Overrides = new() { NudgeY = 2 });
        Assert.True(AwaitUi(studio.SaveDocument(sceneTab)));
        spriteEditor.Document.Edit(template, "Change default alignment", () => template.NudgeY = 7);
        Application.DoEvents();
        var visuals = Assert.IsAssignableFrom<IReadOnlyList<SceneSpriteVisual>>(
            typeof(SceneEditorControl).GetField("_spriteVisuals", Private)!.GetValue(editor));
        Assert.Equal(2, visuals.Single(visual => visual.Placement.Id == sprite.Id).Sprite.NudgeY);
        Assert.Equal(7, visuals.Single(visual => visual.Placement.Id == layer.Sprites[1].Id).Sprite.NudgeY);
        Assert.Null(layer.Sprites[1].Overrides);
        Assert.False(editor.Document.IsDirty);
        using var savedArchive = packed ? AssetsFile.LoadOrCreate(archivePath, null, false, register: false) : null;
        var saved = packed ? SceneDefinitionSerializer.Instance.Load(savedArchive!, sceneEntry, "city")
                           : SceneDefinitionSerializer.Instance.Load(gscn, "city");
        Assert.Equal(layer.Sprites.Select(item => item.Id), saved.Layers[1].Sprites.Select(item => item.Id));
        Assert.Equal(2, saved.Layers[1].Sprites[0].Overrides!.NudgeY);
    });
}
