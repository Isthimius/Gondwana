using System.Reflection;
using Gondwana.Assets;
using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Scenes.GSCN;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Importers;
using Gondwana.Tooling.Studio.Scenes.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms.Session;
using Gondwana.Tooling.Studio.Sprites.WinForms;
using Gondwana.Tooling.Tilesheets.Sources;

namespace Gondwana.Tooling.Studio.WinForms.Tests;

public sealed partial class CompositionTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WorkingDirectorySpriteDragDefersExactMemberChoiceUntilRelease(bool packed) => RunSta(root =>
    {
        var location = SpriteSourceHostFixture(root, packed);
        using var studio = Host(root);
        using var packages = new AssetPackageCatalog();
        var resolver = new AuthoringResourceResolver(packages);
        int choices = 0;
        studio.ChooseDragItem = (_, _, members) =>
        {
            choices++;
            Assert.Equal(["first", "guard.two"], members);
            return "guard.two";
        };

        var data = Assert.IsType<ResourceDragData<SpriteTemplateDrag>>(studio.CreateResourceDrag(new(location)));
        Assert.True(data.IsSavedTemplateSource);
        Assert.True(data.CanResolvePayload);
        Assert.Null(data.Payload);
        Assert.Equal(0, choices);
        Assert.True(data.TryGetData<string>(ResourceDragData.ResourceTransferFormat, out var fileJson));
        var wrappedFile = Assert.IsType<ResourceDragData<SpriteTemplateDrag>>(
            ResourceDragData.Read(new DataObject(ResourceDragData.ResourceTransferFormat, fileJson)));
        Assert.True(wrappedFile.IsSavedTemplateSource);
        Assert.True(data.Matches(wrappedFile));
        Assert.True(wrappedFile.Matches(data));
        Assert.Null(wrappedFile.Address.Member);
        var selected = Assert.IsType<SpriteTemplateDrag>(data.Resolve(studio, resolver));
        Assert.Equal(new ResourceAddress(location, "guard.two"), selected.Address);
        Assert.Equal(1, choices);
        Assert.Empty(studio.Documents);
        data.BeginRead().Verify();

        var exact = Assert.IsType<ResourceDragData<SpriteTemplateDrag>>(
            studio.CreateResourceDrag(selected.Address));
        Assert.Equal(selected.Address, exact.Payload!.Address);
        Assert.True(exact.IsSavedTemplateSource);
        Assert.False(exact.IsImported);
        Assert.Equal(1, choices);
        Assert.True(exact.TryGetData<string>(ResourceDragData.ResourceTransferFormat, out var json));
        var imported = Assert.IsType<ResourceDragData<SpriteTemplateDrag>>(
            ResourceDragData.Read(new DataObject(ResourceDragData.ResourceTransferFormat, json)));
        Assert.True(imported.IsSavedTemplateSource);
        Assert.True(imported.IsImported);
        Assert.Equal(selected.Address, imported.Payload!.Address);
        Assert.False(new ResourceDragData<SpriteTemplateDrag>(new(selected.Address, new object(), 3)).IsSavedTemplateSource);

        var invalid = ResourceDragData.CreateSavedTemplateSource(new(location), (_, _) => new(
            new AssetLocation(AssetTypes.SpriteDefinition, Path.Combine(root, "unrelated.gspr")), "guard.two"));
        Assert.Throws<InvalidDataException>(() => invalid.Resolve(studio, resolver));
        var canceled = ResourceDragData.CreateSavedTemplateSource(new(location), (_, _) => null);
        Assert.Null(canceled.Resolve(studio, resolver));
        File.AppendAllText(location.Path, "changed during drag");
        Assert.Throws<InvalidDataException>(() => data.BeginRead());
        Assert.Throws<InvalidDataException>(() => imported.BeginRead());
        Assert.Throws<InvalidDataException>(() => wrappedFile.BeginRead());
    });

    [Fact]
    public void StandaloneDirectoryDropAddsImportedChestFromEitherSpritesPaneSurface() => RunSta(root =>
    {
        string godot = Path.Combine(root, "chest.tscn");
        File.Copy(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Godot4", "atlas.png"), Path.Combine(root, "atlas.png"));
        File.Copy(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Godot4", "project.godot"), Path.Combine(root, "project.godot"));
        File.WriteAllText(godot, """
            [gd_scene format=3]
            [ext_resource type="Texture2D" path="res://atlas.png" id="sheet"]
            [node name="Chest" type="Sprite2D"]
            texture = ExtResource("sheet")
            region_enabled = true
            region_rect = Rect2(4, 8, 17, 13)
            """);
        string directory = Path.Combine(root, "assets");
        var result = new GodotSceneImporter().Import(new(godot, directory));
        Assert.True(result.Analysis.CanImport, string.Join(Environment.NewLine, result.Analysis.Diagnostics));
        string gspr = Path.Combine(directory, "chest.gspr");
        string scenePath = Path.Combine(directory, "scene.gscn");
        SceneDefinitionSerializer.Instance.Save(scenePath, new SceneDefinition { ID = "scene" });

        using var host = StandaloneHost(scenePath, "gscn");
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        host.GetType().GetField("_directory", Private)!.SetValue(host, directory);
        host.GetType().GetMethod("RefreshDirectory", Private)!.Invoke(host, null);
        var directoryTree = (TreeView)host.GetType().GetField("_tree", Private)!.GetValue(host)!;
        var file = Assert.Single(directoryTree.Nodes[0].Nodes.Cast<TreeNode>(), node => Equals(node.Tag, gspr));
        var scene = Assert.IsType<SceneEditorControl>(StandaloneEditor(host, "gscn"));
        Assert.True(scene.ShowPane("Sprites"));
        Application.DoEvents();
        var tree = Descendants(scene).OfType<TreeView>().Single(control => control.Name == "SpriteSources");
        var preview = Descendants(scene).OfType<SpritePreviewControl>().Single(control => control.AccessibleName == "Selected sprite template preview");

        foreach (var surface in new[] { tree, preview.DropSurface })
        {
            var data = Assert.IsType<ResourceDragData<SpriteTemplateDrag>>(host.GetType().GetMethod("CreateSourceFileDrag", Private)!
                .Invoke(host, [file.Tag]));
            Assert.True(data.TryGetData<string>(ResourceDragData.ResourceTransferFormat, out var json));
            var point = surface.PointToScreen(new Point(2, 2));

            DragDropEffects Raise(string name, IDataObject payload)
            {
                var e = new DragEventArgs(payload, 0, point.X, point.Y, DragDropEffects.Copy, DragDropEffects.None);
                typeof(Control).GetMethod(name, Private)!.Invoke(surface, [e]);
                return e.Effect;
            }

            Assert.Equal(DragDropEffects.Copy, Raise("OnDragEnter", data));
            Assert.Equal(DragDropEffects.Copy, Raise("OnDragOver", new DataObject(ResourceDragData.ResourceTransferFormat, json)));
            Assert.Equal(DragDropEffects.Copy, Raise("OnDragDrop", new DataObject(ResourceDragData.ResourceTransferFormat, json)));
            Application.DoEvents();
            var source = Assert.Single(scene.Definition.SpriteSources);
            Assert.Equal("chest", source.TemplateKey);
            Assert.Equal("chest.gspr", source.GsprPath);
            Assert.Empty(scene.Definition.Layers.SelectMany(layer => layer.Sprites));
            Assert.Contains("chest", tree.SelectedNode!.Text);
            scene.Document.History.Undo();
            Application.DoEvents();
            Assert.Empty(scene.Definition.SpriteSources);
            Assert.False(scene.Document.IsDirty);
        }
    });

    [Fact]
    public void SharedSpriteSourceDropRejectsExpiredLiveGuardBeforeResolving() => RunSta(root =>
    {
        var location = SpriteSourceHostFixture(root, packed: false);
        using var owner = new Form { Opacity = 0, ShowInTaskbar = false };
        using var packages = new AssetPackageCatalog();
        var surface = new Panel { Dock = DockStyle.Fill };
        owner.Controls.Add(surface);
        owner.Show();
        Application.DoEvents();
        bool current = true;
        int selections = 0;
        int imports = 0;
        var data = ResourceDragData.CreateSavedTemplateSource(new(location), (_, _) =>
        {
            selections++;
            return new(location, "guard.two");
        });
        SourcePaneDrop.Attach(surface, AssetTypes.SpriteDefinition, packages, () => () => true,
            (address, _, ready) =>
            {
                Assert.Equal(new ResourceAddress(location, "guard.two"), address);
                Assert.True(ready());
                imports++;
                return true;
            },
            error => Assert.Null(error), _ => current);
        var point = surface.PointToScreen(new Point(8, 8));
        var drag = new DragEventArgs(data, 0, point.X, point.Y, DragDropEffects.Copy, DragDropEffects.None);
        RaiseSourceDrag("Enter");
        Assert.Equal(DragDropEffects.Copy, drag.Effect);
        current = false;
        RaiseSourceDrag("Drop");
        Assert.Equal(DragDropEffects.None, drag.Effect);
        Assert.Equal(0, selections);
        Assert.Equal(0, imports);
        current = true;
        RaiseSourceDrag("Enter");
        RaiseSourceDrag("Drop");
        Assert.Equal(DragDropEffects.Copy, drag.Effect);
        Assert.Equal(1, selections);
        Assert.Equal(1, imports);

        void RaiseSourceDrag(string action) => typeof(Control).GetMethod("OnDrag" + action,
            BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(surface, [drag]);
    });

    [Fact]
    public void PackedSpriteSelectionValidatesTheSelectedTypedMember() => RunSta(root =>
    {
        var location = SpriteSourceHostFixture(root, packed: true);
        using var packages = new AssetPackageCatalog();
        var selection = new PackedResourceSelection(new(location.Path, location.AssetType, location.AssetEntryName), "GUARD.TWO");
        Assert.Equal(["first", "guard.two"], PackedResourceSelection.GetMembers(packages, selection.Resource));
        selection.Validate(packages, AssetTypes.SpriteDefinition);
        Assert.Throws<InvalidDataException>(() => (selection with { Member = null }).Validate(packages, AssetTypes.SpriteDefinition));
        Assert.Throws<InvalidDataException>(() => (selection with { Member = "missing" }).Validate(packages, AssetTypes.SpriteDefinition));
        Assert.Throws<InvalidDataException>(() => selection.Validate(packages, AssetTypes.AnimationDefinition));
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SceneSourceNavigationReusesDirtyGsprTabAndSelectsExactMember(bool packed) => RunSta(root =>
    {
        var location = SpriteSourceHostFixture(root, packed);
        string scenePath = Path.Combine(root, "scene.gscn");
        SceneDefinitionSerializer.Instance.Save(scenePath, new SceneDefinition
        {
            ID = "scene",
            SpriteSources = [packed
                ? SceneSpriteSourceDefinition.Packed("guard.two", location.Path, location.AssetEntryName!)
                : SceneSpriteSourceDefinition.Loose("guard.two", location.Path)]
        });
        var bytes = File.ReadAllBytes(location.Path);
        using var studio = Host(root);
        var templateTab = studio.OpenDocument(location);
        var templates = Assert.IsType<SpriteEditorControl>(templateTab.Document.Editor);
        var first = templates.Document.Definitions[0];
        templates.Document.Edit(first, "Preserved edit", () => first.NudgeX = 17);
        var sceneTab = studio.OpenDocument(scenePath);
        // The scene schedules its sprite-source refresh through BeginInvoke on activation.
        Application.DoEvents();
        var scenes = Assert.IsType<SceneEditorControl>(sceneTab.Document.Editor);
        var tree = Descendants(scenes).OfType<TreeView>().Single(t => t.Name == "SpriteSources");
        DoubleClickSource(Assert.Single(tree.Nodes.Cast<TreeNode>()));
        Assert.Same(templateTab, studio.ActiveDocument);
        Assert.Equal("first", templates.Document.Definition.Key);

        sceneTab.Activate();
        Application.DoEvents();
        var file = Assert.Single(tree.Nodes.Cast<TreeNode>());
        DoubleClickSource(file.Nodes.Cast<TreeNode>().Single(node => node.Text.StartsWith("guard.two", StringComparison.Ordinal)));

        Assert.Same(templateTab, studio.ActiveDocument);
        Assert.Equal("guard.two", templates.Document.Definition.Key);
        Assert.Equal(17, first.NudgeX);
        Assert.True(templates.Document.IsDirty);
        Assert.False(scenes.Document.IsDirty);
        Assert.Equal(2, studio.Documents.Count);
        Assert.Equal(bytes, File.ReadAllBytes(location.Path));
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void StartupSourceRequestSelectsExactMemberOfRestoredDocument(bool packed) => RunSta(root =>
    {
        var location = SpriteSourceHostFixture(root, packed);
        var saved = packed
            ? new WorkspaceSessionDocument(location.Path, "gspr", (int)AssetTypes.SpriteDefinition, location.AssetEntryName)
            : WorkspaceSessionDocument.FromPath(location.Path)!;
        var store = new WorkspaceSessionStore(_ => Assert.Fail());
        Assert.True(store.Write(new() { WorkingDirectory = root, Documents = [saved] }));
        using var studio = new MainForm(loadPlugins: false)
        {
            Opacity = 0,
            ShowInTaskbar = false,
            StartupSource = new(location, "guard.two")
        };
        studio.ReportError = error => Assert.Fail(error.ToString());
        studio.Show();
        Assert.True(AwaitUi(studio.StartupTask));
        var tab = Assert.Single(studio.Documents);
        Assert.Same(tab, studio.ActiveDocument);
        Assert.Equal("guard.two", Assert.IsType<SpriteEditorControl>(tab.Document.Editor).Document.Definition.Key);
        Assert.Null(studio.StartupSource);
        Assert.False(Assert.IsType<SpriteEditorControl>(tab.Document.Editor).Document.IsDirty);
    });

    [Fact]
    public void StandaloneSceneSourceNavigationPassesExactAddressToStudioLauncher() => RunSta(root =>
    {
        string scenePath = Path.Combine(root, "scene.gscn");
        SceneDefinitionSerializer.Instance.Save(scenePath, new SceneDefinition { ID = "scene" });
        var address = new ResourceAddress(SpriteSourceHostFixture(root, packed: true), "guard.two");
        using var host = StandaloneHost(scenePath, "gscn");
        ResourceAddress? launched = null;
        host.GetType().GetProperty("LaunchSource", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(host, new Action<ResourceAddress>(source => launched = source));
        var scenes = Assert.IsType<SceneEditorControl>(StandaloneEditor(host, "gscn"));
        InvokeSourceNavigation(scenes, address);
        Assert.Equal(address, launched);
        Assert.False(scenes.Document.IsDirty);
    });

    [Theory]
    [InlineData(null)]
    [InlineData("nested/sprites with spaces.gspr")]
    public void SourceLaunchArgumentsPreserveIdentityAndExistingEmptyWorkspaceFlag(string? entry) => RunSta(root =>
    {
        var address = new ResourceAddress(new AssetLocation(AssetTypes.SpriteDefinition,
            Path.Combine(root, entry is null ? "loose sprites.gspr" : "packed sprites.gaf"), entry), "guard \"two\"");
        var start = StudioSourceLauncher.CreateStartInfo("studio.exe", address);
        Assert.False(start.UseShellExecute);
        Assert.Equal(address, StudioSourceLauncher.ParseArguments(start.ArgumentList.ToArray()));
        Assert.Equal(address, StudioSourceLauncher.ParseArguments(["--empty-workspace", .. start.ArgumentList]));
        Assert.Equal(address, StudioSourceLauncher.ParseArguments([.. start.ArgumentList, "--empty-workspace"]));
        Assert.Null(StudioSourceLauncher.ParseArguments(["--EMPTY-WORKSPACE"]));
        Assert.Null(StudioSourceLauncher.ParseArguments([]));
        Assert.Throws<ArgumentException>(() => StudioSourceLauncher.ParseArguments(["--source"]));
        Assert.Throws<ArgumentException>(() => StudioSourceLauncher.ParseArguments([.. start.ArgumentList, "--source", address.Location.Path]));
        Assert.Throws<ArgumentException>(() => StudioSourceLauncher.ParseArguments(["--source", "relative.gspr", "--source-type", "SpriteDefinition"]));
    });

    [Theory]
    [InlineData(null)]
    [InlineData("nested/world.gts")]
    public void SourceLaunchArgumentsRoundTripExactTilesheetRegion(string? entry) => RunSta(root =>
    {
        var location = new AssetLocation(AssetTypes.TilesheetDefinition, Path.Combine(root, entry is null ? "world.gts" : "world.gaf"), entry);
        var address = new ResourceAddress(location, "terrain") { Region = "water edge" };
        var start = StudioSourceLauncher.CreateStartInfo("studio.exe", address);
        Assert.Equal(address, StudioSourceLauncher.ParseArguments(start.ArgumentList.ToArray()));
        Assert.Throws<ArgumentException>(() => StudioSourceLauncher.ParseArguments(
            ["--source", location.Path, "--source-type", "TilesheetDefinition", "--source-region", "water edge"]));
    });

    [Fact]
    public void SourceLauncherSkipsIncompleteInstallationAndUsesMatchingBuildConfiguration() => RunSta(root =>
    {
        string editor = Directory.CreateDirectory(Path.Combine(root, "Tooling", "Studio", "Scenes", "bin", "Release", "net10.0-windows")).FullName;
        File.WriteAllText(Path.Combine(editor, StudioSourceLauncher.Component + ".exe"), "incomplete");
        string output = Directory.CreateDirectory(Path.Combine(root, "Tooling", "Studio", StudioSourceLauncher.Component,
            "bin", "Release", "net10.0-windows")).FullName;
        string executable = Path.Combine(output, StudioSourceLauncher.Component + ".exe");

        foreach (var extension in new[] { ".exe", ".dll", ".deps.json", ".runtimeconfig.json" })
            File.WriteAllText(Path.ChangeExtension(executable, extension), "installation component");

        Assert.Equal(executable, StudioSourceLauncher.Locate(editor));
        File.Delete(Path.ChangeExtension(executable, ".deps.json"));
        Assert.Contains("complete Gondwana Studio installation", Assert.Throws<FileNotFoundException>(() =>
            StudioSourceLauncher.Locate(editor)).Message);
    });

    private static AssetLocation SpriteSourceHostFixture(string root, bool packed)
    {
        string path = Path.Combine(root, "templates.gspr");
        SpriteDefinitionSerializer.Instance.SaveAll(path, [new() { Key = "first" }, new() { Key = "guard.two" }]);

        if (!packed)
            return new(AssetTypes.SpriteDefinition, path);

        string archivePath = Path.Combine(root, "templates.gaf");
        const string entry = "nested/templates.gspr";

        using (var archive = AssetsFile.LoadOrCreate(archivePath, null, false, register: false))
        {
            archive.Add(AssetTypes.SpriteDefinition, path, entry);
            string decoy = Path.Combine(root, "decoy.gspr");
            SpriteDefinitionSerializer.Instance.Save(decoy, new SpriteDefinition { Key = "wrong.type" });
            archive.Add(AssetTypes.AnimationDefinition, decoy, entry);
            archive.Save();
            File.Delete(decoy);
        }

        File.Delete(path);
        return new(AssetTypes.SpriteDefinition, archivePath, entry);
    }

    private static void InvokeSourceNavigation(SceneEditorControl editor, ResourceAddress address) =>
        Assert.IsType<Action<ResourceAddress>>(typeof(SceneEditorControl)
            .GetField("OpenSourceRequested", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(editor))(address);
}
