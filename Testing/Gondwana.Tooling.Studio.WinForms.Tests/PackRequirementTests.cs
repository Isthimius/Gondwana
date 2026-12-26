using Gondwana.Assets;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Studio.Assets.WinForms;
using Gondwana.Tooling.Studio.Plugin.ProjectDiagnostics;

namespace Gondwana.Tooling.Studio.WinForms.Tests;

public sealed partial class CompositionTests
{
    [Fact]
    public void WholeArchivePackRowsNavigateWithoutReloadingDirtyEditors() => RunSta(root =>
    {
        var consumer = WritePack(root, "maps", "art", "missing");
        var art = WritePack(root, "art");
        using var studio = Host(root);
        var scan = DefinitionReferenceDiscovery.Inspect(root);
        var panel = studio.DependencyPanel;
        panel.ShowResults(consumer, scan, dirty: false);
        var tree = panel.Controls.OfType<TreeView>().Single();
        Assert.Empty(tree.Nodes[0].Nodes.Cast<TreeNode>());
        var requires = tree.Nodes.Cast<TreeNode>().Single(node => node.Text == "Requires (2)");
        var link = Assert.Single(requires.Nodes.Cast<TreeNode>(), row => row.Tag is ResourceAddress);
        Assert.Contains("requires art 1.0.0", link.Text);
        Assert.Contains("Resolved 1.0.0", link.Text);
        Assert.Contains(art.Location.Path, link.Text);
        Assert.Contains(requires.Nodes.Cast<TreeNode>(), row => row.Tag is null && row.Text.Contains("Missing provider", StringComparison.Ordinal));
        var address = Assert.IsType<ResourceAddress>(link.Tag);
        Assert.Equal(art, address);
        Assert.True(studio.Navigate(address).Exact);
        var document = Assert.Single(studio.Documents);
        var editor = Assert.IsType<AssetEditorControl>(document.Document.Editor);
        editor.MarkChanged();

        panel.ShowResults(art, scan, dirty: true);
        Assert.Contains("unsaved changes", panel.Status);
        var incoming = tree.Nodes.Cast<TreeNode>().Single(node => node.Text == "Required by (1)");
        var source = Assert.IsType<ResourceAddress>(Assert.Single(incoming.Nodes.Cast<TreeNode>()).Tag);
        Assert.Equal(consumer, source);
        Assert.True(studio.Navigate(source).Exact);
        Assert.True(studio.Navigate(address).Exact);
        Assert.Equal(2, studio.Documents.Count);
        Assert.Same(editor, document.Document.Editor);
        Assert.True(document.Document.Dirty());
    });

    [Fact]
    public void ProjectDiagnosticsChecksPackDependenciesAndKeepsOtherResultsOnFailure() => RunSta(root =>
    {
        WritePack(root, "maps", "art");
        WritePack(root, "music");
        var scanner = new ProjectDiagnosticsScanner();
        var scan = scanner.Scan(root);
        var error = Assert.Single(scan.Problems);
        Assert.Equal("maps.gaf", error.SourcePath);
        Assert.Equal("pack.dependency", error.Property);
        Assert.Contains("art.gaf", error.Reason);
        Assert.Contains(scan.Definitions, d => d.RelativePath == "music.gaf" && d.Loaded);
        var art = WritePack(root, "art");
        var refreshed = scanner.Scan(root);
        Assert.Empty(refreshed.Problems);
        var maps = refreshed.Definitions.Single(d => d.RelativePath == "maps.gaf");
        Assert.Equal(art.Location.Path, Assert.Single(maps.References).ResolvedPath);
    });

    private static ResourceAddress WritePack(string root, string id, params string[] dependencies)
    {
        var path = Path.Combine(root, id + ".gaf");
        using var archive = AssetsFile.LoadOrCreate(path, null, false, register: false);
        AssetPackManifestEditor.Write(archive, new AssetPackManifest
        {
            Id = id,
            DisplayName = id,
            Version = "1.0.0",
            Dependencies = dependencies.Select(key => new AssetPackDependency { Id = key, Version = "1.0.0" }).ToList()
        });
        archive.Save();
        return new ResourceAddress(new AssetLocation(AssetTypes.Misc, path));
    }
}
