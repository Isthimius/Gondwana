using System.ComponentModel;
using System.Drawing.Design;
using System.Text;
using System.Windows.Forms.Design;
using Gondwana.Assets;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Tooling.Animations.Editing;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms.Navigation;
using Gondwana.Tooling.Tilesheets.Sources;

namespace Gondwana.Tooling.Studio.Animations.WinForms.Tests;

public sealed partial class AnimationEditorTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NextCycleChoicesUseEachMembersExactFirstFrameAndOneUndo(bool packed) =>
        WithNextCycleEditor(packed, (editor, document) =>
        {
            var adapter = Field<AnimationPropertyAdapter>(editor, "_propertyAdapter");
            var property = TypeDescriptor.GetProperties(adapter)[nameof(AnimationPropertyAdapter.NextCycleKey)]!;
            var context = new NextCycleContext(adapter, property);
            var chooser = Assert.IsType<ThumbnailPropertyEditor>(property.GetEditor(typeof(UITypeEditor)));
            var borrowed = Assert.Single(Field<List<TilesheetSource>>(editor, "_sources"));
            TilesheetSource[] owned = [];
            AssertNextCycleColor(adapter, Color.Red);
            var service = new NextCycleEditorService(list =>
            {
                Assert.Equal(5, list.Choices.Count);
                int idle = list.Choices.IndexOf("ACTOR.IDLE");
                var choice = list.Choices[idle];
                Assert.Equal("actor.idle", choice.Value);
                Assert.Contains(packed ? "resources.gaf/animations/cycles.gani" : "cycles.gani", choice.Text);
                Assert.Equal(new Rectangle(16, 0, 16, 16), choice.Preview!.Value.SourceBounds);
                Assert.Equal(Color.Blue.ToArgb(), choice.Preview.Value.Image.GetPixel(20, 8).ToArgb());
                Assert.Same(borrowed.Image, list.Choices[list.Choices.IndexOf("actor.walk")].Preview!.Value.Image);
                Assert.NotSame(borrowed.Image, choice.Preview.Value.Image);
                owned = CachedNextCycleSources(editor);
                Assert.Single(owned); // The two members using the second GTS share its decoded image.
                SelectNextCycleRow(list, idle, Keys.Enter);
            });

            object? selected = chooser.EditValue(context, service, adapter.NextCycleKey);
            Assert.Equal("actor.idle", selected);
            Assert.False(document.IsDirty);
            property.SetValue(adapter, selected);
            Application.DoEvents();
            Assert.Equal("actor.idle", document.Definition.NextCycleKey);
            AssertNextCycleColor(adapter, Color.Blue);
            Assert.All(owned, source => Assert.NotNull(source.Image));
            Assert.Same(Assert.Single(owned).Image, adapter.Visuals!.Preview("actor.idle")!.Value.Image);
            Assert.NotNull(borrowed.Image);
            Assert.Equal(new[] { "actor.walk", "actor.idle", "actor.jump", "(self)" }, document.Definitions.Select(member => member.Key));
            document.History.Undo();
            Application.DoEvents();
            Assert.Null(document.Definition.NextCycleKey);
            AssertNextCycleColor(adapter, Color.Red);
            Assert.False(document.History.CanUndo);
            Assert.False(document.IsDirty);
            document.History.Redo();
            Application.DoEvents();
            Assert.Equal("actor.idle", document.Definition.NextCycleKey);
            AssertNextCycleColor(adapter, Color.Blue);
        });

    [Fact]
    public void LocalCycleSelectionSurvivesLateNavigationBindingDisposal() =>
        WithNextCycleEditor(false, (editor, document) =>
        {
            var sourceTree = Field<TreeView>(editor, "_sourceTree");
            var animationTree = Field<TreeView>(editor, "_animationSourceTree");
            var sourceSizing = NavigationSizing.Attach(sourceTree);
            sourceSizing.Dispose();

            // A teardown refresh must not throw when the source tree's image binding
            // has already been released but a native selection notification arrives.
            animationTree.SelectedNode = animationTree.Nodes[0].Nodes[1];
            Application.DoEvents();

            Assert.Same(document.Definitions[1], document.Definition);
        });

    [Fact]
    public void GaniAnimationSourcesShowSelfFirstAndRetainLocalChoicesWhenExternalKeysOverlap() =>
        WithNextCycleEditor(false, (editor, document) =>
        {
            string directory = Path.Combine(document.BaseDirectory, "external");
            using var external = CreateNextCycleDocument(directory, packed: false);
            editor.AddAnimationSources([external.FilePath!]);
            Application.DoEvents();

            var tree = Field<TreeView>(editor, "_animationSourceTree");
            Assert.Equal(2, tree.Nodes.Count);
            var self = tree.Nodes[0];
            Assert.Equal("cycles.gani (self)", self.Text);
            Assert.Equal(document.Definitions.Select(member => member.Key),
                self.Nodes.Cast<TreeNode>().Select(node => node.Text));
            var externalRoot = tree.Nodes[1];
            Assert.Equal("cycles.gani", externalRoot.Text);
            Assert.Equal(document.AnimationSources.Count, externalRoot.Nodes.Count);
            Assert.All(externalRoot.Nodes.Cast<TreeNode>(), node =>
                Assert.Contains("Duplicate key", node.ToolTipText));

            var adapter = Field<AnimationPropertyAdapter>(editor, "_propertyAdapter");
            var choices = adapter.Visuals!.Choices(adapter.NextCycleKey);
            Assert.Equal(document.Definitions.Count + 1, choices.Count);
            var idle = choices[choices.IndexOf("actor.idle")];
            Assert.True(idle.CanSelect);
            Assert.Contains("cycles.gani (self)", idle.Text);
            Assert.Contains("duplicates a cycle in this GANI",
                Field<ValidationTextBox>(editor, "_validation").Text);

            // One click on a local cycle switches the viewed definition and retains
            // the same document-level source inventory and next-cycle choices.
            var secondLocal = document.Definitions[1];
            tree.SelectedNode = self.Nodes[1];
            Application.DoEvents();
            Assert.Same(secondLocal, document.Definition);
            Assert.Equal(2, tree.Nodes.Count);
            Assert.Same(externalRoot, tree.Nodes[1]);
            Assert.Equal(document.AnimationSources.Count, externalRoot.Nodes.Count);
            var secondChoices = adapter.Visuals!.Choices(adapter.NextCycleKey);
            Assert.True(secondChoices[secondChoices.IndexOf("actor.walk")].CanSelect);

            // The toolbar must update the (self) selection as well as the preview.
            var definitionBar = Assert.Single(editor.Controls.OfType<DefinitionSelectionBar<AnimationDefinition>>());
            var selector = Assert.Single(definitionBar.Items.OfType<ToolStripComboBox>());
            bool wasDirty = document.IsDirty;
            selector.SelectedIndex = 2;
            Application.DoEvents();
            Assert.Same(document.Definitions[2], document.Definition);
            Assert.Same(self.Nodes[2], tree.SelectedNode);
            Assert.Equal(wasDirty, document.IsDirty);

            selector.SelectedIndex = 1;
            Application.DoEvents();
            Assert.Same(secondLocal, document.Definition);
            Assert.Same(self.Nodes[1], tree.SelectedNode);
            Assert.Equal(wasDirty, document.IsDirty);

            // Selecting an external node is informational; only double-click opens it.
            var externalCycle = externalRoot.Nodes.Cast<TreeNode>()
                .Single(node => node.Name == "actor.idle");
            tree.SelectedNode = externalCycle;
            Application.DoEvents();
            Assert.Same(secondLocal, document.Definition);
            ResourceAddress? opened = null;
            editor.OpenSourceRequested += address => opened = address;
            typeof(TreeView).GetMethod("OnNodeMouseDoubleClick", PrivateInstance)!.Invoke(tree,
            [
                new TreeNodeMouseClickEventArgs(externalCycle, MouseButtons.Left, 2, 0, 0)
            ]);
            Assert.Equal("actor.idle", opened?.Member);
            Assert.Same(secondLocal, document.Definition);

            int count = document.AnimationSources.Count;
            var remove = typeof(AnimationEditorControl).GetMethod("RemoveSelectedAnimationSources", PrivateInstance)!;
            tree.SelectedNode = self;
            remove.Invoke(editor, null);
            tree.SelectedNode = self.Nodes[0];
            remove.Invoke(editor, null);
            Assert.Equal(count, document.AnimationSources.Count);

            using var toolbar = Assert.IsAssignableFrom<ToolStrip>(
                typeof(AnimationEditorControl).GetMethod("BuildSourceToolbar", PrivateInstance)!.Invoke(editor, null));
            Assert.DoesNotContain(toolbar.Items.Cast<ToolStripItem>(), item =>
                item.Text == "Reload sources" || item.ToolTipText == "Reload sources");
        });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ExternalNextCycleUsesReferencedMemberAndKeepsDropdownDuringRefresh(bool packed) =>
        WithNextCycleEditor(false, (editor, document) =>
        {
            string directory = Path.Combine(document.BaseDirectory, "external");
            using var external = CreateNextCycleDocument(directory, packed);
            var adapter = Field<AnimationPropertyAdapter>(editor, "_propertyAdapter");
            var descriptor = TypeDescriptor.GetProperties(adapter)[nameof(AnimationPropertyAdapter.NextCycleKey)]!;
            var context = new NextCycleContext(adapter, descriptor);
            var chooser = Assert.IsType<ThumbnailPropertyEditor>(descriptor.GetEditor(typeof(UITypeEditor)));

            // Give the external member a unique key so its own source can be selected.
            editor.SelectDefinition(document.Definitions[1]);
            document.RenameDefinition("local.idle");
            editor.SelectDefinition(document.Definitions[0]);

            if (packed)
                editor.AddPackedAnimationSource(new(
                    new(external.PackedLocation!.Path, AssetTypes.AnimationDefinition, external.PackedLocation.AssetEntryName),
                    "actor.idle"));
            else
            {
                using var image = new Bitmap(32, 16);
                using (var graphics = Graphics.FromImage(image))
                    graphics.Clear(Color.Lime);
                image.Save(Path.Combine(directory, "second", "sheet.png"), System.Drawing.Imaging.ImageFormat.Png);
                editor.AddAnimationSources([external.FilePath!]);
            }

            Assert.False(adapter.Visuals!.IsCurrent);
            Assert.Equal(UITypeEditorEditStyle.DropDown, chooser.GetEditStyle(context));
            Application.DoEvents();
            var choices = adapter.Visuals!.Choices("actor.idle");
            var selected = choices[choices.IndexOf("actor.idle")];
            Assert.True(selected.CanSelect);
            Assert.Contains(packed ? "resources.gaf/animations/cycles.gani" : "cycles.gani", selected.Text);
            Assert.Equal((packed ? Color.Blue : Color.Lime).ToArgb(), selected.Preview!.Value.Image.GetPixel(20, 8).ToArgb());
            Assert.True(choices[choices.IndexOf("local.idle")].CanSelect);
            if (!packed)
            {
                var local = choices[choices.IndexOf("actor.jump")];
                Assert.True(local.CanSelect); // The external file also defines it; the local definition wins.
                Assert.Contains("cycles.gani (self)", local.Text);
            }

            var reference = document.AnimationSources.Single(source => source.AnimationKey == "actor.idle");
            Assert.True(document.Edit(reference, "Change animation source", () =>
            {
                if (packed)
                    reference.AssetEntryName = "missing.gani";
                else
                    reference.GaniPath = "missing.gani";
            }));
            Application.DoEvents();
            var missing = adapter.Visuals!.Choices("actor.idle");
            Assert.False(missing[missing.IndexOf("actor.idle")].CanSelect);
            document.History.Undo();
            Application.DoEvents();
            var restored = adapter.Visuals!.Choices("actor.idle");
            Assert.True(restored[restored.IndexOf("actor.idle")].CanSelect);

            document.History.Undo();
            Application.DoEvents();
            var removed = adapter.Visuals!.Choices("actor.idle");
            Assert.False(removed[removed.IndexOf("actor.idle")].CanSelect);
            Assert.Equal(UITypeEditorEditStyle.DropDown, chooser.GetEditStyle(context));
        });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NextCycleMetadataEditsReuseDecodedSourcesAndInvalidateOldChoices(bool packed) =>
        WithNextCycleEditor(packed, (editor, document) =>
        {
            var adapter = Field<AnimationPropertyAdapter>(editor, "_propertyAdapter");
            var packages = Field<AssetPackageCatalog>(editor, "_packages");
            int imageReads = 0;
            packages.OpenAssetOverride = (_, type, _) =>
            {
                if (type == AssetTypes.Image)
                    imageReads++;

                return null;
            };

            adapter.NextCycleKey = "actor.idle";
            Application.DoEvents();
            var snapshot = adapter.Visuals!;
            var choices = snapshot.Choices(adapter.NextCycleKey);
            int idle = choices.IndexOf("actor.idle");
            var cached = Assert.Single(CachedNextCycleSources(editor));
            var image = cached.Image;
            int previousReads = imageReads;

            if (packed)
                Assert.True(previousReads > 0);

            adapter.ThrottleTime = .25;
            Assert.False(choices[idle].CanSelect);
            Assert.Null(choices[idle].Preview);
            Assert.Same(image, cached.Image);
            Application.DoEvents();
            Assert.NotSame(snapshot, adapter.Visuals);
            Assert.Same(cached, Assert.Single(CachedNextCycleSources(editor)));
            Assert.Same(image, adapter.Visuals!.Preview("actor.idle")!.Value.Image);
            Assert.False(choices[0].CanSelect);
            var frame = document.Definition.Frames[0];
            document.Edit(frame, "Change frame duration", () => frame.DurationSeconds = .5);
            Application.DoEvents();
            Assert.Same(image, adapter.Visuals!.Preview("actor.idle")!.Value.Image);
            Assert.Equal(previousReads, imageReads);
            AssertNextCycleColor(adapter, Color.Blue);
            editor.ReloadSources();
            Application.DoEvents();
            var reloaded = Assert.Single(CachedNextCycleSources(editor));
            Assert.Null(cached.Image);
            Assert.NotSame(image, reloaded.Image);
            AssertNextCycleColor(adapter, Color.Blue);

            if (packed)
                Assert.True(imageReads > previousReads);

            editor.Dispose();
            Assert.Null(reloaded.Image);
        });

    [Fact]
    public void NextCycleSourceReplacementPrunesUnusedImagesAndSaveAsReloadsTheirContext() =>
        WithNextCycleEditor(false, (editor, document) =>
        {
            var adapter = Field<AnimationPropertyAdapter>(editor, "_propertyAdapter");
            adapter.NextCycleKey = "actor.idle";
            Application.DoEvents();
            var cached = Assert.Single(CachedNextCycleSources(editor));
            var image = cached.Image;
            var idle = document.Definitions[1];
            var literal = document.Definitions[3];
            document.Edit(idle, "Change next cycle source", () => idle.TilesheetSources =
                [AnimationTilesheetSourceDefinition.Loose("test-sheet", "first/sheet.gts")]);
            Application.DoEvents();
            AssertNextCycleColor(adapter, Color.Red);
            Assert.Same(image, cached.Image); // The literal-key member still uses this exact source.
            document.Edit(literal, "Change remaining cycle source", () => literal.TilesheetSources =
                [AnimationTilesheetSourceDefinition.Loose("test-sheet", "first/sheet.gts")]);
            Application.DoEvents();
            Assert.Null(cached.Image);
            Assert.Empty(CachedNextCycleSources(editor));
            document.Edit(idle, "Restore next cycle source", () => idle.TilesheetSources =
                [AnimationTilesheetSourceDefinition.Loose("test-sheet", "second/sheet.gts")]);
            Application.DoEvents();
            cached = Assert.Single(CachedNextCycleSources(editor));
            image = cached.Image;
            string destination = Path.Combine(document.BaseDirectory, "saved-as", "renamed.gani");
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            document.Save(destination);
            Application.DoEvents();
            Assert.Null(cached.Image);
            Assert.NotSame(image, Assert.Single(CachedNextCycleSources(editor)).Image);
            AssertNextCycleColor(adapter, Color.Blue);
            Assert.False(document.IsDirty);
        });

    [Fact]
    public void NextCycleUnavailablePreviewRecoversOnExplicitReload() =>
        WithNextCycleEditor(false, (editor, document) =>
        {
            var adapter = Field<AnimationPropertyAdapter>(editor, "_propertyAdapter");
            string imagePath = Path.Combine(document.BaseDirectory, "second", "sheet.png");
            byte[] bytes = File.ReadAllBytes(imagePath);
            File.Delete(imagePath);
            adapter.NextCycleKey = "actor.idle";
            Application.DoEvents();
            var unavailable = Assert.Single(CachedNextCycleSources(editor));
            Assert.Null(unavailable.Image);
            Assert.Null(adapter.Visuals!.Preview("actor.idle"));
            File.WriteAllBytes(imagePath, bytes);
            adapter.ThrottleTime = .25;
            Application.DoEvents();
            Assert.Same(unavailable, Assert.Single(CachedNextCycleSources(editor)));
            Assert.Null(adapter.Visuals!.Preview("actor.idle"));
            editor.ReloadSources();
            Application.DoEvents();
            Assert.NotSame(unavailable, Assert.Single(CachedNextCycleSources(editor)));
            AssertNextCycleColor(adapter, Color.Blue);
        });

    [Theory]
    [InlineData("Escape")]
    [InlineData("Dismiss")]
    [InlineData("Reload")]
    [InlineData("Definition")]
    public void NextCycleChoicesCancelAndRejectStaleSourceOrMemberSelection(string action) =>
        WithNextCycleEditor(false, (editor, document) =>
        {
            var original = document.Definition;
            var adapter = Field<AnimationPropertyAdapter>(editor, "_propertyAdapter");
            var property = TypeDescriptor.GetProperties(adapter)[nameof(AnimationPropertyAdapter.NextCycleKey)]!;
            var chooser = Assert.IsType<ThumbnailPropertyEditor>(property.GetEditor(typeof(UITypeEditor)));
            var context = new NextCycleContext(adapter, property);
            var service = new NextCycleEditorService(list =>
            {
                int index = list.Choices.IndexOf("actor.idle");
                list.SelectedIndices.Clear();
                list.Items[index].Selected = true;
                Assert.Null(original.NextCycleKey);

                if (action == "Escape")
                    SelectNextCycleRow(list, index, Keys.Escape);
                else if (action is "Reload" or "Definition")
                {
                    SelectNextCycleRow(list, index, Keys.Enter);

                    if (action == "Reload")
                        editor.ReloadSources();
                    else
                        editor.SelectDefinition(document.Definitions[1]);

                    Application.DoEvents();
                    Assert.False(list.Choices[index].CanSelect);
                    Assert.Null(list.Choices[index].Preview);
                    Assert.False(list.Choices[0].CanSelect);
                }
            });

            Assert.Equal(string.Empty, chooser.EditValue(context, service, adapter.NextCycleKey));
            Assert.All(document.Definitions, member => Assert.Null(member.NextCycleKey));
            Assert.False(document.History.CanUndo);
            Assert.False(document.IsDirty);
        });

    [Fact]
    public void NextCycleChoicesKeepSelfLiteralKeysManualTextAndAmbiguityDistinct() =>
        WithNextCycleEditor(false, (editor, document) =>
        {
            var adapter = Field<AnimationPropertyAdapter>(editor, "_propertyAdapter");
            var properties = TypeDescriptor.GetProperties(adapter);
            Assert.DoesNotContain(properties.Cast<PropertyDescriptor>(), property => property.Name == "RequireRegisteredTypes");
            var property = properties[nameof(AnimationPropertyAdapter.NextCycleKey)]!;
            Assert.True(property.Converter.CanConvertFrom(typeof(string)));
            Assert.Equal(" arbitrary.KEY ", property.Converter.ConvertFromString(" arbitrary.KEY "));
            Assert.Equal("(self)", property.Converter.ConvertToString(string.Empty));
            Assert.Equal(string.Empty, property.Converter.ConvertFromString("(self)"));
            Assert.Equal("\"(self)\"", property.Converter.ConvertToString("(self)"));
            Assert.Equal("(self)", property.Converter.ConvertFromString("\"(self)\""));
            const string quotedSelf = "\"(self)\"";
            string encodedQuotedSelf = System.Text.Json.JsonSerializer.Serialize(quotedSelf);
            Assert.Equal(encodedQuotedSelf, property.Converter.ConvertToString(quotedSelf));
            Assert.Equal(quotedSelf, property.Converter.ConvertFromString(encodedQuotedSelf));
            const string quotedKey = "\"actor.idle\"";
            string encodedQuotedKey = System.Text.Json.JsonSerializer.Serialize(quotedKey);
            Assert.Equal(encodedQuotedKey, property.Converter.ConvertToString(quotedKey));
            Assert.Equal(quotedKey, property.Converter.ConvertFromString(encodedQuotedKey));
            adapter.NextCycleKey = " ACTOR.IDLE ";
            Application.DoEvents();
            Assert.Equal("ACTOR.IDLE", document.Definition.NextCycleKey);
            Assert.Equal("ACTOR.IDLE", property.Converter.ConvertToString(adapter.NextCycleKey));
            AssertNextCycleColor(adapter, Color.Blue);
            var source = (IThumbnailPropertySource)adapter;
            var choices = source.GetThumbnailChoices(nameof(AnimationPropertyAdapter.NextCycleKey), adapter.NextCycleKey);
            Assert.Equal(5, choices.Count);
            Assert.True(choices[choices.IndexOf("ACTOR.IDLE")].CanSelect);
            int literal = choices.IndexOf("(self)");
            Assert.True(literal > 0);
            Assert.Equal(string.Empty, choices[0].Value);
            Assert.Equal("(self)", choices[literal].Value);
            Assert.NotEqual(choices[0].Text, choices[literal].Text);
            property.SetValue(adapter, choices[literal].Value);
            Application.DoEvents();
            Assert.Equal("(self)", document.Definition.NextCycleKey);
            AssertNextCycleColor(adapter, Color.Blue);
            adapter.NextCycleKey = "   ";
            Application.DoEvents();
            Assert.Null(document.Definition.NextCycleKey);
            adapter.NextCycleKey = "external.cycle";
            Application.DoEvents();
            choices = source.GetThumbnailChoices(nameof(AnimationPropertyAdapter.NextCycleKey), adapter.NextCycleKey);
            var unresolved = choices[choices.IndexOf(adapter.NextCycleKey)];
            Assert.Contains("external.cycle (unavailable)", unresolved.Text);
            Assert.False(unresolved.CanSelect);
            Assert.Null(unresolved.Preview);
            Assert.Equal("external.cycle", property.Converter.ConvertToString(adapter.NextCycleKey));
            adapter.NextCycleKey = "actor.idle";
            document.Edit(document.Definitions[2], "Duplicate logical key", () => document.Definitions[2].Key = "ACTOR.IDLE");
            Application.DoEvents();
            choices = source.GetThumbnailChoices(nameof(AnimationPropertyAdapter.NextCycleKey), adapter.NextCycleKey);
            var ambiguous = choices[choices.IndexOf(adapter.NextCycleKey)];
            Assert.Contains("ambiguous", ambiguous.Text);
            Assert.False(ambiguous.CanSelect);
            Assert.Null(ambiguous.Preview);
        });

    private static TilesheetSource[] CachedNextCycleSources(AnimationEditorControl editor) =>
        Field<List<TilesheetSource>>(Field<AnimationNextCyclePreviewCache>(editor, "_nextCyclePreviewCache"), "_owned").ToArray();

    private static void AssertNextCycleColor(AnimationPropertyAdapter adapter, Color expected)
    {
        var property = TypeDescriptor.GetProperties(adapter)[nameof(AnimationPropertyAdapter.NextCycleKey)]!;
        var chooser = Assert.IsType<ThumbnailPropertyEditor>(property.GetEditor(typeof(UITypeEditor)));
        using var bitmap = new Bitmap(24, 24);

        using (var graphics = Graphics.FromImage(bitmap))
            chooser.PaintValue(new(new NextCycleContext(adapter, property), adapter.NextCycleKey, graphics,
                new Rectangle(Point.Empty, bitmap.Size)));

        Assert.Equal(expected.ToArgb(), bitmap.GetPixel(12, 12).ToArgb());
    }

    private static void WithNextCycleEditor(bool packed, Action<AnimationEditorControl, AnimationDocument> test) => RunSta(() =>
    {
        string directory = CreateTempDirectory();

        try
        {
            using var document = CreateNextCycleDocument(directory, packed);
            using var form = new Form { Opacity = 0, ShowInTaskbar = false, Size = new(1200, 800) };
            using var editor = new AnimationEditorControl(document);
            form.Controls.Add(editor);
            form.Show();
            Application.DoEvents();
            test(editor, document);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    });

    private static AnimationDocument CreateNextCycleDocument(string directory, bool packed)
    {
        string[] folders = ["first", "second"];
        Color[] colors = [Color.Red, Color.Blue];
        var sheets = new TilesheetDefinition[2];
        var imageBytes = new byte[2][];

        for (int i = 0; i < folders.Length; i++)
        {
            string folder = Path.Combine(directory, folders[i]);
            string path = CreateGts(folder);
            sheets[i] = TilesheetDefinitionSerializer.Instance.Load(path);
            using var image = new Bitmap(32, 16);

            using (var graphics = Graphics.FromImage(image))
                graphics.Clear(colors[i]);

            using var bytes = new MemoryStream();
            image.Save(bytes, System.Drawing.Imaging.ImageFormat.Png);
            imageBytes[i] = bytes.ToArray();
            File.WriteAllBytes(Path.Combine(folder, "sheet.png"), imageBytes[i]);

            if (packed)
                sheets[i].Image = new() { AssetEntryName = $"images/{folders[i]}.png" };
        }

        AnimationDefinition Member(string key, int source) => new()
        {
            Key = key,
            Frames = [new() { Tilesheet = "test-sheet", RegionName = "walk", XTile = source }],
            TilesheetSources =
            [
                packed
                    ? AnimationTilesheetSourceDefinition.Packed("test-sheet", "resources.gaf", $"{folders[source]}/sheet.gts")
                    : AnimationTilesheetSourceDefinition.Loose("test-sheet", $"{folders[source]}/sheet.gts")
            ]
        };

        AnimationDefinition[] members = [Member("actor.walk", 0), Member("actor.idle", 1), Member("actor.jump", 0), Member("(self)", 1)];
        string gani = Path.Combine(directory, "cycles.gani");

        if (!packed)
        {
            AnimationDefinitionSerializer.Instance.SaveAll(gani, members);
            return AnimationDocument.Open(gani);
        }

        using var archive = AssetsFile.LoadOrCreate(Path.Combine(directory, "resources.gaf"),
            password: null, encrypt: false, register: false);

        for (int i = 0; i < folders.Length; i++)
        {
            using var image = new MemoryStream(imageBytes[i]);
            archive.Add(AssetTypes.Image, $"images/{folders[i]}.png", image);
            using var sheet = new MemoryStream(Encoding.UTF8.GetBytes(TilesheetDefinitionSerializer.Instance.ToJson(sheets[i])));
            archive.Add(AssetTypes.TilesheetDefinition, $"{folders[i]}/sheet.gts", sheet);
        }

        using var data = new MemoryStream(Encoding.UTF8.GetBytes(
            AnimationDefinitionSerializer.Instance.ToDocumentJson(new() { Definitions = [.. members] })));
        archive.Add(AssetTypes.AnimationDefinition, "animations/cycles.gani", data);
        archive.Save();
        return AnimationDocument.Open(archive, "animations/cycles.gani");
    }

    private static void SelectNextCycleRow(ThumbnailChoiceList list, int index, Keys key)
    {
        list.SelectedIndices.Clear();
        list.Items[index].Selected = true;
        list.Items[index].Focused = true;
        list.EnsureVisible(index);
        typeof(Control).GetMethod("OnKeyDown", PrivateInstance)!.Invoke(list, [new KeyEventArgs(key)]);
    }

    private sealed class NextCycleContext(object instance, PropertyDescriptor property) : ITypeDescriptorContext
    {
        public IContainer? Container => null;
        public object Instance => instance;
        public PropertyDescriptor PropertyDescriptor => property;
        public object? GetService(Type serviceType) => null;
        public bool OnComponentChanging() => true;
        public void OnComponentChanged() { }
    }

    private sealed class NextCycleEditorService(Action<ThumbnailChoiceList> action) : IServiceProvider, IWindowsFormsEditorService
    {
        public object? GetService(Type serviceType) => serviceType == typeof(IWindowsFormsEditorService) ? this : null;
        public void CloseDropDown() { }
        public DialogResult ShowDialog(Form dialog) => throw new NotSupportedException();

        public void DropDownControl(Control? control)
        {
            var list = Assert.IsType<ThumbnailChoiceList>(control);
            using var host = new Form { ClientSize = list.Size, Opacity = 0, ShowInTaskbar = false };
            host.Controls.Add(list);
            host.Show();
            Application.DoEvents();

            try
            {
                action(list);
            }
            finally
            {
                host.Controls.Remove(list);
            }
        }
    }
}
