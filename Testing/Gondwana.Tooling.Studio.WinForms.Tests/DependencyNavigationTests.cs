using System.IO.Compression;
using System.Reflection;
using System.Text;
using Gondwana.Assets;
using Gondwana.Audio.GSND;
using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Audio.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;
using Gondwana.Tooling.Studio.Sprites.WinForms;
using Gondwana.Tooling.Studio.WinForms.Documents;
using Gondwana.Tooling.Studio.WinForms.Panels;

namespace Gondwana.Tooling.Studio.WinForms.Tests;

public sealed partial class CompositionTests
{
    [Fact]
    public void DependencyExplorerStatusFitsWrappedScanSummaryWhenResized() => RunSta(root =>
    {
        using var panel = new DependencyExplorerPanel { Size = new Size(440, 560) };
        panel.CreateControl();
        var status = panel.Controls.OfType<Label>().Single();
        var tree = panel.Controls.OfType<TreeView>().Single();

        var header = panel.Controls.OfType<TableLayoutPanel>().Single();
        var target = new ResourceAddress(new AssetLocation(AssetTypes.AnimationDefinition, Path.Combine(root, "beach_tileset-tile-259.gani")));
        panel.SetStatus(
            $"Scan scope: {root}\nCompleted scan. Saved content only; arbitrary C# references are not discovered. Remote URIs are not fetched.",
            target);

        Assert.True(header.Visible);
        Assert.True(status.Top >= header.Bottom);
        Assert.True(status.Height >= status.GetPreferredSize(new Size(status.ClientSize.Width, 0)).Height);
        Assert.True(tree.Top >= status.Bottom);

        var wideHeight = tree.Top - header.Top;
        panel.Width = 260;
        Assert.True(tree.Top - header.Top >= wideHeight);
        var location = header.Controls.OfType<Label>().Single(label => label.Text == target.Location.ToString());
        Assert.True(location.Right <= header.ClientSize.Width);
        Assert.True(location.Height >= location.GetPreferredSize(new Size(location.Width, 0)).Height);
        Assert.True(status.Top >= header.Bottom);
        Assert.True(status.Height >= status.GetPreferredSize(new Size(status.ClientSize.Width, 0)).Height);
        Assert.True(tree.Top >= status.Bottom);

        panel.SetStatus("Scanning saved content…");
        Assert.False(header.Visible);
        Assert.Equal("Scanning saved content…", panel.Status);
    });

    [Fact]
    public void DependencyResultRowsWrapPathsAndDiagnosticsWhenThePaneNarrows() => RunSta(root =>
    {
        using var panel = new DependencyExplorerPanel { Size = new Size(950, 900) };
        panel.CreateControl();
        var tree = panel.Controls.OfType<DependencyResultsTree>().Single();
        var path = Path.Combine(root, new string('w', 70) + ".gscn");
        var group = tree.Nodes.Add("Dependencies");
        var resource = group.Nodes.Add(path);
        var diagnostic = new DependencyResultsTree.DiagnosticNode("Ambiguous:", path,
            Assert.IsType<string>(StudioFileTypeIcons.ResourceFileFor("gscn")));
        group.Nodes.Add(diagnostic);
        group.Expand();
        tree.SelectedNode = resource;
        Application.DoEvents();
        int headingHeight = group.Bounds.Height;
        int wideResource = resource.Bounds.Height;
        int wideDiagnostic = diagnostic.Bounds.Height;

        panel.Width = 290;
        Application.DoEvents();
        Assert.True(resource.Bounds.Height > wideResource);
        Assert.True(diagnostic.Bounds.Height > wideDiagnostic);
        Assert.Equal(headingHeight, group.Bounds.Height);
        Assert.Same(resource, tree.GetNodeAt(resource.Bounds.Left + 2, resource.Bounds.Bottom - 2));
        Assert.True(diagnostic.Bounds.Top >= resource.Bounds.Bottom);

        panel.Width = 950;
        Application.DoEvents();
        Assert.Equal(wideResource, resource.Bounds.Height);
        Assert.Equal(wideDiagnostic, diagnostic.Bounds.Height);
        Assert.Same(resource, tree.SelectedNode);
    });

    [Fact]
    public void DiagnosticWithoutNavigationShowsSourceIconAfterItsStatus() => RunSta(root =>
    {
        var file = Path.Combine(root, "island.gscn");
        File.WriteAllText(file, "{");
        var target = new ResourceAddress(new AssetLocation(AssetTypes.SceneDefinition, file));
        var scan = DefinitionReferenceDiscovery.Inspect(root);
        using var panel = new DependencyExplorerPanel();
        panel.ShowResults(target, scan, dirty: false);

        var tree = panel.Controls.OfType<TreeView>().Single();
        var diagnostics = tree.Nodes.Cast<TreeNode>().Single(node => node.Text.StartsWith("Scan diagnostics"));
        var row = Assert.Single(diagnostics.Nodes.OfType<DependencyResultsTree.DiagnosticNode>());
        Assert.Equal("Invalid:", row.Prefix);
        Assert.StartsWith(target.Location.ToString(), row.Detail);
        Assert.Equal(StudioFileTypeIcons.ResourceFileFor("gscn"), row.IconKey);
        Assert.Equal($"{row.Prefix} {row.Detail}", row.ToolTipText);
        Assert.Null(row.Tag);
        Assert.Equal(MessageColors.For(MessageSeverity.Error), row.ForeColor);
        Assert.Equal(row.ForeColor, diagnostics.ForeColor);
        Assert.Equal(MessageColors.For(MessageSeverity.Warning), panel.Controls.OfType<Label>().Single().ForeColor);
    });

    [Fact]
    public void DependencyScanOnlyReportsSuccessForCleanCurrentInScopeResults() => RunSta(root =>
    {
        var target = new ResourceAddress(new AssetLocation(AssetTypes.Image, Path.Combine(root, "warning.png")));
        File.WriteAllBytes(target.Location.Path, Array.Empty<byte>());
        var scan = DefinitionReferenceDiscovery.Inspect(root);
        Assert.True(scan.IsComplete);
        using var panel = new DependencyExplorerPanel();
        var status = panel.Controls.OfType<Label>().Single();
        panel.ShowResults(target, scan, dirty: false);
        Assert.Equal(MessageColors.For(MessageSeverity.Success), status.ForeColor);
        panel.ShowResults(target, scan, dirty: true);
        Assert.Equal(MessageColors.For(MessageSeverity.Warning), status.ForeColor);
        Assert.Contains("unsaved", status.Text);

        var outside = Path.GetFullPath(Path.Combine(root, "..", "other.png"));
        panel.ShowResults(new ResourceAddress(new AssetLocation(AssetTypes.Image, outside)), scan, dirty: false);
        Assert.Equal(MessageColors.For(MessageSeverity.Warning), status.ForeColor);
        Assert.Contains("outside", status.Text);
        panel.SetStatus("No selection.");
        Assert.Equal(ToolingAppearance.Palette.Foreground, status.ForeColor);
    });

    [Fact]
    public void DependencySummaryMatchesAnOutsideScopeImageWarning() => RunSta(root =>
    {
        string scope = Path.Combine(root, "definitions.gaf");
        string artwork = Path.Combine(root, "artwork.gaf");
        string file = Path.Combine(root, "terrain.png");

        using (var image = new Bitmap(16, 16))
            image.Save(file, System.Drawing.Imaging.ImageFormat.Png);

        using (var archive = AssetsFile.LoadOrCreate(artwork, null, false, register: false))
        {
            archive.Add(AssetTypes.Image, file, "terrain.png");
            archive.Save();
        }

        var sheet = new TilesheetDefinition
        {
            Name = "terrain",
            Image = new() { AssetsFilePath = artwork, AssetEntryName = "terrain.png" },
            Regions = [new() { Name = "default", Area = new Rectangle(0, 0, 16, 16), TileSize = new Size(16, 16) }]
        };

        using (var archive = AssetsFile.LoadOrCreate(scope, null, false, register: false))
        {
            using var bytes = new MemoryStream(Encoding.UTF8.GetBytes(TilesheetDefinitionSerializer.Instance.ToJson(sheet)));
            archive.Add(AssetTypes.TilesheetDefinition, "terrain.gts", bytes);
            archive.Save();
        }

        var scan = DefinitionReferenceDiscovery.Inspect(scope);
        Assert.True(scan.IsComplete, string.Join(Environment.NewLine, scan.Problems));
        var reference = Assert.Single(scan.References);
        Assert.False(scan.IsWithinScope(reference.Target));
        using var panel = new DependencyExplorerPanel();
        panel.ShowResults(new ResourceAddress(reference.Document), scan, dirty: false);
        var status = panel.Controls.OfType<Label>().Single();
        var tree = panel.Controls.OfType<TreeView>().Single();
        var dependency = Assert.Single(tree.Nodes[0].Nodes.Cast<TreeNode>());
        Assert.Equal(MessageColors.For(MessageSeverity.Warning), dependency.ForeColor);
        Assert.Equal(dependency.ForeColor, status.ForeColor);
        Assert.Contains("outside the inspected scope", status.Text);
    });

    [Fact]
    public void DependencyScopeSelectorSwitchesWithoutRescanningAndFollowsSelectedMember() => RunSta(root =>
    {
        var file = Path.Combine(root, "terrain.gts");

        foreach (var imageName in new[] { "one.png", "two.png" })
        {
            using var image = new Bitmap(16, 16);
            image.Save(Path.Combine(root, imageName), System.Drawing.Imaging.ImageFormat.Png);
        }

        File.WriteAllText(
            file,
            TilesheetDefinitionSerializer.Instance.ToDocumentJson(
                new()
                {
                    Definitions =
                    [
                        new() { Name = "first", Image = new() { FilePath = "one.png" } },
                        new() { Name = "sibling", Image = new() { FilePath = "two.png" } }
                    ]
                }));

        using var studio = Host(root);
        studio.OpenDocument(file);
        int scans = 0;

        studio.InspectDependencies = (scope, credentials, token) => Task.Run(() =>
        {
            Interlocked.Increment(ref scans);
            return DefinitionReferenceDiscovery.Inspect(scope, credentials, token);
        });

        studio.ShowDependencies();
        Assert.True(AwaitUi(CompleteDependencyTask(studio.DependencyRefresh)));
        var snapshot = Assert.IsType<DefinitionReferenceDiscovery>(studio.DependencyScan);
        var tree = studio.DependencyPanel.Controls.OfType<TreeView>().Single();
        var header = studio.DependencyPanel.Controls.OfType<TableLayoutPanel>().Single();
        var targetIcon = header.Controls.OfType<Label>().Single(label => label.ImageList is not null);
        Assert.Same(tree.ImageList, targetIcon.ImageList);
        Assert.Equal(StudioFileTypeIcons.ResourceFileFor("gts"), targetIcon.ImageKey);
        var dependency = Assert.Single(tree.Nodes[0].Nodes.Cast<TreeNode>());
        var detail = Assert.Single(dependency.Nodes.Cast<TreeNode>());

        foreach (var row in new[] { dependency, detail })
        {
            Assert.Equal("icons8-insert-raster-image.png", row.ImageKey);
            Assert.Equal(row.ImageKey, row.SelectedImageKey);
            Assert.True(tree.ImageList!.Images.ContainsKey(row.ImageKey));
        }

        var toolbar = studio.DependencyPanel.Controls.OfType<ToolStrip>().Single();
        var member = toolbar.Items.OfType<ToolStripButton>().Single(item => item.Name == "DependencyScopeMember");
        var whole = toolbar.Items.OfType<ToolStripButton>().Single(item => item.Name == "DependencyScopeDocument");

        Assert.True(member.Enabled);
        Assert.True(member.Checked);
        Assert.False(whole.Checked);
        Assert.Equal("Dependencies / Used By This Resource (1)", tree.Nodes[0].Text);
        Assert.Contains("Selected member 'first'", studio.DependencyPanel.Status);

        whole.PerformClick();
        Assert.False(member.Checked);
        Assert.True(whole.Checked);
        Assert.Equal("Dependencies / Used By This Resource (2)", tree.Nodes[0].Text);
        Assert.Contains("Query: Whole document", studio.DependencyPanel.Status);
        Assert.Same(snapshot, studio.DependencyScan);
        Assert.Equal(1, Volatile.Read(ref scans));

        // Whole-document inspection must not forget the member chosen by the editor.
        Assert.True(studio.Navigate(new(new AssetLocation(AssetTypes.TilesheetDefinition, file), "sibling")).Exact);
        Assert.True(whole.Checked);
        Assert.Equal("Dependencies / Used By This Resource (2)", tree.Nodes[0].Text);
        member.PerformClick();
        Assert.True(member.Checked);
        Assert.False(whole.Checked);
        Assert.Equal("Dependencies / Used By This Resource (1)", tree.Nodes[0].Text);
        Assert.Contains("Selected member 'sibling'", studio.DependencyPanel.Status);
        Assert.Same(snapshot, studio.DependencyScan);
        Assert.Equal(1, Volatile.Read(ref scans));
    });

    [Fact]
    public void DependencyExplorerIgnoresOrdinaryZipInWorkingDirectory() => RunSta(root =>
    {
        var file = Path.Combine(root, "loose.gts");
        File.WriteAllText(file, NativeJson("gts"));
        var fonts = Path.Combine(root, "fonts.zip");

        using (var zip = ZipFile.Open(fonts, ZipArchiveMode.Create))
        {
            using var stream = zip.CreateEntry("Architects_Daughter/OFL.txt").Open();
            stream.WriteByte(1);
        }

        using var studio = Host(root);
        studio.ShowDependencies(new(new AssetLocation(AssetTypes.TilesheetDefinition, file)), follow: false);
        Assert.True(AwaitUi(CompleteDependencyTask(studio.DependencyRefresh)));
        var scan = Assert.IsType<DefinitionReferenceDiscovery>(studio.DependencyScan);
        Assert.DoesNotContain(scan.Problems, problem => problem.Source == fonts);
        Assert.DoesNotContain(fonts, scan.InspectedFiles);
        Assert.DoesNotContain(fonts, studio.DependencyPanel.Status);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DependencyExplorerValidatesExplicitZipEvenWithCachedOrPendingScopeScan(bool pendingScan) => RunSta(root =>
    {
        var file = Path.Combine(root, "loose.gts");
        File.WriteAllText(file, NativeJson("gts"));
        var fonts = Path.Combine(root, "fonts.zip");

        using (var zip = ZipFile.Open(fonts, ZipArchiveMode.Create))
        {
            using var stream = zip.CreateEntry("Architects_Daughter/OFL.txt").Open();
            stream.WriteByte(1);
        }

        var snapshot = DefinitionReferenceDiscovery.Inspect(root);
        using var studio = Host(root);
        var pending = new TaskCompletionSource<DefinitionReferenceDiscovery>(TaskCreationOptions.RunContinuationsAsynchronously);
        int scans = 0;
        studio.InspectDependencies = (_, _, _) =>
        {
            Interlocked.Increment(ref scans);
            return pending.Task;
        };

        var loose = new ResourceAddress(new AssetLocation(AssetTypes.TilesheetDefinition, file));

        try
        {
            studio.ShowDependencies(loose, follow: false);
            var originalTask = studio.DependencyRefresh;

            if (!pendingScan)
            {
                pending.SetResult(snapshot);
                Assert.True(AwaitUi(CompleteDependencyTask(originalTask)));
            }

            var tree = studio.DependencyPanel.Controls.OfType<TreeView>().Single();
            Assert.Equal(DragDropEffects.Copy, DropDependencyResource(
                tree, new DataObject(DataFormats.FileDrop, new[] { fonts })));

            if (pendingScan)
            {
                Assert.Same(originalTask, studio.DependencyRefresh);
                pending.SetResult(snapshot);
            }

            Assert.True(AwaitUi(CompleteDependencyTask(studio.DependencyRefresh)));
            var explicitScan = Assert.IsType<DefinitionReferenceDiscovery>(studio.DependencyScan);
            Assert.False(explicitScan.IsComplete);
            Assert.Contains(explicitScan.Problems, problem => problem.Source == fonts);
            Assert.Equal(root, explicitScan.Scope);
            Assert.Contains("Incomplete scan", studio.DependencyPanel.Status);
            Assert.Contains(fonts, studio.DependencyPanel.Status);

            studio.ShowDependencies(loose, follow: false);
            Assert.True(AwaitUi(CompleteDependencyTask(studio.DependencyRefresh)));
            Assert.Same(snapshot, studio.DependencyScan);
            Assert.DoesNotContain(fonts, studio.DependencyPanel.Status);
            Assert.Equal(1, Volatile.Read(ref scans));
        }
        finally
        {
            pending.TrySetResult(snapshot);
        }
    });

    [Fact]
    public void DependencyExplorerClearsTargetWhenLastDocumentClosesDuringScan() => RunSta(root =>
    {
        var file = Path.Combine(root, "loose.gts");
        File.WriteAllText(file, NativeJson("gts"));
        var snapshot = DefinitionReferenceDiscovery.Inspect(root);
        using var studio = Host(root);
        var document = studio.OpenDocument(file);
        var pending = new TaskCompletionSource<DefinitionReferenceDiscovery>(TaskCreationOptions.RunContinuationsAsynchronously);
        studio.InspectDependencies = (_, _, _) => pending.Task;

        try
        {
            studio.ShowDependencies();
            var originalTask = studio.DependencyRefresh;
            document.Close();
            Application.DoEvents();
            Assert.Empty(studio.Documents);
            Assert.Same(originalTask, studio.DependencyRefresh);
            Assert.Contains("Select a saved document", studio.DependencyPanel.Status);
            Assert.Empty(studio.DependencyPanel.Controls.OfType<TreeView>().Single().Nodes.Cast<TreeNode>());

            pending.SetResult(snapshot);
            Assert.True(AwaitUi(CompleteDependencyTask(originalTask)));
            Assert.Same(snapshot, studio.DependencyScan);
            Assert.Contains("Select a saved document", studio.DependencyPanel.Status);
            Assert.Empty(studio.DependencyPanel.Controls.OfType<TreeView>().Single().Nodes.Cast<TreeNode>());
        }
        finally
        {
            pending.TrySetResult(snapshot);
        }
    });

    [Fact]
    public void DependencyScopeSelectorDisablesMemberModeForPhysicalFileQueries() => RunSta(root =>
    {
        var file = Path.Combine(root, "loose.gts");
        File.WriteAllText(file, NativeJson("gts"));
        using var studio = Host(root);
        studio.ShowDependencies(new(new AssetLocation(AssetTypes.TilesheetDefinition, file)), follow: false);
        Assert.True(AwaitUi(CompleteDependencyTask(studio.DependencyRefresh)));
        var toolbar = studio.DependencyPanel.Controls.OfType<ToolStrip>().Single();
        var member = toolbar.Items.OfType<ToolStripButton>().Single(item => item.Name == "DependencyScopeMember");
        var whole = toolbar.Items.OfType<ToolStripButton>().Single(item => item.Name == "DependencyScopeDocument");
        Assert.False(member.Enabled);
        Assert.True(whole.Checked);
        Assert.Contains("Query: Whole document", studio.DependencyPanel.Status);

        studio.OpenDocument(file);
        studio.ShowDependencies();
        Assert.True(AwaitUi(CompleteDependencyTask(studio.DependencyRefresh)));
        Assert.True(member.Enabled);
        Assert.True(member.Checked);
        Assert.False(whole.Checked);
    });

    [Theory]
    [InlineData("gts")]
    [InlineData("gani")]
    [InlineData("gscn")]
    [InlineData("gspr")]
    [InlineData("gsnd")]
    public void DependencyNavigationSelectsNonFirstMemberInLooseAndPackedDocuments(string format) => RunSta(root =>
    {
        var archive = NativeArchive(root);
        var loose = Path.Combine(root, "loose." + format);
        File.WriteAllText(loose, NativeJson(format));
        using var studio = Host(root);

        foreach (var location in new[]
                     { NativeLocation(archive, format), new AssetLocation(StudioDocument.TypeFor(format), loose) })
        {
            var result = studio.Navigate(new(location, "sibling"));
            Assert.True(result.Exact, result.Message);
            Assert.Equal("sibling", studio.ActiveDocument!.Document.SelectedMember);
            Assert.False(studio.ActiveDocument.Document.Dirty());
        }

        Assert.Equal(2, studio.Documents.Count);
    });

    [Fact]
    public void DependencyExplorerAcceptsAllPhysicalFilesAndPackedEntriesWithoutPickers() => RunSta(root =>
    {
        var archive = CreatePreviewArchive(root, "assets.gaf", Color.LimeGreen);
        var otherArchive = NativeArchive(root, "other.gaf");
        var sprite = Path.Combine(root, "sprite.gspr");
        var sound = Path.Combine(root, "sound.gsnd");
        var unknown = Path.Combine(root, "future.unknown");
        var video = Path.Combine(root, "intro.gvid");
        File.WriteAllText(video, """{"Definitions":[{"Key":"intro","Resources":[]}]}""");
        File.WriteAllText(sprite, NativeJson("gspr"));
        File.WriteAllText(sound, NativeJson("gsnd"));
        File.WriteAllText(unknown, "future format");

        using var studio = Host(root);
        studio.ChooseDragItem = (_, _, _) => throw new InvalidOperationException("A dependency query must not request a member or layer.");
        studio.ChooseDragCoordinates = (_, _, _) => throw new InvalidOperationException("A dependency query must not request coordinates.");
        WaitForArchives(studio.Browser);
        studio.ShowDependencies();
        Application.DoEvents();

        var panel = studio.DependencyPanel;
        var tree = panel.Controls.OfType<TreeView>().Single();
        var status = panel.Controls.OfType<Label>().Single();
        var bar = panel.Controls.OfType<ToolStrip>().Single();
        Assert.All(new Control[] { panel, tree, status, bar }, control => Assert.True(control.AllowDrop));

        var files = new[]
        {
            archive, Path.Combine(root, "world.gts"), Path.Combine(root, "water.gani"),
            Path.Combine(root, "island.gscn"), sprite, sound, Path.Combine(root, "atlas.png"), video, unknown
        };
        var targetIcon = panel.Controls.OfType<TableLayoutPanel>().Single().Controls
            .OfType<Label>().Single(label => label.ImageList is not null);
        var addresses = files.Select(path => Assert.IsType<ResourceAddress>(
            MainForm.DirectoryDragAddress(new TreeNode { Tag = path }))).ToList();

        foreach (string format in new[] { "gts", "gani", "gscn", "gspr", "gsnd" })
        {
            var location = NativeLocation(otherArchive, format);
            addresses.Add(Assert.IsType<ResourceAddress>(MainForm.DirectoryDragAddress(
                new TreeNode { Tag = new PackedAssetNodeIdentity(location.Path, location.AssetType, location.AssetEntryName!) })));
        }

        addresses.Add(new(new AssetLocation(AssetTypes.Image, archive, "images/atlas.png")));
        DefinitionReferenceDiscovery? snapshot = null;

        foreach (var address in addresses)
        {
            Assert.Equal(DragDropEffects.Copy, DropDependencyResource(tree, studio.CreateAddressDrag(address)));
            Assert.True(AwaitUi(CompleteDependencyTask(studio.DependencyRefresh)));
            snapshot ??= Assert.IsType<DefinitionReferenceDiscovery>(studio.DependencyScan);
            Assert.Same(snapshot, studio.DependencyScan);
            Assert.Contains("Query: Whole document", panel.Status);
            Assert.Contains($"Target: {address.Location}", panel.Status);
            var expectedIcon = address.Location.Path == archive && address.Location.AssetEntryName is null
                ? StudioFileTypeIcons.ResourceFileFor("gaf")
                : AssetTypeIcons.FileName(address.Location.AssetType);

            Assert.NotNull(expectedIcon);
            Assert.Equal(expectedIcon, targetIcon.ImageKey);
            Assert.True(tree.ImageList!.Images.ContainsKey(expectedIcon));
            var query = new DefinitionReferenceQuery(snapshot);
            Assert.Equal($"Dependencies / Used By This Resource ({query.Dependencies(address).Count})", tree.Nodes[0].Text);
            Assert.Equal($"Referenced By / Dependents ({query.Dependents(address).Count})", tree.Nodes[1].Text);
            Assert.Same(tree.Nodes[0], tree.SelectedNode);
            Assert.Empty(studio.Documents);
        }

        // The fixture's packed GTS references the image in the same archive.
        Assert.NotEmpty(new DefinitionReferenceQuery(snapshot!).Dependents(addresses[^1]));

        var memberAddress = new ResourceAddress(NativeLocation(otherArchive, "gani"), "sibling", "diagnostic.field");
        Assert.Equal(DragDropEffects.Copy, DropDependencyResource(status, studio.CreateAddressDrag(memberAddress)));
        Assert.Contains("Selected member 'sibling'", panel.Status);
        Assert.Contains($"Target: {memberAddress.Location}", panel.Status);

        foreach (string format in new[] { "gts", "gani", "gspr" })
        {
            var address = new ResourceAddress(NativeLocation(otherArchive, format), "sibling");

            ResourceDragData source = format switch
            {
                "gts" => ResourceDragData.CreateTilesheetSource(address),
                "gani" => new ResourceDragData<AnimationDrag>(new(address)),
                _ => new ResourceDragData<SpriteTemplateDrag>(new(address, new object(), 0), allowSavedTemplateTransfer: true)
            };

            string transferFormat = format == "gani"
                ? ResourceDragData.AnimationTransferFormat
                : ResourceDragData.ResourceTransferFormat;
            Assert.True(source.TryGetData<string>(transferFormat, out var json));
            Assert.Equal(DragDropEffects.Copy, DropDependencyResource(status, new DataObject(transferFormat, json)));
            Assert.Contains("Selected member 'sibling'", panel.Status);
            Assert.Contains($"Target: {address.Location}", panel.Status);
            Assert.Same(snapshot, studio.DependencyScan);
        }

        // Windows Explorer drops use the same physical-file query and scope.
        Assert.Equal(DragDropEffects.Copy, DropDependencyResource(bar, new DataObject(DataFormats.FileDrop, new[] { sound })));
        Assert.Contains($"Target: {new AssetLocation(AssetTypes.AudioDefinition, sound)}", panel.Status);
        Assert.Contains("Query: Whole document", panel.Status);

        var previousStatus = panel.Status;
        Assert.Equal(DragDropEffects.None, DropDependencyResource(tree, new DataObject(DataFormats.UnicodeText, sound)));
        Assert.Equal(DragDropEffects.None, DropDependencyResource(tree, new DataObject(DataFormats.FileDrop, new[] { sprite, sound })));
        Assert.Equal(DragDropEffects.None, DropDependencyResource(tree, new DataObject(DataFormats.FileDrop, new[] { root })));
        Assert.Equal(DragDropEffects.None, DropDependencyResource(tree, new DataObject(DataFormats.FileDrop, new[] { Path.Combine(root, "missing.gts") })));
        Assert.Equal(DragDropEffects.None, DropDependencyResource(tree, studio.CreateAddressDrag(addresses[0]), DragDropEffects.Move));
        Assert.Equal(previousStatus, panel.Status);

        panel.CanAcceptResourceDrop = () => false;
        Assert.Equal(DragDropEffects.None, DropDependencyResource(tree, studio.CreateAddressDrag(addresses[0])));
        Assert.Equal(previousStatus, panel.Status);
        panel.CanAcceptResourceDrop = () => true;

        // Dropping a target pins it; activating a different editor does not retarget it.
        studio.OpenDocument(sprite);
        Application.DoEvents();
        Assert.Contains($"Target: {new AssetLocation(AssetTypes.AudioDefinition, sound)}", panel.Status);
    });

    [Fact]
    public void DependencyExplorerDropDuringScanPublishesLatestTargetWithoutStartingAnotherScan() => RunSta(root =>
    {
        var first = Path.Combine(root, "first.gspr");
        var second = Path.Combine(root, "second.gsnd");
        File.WriteAllText(first, NativeJson("gspr"));
        File.WriteAllText(second, NativeJson("gsnd"));
        var scan = DefinitionReferenceDiscovery.Inspect(root);
        using var studio = Host(root);
        var pending = new TaskCompletionSource<DefinitionReferenceDiscovery>(TaskCreationOptions.RunContinuationsAsynchronously);
        int calls = 0;
        studio.InspectDependencies = (_, _, _) =>
        {
            Interlocked.Increment(ref calls);
            return pending.Task;
        };
        studio.ShowDependencies();
        var tree = studio.DependencyPanel.Controls.OfType<TreeView>().Single();

        try
        {
            Assert.Equal(DragDropEffects.Copy, DropDependencyResource(tree, new DataObject(DataFormats.FileDrop, new[] { first })));
            var firstTask = studio.DependencyRefresh;
            Assert.Equal(DragDropEffects.Copy, DropDependencyResource(tree, new DataObject(DataFormats.FileDrop, new[] { second })));
            Assert.Same(firstTask, studio.DependencyRefresh);
            pending.SetResult(scan);
            Assert.True(AwaitUi(CompleteDependencyTask(studio.DependencyRefresh)));
            Assert.Equal(1, Volatile.Read(ref calls));
            Assert.Contains($"Target: {new AssetLocation(AssetTypes.AudioDefinition, second)}", studio.DependencyPanel.Status);
        }
        finally
        {
            pending.TrySetResult(scan);
        }
    });

    private static DragDropEffects DropDependencyResource(
        Control target,
        IDataObject data,
        DragDropEffects allowed = DragDropEffects.Copy)
    {
        var point = target.PointToScreen(new Point(5, 5));
        var args = new DragEventArgs(data, 0, point.X, point.Y, allowed, DragDropEffects.None);

        foreach (string method in new[] { "OnDragEnter", "OnDragOver", "OnDragDrop" })
            typeof(Control).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(target, [args]);

        return args.Effect;
    }

    private static async Task<bool> CompleteDependencyTask(Task task)
    {
        await task;
        return true;
    }

    [Fact]
    public void DependencyExplorerDiscardsObsoleteScansAndPresentsOnUiThread() => RunSta(root =>
    {
        var other = Directory.CreateDirectory(Path.Combine(root, "other")).FullName;
        var oldScan = DefinitionReferenceDiscovery.Inspect(root);
        var newScan = DefinitionReferenceDiscovery.Inspect(other);
        using var studio = Host(root);

        var first = new TaskCompletionSource<DefinitionReferenceDiscovery>(
            TaskCreationOptions.RunContinuationsAsynchronously);

        var second =
            new TaskCompletionSource<DefinitionReferenceDiscovery>(TaskCreationOptions.RunContinuationsAsynchronously);

        CancellationToken oldToken = default;
        int calls = 0;

        studio.InspectDependencies = (_, _, token) =>
        {
            if (++calls == 1)
            {
                oldToken = token;
                return first.Task;
            }

            return second.Task;
        };

        int uiThread = Environment.CurrentManagedThreadId;
        var status = studio.DependencyPanel.Controls.OfType<Label>().Single();
        status.TextChanged += (_, _) => Assert.Equal(uiThread, Environment.CurrentManagedThreadId);

        studio.ShowDependencies(
            new(new AssetLocation(AssetTypes.Image, Path.Combine(root, "image.png"))),
            follow: false);

        var oldTask = studio.DependencyRefresh;
        studio.SetWorkingDirectory(other);
        Assert.True(oldToken.IsCancellationRequested);

        studio.ShowDependencies(
            new(new AssetLocation(AssetTypes.Image, Path.Combine(other, "image.png"))),
            follow: false);

        // The obsolete scan still owns the shared reader gate until it actually exits.
        first.SetResult(oldScan);
        Assert.True(AwaitUi(CompleteDependencyTask(oldTask)));
        second.SetResult(newScan);
        Assert.True(AwaitUi(CompleteDependencyTask(studio.DependencyRefresh)));
        Assert.Same(newScan, studio.DependencyScan);

        studio.ShowDependencies(
            new(new AssetLocation(AssetTypes.Image, Path.Combine(other, "another.png"))),
            follow: false);

        Assert.Equal(2, calls); // completed snapshot reused for another query
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DependencySaveWaitsForActualReaderReleaseWithoutBlockingUi(bool parentArchive) => RunSta(root =>
    {
        var archive = NativeArchive(root);
        var snapshot = DefinitionReferenceDiscovery.Inspect(root);
        using var studio = Host(root);

        var document = parentArchive
            ? studio.OpenDocument(archive)
            : studio.OpenDocument(NativeLocation(archive, "gsnd"));

        WaitForArchives(studio.Browser);

        if (!parentArchive)
            RenameFirst(document.Document, "saved-after-scan");

        var opened = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        CancellationToken scanToken = default;

        studio.InspectDependencies = (_, _, token) => Task.Run(async () =>
        {
            scanToken = token;

            using var heldArchive = new FileStream(
                archive,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read);

            opened.SetResult(true);
            await release.Task;
            return snapshot;
        });

        studio.ShowDependencies();
        var scan = studio.DependencyRefresh;
        Assert.True(AwaitUi(opened.Task));

        try
        {
            var save = studio.SaveDocument(document);
            Assert.False(save.IsCompleted);
            Assert.True(scanToken.IsCancellationRequested);
            bool responsive = false;
            studio.BeginInvoke(() => responsive = true);
            Application.DoEvents();
            Assert.True(responsive);
            Assert.False(save.IsCompleted);
            release.SetResult(true);
            Assert.True(AwaitUi(save));
            Assert.True(AwaitUi(CompleteDependencyTask(scan)));
            Assert.Null(studio.DependencyScan);
            Assert.False(document.Document.Dirty());
        }
        finally
        {
            release.TrySetResult(true);
        }
    });

    [Theory]
    [InlineData("Find References", true)]
    [InlineData("Show Dependencies", false)]
    [InlineData("Show Dependents", true)]
    public void DependencyBrowserCommandsSelectRequestedSection(string command, bool dependents) => RunSta(root =>
    {
        var archive = NativeArchive(root);
        var loose = Path.Combine(root, "loose.gsnd");
        File.WriteAllText(loose, NativeJson("gsnd"));
        using var studio = Host(root);
        WaitForArchives(studio.Browser);

        foreach (var node in new[]
                 {
                     new TreeNode { Tag = loose },
                     new TreeNode
                         { Tag = new PackedAssetNodeIdentity(archive, AssetTypes.AudioDefinition, "nested/same.gsnd") }
                 })
        {
            Assert.True(studio.Browser.PrepareFileMenu(node));

            studio.Browser.FileMenu.Items.OfType<ToolStripMenuItem>().Single(item => item.Text == command)
                .PerformClick();

            Assert.True(AwaitUi(CompleteDependencyTask(studio.DependencyRefresh)));
            var tree = studio.DependencyPanel.Controls.OfType<TreeView>().Single();
            Assert.Same(tree.Nodes[dependents ? 1 : 0], tree.SelectedNode);
            Assert.Empty(studio.Documents);
        }
    });

    [Theory]
    [InlineData("gsnd")]
    [InlineData("gspr")]
    public void DependencyNavigationRefreshesVisibleMemberContentWithoutLosingEdits(string format) => RunSta(root =>
    {
        var file = Path.Combine(root, "visible." + format);

        File.WriteAllText(
            file,
            format == "gsnd"
                ? AudioDefinitionSerializer.Instance.ToDocumentJson(
                    new()
                    {
                        Definitions =
                        [
                            new() { Key = "first", Resources = [new() { Key = "old", FilePath = "old.wav" }] },
                            new() { Key = "second", Resources = [new() { Key = "new", FilePath = "new.wav" }] }
                        ]
                    })
                : SpriteDefinitionSerializer.Instance.ToDocumentJson(
                    new()
                    {
                        Definitions =
                        [
                            new() { Key = "first" },
                            new() { Key = "second" }
                        ]
                    }));

        using var studio = Host(root);
        var doc = studio.OpenDocument(file);
        RenameFirst(doc.Document, "edited-first");
        var before = doc.Document.SerializePacked!();
        Assert.True(studio.Navigate(new(doc.Document.Location!, "second")).Exact);

        if (doc.Document.Editor is AudioEditorControl audio)
        {
            var list = (ListView)Private(audio, "_resources");
            Assert.Equal("new", Assert.Single(list.Items.Cast<ListViewItem>()).Text);
            Assert.Same(audio.Document.Definition.Resources[0], list.Items[0].Tag);
        }
        else
        {
            var sprites = (SpriteEditorControl)doc.Document.Editor;
            Assert.Same(sprites.Document.Definition, sprites.SelectedTemplate);
        }

        Assert.True(doc.Document.Dirty());
        Assert.Equal(before, doc.Document.SerializePacked!());
    });

    [Fact]
    public void DependencyExplorerInvalidatesAfterSaveAndCancelsOnDispose() => RunSta(root =>
    {
        var archive = NativeArchive(root);
        using var studio = Host(root);
        var document = studio.OpenDocument(NativeLocation(archive, "gsnd"));
        studio.ShowDependencies();
        Assert.True(AwaitUi(CompleteDependencyTask(studio.DependencyRefresh)));
        Assert.NotNull(studio.DependencyScan);
        RenameFirst(document.Document, "changed");
        Assert.Contains("unsaved", studio.DependencyPanel.Status);
        Assert.True(AwaitUi(studio.SaveDocument(document)));
        Assert.Null(studio.DependencyScan);
        Assert.True(AwaitUi(CompleteDependencyTask(studio.RefreshDependenciesAsync())));
        Assert.NotNull(studio.DependencyScan);
        studio.SetWorkingDirectory(root);

        var pending =
            new TaskCompletionSource<DefinitionReferenceDiscovery>(TaskCreationOptions.RunContinuationsAsynchronously);

        var started = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        CancellationToken captured = default;

        studio.InspectDependencies = (_, _, token) =>
        {
            captured = token;
            started.SetResult(true);
            return pending.Task;
        };

        studio.ShowDependencies();
        var task = studio.DependencyRefresh;
        Assert.True(AwaitUi(started.Task));
        studio.Dispose();
        Assert.True(captured.IsCancellationRequested);
        pending.SetResult(DefinitionReferenceDiscovery.Inspect(root));
        Assert.True(AwaitUi(CompleteDependencyTask(task)));
    });

    [Theory]
    [InlineData("gts", "terrain")]
    [InlineData("gani", "water.flow")]
    [InlineData("gscn", "island")]
    public void DependencyNavigationOpensExactPackedMemberAndPreservesDirtyEditor(string format, string member) =>
        RunSta(root =>
        {
            var path = CreatePreviewArchive(root, "assets.gaf", Color.LimeGreen);
            using var studio = Host(root);

            string entry = format switch
            {
                "gts" => "definitions/world.gts",
                "gani" => "definitions/water.gani",
                _ => "definitions/island.gscn"
            };

            var address = new ResourceAddress(new AssetLocation(StudioDocument.TypeFor(format), path, entry), member);
            Assert.True(studio.Navigate(address).Exact);
            var document = Assert.Single(studio.Documents);
            Assert.Equal(member, document.Document.SelectedMember);
            RenameFirst(document.Document, "edited");
            var bytes = document.Document.SerializePacked!();
            var result = studio.Navigate(address with { Member = "edited", FieldPath = "known.source[1]" });
            Assert.True(result.Opened);
            Assert.False(result.Exact);
            Assert.Contains("known.source[1]", result.Message);
            Assert.Same(document, Assert.Single(studio.Documents));
            Assert.True(document.Document.Dirty());
            Assert.Equal(bytes, document.Document.SerializePacked!());
            var missing = studio.Navigate(address with { Member = "missing" });
            Assert.True(missing.Opened);
            Assert.False(missing.Exact);
        });

    [Fact]
    public void DependencyNavigationUsesSaveAsIdentityAndReportsMissingTargets() => RunSta(root =>
    {
        var path = CreatePreviewArchive(root, "assets.gaf", Color.LimeGreen);
        using var studio = Host(root);
        var location = new AssetLocation(AssetTypes.TilesheetDefinition, path, "definitions/world.gts");
        Assert.True(studio.Navigate(new(location, "terrain")).Exact);
        var document = Assert.Single(studio.Documents);
        var destination = Path.Combine(root, "copy.gts");
        Assert.True(AwaitUi(studio.SaveDocument(document, saveAs: true, destination: destination)));

        Assert.True(
            studio.Navigate(new(new AssetLocation(AssetTypes.TilesheetDefinition, destination), "terrain")).Exact);

        Assert.Same(document, Assert.Single(studio.Documents));

        Assert.False(
            studio.Navigate(new(new AssetLocation(AssetTypes.TilesheetDefinition, Path.Combine(root, "missing.gts"))))
                .Opened);

        Assert.False(studio.Navigate(new(new AssetLocation(AssetTypes.AnimationDefinition, destination))).Opened);
    });
}
