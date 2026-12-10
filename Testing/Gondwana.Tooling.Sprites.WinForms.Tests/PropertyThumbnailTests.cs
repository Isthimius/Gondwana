using System.ComponentModel;
using System.Drawing.Design;
using System.Reflection;
using System.Windows.Forms.Design;
using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Sprites.Editing;
using Gondwana.Tooling.Studio.Shared.WinForms;

namespace Gondwana.Tooling.Studio.Sprites.WinForms.Tests;

public sealed partial class InteractionTests
{
    /// <summary>Accepting an equal value updates only the inspected artwork despite native PropertyGrid equality suppression.</summary>
    [Fact]
    public void EqualSpriteThumbnailChoicesUpdatePreviewWithoutAnotherPropertyGridCommit() => Sta(root =>
    {
        var (frame, animation, _) = MakeSpriteDragResources(root, packed: false, paint: PaintTemplatePreviewAtlas);
        using var document = SpriteDocument.Create(root);
        AddThumbnailSources(document, frame, animation);
        var definition = document.Definition;
        definition.Visible = true;
        document.AssignFrame(definition, new() { Tilesheet = "terrain", RegionName = "ground" });
        document.AssignAnimation(definition, "torch.burn");
        document.Edit(definition, "Start animation", () => definition.StartAnimation = true);
        document.History.ResetSaved();
        using var editor = new SpriteEditorControl(document);
        using var host = ShowSpriteDropHost(editor);
        var preview = Descendants(editor).OfType<SpritePreviewControl>().Single();
        preview.Overlays.Clear();
        var properties = Assert.IsType<SpriteProperties>(Descendants(editor).OfType<PropertyGrid>().Single().SelectedObject);
        var originalFrame = properties.Frame;
        string? originalAnimation = properties.AnimationKey;
        long revision = document.Revision;
        AssertTemplatePreviewColor(preview.DropSurface, Color.Coral);

        object? Pick(string name, Keys key, bool reload = false)
        {
            var property = TypeDescriptor.GetProperties(properties)[name]!;
            var picker = Assert.IsType<ThumbnailPropertyEditor>(property.GetEditor(typeof(UITypeEditor)));
            var value = property.GetValue(properties);
            var service = new SpriteThumbnailEditorService(list =>
            {
                SelectThumbnail(list, 1, key);

                if (reload)
                    editor.ReloadSources();
            });

            // Native PropertyGrid skips SetValue when the returned value equals its current value.
            return picker.EditValue(new PropertyContext(properties, property), service, value);
        }

        Assert.Same(originalFrame, Pick(nameof(SpriteProperties.Frame), Keys.Escape));
        AssertTemplatePreviewColor(preview.DropSurface, Color.Coral);
        Assert.Same(originalFrame, Pick(nameof(SpriteProperties.Frame), Keys.Enter));
        AssertTemplatePreviewColor(preview.DropSurface, Color.SteelBlue);
        Application.DoEvents();
        AssertTemplatePreviewColor(preview.DropSurface, Color.SteelBlue);
        Assert.Same(originalAnimation, Pick(nameof(SpriteProperties.AnimationKey), Keys.Enter));
        AssertTemplatePreviewColor(preview.DropSurface, Color.Coral);
        Application.DoEvents();
        AssertTemplatePreviewColor(preview.DropSurface, Color.Coral);
        Assert.Same(originalFrame, Pick(nameof(SpriteProperties.Frame), Keys.Enter, reload: true));
        AssertTemplatePreviewColor(preview.DropSurface, Color.Coral);
        Assert.Same(originalFrame, definition.Frame);
        Assert.Equal(originalAnimation, definition.AnimationKey);
        Assert.True(definition.StartAnimation);
        Assert.Equal(revision, document.Revision);
        Assert.False(document.IsDirty);
        Assert.False(document.History.CanUndo);
    });

    /// <summary>Both properties use the shared picker and retain exact member artwork and authored assignment behavior.</summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void SpritePropertyThumbnailsChooseLooseOrPackedMembersAndPreserveFlags(bool packed, bool startAnimation) => Sta(root =>
    {
        var (frame, animation, _) = MakeSpriteDragResources(root, packed);
        using var document = SpriteDocument.Create(root);
        AddThumbnailSources(document, frame, animation);
        var definition = document.Definition;
        document.AssignFrame(definition, new() { Tilesheet = "terrain", RegionName = "ground" });
        document.AssignAnimation(definition, "torch.burn");
        document.Edit(definition, "Set startup preference", () => definition.StartAnimation = startAnimation);
        document.History.ResetSaved();
        using var editor = new SpriteEditorControl(document);
        using var host = ShowSpriteDropHost(editor);
        var properties = Assert.IsType<SpriteProperties>(Descendants(editor).OfType<PropertyGrid>().Single().SelectedObject);
        var source = Assert.IsAssignableFrom<IThumbnailPropertySource>(properties);
        Assert.True(source.ThumbnailContextIsCurrent);
        var descriptor = TypeDescriptor.GetProperties(properties)[nameof(SpriteProperties.Frame)]!;
        var picker = Assert.IsType<ThumbnailPropertyEditor>(descriptor.GetEditor(typeof(UITypeEditor)));
        var context = new PropertyContext(properties, descriptor);
        Assert.Equal(UITypeEditorEditStyle.DropDown, picker.GetEditStyle(context));
        Assert.True(picker.GetPaintValueSupported(context));
        var choices = source.GetThumbnailChoices(descriptor.Name, properties.Frame);
        Assert.Equal(5, choices.Count);
        var chosen = Assert.IsType<SpriteFrameDefinition>(choices[4].Value);
        Assert.Equal(("terrain", "ground", 1, 1), (chosen.Tilesheet, chosen.RegionName, chosen.XTile, chosen.YTile));
        Assert.Equal(new Rectangle(16, 16, 16, 16), choices[4].Preview!.Value.SourceBounds);
        Assert.Contains(packed ? "assets.gaf/tiles/nested/atlas.gts" : "atlas.gts", choices[4].Text);
        Assert.Equal(new Rectangle(0, 0, 16, 16), source.GetThumbnailPreview(descriptor.Name, properties.Frame)!.Value.SourceBounds);

        var service = new SpriteThumbnailEditorService(list => SelectThumbnail(list, 4, Keys.Enter));
        var selected = picker.EditValue(context, service, properties.Frame);
        Assert.True(service.Closed);
        Assert.False(document.IsDirty);
        descriptor.SetValue(properties, selected);
        Application.DoEvents();
        Assert.Equal((1, 1), (definition.Frame!.XTile, definition.Frame.YTile));
        Assert.NotSame(selected, definition.Frame);
        Assert.Equal("torch.burn", definition.AnimationKey);
        Assert.Equal(startAnimation, definition.StartAnimation);
        Assert.True(document.History.CanUndo);
        document.History.Undo();
        Application.DoEvents();
        Assert.Equal((0, 0), (definition.Frame!.XTile, definition.Frame.YTile));
        Assert.False(document.IsDirty);
        document.History.Redo();
        Application.DoEvents();
        Assert.Equal((1, 1), (definition.Frame!.XTile, definition.Frame.YTile));

        properties.Frame = null;
        Application.DoEvents();
        Assert.Null(definition.Frame);
        Assert.Equal("torch.burn", definition.AnimationKey);
        Assert.Equal(startAnimation, definition.StartAnimation);
        document.History.Undo();
        Application.DoEvents();
        Assert.NotNull(definition.Frame);

        properties.AnimationKey = null;
        Application.DoEvents();
        Assert.False(definition.StartAnimation);
        document.History.ResetSaved();
        descriptor = TypeDescriptor.GetProperties(properties)[nameof(SpriteProperties.AnimationKey)]!;
        picker = Assert.IsType<ThumbnailPropertyEditor>(descriptor.GetEditor(typeof(UITypeEditor)));
        context = new PropertyContext(properties, descriptor);
        choices = source.GetThumbnailChoices(descriptor.Name, properties.AnimationKey);
        Assert.Equal(2, choices.Count);
        Assert.Equal("torch.burn", choices[1].Value);
        Assert.Contains(packed ? "assets.gaf/animations/nested/torch.gani" : "torch.gani", choices[1].Text);
        Assert.Equal(new Rectangle(16, 16, 16, 16), choices[1].Preview!.Value.SourceBounds);
        var savedFrame = definition.Frame;
        service = new SpriteThumbnailEditorService(list => SelectThumbnail(list, 1, Keys.Enter));
        selected = picker.EditValue(context, service, properties.AnimationKey);
        Assert.False(document.IsDirty);
        descriptor.SetValue(properties, selected);
        Application.DoEvents();
        Assert.Equal("torch.burn", definition.AnimationKey);
        Assert.False(definition.StartAnimation);
        Assert.Same(savedFrame, definition.Frame);
        document.History.Undo();
        Application.DoEvents();
        Assert.Null(definition.AnimationKey);
        Assert.False(document.IsDirty);
    });

    /// <summary>Navigation, cancellation, source replacement, and changing templates cannot commit a stale dropdown value.</summary>
    [Theory]
    [InlineData("escape")]
    [InlineData("dismiss")]
    [InlineData("reload")]
    [InlineData("definition")]
    public void SpritePropertyThumbnailsCancelAndRejectStaleSelections(string action) => Sta(root =>
    {
        var (frame, animation, _) = MakeSpriteDragResources(root, packed: false);
        using var document = SpriteDocument.Create(root);
        var first = document.Definition;
        var second = document.AddDefinition();
        document.SelectDefinition(first);
        AddThumbnailSources(document, frame, animation);
        document.AssignFrame(first, new() { Tilesheet = "terrain", RegionName = "ground" });
        document.History.ResetSaved();
        using var editor = new SpriteEditorControl(document);
        using var host = ShowSpriteDropHost(editor);
        var properties = Assert.IsType<SpriteProperties>(Descendants(editor).OfType<PropertyGrid>().Single().SelectedObject);
        var descriptor = TypeDescriptor.GetProperties(properties)[nameof(SpriteProperties.Frame)]!;
        var picker = Assert.IsType<ThumbnailPropertyEditor>(descriptor.GetEditor(typeof(UITypeEditor)));
        var context = new PropertyContext(properties, descriptor);
        var original = properties.Frame;
        var service = new SpriteThumbnailEditorService(list =>
        {
            SelectThumbnail(list, 4, action == "escape" ? Keys.Escape : action == "dismiss" ? null : Keys.Enter);

            if (action == "reload")
            {
                editor.ReloadSources();
                Assert.False(list.Choices[4].CanSelect);
                Assert.Null(list.Choices[4].Preview);
            }

            if (action == "definition")
                editor.SelectDefinition(second);
        });

        Assert.Same(original, picker.EditValue(context, service, original));
        Assert.Same(original, first.Frame);
        Assert.Null(second.Frame);
        Assert.False(document.IsDirty);
        Assert.False(document.History.CanUndo);
    });

    /// <summary>Duplicate logical GTS names remain unavailable instead of silently choosing one physical source.</summary>
    [Fact]
    public void SpriteFrameThumbnailsKeepMissingAndAmbiguousReferencesVisible() => Sta(root =>
    {
        var (frame, _, _) = MakeSpriteDragResources(root, packed: false);
        var (duplicate, _, _) = MakeSpriteDragResources(Path.Combine(root, "other"), packed: false);
        using var document = SpriteDocument.Create(root);
        document.Definition.TilesheetSources.Add(SpriteTilesheetSourceDefinition.Loose("terrain", frame.Address.Resource.Path));
        document.Definition.TilesheetSources.Add(SpriteTilesheetSourceDefinition.Loose("terrain", duplicate.Address.Resource.Path));
        document.AssignFrame(document.Definition, new() { Tilesheet = "terrain", RegionName = "ground", XTile = 1 });
        document.AssignAnimation(document.Definition, "missing.animation");
        document.History.ResetSaved();
        using var editor = new SpriteEditorControl(document);
        using var host = ShowSpriteDropHost(editor);
        var properties = Assert.IsType<SpriteProperties>(Descendants(editor).OfType<PropertyGrid>().Single().SelectedObject);
        var source = Assert.IsAssignableFrom<IThumbnailPropertySource>(properties);
        var frames = source.GetThumbnailChoices(nameof(SpriteProperties.Frame), properties.Frame);
        Assert.Equal(2, frames.Count);
        Assert.Equal(1, frames.IndexOf(properties.Frame));
        Assert.False(frames[1].CanSelect);
        Assert.Contains("terrain:ground (1,0)", frames[1].Text);
        Assert.Null(frames[1].Preview);
        Assert.Null(source.GetThumbnailPreview(nameof(SpriteProperties.Frame), properties.Frame));
        var animations = source.GetThumbnailChoices(nameof(SpriteProperties.AnimationKey), properties.AnimationKey);
        Assert.Equal(2, animations.Count);
        Assert.Equal(1, animations.IndexOf(properties.AnimationKey));
        Assert.False(animations[1].CanSelect);
        Assert.Contains("missing.animation", animations[1].Text);
        Assert.False(document.IsDirty);
    });

    private static void AddThumbnailSources(SpriteDocument document, TilesheetFrameDrag frame, AnimationDrag animation)
    {
        if (frame.Address.Resource.EntryName is { } gtsEntry && animation.Address.Resource.EntryName is { } ganiEntry)
        {
            document.AddPackedTilesheetSource(frame.Address.Member!, frame.Address.Resource.Path, gtsEntry);
            document.AddPackedAnimationSource(animation.Address.Member!, animation.Address.Resource.Path, ganiEntry);
        }
        else
        {
            document.SetLooseTilesheetSource(frame.Address.Member!, frame.Address.Resource.Path);
            document.SetLooseAnimationSource(animation.Address.Member!, animation.Address.Resource.Path);
        }
    }

    private static void SelectThumbnail(ThumbnailChoiceList list, int index, Keys? key)
    {
        list.SelectedIndices.Clear();
        list.Items[index].Selected = true;
        list.Items[index].Focused = true;

        if (key is { } command)
            typeof(ThumbnailChoiceList).GetMethod("OnKeyDown", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(list, [new KeyEventArgs(command)]);
    }

    private sealed class SpriteThumbnailEditorService(Action<ThumbnailChoiceList> choose) : IWindowsFormsEditorService, IServiceProvider
    {
        internal bool Closed { get; private set; }
        public object? GetService(Type serviceType) => serviceType == typeof(IWindowsFormsEditorService) ? this : null;
        public void CloseDropDown() => Closed = true;
        public DialogResult ShowDialog(Form dialog) => throw new NotSupportedException();

        public void DropDownControl(Control control)
        {
            control.CreateControl();
            choose(Assert.IsType<ThumbnailChoiceList>(control));
        }
    }
}
