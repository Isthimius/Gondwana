using System.Reflection;
using Gondwana.Tooling.Studio.Shared.WinForms.Dpi;
using Gondwana.Tooling.Studio.Shared.WinForms.Navigation;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;
using WeifenLuo.WinFormsUI.Docking;

namespace Gondwana.Tooling.Studio.WinForms.Tests;

public sealed partial class CompositionTests
{
    [Theory]
    [InlineData(NavigationIconSize.Small)]
    [InlineData(NavigationIconSize.Medium)]
    [InlineData(NavigationIconSize.Large)]
    public void NavigationPreferenceMigratesStudioAndIsSharedAcrossApplicationIds(NavigationIconSize size)
    {
        var root = (string)AppContext.GetData("Gondwana.Tooling.SettingsRoot")!;
        // Exercise Studio's actual assembly name as well as the configured test-host scope.
        AppContext.SetData("Gondwana.Tooling.ApplicationId", null);

        var legacy = Path.Combine(
            root,
            "Gondwana.Studio.WinForms",
            "Studio",
            "directory-icon-size.txt");

        Directory.CreateDirectory(Path.GetDirectoryName(legacy)!);
        File.WriteAllText(legacy, size.ToString());
        var studio = new NavigationPreferenceStore();
        Assert.Equal(size, studio.Read());
        Assert.Equal(size.ToString(), File.ReadAllText(studio.FilePath));
        File.WriteAllText(legacy, "Small"); // The migrated preference takes precedence.

        foreach (var app in new[] { "Assets", "Tilesheets", "Animations", "Audio", "Scenes", "Sprites", "Studio" })
        {
            AppContext.SetData("Gondwana.Tooling.ApplicationId", app);
            var standalone = new NavigationPreferenceStore();
            Assert.Equal(studio.FilePath, standalone.FilePath);
            Assert.Equal(size, standalone.Read());
        }

        Assert.Empty(Directory.GetFiles(root, "*.tmp"));
    }

    [Fact]
    public void ConfiguredStudioScopeMigratesAndInvalidSharedPreferenceDoesNotResurrectLegacy()
    {
        var root = (string)AppContext.GetData("Gondwana.Tooling.SettingsRoot")!;

        var legacy = Path.Combine(
            root,
            "test-host",
            "Studio",
            "directory-icon-size.txt");

        Directory.CreateDirectory(Path.GetDirectoryName(legacy)!);
        File.WriteAllText(legacy, "Large");
        var store = new NavigationPreferenceStore();
        Assert.Equal(NavigationIconSize.Large, store.Read());
        File.WriteAllText(store.FilePath, "128");
        Assert.Null(store.Read());
        File.WriteAllText(store.FilePath, new string('x', 5000));
        Assert.Null(store.Read());
        Assert.Throws<ArgumentOutOfRangeException>(() => store.Write((NavigationIconSize)128));
    }

    [Fact]
    public void DelayedMigrationReadsTheWinningExplicitChoiceWithoutOverwritingIt()
    {
        var messages = new List<string>();
        var migrating = new NavigationPreferenceStore(report: messages.Add);
        Assert.False(File.Exists(migrating.FilePath));
        // The migration has already read legacy Large, then another application saves Small.
        var explicitWriter = new NavigationPreferenceStore();
        Assert.True(explicitWriter.Write(NavigationIconSize.Small));
        Assert.Equal(NavigationIconSize.Small, migrating.Migrate(NavigationIconSize.Large));
        Assert.Equal("Small", File.ReadAllText(migrating.FilePath));
        Assert.Empty(messages); // Losing a migration race is expected, not a persistence error.
        Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(migrating.FilePath)!, "*.tmp"));
        Assert.True(explicitWriter.Write(NavigationIconSize.Medium));
        Assert.Equal(NavigationIconSize.Medium, migrating.Read()); // Explicit changes still replace earlier choices.
    }

    [Theory]
    [InlineData(
        96,
        16,
        32,
        48)]
    [InlineData(
        120,
        20,
        40,
        60)]
    [InlineData(
        144,
        24,
        48,
        72)]
    [InlineData(
        192,
        32,
        64,
        96)]
    [InlineData(
        384,
        64,
        128,
        192)]
    [InlineData(
        768,
        128,
        256,
        256)]
    public void NavigationMetricsScaleDevicePixelsButKeepPointFonts(
        int dpi,
        int small,
        int medium,
        int large)
    {
        Assert.Equal(small, NavigationSizing.IconPixels(NavigationIconSize.Small, dpi));
        Assert.Equal(medium, NavigationSizing.IconPixels(NavigationIconSize.Medium, dpi));
        Assert.Equal(large, NavigationSizing.IconPixels(NavigationIconSize.Large, dpi));
        Assert.Equal(new[] { 9f, 11f, 13f }, Enum.GetValues<NavigationIconSize>().Select(NavigationSizing.FontPoints));
        Assert.Throws<ArgumentOutOfRangeException>(() => NavigationSizing.IconPixels((NavigationIconSize)128, dpi));
        Assert.Throws<ArgumentOutOfRangeException>(() => NavigationSizing.IconPixels(NavigationIconSize.Small, 0));
    }

    [Fact]
    public void ExplicitNullFallbackPreservesControlDefaultsAndFailedSaveRetainsPresentation() =>
        RunSta(directory =>
        {
            using var owner = new Form();
            using var tree = new TreeView { ItemHeight = 37 };
            using var font = new Font("Segoe UI", 10f);
            tree.Font = font;
            using var images = new ImageList { ImageSize = new Size(32, 32) };
            tree.ImageList = images;
            using var binding = NavigationSizing.Attach(tree, defaultSize: null);
            Assert.Null(binding.Size);
            Assert.Same(font, tree.Font);
            Assert.Same(images, tree.ImageList);
            Assert.Equal(37, tree.ItemHeight);
            var warnings = new List<string>();
            using var menu = NavigationSizing.CreateMenu(owner, notify: warnings.Add);
            var store = new NavigationPreferenceStore();
            Directory.CreateDirectory(store.FilePath); // Save is blocked by a directory at the destination.
            menu.DropDownItems.Cast<ToolStripMenuItem>().Single(i => i.Text == "Large").PerformClick();
            Assert.Single(warnings);
            Assert.Null(binding.Size);
            Assert.Same(font, tree.Font);
            Assert.Null(store.Read());
            Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(store.FilePath)!, "*.tmp"));
        });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NavigationUsesSmallFallbackWithoutSavingAnExplicitChoice(bool invalidPreference) => RunSta(directory =>
    {
        var store = new NavigationPreferenceStore();

        if (invalidPreference)
            File.WriteAllText(store.FilePath, "invalid");

        Assert.Null(store.Read());
        using var owner = new Form();
        using var images = new ImageList { ImageSize = new Size(32, 32) };
        using var tree = new TreeView { ImageList = images };
        owner.Controls.Add(tree);
        using var binding = NavigationSizing.Attach(tree);
        using var menu = NavigationSizing.CreateMenu(owner);

        Assert.Equal(NavigationIconSize.Small, binding.Size);
        Assert.Equal(NavigationIconSize.Small, Assert.Single(menu.DropDownItems.OfType<ToolStripMenuItem>(), item => item.Checked).Tag);
        AssertSmallNavigation(tree);
        Assert.Null(store.Read());
        Assert.Equal(invalidPreference, File.Exists(store.FilePath));

        if (invalidPreference)
            Assert.Equal("invalid", File.ReadAllText(store.FilePath));

        menu.DropDownItems.OfType<ToolStripMenuItem>().Single(item => item.Text == "Medium").PerformClick();
        Assert.Equal(NavigationIconSize.Medium, store.Read());

        using var later = new TreeView();
        using var laterBinding = NavigationSizing.Attach(later);
        Assert.Equal(NavigationIconSize.Medium, laterBinding.Size);
        Assert.Equal(11f, later.Font.SizeInPoints);
    });

    [Theory]
    [InlineData("gani", 2)]
    [InlineData("gscn", 4)]
    [InlineData("gspr", 2)]
    public void StudioHostedEditorNavigationUsesSmallBeforeAnyMenuSelection(string format, int expectedTrees) => RunSta(directory =>
    {
        var store = new NavigationPreferenceStore();
        Assert.Null(store.Read());
        using var studio = Host(directory);
        var document = studio.NewDocument(format);
        document.Activate();
        Application.DoEvents();

        // Include inactive dock tabs, not just the currently presented tree.
        var dock = Descendants(document.Document.Editor).OfType<DockPanel>().Single();
        var trees = dock.Contents.OfType<DockContent>().SelectMany(Descendants).OfType<TreeView>().ToArray();
        Assert.Equal(expectedTrees, trees.Length);
        Assert.All(trees, AssertSmallNavigation);
        AssertSmallNavigation(studio.Browser.Tree);
        Assert.False(File.Exists(store.FilePath));
    });

    private static void AssertSmallNavigation(TreeView tree)
    {
        Assert.Equal(NavigationSizing.FontPoints(NavigationIconSize.Small), tree.Font.SizeInPoints);
        int pixels = NavigationSizing.IconPixels(NavigationIconSize.Small, tree.DeviceDpi);
        Assert.True(tree.ItemHeight > pixels);

        if (tree.ImageList is { } images)
            Assert.Equal(new Size(pixels, pixels), images.ImageSize);
    }

    [Fact]
    public void AnotherApplicationsPreferenceIsAppliedOnActivationWithoutRestart() => RunSta(directory =>
    {
        var store = new NavigationPreferenceStore();
        Assert.True(store.Write(NavigationIconSize.Small));
        using var owner = new Form();
        using var tree = new TreeView();
        owner.Controls.Add(tree);
        using var binding = NavigationSizing.Attach(tree);
        using var menu = NavigationSizing.CreateMenu(owner);
        Assert.Equal(9f, tree.Font.SizeInPoints);
        Assert.True(store.Write(NavigationIconSize.Large)); // Another executable updates the same file.

        typeof(Form).GetMethod("OnActivated", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(owner, new object[] { EventArgs.Empty });

        Assert.Equal(13f, tree.Font.SizeInPoints);

        Assert.Equal(
            NavigationIconSize.Large,
            Assert.Single(menu.DropDownItems.Cast<ToolStripMenuItem>(), i => i.Checked).Tag);
    });

    [Fact]
    public void StudioActivationRefreshesBeforeViewIsEverOpenedAndAfterMenuRebuilds() => RunSta(directory =>
    {
        var store = new NavigationPreferenceStore();
        Assert.True(store.Write(NavigationIconSize.Small));
        using var studio = Host(directory);
        var view = studio.MainMenuStrip!.Items.OfType<ToolStripMenuItem>().Single(i => i.Text == "&View");
        Assert.Empty(view.DropDownItems.Cast<ToolStripItem>());
        Assert.True(store.Write(NavigationIconSize.Large));

        typeof(Form).GetMethod("OnActivated", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(studio, new object[] { EventArgs.Empty });

        Assert.Equal(NavigationIconSize.Large, studio.Browser.IconSize);
        studio.RebuildViewMenu();
        studio.RebuildViewMenu();

        // Menu disposal must not unregister the shell's activation synchronization.
        foreach (ToolStripItem item in view.DropDownItems.Cast<ToolStripItem>().ToArray())
            item.Dispose();

        Assert.True(store.Write(NavigationIconSize.Medium));

        typeof(Form).GetMethod("OnActivated", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(studio, new object[] { EventArgs.Empty });

        Assert.Equal(NavigationIconSize.Medium, studio.Browser.IconSize);
    });

    [Fact]
    public void IsolatedMenusAndBindingsShareOneSourceWithoutChangingOtherScopes() => RunSta(directory =>
    {
        var global = new NavigationPreferenceStore();
        Assert.True(global.Write(NavigationIconSize.Small));
        var isolated = new NavigationPreferenceStore(Path.Combine(directory, "isolated-preferences"));
        Assert.True(isolated.Write(NavigationIconSize.Medium));
        using var owner = new Form();
        using var isolatedTree = new TreeView();
        using var sameScopeTree = new TreeView();
        using var globalTree = new TreeView();
        owner.Controls.AddRange(new Control[] { isolatedTree, sameScopeTree });
        using var binding = NavigationSizing.Attach(isolatedTree, store: isolated);

        using var sameScopeBinding = NavigationSizing.Attach(
            sameScopeTree,
            store: new NavigationPreferenceStore(Path.GetDirectoryName(isolated.FilePath)));

        using var globalBinding = NavigationSizing.Attach(globalTree);
        using var menu = NavigationSizing.CreateMenu(owner, isolated);
        Assert.Equal(11f, isolatedTree.Font.SizeInPoints);
        menu.DropDownItems.Cast<ToolStripMenuItem>().Single(i => i.Text == "Large").PerformClick();
        Assert.Equal(NavigationIconSize.Large, isolated.Read());
        Assert.Equal(13f, isolatedTree.Font.SizeInPoints);
        Assert.Equal(13f, sameScopeTree.Font.SizeInPoints);

        Assert.Equal(
            NavigationIconSize.Large,
            Assert.Single(menu.DropDownItems.Cast<ToolStripMenuItem>(), i => i.Checked).Tag);

        Assert.Equal(9f, globalTree.Font.SizeInPoints);
        Assert.Equal(NavigationIconSize.Small, global.Read());
        Assert.True(isolated.Write(NavigationIconSize.Small));

        typeof(Form).GetMethod("OnActivated", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(owner, new object[] { EventArgs.Empty });

        Assert.Equal(9f, isolatedTree.Font.SizeInPoints);
        Assert.Equal(9f, sameScopeTree.Font.SizeInPoints);

        Assert.Equal(
            NavigationIconSize.Small,
            Assert.Single(menu.DropDownItems.Cast<ToolStripMenuItem>(), i => i.Checked).Tag);

        Assert.Throws<ArgumentException>(() => NavigationSizing.Attach(isolatedTree, store: global));
        Assert.Throws<ArgumentException>(() => NavigationSizing.CreateMenu(owner, global));
    });

    [Fact]
    public void NavigationImageRefreshAfterBindingOrTreeDisposalIsSafe() => RunSta(directory =>
    {
        using var tree = new TreeView();
        var binding = NavigationSizing.Attach(tree);
        binding.Dispose();

        // GANI's source tree can issue a final image refresh while its dock pane
        // is being torn down. It must not revive a disposed sizing binding.
        NavigationSizing.RefreshImages(tree);
        tree.Dispose();
        NavigationSizing.RefreshImages(tree);
    });

    [Fact]
    public void NavigationThumbnailRefreshKeepsOriginalKeysPixelsNodesAndSelection() => RunSta(directory =>
    {
        using var owner = new Form { Size = new Size(600, 600), Opacity = 0, ShowInTaskbar = false };
        using var images = new ImageList { ImageSize = new Size(32, 32), ColorDepth = ColorDepth.Depth32Bit };
        using var red = new Bitmap(32, 32);

        using (var graphics = Graphics.FromImage(red))
            graphics.Clear(Color.Red);

        images.Images.Add("red", red);
        _ = images.Handle;
        using var tree = new TreeView { Dock = DockStyle.Fill, ImageList = images };
        owner.Controls.Add(tree);
        var root = tree.Nodes.Add("root");
        var selected = root.Nodes.Add("selected");
        selected.ImageKey = selected.SelectedImageKey = "red";
        owner.Show();
        root.Expand();
        tree.SelectedNode = selected;
        int selections = 0;
        tree.AfterSelect += (_, _) => selections++;
        using var binding = NavigationSizing.Attach(tree);
        using var menu = NavigationSizing.CreateMenu(owner);
        menu.DropDownItems.Cast<ToolStripMenuItem>().Single(i => i.Text == "Large").PerformClick();
        var first = tree.ImageList!;
        var currentFont = tree.Font;
        Assert.NotSame(images, first);
        Assert.Equal("red", first.Images.Keys[0]);

        using (var pixel = new Bitmap(first.Images[0]))
            Assert.Equal(Color.Red.ToArgb(), pixel.GetPixel(20, 20).ToArgb());

        bool disposed = false;
        first.Disposed += (_, _) => disposed = true;
        using var blue = new Bitmap(32, 32);

        using (var graphics = Graphics.FromImage(blue))
            graphics.Clear(Color.Blue);

        images.Images.Add(blue); // Lazy frame thumbnails use numeric indices without keys.
        NavigationSizing.RefreshImages(tree);
        Assert.Same(currentFont, tree.Font);
        Assert.True(tree.Font.GetHeight() > 0);
        Assert.True(disposed);
        Assert.Equal(2, tree.ImageList!.Images.Count);
        Assert.Equal("red", tree.ImageList.Images.Keys[0]);
        Assert.True(string.IsNullOrEmpty(tree.ImageList.Images.Keys[1]));

        using (var pixel = new Bitmap(tree.ImageList.Images[1]))
            Assert.Equal(Color.Blue.ToArgb(), pixel.GetPixel(20, 20).ToArgb());

        Assert.Equal(new Size(32, 32), images.ImageSize);
        Assert.Same(selected, tree.SelectedNode);
        Assert.Equal("red", selected.ImageKey);
        Assert.True(root.IsExpanded);
        Assert.Equal(0, selections);
        var currentImages = tree.ImageList;
        binding.Apply(NavigationIconSize.Large); // Same size/DPI is a no-op.
        Assert.Same(currentImages, tree.ImageList);
        Assert.Same(currentFont, tree.Font);
        images.Images.Clear();
        NavigationSizing.RefreshImages(tree);
        Assert.True(tree.Font.GetHeight() > 0);
        Assert.Empty(tree.ImageList!.Images.Cast<Image>());

        // Docking may recreate the native tree after its images have been refreshed.
        typeof(Control).GetMethod("RecreateHandle", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(tree, null);
        Assert.True(tree.IsHandleCreated);
        Assert.Same(selected, tree.SelectedNode);
    });

    [Theory]
    [InlineData("Assets")]
    [InlineData("Tilesheets")]
    [InlineData("Animations")]
    [InlineData("Audio")]
    [InlineData("Scenes")]
    [InlineData("Sprites")]
    public void AllStandaloneMenusResizeOnlyNavigationAndRestoreTheSharedChoice(string app) => RunSta(directory =>
    {
        string previousDirectory = Environment.CurrentDirectory;
        Environment.CurrentDirectory = directory;

        try
        {
            var assembly = Assembly.Load($"Gondwana.Tooling.Studio.{app}.WinForms");
            // The shell type namespace is not necessarily the same as its assembly identity.
            var type = assembly.GetTypes().Single(t => t.Name == "MainForm" && typeof(Form).IsAssignableFrom(t));
            using var shell = (Form)Activator.CreateInstance(type, nonPublic: true)!;
            shell.Opacity = 0;
            shell.ShowInTaskbar = false;
            shell.Show();

            if (app == "Assets")
                type.GetMethod("OpenDocument", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!
                    .Invoke(shell, new object?[] { Path.Combine(directory, "test.gaf") });
            else
            {
                var create = type.GetMethods(BindingFlags.Instance | BindingFlags.NonPublic)
                    .First(m => m.Name == "NewDocument" && m.GetParameters().All(p => p.IsOptional));

                create.Invoke(shell, create.GetParameters().Select(p => p.DefaultValue).ToArray());
            }

            Application.DoEvents();
            var trees = Descendants(shell).OfType<TreeView>().ToArray();
            Assert.NotEmpty(trees);
            Assert.All(trees, AssertSmallNavigation);
            Assert.False(File.Exists(new NavigationPreferenceStore().FilePath));

            var paneBars = Descendants(shell).OfType<DpiToolStrip>()
                .Where(strip => strip is PaneToolStrip || strip.Name is "GtsImageToolbar" or "GtsRegionToolbar")
                .ToArray();
            Assert.NotEmpty(paneBars);

            foreach (var strip in paneBars)
            {
                int button = ToolbarSizing.Pixels(28, strip.DeviceDpi);
                int image = ToolbarSizing.Pixels(16, strip.DeviceDpi);
                Assert.Equal(new Size(image, image), strip.ImageScalingSize);
                Assert.True(strip.ShowItemToolTips);

                foreach (var item in strip.Items.Cast<ToolStripItem>().Where(item => item.Image is not null))
                {
                    Assert.Equal(new Size(image, image), item.Image!.Size);
                    Assert.Equal(button, item.Height);
                    Assert.False(string.IsNullOrWhiteSpace(item.ToolTipText));
                    Assert.False(string.IsNullOrWhiteSpace(item.AccessibleName));

                    if (item.DisplayStyle == ToolStripItemDisplayStyle.Image)
                        Assert.Equal(button, item.Width);
                    else
                        Assert.Equal(Math.Max(button, item.GetPreferredSize(Size.Empty).Width), item.Width);
                }
            }

            var untouched = Descendants(shell).Where(c => c is PropertyGrid or ToolStrip ||
                                                          c.GetType().Name.Contains("PreviewControl") ||
                                                          c.GetType().Name == "ImageViewport")
                .ToDictionary(c => c, c => (c.Font, c.Size, c.BackColor));

            var selected = trees.ToDictionary(tree => tree, tree => tree.SelectedNode);
            var roots = trees.ToDictionary(tree => tree, tree => tree.Nodes.Cast<TreeNode>().ToArray());
            var view = shell.MainMenuStrip!.Items.OfType<ToolStripMenuItem>().Single(i => i.Text == "&View");
            var menu = view.DropDownItems.OfType<ToolStripMenuItem>().Single(i => i.Text == "Icon Size");

            Assert.Equal(
                new[] { "Small", "Medium", "Large" },
                menu.DropDownItems.Cast<ToolStripMenuItem>().Select(i => i.Text));

            Assert.Equal(NavigationIconSize.Small,
                Assert.Single(menu.DropDownItems.Cast<ToolStripMenuItem>(), item => item.Checked).Tag);

            foreach (var size in Enum.GetValues<NavigationIconSize>())
            {
                menu.DropDownItems.Cast<ToolStripMenuItem>().Single(i => Equals(i.Tag, size)).PerformClick();
                Assert.Equal(size, Assert.Single(menu.DropDownItems.Cast<ToolStripMenuItem>(), i => i.Checked).Tag);
                Assert.Equal(size, new NavigationPreferenceStore().Read());

                foreach (var tree in trees)
                {
                    Assert.Equal(NavigationSizing.FontPoints(size), tree.Font.SizeInPoints);
                    Assert.True(tree.ItemHeight > NavigationSizing.IconPixels(size, tree.DeviceDpi));

                    if (tree.ImageList is { } list)
                        Assert.Equal(NavigationSizing.IconPixels(size, tree.DeviceDpi), list.ImageSize.Width);

                    Assert.Equal(roots[tree], tree.Nodes.Cast<TreeNode>());
                    Assert.Same(selected[tree], tree.SelectedNode);
                    Assert.Equal(ToolingAppearance.Palette.Background, tree.BackColor);
                }

                foreach (var (control, snapshot) in untouched)
                {
                    Assert.Same(snapshot.Font, control.Font);
                    Assert.Equal(snapshot.Size, control.Size);
                    Assert.Equal(snapshot.BackColor, control.BackColor);
                }
            }

            using var studio = Host(directory);
            Assert.Equal(NavigationIconSize.Large, studio.Browser.IconSize);
            using var reopened = (Form)Activator.CreateInstance(type, nonPublic: true)!;
            reopened.Opacity = 0;
            reopened.ShowInTaskbar = false;
            reopened.Show(); // DockPanelSuite attaches the workspace controls when the shell is shown.
            Application.DoEvents();
            var reopenedTrees = Descendants(reopened).OfType<TreeView>().ToArray();
            Assert.NotEmpty(reopenedTrees);
            Assert.All(reopenedTrees, tree => Assert.Equal(13f, tree.Font.SizeInPoints));
        }
        finally
        {
            Environment.CurrentDirectory = previousDirectory;
        }
    });
}
