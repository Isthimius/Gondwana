using System.ComponentModel;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Sprites.Editing;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Tilesheets.Sources;
using WeifenLuo.WinFormsUI.Docking;

namespace Gondwana.Tooling.Studio.Sprites.WinForms.Tests;

public sealed partial class InteractionTests
{
    [Theory]
    [InlineData(false, null, false)]
    [InlineData(true, null, false)]
    [InlineData(true, "secret", false)]
    [InlineData(false, null, true)]
    [InlineData(true, null, true)]
    [InlineData(true, "secret", true)]
    public void AnimationSourceDropsSelectMembersWithoutAssigningAndReplay(bool packed, string? password, bool external) => Sta(root =>
    {
        var (_, animation, _) = MakeSpriteDragResources(root, packed, password);
        using var document = SpriteDocument.Create(root);
        var first = document.Definition;
        var second = document.AddDefinition();
        document.SelectDefinition(first);
        document.History.ResetSaved();
        using var packages = new AssetPackageCatalog { PasswordProvider = _ => password };
        using var editor = new SpriteEditorControl(document, packages);
        using var host = ShowSpriteDropHost(editor);
        editor.ShowPane("Animations");
        Application.DoEvents();
        var browser = Descendants(editor).OfType<AnimationSourceBrowser<AnimationDefinition>>().Single();
        var tree = browser.SourceTree;
        int choices = 0;
        var data = new ResourceDragData<AnimationDrag>(animation.Address with { Member = null }, (_, resolver) =>
        {
            choices++;
            Assert.Contains("torch.burn", resolver.GetMembers(animation.Address.Resource));
            return animation;
        });
        string? transfer = null;
        IDataObject input = data;

        if (external)
        {
            var source = new ResourceDragData<AnimationDrag>(animation);
            Assert.True(source.TryGetData<string>(ResourceDragData.AnimationTransferFormat, out var json));
            transfer = json;
            input = new DataObject(ResourceDragData.AnimationTransferFormat, transfer);
        }

        var args = SpriteDragAt(tree, input, new Point(10, 10));
        RaiseSpriteDrag(tree, "Enter", args);
        Assert.Equal(DragDropEffects.Copy, args.Effect);
        Assert.Equal(0, choices);

        if (transfer is not null)
            args = SpriteDragAt(tree, new DataObject(ResourceDragData.AnimationTransferFormat, transfer), new Point(10, 10));

        RaiseSpriteDrag(tree, "Drop", args);
        Assert.Equal(DragDropEffects.Copy, args.Effect);
        Assert.Equal(external ? 0 : 1, choices);
        Application.DoEvents();
        Assert.Equal(animation.Address, SpriteAnimationAddress(document));
        Assert.Null(first.AnimationKey);
        Assert.False(first.StartAnimation);
        Assert.Null(first.Frame);
        Assert.Empty(second.AnimationSources);
        var physical = Assert.Single(tree.Nodes.Cast<TreeNode>());
        var member = Assert.Single(physical.Nodes.Cast<TreeNode>());
        Assert.Equal("torch.burn", member.Text);
        tree.SelectedNode = member;
        var definition = Assert.IsType<AnimationDefinition>(member.Tag);
        var frame = editor.CreateAnimationFrameDrag(definition, definition.Frames[0]);
        Assert.NotNull(frame);
        Assert.Equal(("terrain", "ground", 1, 1), (frame.Address.Member, frame.RegionName, frame.X, frame.Y));
        Assert.Equal(packed, frame.Address.Location.AssetEntryName is not null);

        document.History.Undo();
        Application.DoEvents();
        Assert.Empty(tree.Nodes);
        Assert.False(document.IsDirty);
        document.History.Redo();
        Application.DoEvents();
        Assert.Single(tree.Nodes);
        document.History.ResetSaved();
        document.SelectDefinition(second);
        Application.DoEvents();
        Assert.Empty(tree.Nodes);
        Assert.Null(tree.SelectedNode);
        Assert.Same(second, editor.SelectedTemplate);
        Assert.Empty(AnimationValues(editor).OfType<string>());
        Assert.False(document.IsDirty);
        document.SelectDefinition(first);
        Application.DoEvents();
        Assert.Single(tree.Nodes);
        Assert.Contains("torch.burn", AnimationValues(editor));
        Assert.False(document.IsDirty);
    });

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void TilesheetDropRefreshesAnimationFrameDiagnosticsWithoutClearingLoadErrors(bool packed, bool missingSource) => Sta(root =>
    {
        var (frame, _, _) = MakeSpriteDragResources(root, packed);
        string path = Path.Combine(root, "fallback.gani");
        var animation = new AnimationDefinition
        {
            Key = "fallback",
            ThrottleTime = .2,
            Frames = [new() { Tilesheet = frame.Address.Member!, RegionName = frame.RegionName, XTile = frame.X, YTile = frame.Y }]
        };

        AnimationDefinitionSerializer.Instance.Save(path, animation);
        using var document = SpriteDocument.Create(root);
        document.SetLooseAnimationSource(animation.Key, path);

        if (missingSource)
            document.SetLooseAnimationSource("missing", Path.Combine(root, "missing.gani"));

        document.History.ResetSaved();
        using var editor = new SpriteEditorControl(document);
        using var host = ShowSpriteDropHost(editor);
        Assert.True(editor.ShowPane("Tilesheets"));
        Application.DoEvents();
        var tiles = Descendants(editor).OfType<TilesheetSourceBrowser>().Single();
        var animations = Descendants(editor).OfType<AnimationSourceBrowser<AnimationDefinition>>().Single();
        var validation = Descendants(editor).OfType<DockContent>().Single(pane => pane.Text == "Validation")
            .Controls.OfType<RichTextBox>().Single();

        const string warning = "WARNING: GANI 'fallback': frame 'terrain:ground (1,1)' is missing or ambiguous.";
        string[] loadWarnings = validation.Lines.Where(line => line.StartsWith("WARNING: ", StringComparison.Ordinal) &&
            line != warning && line.Contains("missing.gani", StringComparison.OrdinalIgnoreCase)).ToArray();

        if (missingSource)
            Assert.NotEmpty(loadWarnings);
        else
            Assert.Empty(loadWarnings);

        Assert.Contains(warning, validation.Lines);
        Assert.False(editor.SourcesLoadedSuccessfully);

        var args = SpriteDragAt(tiles.SourceTree, new ResourceDragData<TilesheetFrameDrag>(frame), new Point(10, 10));
        RaiseSpriteDrag(tiles.SourceTree, "Enter", args);
        Assert.Equal(DragDropEffects.Copy, args.Effect);
        RaiseSpriteDrag(tiles.SourceTree, "Drop", args);
        Assert.Equal(DragDropEffects.Copy, args.Effect);
        Application.DoEvents();
        AssertResolved();

        document.History.Undo();
        Application.DoEvents();
        Assert.Contains(warning, validation.Lines);
        Assert.False(editor.SourcesLoadedSuccessfully);
        document.History.Redo();
        Application.DoEvents();
        AssertResolved();

        void AssertResolved()
        {
            Assert.DoesNotContain(warning, validation.Lines);
            Assert.Equal(!missingSource, editor.SourcesLoadedSuccessfully);
            Assert.All(loadWarnings, line => Assert.Contains(line, validation.Lines));
            animations.Select(animation.Key);
            var selected = Assert.IsType<AnimationDefinition>(animations.SelectedSource);
            Assert.NotNull(editor.CreateAnimationFrameDrag(selected, Assert.Single(selected.Frames)));
            Assert.Null(document.Definition.Frame);
            Assert.Null(document.Definition.AnimationKey);
            editor.UpdateValidation();
            Assert.DoesNotContain(warning, validation.Lines);
        }
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TemplateSwitchReusesOnlyCurrentExactArtwork(bool packed) => Sta(root =>
    {
        var (frame, _, _) = MakeSpriteDragResources(root, packed);
        var resource = frame.Address.Resource;
        using var packages = new AssetPackageCatalog();
        using var document = SpriteDocument.Create(root);
        var first = document.Definition;

        if (packed)
            document.AddPackedTilesheetSource("terrain", resource.Path, resource.EntryName!);
        else
            document.SetLooseTilesheetSource("terrain", resource.Path);

        var second = document.DuplicateDefinition();
        using var editor = new SpriteEditorControl(document, packages);
        using var host = ShowSpriteDropHost(editor);
        var sheets = TemplatePlaybackField<List<SpriteTilesheetSource>>(editor, "_sources");
        var original = Assert.Single(sheets);
        var image = Assert.IsType<Bitmap>(original.Image);
        editor.SelectDefinition(first);
        Application.DoEvents();
        Assert.Same(image, Assert.Single(sheets).Image);

        if (packed)
            packages.Invalidate(resource.Path);
        else
        {
            var path = Path.Combine(root, "atlas.png");
            File.SetLastWriteTimeUtc(path, File.GetLastWriteTimeUtc(path).AddMinutes(1));
        }

        editor.SelectDefinition(second);
        Application.DoEvents();
        Assert.Null(original.Image);
        var replaced = Assert.Single(sheets);
        Assert.NotNull(replaced.Image);
        Assert.NotSame(image, replaced.Image);
        editor.Dispose();
        Assert.Null(replaced.Image);
    });

    [Fact]
    public void BothSourceBrowsersAndPropertiesFollowOnlyTheDocumentSelection() => Sta(root =>
    {
        var (frame, animation, _) = MakeSpriteDragResources(root, false);
        using var document = SpriteDocument.Create(root);
        var first = document.Definition;
        var second = document.AddDefinition();
        document.SelectDefinition(first);
        using var editor = new SpriteEditorControl(document);
        using var host = ShowSpriteDropHost(editor);
        editor.AddTilesheetSources([frame.Address.Location.Path]);
        editor.AddAnimationSources([animation.Address.Location.Path]);
        Application.DoEvents();
        var tiles = Descendants(editor).OfType<TilesheetSourceBrowser>().Single();
        var animations = Descendants(editor).OfType<AnimationSourceBrowser<AnimationDefinition>>().Single();
        Assert.NotEmpty(tiles.SourceTree.Nodes);
        Assert.Equal(2, animations.SourceTree.Nodes[0].Nodes.Count);
        Assert.Null(first.AnimationKey);
        document.History.ResetSaved();

        document.SelectDefinition(second);
        Application.DoEvents();
        Assert.Empty(tiles.SourceTree.Nodes);
        Assert.Empty(animations.SourceTree.Nodes);
        Assert.Null(tiles.SelectedFrameTag);
        var properties = Assert.IsType<SpriteProperties>(Descendants(editor).OfType<PropertyGrid>().Single().SelectedObject);
        Assert.Equal(second.Key, properties.Key);
        Assert.Equal(new string?[] { null }, AnimationValues(editor));
        Assert.False(document.IsDirty);
        document.SelectDefinition(first);
        Application.DoEvents();
        Assert.NotEmpty(tiles.SourceTree.Nodes);
        Assert.Equal(2, animations.SourceTree.Nodes[0].Nodes.Count);
        Assert.False(document.IsDirty);

        document.AssignAnimation(first, "TORCH.BURN");
        Application.DoEvents();
        animations.Select("torch.burn");
        var toolbar = Descendants(editor).OfType<ToolStrip>().Single(bar => bar.Name == "GsprAnimationsToolbar");
        Assert.Equal(new[] { "Add GANI…", "Add from GAF…", "Remove", "Sprite states…" },
            toolbar.Items.OfType<ToolStripButton>().Select(button => button.Text));
        var remove = toolbar.Items.OfType<ToolStripButton>().Single(button => button.Text == "Remove");
        Assert.Equal(ToolStripItemDisplayStyle.Image, remove.DisplayStyle);
        Assert.Equal("Remove", remove.ToolTipText);
        remove.PerformClick();
        Application.DoEvents();
        Assert.Equal("TORCH.BURN", first.AnimationKey);
        Assert.Contains("TORCH.BURN", AnimationValues(editor));
        Assert.Single(first.AnimationSources);
        document.History.Undo();
        Application.DoEvents();
        Assert.Equal(2, first.AnimationSources.Count);
        Assert.Equal(2, animations.SourceTree.Nodes[0].Nodes.Count);

        var changed = AnimationDefinitionSerializer.Instance.LoadAll(animation.Address.Location.Path).ToList();
        changed.Single(member => member.Key == "torch.burn").Frames.Clear();
        AnimationDefinitionSerializer.Instance.SaveAll(animation.Address.Location.Path, changed);
        document.History.ResetSaved();
        editor.ReloadSources();
        animations.Select("TORCH.BURN");
        Assert.Empty(animations.SelectedSource!.Frames);
        Assert.False(document.IsDirty);
    });

    [Fact]
    public void AnimationSourceDropRejectsChangedSelectionAndMissingDependencies() => Sta(root =>
    {
        var (frame, animation, _) = MakeSpriteDragResources(root, false);
        using var document = SpriteDocument.Create(root);
        var first = document.Definition;
        var second = document.AddDefinition();
        document.SelectDefinition(first);
        document.History.ResetSaved();
        using var editor = new SpriteEditorControl(document);
        using var host = ShowSpriteDropHost(editor);
        editor.ShowPane("Animations");
        Application.DoEvents();
        var tree = Descendants(editor).OfType<AnimationSourceBrowser<AnimationDefinition>>().Single().SourceTree;
        var args = SpriteDragAt(tree, new ResourceDragData<AnimationDrag>(animation), new Point(10, 10));
        RaiseSpriteDrag(tree, "Enter", args);
        document.SelectDefinition(second);
        RaiseSpriteDrag(tree, "Drop", args);
        Assert.Equal(DragDropEffects.None, args.Effect);
        Assert.Empty(first.AnimationSources);
        Assert.Empty(second.AnimationSources);
        File.Delete(frame.Address.Location.Path);
        args = SpriteDragAt(tree, new ResourceDragData<AnimationDrag>(animation), new Point(10, 10));
        RaiseSpriteDrag(tree, "Enter", args);
        RaiseSpriteDrag(tree, "Drop", args);
        Assert.Equal(DragDropEffects.None, args.Effect);
        Assert.Empty(second.AnimationSources);
        Assert.False(document.IsDirty);
        Assert.False(document.History.CanUndo);
    });

    [Fact]
    public void RemovedTemplatesPaneRecoversAndRetainsDockIdentities() => Sta(root =>
    {
        var store = new DockLayoutStore("gspr");

        using (var editor = new SpriteEditorControl(SpriteDocument.Create(root)))
        using (var host = ShowSpriteDropHost(editor))
        {
            var dock = Descendants(editor).OfType<DockPanel>().Single();
            using var bytes = new MemoryStream();
            dock.SaveAsXml(bytes, System.Text.Encoding.UTF8);
            var xml = System.Text.Encoding.UTF8.GetString(bytes.ToArray())
                .Replace("gspr.gani-animations", "gspr.sprites", StringComparison.Ordinal);
            Assert.True(store.Write(System.Text.Encoding.UTF8.GetBytes(xml)));
        }

        using var restored = new SpriteEditorControl(SpriteDocument.Create(root));
        using var restoredHost = ShowSpriteDropHost(restored);
        var panes = Descendants(restored).OfType<DockPanel>().Single().Contents.OfType<PersistentDockContent>().ToArray();
        Assert.Equal(new[] { "Template preview", "Tilesheets", "Animations", "Properties", "Validation" }, SpriteEditorControl.PaneNames);
        Assert.Equal(5, panes.Length);
        Assert.DoesNotContain(panes, pane => pane.Text == "Templates" || pane.PersistenceId == "gspr.sprites");
        Assert.Equal(new[] { "gspr.gani-animations", "gspr.gts-sources", "gspr.properties", "gspr.sprite-preview", "gspr.validation" },
            panes.Select(pane => pane.PersistenceId).Order());
        Assert.True(restored.IsPaneVisible("Animations"));
        Assert.Empty(Descendants(restored).OfType<ListBox>());
        var preview = Descendants(restored).OfType<SpritePreviewControl>().Single();
        var handle = preview.Toolbar.Items.OfType<ToolStripControlHost>().Single(item => item.Name == "DragTemplate");
        Assert.Equal("Drag template", handle.Control.Text);
        Assert.Null(restored.CreateTemplateDrag(restored.SelectedTemplate));
        restored.Document.Save(Path.Combine(root, "actors.gspr"));
        var drag = restored.CreateTemplateDrag(restored.SelectedTemplate)!;
        Assert.Equal(restored.SelectedTemplate.Key, drag.Address.Member);
    });

    private static PropertyContext AnimationContext(SpriteProperties properties) =>
        new(properties, TypeDescriptor.GetProperties(properties)[nameof(SpriteProperties.AnimationKey)]!);

    private static string?[] AnimationValues(SpriteEditorControl editor)
    {
        var properties = Assert.IsType<SpriteProperties>(Descendants(editor).OfType<PropertyGrid>().Single().SelectedObject);
        var context = AnimationContext(properties);
        return context.PropertyDescriptor.Converter.GetStandardValues(context)!.Cast<string?>().ToArray();
    }

    private sealed class PropertyContext(object instance, PropertyDescriptor property) : ITypeDescriptorContext
    {
        public IContainer? Container => null;
        public object Instance => instance;
        public PropertyDescriptor PropertyDescriptor => property;
        public object? GetService(Type serviceType) => null;
        public bool OnComponentChanging() => true;
        public void OnComponentChanged() { }
    }
}
