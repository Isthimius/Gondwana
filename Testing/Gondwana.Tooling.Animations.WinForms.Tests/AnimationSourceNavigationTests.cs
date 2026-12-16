using System.Text;
using Gondwana.Assets;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Tooling.Animations.Editing;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms.Navigation;

namespace Gondwana.Tooling.Studio.Animations.WinForms.Tests;

public sealed partial class AnimationEditorTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RenamingALocalAnimationFromItsTreeUpdatesMachineReferencesInOneUndo(bool useKeyboard) =>
        WithAnimationSources(false, (editor, document) =>
        {
            var machine = document.ApplyMachine(null, new()
            {
                Key = "movement",
                DefaultState = "idle",
                States = [new() { Name = "idle", AnimationKey = "actor.idle" }, new() { Name = "rest" }],
                Transitions = [new() { From = "rest", To = "idle", AnimationKeys = ["actor.idle", "actor.idle"] }]
            });
            document.History.ResetSaved();
            Application.DoEvents();
            editor.ShowPane("Animations");
            var tree = Field<TreeView>(editor, "_animationSourceTree");
            var node = tree.Nodes["self"]!.Nodes["actor.idle"]!;
            tree.SelectedNode = node;
            node.EnsureVisible();
            tree.Focus();
            Assert.Contains("F2", node.ToolTipText);

            if (useKeyboard)
                typeof(TreeView).GetMethod("OnKeyDown", PrivateInstance)!.Invoke(tree, [new KeyEventArgs(Keys.F2)]);
            else
                typeof(TreeView).GetMethod("OnNodeMouseDoubleClick", PrivateInstance)!.Invoke(tree,
                    [new TreeNodeMouseClickEventArgs(node, MouseButtons.Left, 2, node.Bounds.Left + 1, node.Bounds.Top + 1)]);

            SetEditedLabel(tree, node, "actor.stand");
            Application.DoEvents();
            Assert.Equal("actor.stand", tree.SelectedNode!.Name);
            Assert.Equal("actor.stand", machine.States[0].AnimationKey);
            Assert.Equal(new[] { "actor.stand", "actor.stand" }, machine.Transitions[0].AnimationKeys);
            document.History.Undo();
            Application.DoEvents();
            Assert.Equal("actor.idle", tree.SelectedNode!.Name);
            Assert.Equal("actor.idle", machine.States[0].AnimationKey);
            Assert.Equal(new[] { "actor.idle", "actor.idle" }, machine.Transitions[0].AnimationKeys);
            Assert.False(document.IsDirty);
        });

    [Fact]
    public void LocalCycleSelectionSurvivesLateNavigationBindingDisposal() =>
        WithAnimationSources(false, (editor, document) =>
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
    public void AnimationSourcesShowSelfFirstAndKeepLocalSelectionWhenKeysOverlap() =>
        WithAnimationSources(false, (editor, document) =>
        {
            string directory = Path.Combine(document.BaseDirectory, "external");
            using var external = CreateAnimationSourceDocument(directory, packed: false);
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

            Assert.Contains("duplicates a cycle in this GANI",
                Field<ValidationTextBox>(editor, "_validation").Text);

            // One click on a local cycle switches the viewed definition and retains
            // the same document-level source inventory.
            var secondLocal = document.Definitions[1];
            tree.SelectedNode = self.Nodes[1];
            Application.DoEvents();
            Assert.Same(secondLocal, document.Definition);
            Assert.Equal(2, tree.Nodes.Count);
            Assert.Same(externalRoot, tree.Nodes[1]);
            Assert.Equal(document.AnimationSources.Count, externalRoot.Nodes.Count);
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

            var commands = Assert.Single(Descendants<ToolStrip>(editor), bar => bar.Name == "GaniAnimationsToolbar");
            var unlink = Assert.Single(commands.Items.OfType<ToolStripButton>(), button => button.ToolTipText == "Remove gani reference");
            var add = Assert.Single(commands.Items.OfType<ToolStripButton>(), button => button.ToolTipText == "Add cycle");
            var remove = Assert.Single(commands.Items.OfType<ToolStripButton>(), button => button.ToolTipText == "Remove cycle");
            Assert.IsType<ToolStripSeparator>(commands.Items[commands.Items.IndexOf(add) - 1]);
            Assert.Equal(ToolStripItemDisplayStyle.Image, add.DisplayStyle);
            Assert.Equal(ToolStripItemDisplayStyle.Image, remove.DisplayStyle);
            Assert.True(unlink.Enabled);
            Assert.False(add.Enabled);
            Assert.False(remove.Enabled);
            int count = document.AnimationSources.Count;
            tree.SelectedNode = self;
            Assert.True(add.Enabled);
            Assert.False(remove.Enabled);
            Assert.False(unlink.Enabled);
            tree.SelectedNode = self.Nodes[0];
            Assert.True(add.Enabled);
            Assert.True(remove.Enabled);
            Assert.False(unlink.Enabled);
            tree.SelectedNode = externalRoot;
            Assert.True(unlink.Enabled);
            Assert.False(add.Enabled);
            Assert.False(remove.Enabled);
            unlink.PerformClick();
            Assert.Empty(document.AnimationSources);
            Assert.Equal(4, document.Definitions.Count);
            document.History.Undo();
            Application.DoEvents();
            Assert.Equal(count, document.AnimationSources.Count);
            tree.SelectedNode = tree.Nodes[1].Nodes[0];
            unlink.PerformClick();
            Assert.Equal(count - 1, document.AnimationSources.Count);
            Assert.Equal(4, document.Definitions.Count);

            using var toolbar = Assert.IsAssignableFrom<ToolStrip>(
                typeof(AnimationEditorControl).GetMethod("BuildSourceToolbar", PrivateInstance)!.Invoke(editor, null));
            Assert.DoesNotContain(toolbar.Items.Cast<ToolStripItem>(), item =>
                item.Text == "Reload sources" || item.ToolTipText == "Reload sources");
        });

    [Fact]
    public void CycleMenuAndToolbarEditTheLocalDocumentAndProtectItsLastMember() =>
        WithAnimationSources(false, (editor, document) =>
        {
            editor.ShowPane("Animations");
            var tree = Field<TreeView>(editor, "_animationSourceTree");
            var add = Field<ToolStripButton>(editor, "_addCycle");
            var remove = Field<ToolStripButton>(editor, "_removeCycle");
            int originalCount = document.Definitions.Count;
            var root = tree.Nodes["self"]!;
            var addItem = OpenNodeMenu(tree, root, "Add cycle");
            Assert.False(remove.Enabled);
            addItem.PerformClick();
            Application.DoEvents();
            var added = document.Definition;
            Assert.Equal(originalCount + 1, document.Definitions.Count);
            Assert.Same(added, tree.SelectedNode!.Tag);
            add.PerformClick();
            Application.DoEvents();
            Assert.Equal(originalCount + 2, document.Definitions.Count);

            // The pointer targets a different cycle than the one in the top Definition selector.
            var target = tree.Nodes["self"]!.Nodes[added.Key]!;
            var removeItem = OpenNodeMenu(tree, target, $"Remove {added.Key}");
            removeItem.PerformClick();
            Application.DoEvents();
            Assert.DoesNotContain(added, document.Definitions);
            Assert.Equal(originalCount + 1, document.Definitions.Count);
            document.History.Undo();
            Application.DoEvents();
            Assert.Contains(added, document.Definitions);
            tree.SelectedNode = tree.Nodes["self"]!.Nodes[added.Key];
            remove.PerformClick();
            Application.DoEvents();
            Assert.DoesNotContain(added, document.Definitions);

            while (document.Definitions.Count > 1)
                document.RemoveDefinition(document.Definitions[^1]);

            Application.DoEvents();
            var last = Assert.Single(document.Definitions);
            target = tree.Nodes["self"]!.Nodes[last.Key]!;
            Assert.False(OpenNodeMenu(tree, target, $"Remove {last.Key}").Enabled);
            tree.ContextMenuStrip!.Close();
            Assert.False(remove.Enabled);
            var machine = document.ApplyMachine(null, new()
            {
                Key = "movement",
                DefaultState = "idle",
                States = [new() { Name = "idle" }]
            });
            Application.DoEvents();
            Assert.True(remove.Enabled);
            remove.PerformClick();
            Application.DoEvents();
            Assert.Empty(document.Definitions);
            Assert.Same(machine, Assert.Single(document.StateMachines));
            Assert.Same(tree.Nodes["self"], tree.SelectedNode);
            Assert.True(add.Enabled);
            Assert.False(remove.Enabled);
            add.PerformClick();
            Application.DoEvents();
            Assert.Same(Assert.Single(document.Definitions), tree.SelectedNode!.Tag);
        });

    private static ToolStripMenuItem OpenNodeMenu(TreeView tree, TreeNode target, string text)
    {
        var menu = tree.ContextMenuStrip!;
        menu.Close();
        target.EnsureVisible();
        tree.Refresh();
        var location = new Point(target.Bounds.Left + 1, target.Bounds.Top + target.Bounds.Height / 2);
        Assert.Same(target, tree.GetNodeAt(location));
        typeof(TreeView).GetMethod("OnMouseDown", PrivateInstance)!.Invoke(tree,
            [new MouseEventArgs(MouseButtons.Right, 1, location.X, location.Y, 0)]);
        menu.Show(tree, location);
        Assert.True(menu.Visible);
        Assert.Same(target, tree.SelectedNode);
        var item = Assert.Single(menu.Items.OfType<ToolStripMenuItem>());
        Assert.Equal(text, item.Text);
        return item;
    }

    private static void WithAnimationSources(bool packed, Action<AnimationEditorControl, AnimationDocument> test) => RunSta(() =>
    {
        string directory = CreateTempDirectory();

        try
        {
            using var document = CreateAnimationSourceDocument(directory, packed);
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

    private static AnimationDocument CreateAnimationSourceDocument(string directory, bool packed)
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
}
