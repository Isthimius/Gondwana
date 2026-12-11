using System.Reflection;
using Gondwana.Drawing.Animation;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Physics.Collisions;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Sprites.Editing;
using Gondwana.Tooling.Studio.Animations.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms;
using WeifenLuo.WinFormsUI.Docking;

namespace Gondwana.Tooling.Studio.Sprites.WinForms.Tests;

public sealed partial class InteractionTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TemplatePreviewAutoplaysTheExactAnimationSourceWithoutChangingAuthoredValues(bool packed) => Sta(root =>
    {
        var (animationFrame, animation, _) = MakeSpriteDragResources(
            Path.Combine(root, "animation"), packed, paint: PaintTemplatePreviewAtlas,
            configureAnimation: ConfigureTemplatePlaybackAnimation);
        var (authoredFrame, _, _) = MakeSpriteDragResources(Path.Combine(root, "authored"), packed, paint: image =>
        {
            using var graphics = Graphics.FromImage(image);
            graphics.Clear(Color.SteelBlue);
        });
        using var document = SpriteDocument.Create(root);
        ConfigureTemplatePlaybackDocument(document, authoredFrame, animation, startAnimation: true);
        var template = document.Definition;
        var originalFrame = template.Frame;
        string originalJson = SpriteDefinitionSerializer.Instance.ToJson(template);
        long revision = document.Revision;
        using var editor = new SpriteEditorControl(document);
        using var host = ShowSpriteDropHost(editor);
        var preview = Descendants(editor).OfType<SpritePreviewControl>().Single();
        preview.Overlays.Clear();
        var canvas = preview.DropSurface;
        var playback = TemplatePlaybackField<AnimationPreviewPlayback>(editor, "_previewPlayback");
        var play = TemplatePlaybackField<ToolStripButton>(editor, "_previewPlay");
        Assert.Equal("PlayTemplatePreview", play.Name);
        Assert.True(play.Enabled);
        Assert.True(playback.IsPlaying);
        Assert.Equal("Pause", play.Text);
        Assert.Equal("torch.burn", TemplatePlaybackField<AnimationDefinition>(editor, "_previewAnimation").Key);
        AssertTemplatePreviewColor(canvas, Color.Coral);
        AssertAnimationSource();

        Assert.True(playback.Advance());
        Assert.Equal(1, playback.CurrentFrameIndex);
        AssertTemplatePreviewColor(canvas, Color.ForestGreen);
        AssertAnimationSource();
        Application.DoEvents();
        AssertTemplatePreviewColor(canvas, Color.ForestGreen);

        play.PerformClick();
        Assert.False(playback.IsPlaying);
        Assert.Equal("Play", play.Text);
        AssertTemplatePreviewColor(canvas, Color.ForestGreen);
        Assert.Same(originalFrame, template.Frame);
        Assert.Equal(originalJson, SpriteDefinitionSerializer.Instance.ToJson(template));
        Assert.Equal(revision, document.Revision);
        Assert.False(document.IsDirty);
        Assert.False(document.History.CanUndo);

        void AssertAnimationSource()
        {
            var source = CanvasValue<SpriteTilesheetSource>(canvas, "_source");
            Assert.Equal(animationFrame.Address, new ResourceAddress(source.Resource, source.Definition.Name));
            Assert.NotEqual(authoredFrame.Address, new ResourceAddress(source.Resource, source.Definition.Name));
        }
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TemplatePreviewAnimationRefreshesFrameOverlaysAndInheritedInsets(bool followFrames) => Sta(root =>
    {
        var (frame, animation, _) = MakeSpriteDragResources(
            root, packed: false, paint: PaintTemplatePreviewAtlas,
            configureAnimation: ConfigureTemplatePlaybackAnimation);
        var authoredInsets = new CollisionAdjust { Top = 2, Right = 1 };
        var firstInsets = new CollisionAdjust { Top = 4, Left = 3 };
        var secondInsets = new CollisionAdjust { Top = 7, Bottom = 2 };
        var sheet = TilesheetDefinitionSerializer.Instance.Load(frame.Address.Location.Path, "terrain");
        var region = Assert.Single(sheet.Regions);
        region.CollisionType = TileCollisionType.Blocking;
        region.CollisionAdjust = authoredInsets;
        region.Frames =
        [
            new() { XTile = 1, YTile = 1, CollisionType = TileCollisionType.Trigger, CollisionAdjust = firstInsets },
            new() { XTile = 0, YTile = 1, CollisionType = TileCollisionType.None, CollisionAdjust = secondInsets }
        ];
        TilesheetDefinitionSerializer.Instance.SaveAll(frame.Address.Location.Path, [new() { Name = "other" }, sheet]);
        using var document = SpriteDocument.Create(root);
        ConfigureTemplatePlaybackDocument(document, frame, animation, startAnimation: true);
        var template = document.Definition;
        template.CollisionTypeByFrame = followFrames;
        template.AdjustCollisionAreaByFrame = followFrames;
        string originalJson = SpriteDefinitionSerializer.Instance.ToJson(template);
        long revision = document.Revision;
        using var editor = new SpriteEditorControl(document);
        using var host = ShowSpriteDropHost(editor);
        var preview = Descendants(editor).OfType<SpritePreviewControl>().Single();
        var canvas = preview.DropSurface;
        var playback = TemplatePlaybackField<AnimationPreviewPlayback>(editor, "_previewPlayback");
        var properties = Assert.IsType<SpriteProperties>(Descendants(editor).OfType<PropertyGrid>().Single().SelectedObject);
        Assert.True(playback.IsPlaying);
        Assert.Equal(followFrames ? firstInsets : authoredInsets, CanvasValue<CollisionAdjust>(canvas, "_collision"));
        Assert.Equal(followFrames ? firstInsets : authoredInsets, properties.AdjustCollisionArea);

        Assert.True(playback.Advance());
        Assert.Equal((0, 1), (CanvasValue<SpriteFrameDefinition>(canvas, "_frame").XTile,
            CanvasValue<SpriteFrameDefinition>(canvas, "_frame").YTile));
        Assert.Equal(followFrames ? secondInsets : authoredInsets, properties.AdjustCollisionArea);

        if (followFrames)
            Assert.Null(CanvasValue<CollisionAdjust?>(canvas, "_collision"));
        else
            Assert.Equal(authoredInsets, CanvasValue<CollisionAdjust>(canvas, "_collision"));

        Application.DoEvents();
        Assert.True(playback.Advance());
        Assert.Equal(followFrames ? firstInsets : authoredInsets, CanvasValue<CollisionAdjust>(canvas, "_collision"));
        Assert.Equal(followFrames ? firstInsets : authoredInsets, properties.AdjustCollisionArea);
        Assert.Equal(originalJson, SpriteDefinitionSerializer.Instance.ToJson(template));
        Assert.Equal(revision, document.Revision);
        Assert.False(document.IsDirty);
        Assert.False(document.History.CanUndo);
    });

    [Fact]
    public void TemplatePreviewPlaybackPreferenceSurvivesSelectionReloadAndVisibilityWithoutEditingTheTemplate() => Sta(root =>
    {
        var (frame, animation, _) = MakeSpriteDragResources(
            root, packed: false, paint: PaintTemplatePreviewAtlas,
            configureAnimation: ConfigureTemplatePlaybackAnimation);
        using var document = SpriteDocument.Create(root);
        ConfigureTemplatePlaybackDocument(document, frame, animation, startAnimation: false);
        var template = document.Definition;
        var other = document.DuplicateDefinition();
        other.StartAnimation = true;
        var empty = document.AddDefinition();
        document.SelectDefinition(template);
        document.History.ResetSaved();
        string originalJson = SpriteDefinitionSerializer.Instance.ToJson(template);
        string otherJson = SpriteDefinitionSerializer.Instance.ToJson(other);
        long revision = document.Revision;
        using var editor = new SpriteEditorControl(document);
        using var host = ShowSpriteDropHost(editor);
        var preview = Descendants(editor).OfType<SpritePreviewControl>().Single();
        preview.Overlays.Clear();
        var canvas = preview.DropSurface;
        var playback = TemplatePlaybackField<AnimationPreviewPlayback>(editor, "_previewPlayback");
        var play = TemplatePlaybackField<ToolStripButton>(editor, "_previewPlay");
        Assert.True(play.Enabled);
        Assert.False(playback.IsPlaying);
        AssertTemplatePreviewColor(canvas, Color.SteelBlue);

        play.PerformClick();
        Assert.True(playback.IsPlaying);
        AssertTemplatePreviewColor(canvas, Color.Coral);
        Assert.False(template.StartAnimation);

        // An accepted assignment of the same authored frame changes only the local preview choice.
        var drop = AtTemplatePreview(canvas, new ResourceDragData<TilesheetFrameDrag>(frame with { X = 0, Y = 0 }));
        RaiseSpriteDrag(canvas, "Enter", drop);
        Assert.Equal(DragDropEffects.Copy, drop.Effect);
        RaiseSpriteDrag(canvas, "Drop", drop);
        Assert.Equal(DragDropEffects.Copy, drop.Effect);
        Assert.False(playback.IsPlaying);
        AssertTemplatePreviewColor(canvas, Color.SteelBlue);
        Assert.Equal(revision, document.Revision);
        play.PerformClick();
        Assert.True(playback.IsPlaying);
        AssertTemplatePreviewColor(canvas, Color.Coral);
        play.PerformClick();
        Assert.False(playback.IsPlaying);

        editor.SelectDefinition(other);
        Application.DoEvents();
        Assert.True(play.Enabled);
        Assert.False(playback.IsPlaying);
        editor.SelectDefinition(empty);
        Application.DoEvents();
        Assert.False(play.Enabled);
        Assert.False(playback.IsPlaying);
        editor.SelectDefinition(other);
        editor.ReloadSources();
        Application.DoEvents();
        Assert.True(play.Enabled);
        Assert.False(playback.IsPlaying);
        var pane = Descendants(editor).OfType<DockPanel>().Single().Contents.OfType<DockContent>()
            .Single(content => content.Text == "Template preview");
        pane.Hide();
        Application.DoEvents();
        Assert.True(editor.ShowPane("Template preview"));
        Application.DoEvents();
        Assert.False(playback.IsPlaying);

        editor.SelectDefinition(template);
        Application.DoEvents();
        play.PerformClick();
        Assert.True(playback.IsPlaying);
        pane.Hide();
        Application.DoEvents();
        Assert.False(playback.IsPlaying);
        Assert.True(editor.ShowPane("Template preview"));
        Application.DoEvents();
        Assert.True(playback.IsPlaying);
        editor.Visible = false;
        Application.DoEvents();
        Assert.False(playback.IsPlaying);
        editor.Visible = true;
        Application.DoEvents();
        Assert.True(playback.IsPlaying);

        var previousSource = CanvasValue<SpriteTilesheetSource>(canvas, "_source");
        editor.ReloadSources();
        Application.DoEvents();
        Assert.True(playback.IsPlaying);
        Assert.Null(previousSource.Image);
        Assert.NotSame(previousSource, CanvasValue<SpriteTilesheetSource>(canvas, "_source"));
        Assert.True(playback.Advance());
        AssertTemplatePreviewColor(canvas, Color.ForestGreen);
        Assert.Equal(originalJson, SpriteDefinitionSerializer.Instance.ToJson(template));
        Assert.Equal(otherJson, SpriteDefinitionSerializer.Instance.ToJson(other));
        Assert.False(document.IsDirty);
        Assert.False(document.History.CanUndo);
        editor.Dispose();
        Assert.False(playback.IsPlaying);
        Assert.False(playback.Advance());
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TemplatePreviewRetainsTheSimpleCycleEndUntilPlayRestartsIt(bool hideAtEnd) => Sta(root =>
    {
        var (frame, animation, _) = MakeSpriteDragResources(
            root, packed: false, paint: PaintTemplatePreviewAtlas,
            configureAnimation: definition =>
            {
                ConfigureTemplatePlaybackAnimation(definition);
                definition.CycleType = CycleType.Simple;
                definition.HideTileOnCycleEnd = hideAtEnd;
            });
        using var document = SpriteDocument.Create(root);
        ConfigureTemplatePlaybackDocument(document, frame, animation, startAnimation: true);
        var template = document.Definition;
        using var editor = new SpriteEditorControl(document);
        using var host = ShowSpriteDropHost(editor);
        var preview = Descendants(editor).OfType<SpritePreviewControl>().Single();
        preview.Overlays.Clear();
        var canvas = preview.DropSurface;
        var playback = TemplatePlaybackField<AnimationPreviewPlayback>(editor, "_previewPlayback");
        var play = TemplatePlaybackField<ToolStripButton>(editor, "_previewPlay");
        Assert.True(playback.IsPlaying);
        Assert.True(playback.Advance());
        AssertTemplatePreviewColor(canvas, Color.ForestGreen);
        Assert.False(playback.Advance());
        AssertTerminalState();

        document.Edit(template, "Move preview anchor", () => template.NudgeX = 3);
        Application.DoEvents();
        AssertTerminalState();
        var pane = Descendants(editor).OfType<DockPanel>().Single().Contents.OfType<DockContent>()
            .Single(content => content.Text == "Template preview");
        pane.Hide();
        Application.DoEvents();
        Assert.True(editor.ShowPane("Template preview"));
        Application.DoEvents();
        AssertTerminalState();
        long revision = document.Revision;
        play.PerformClick();
        Assert.True(playback.IsPlaying);
        Assert.False(playback.IsHiddenAtEnd);
        Assert.Equal(0, playback.CurrentFrameIndex);
        AssertTemplatePreviewColor(canvas, Color.Coral);
        Assert.Equal(revision, document.Revision);
        Assert.True(template.StartAnimation);
        Assert.Equal((0, 0), (template.Frame!.XTile, template.Frame.YTile));

        void AssertTerminalState()
        {
            Assert.False(playback.IsPlaying);
            Assert.Equal(1, playback.CurrentFrameIndex);
            Assert.Equal(hideAtEnd, playback.IsHiddenAtEnd);
            Assert.True(play.Enabled);
            Assert.Equal("Play", play.Text);

            if (hideAtEnd)
                Assert.False(HasColor(canvas, Color.ForestGreen));
            else
                AssertTemplatePreviewColor(canvas, Color.ForestGreen);
        }
    });

    private static void ConfigureTemplatePlaybackAnimation(AnimationDefinition definition)
    {
        definition.ThrottleTime = 3600;
        definition.CycleType = CycleType.Repeating;
        definition.Frames.Add(new() { Tilesheet = "terrain", RegionName = "ground", XTile = 0, YTile = 1 });
    }

    private static void ConfigureTemplatePlaybackDocument(
        SpriteDocument document,
        TilesheetFrameDrag frame,
        AnimationDrag animation,
        bool startAnimation)
    {
        var template = document.Definition;
        template.Visible = true;
        template.Frame = new() { Tilesheet = "terrain", RegionName = "ground", XTile = 0, YTile = 0 };
        template.AnimationKey = "TORCH.BURN";
        template.StartAnimation = startAnimation;

        if (frame.Address.Location.AssetEntryName is { } frameEntry)
            document.AddPackedTilesheetSource("terrain", frame.Address.Location.Path, frameEntry);
        else
            document.SetLooseTilesheetSource("terrain", frame.Address.Location.Path);

        if (animation.Address.Location.AssetEntryName is { } animationEntry)
            document.AddPackedAnimationSource("torch.burn", animation.Address.Location.Path, animationEntry);
        else
            document.SetLooseAnimationSource("torch.burn", animation.Address.Location.Path);

        document.History.ResetSaved();
    }

    private static T TemplatePlaybackField<T>(SpriteEditorControl editor, string name) =>
        (T)typeof(SpriteEditorControl).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(editor)!;
}
