using System.ComponentModel;
using System.Reflection;
using System.Runtime.ExceptionServices;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Drawing.Sprites;
using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Drawing.Tilesheets;
using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Physics.Collisions;
using Gondwana.Scenes;
using Gondwana.Tooling.Sprites.Editing;
using Gondwana.Tooling.Studio.Shared.WinForms;
using WeifenLuo.WinFormsUI.Docking;

namespace Gondwana.Tooling.Studio.Sprites.WinForms.Tests;

/// <summary>
/// Contains regression tests for interaction.
/// </summary>
public sealed partial class InteractionTests
{
    [Fact]
    public void CollisionInsetsExpandInlineAndFollowFrameLockWithoutLosingOverrides() => Sta(directory =>
    {
        string gts = Path.Combine(directory, "actors.gts");
        string gani = Path.Combine(directory, "actors.gani");
        var initial = new CollisionAdjust(1, 2, 3, 4);
        var animated = new CollisionAdjust(5, 6, 7, 8);

        using (var bitmap = new Bitmap(32, 16))
            bitmap.Save(Path.Combine(directory, "actors.png"));

        TilesheetDefinitionSerializer.Instance.Save(gts, new TilesheetDefinition
        {
            Name = "actors",
            Image = new() { FilePath = "actors.png" },
            Regions =
            [
                new()
                {
                    Name = "body",
                    Area = new Rectangle(0, 0, 32, 16),
                    TileSize = new Size(16, 16),
                    CollisionAdjust = initial,
                    Frames = [new() { XTile = 1, YTile = 0, CollisionAdjust = animated }]
                }
            ]
        });
        AnimationDefinitionSerializer.Instance.Save(gani, new AnimationDefinition
        {
            Key = "walk",
            ThrottleTime = .2,
            Frames = [new() { Tilesheet = "actors", RegionName = "body", XTile = 1 }]
        });

        using var document = SpriteDocument.Create(directory);
        var entry = document.Definition;
        using var editor = new SpriteEditorControl(document);
        using var host = ShowSpriteDropHost(editor);
        editor.AddTilesheetSources([gts]);
        editor.AddAnimationSources([gani]);
        document.AssignFrame(entry, new SpriteFrameDefinition { Tilesheet = "actors", RegionName = "body" });
        document.AssignAnimation(entry, "walk");
        document.Edit(entry, "Start animation", () => entry.StartAnimation = true);
        Application.DoEvents();
        Assert.True(editor.ShowPane("Properties"));
        Application.DoEvents();

        var grid = Descendants(editor).OfType<PropertyGrid>().Single();
        var properties = Assert.IsType<SpriteProperties>(grid.SelectedObject);
        document.History.ResetSaved();
        var property = InsetProperty();
        var context = new PropertyContext(properties, property);
        var converter = property.Converter;

        Assert.Equal(initial, properties.AdjustCollisionArea);
        Assert.Null(entry.AdjustCollisionArea);
        Assert.False(property.ShouldSerializeValue(properties));
        Assert.Equal("Inherit frame (1, 4, 2, 3)", converter.ConvertTo(context, null, property.GetValue(properties), typeof(string)));
        Assert.Null(property.GetEditor(typeof(System.Drawing.Design.UITypeEditor)));
        AssertEdges(property, readOnly: false);
        Assert.False(document.IsDirty);

        var edited = new CollisionAdjust(-2, 2, 3, 4);
        // Exercise the actual inline PropertyGrid editor and its parent-value reconstruction.
        var row = InsetRow();
        row.Expanded = true;
        var top = row.GridItems.Cast<GridItem>().Single(child => child.PropertyDescriptor?.Name == "Top");
        grid.SelectedGridItem = top;
        grid.Focus();
        Application.DoEvents();
        var input = Descendants(grid).OfType<TextBox>().Single(box => box.Visible);
        Assert.False(input.ReadOnly);
        input.Focus();
        input.Text = "-2";
        Assert.True((bool)input.GetType().GetMethod("ProcessDialogKey", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(input, [Keys.Enter])!);
        Application.DoEvents();
        Assert.Equal(edited, entry.AdjustCollisionArea);
        Assert.True(document.History.CanUndo);
        Assert.True(InsetProperty().CanResetValue(properties));
        document.History.Undo();
        Application.DoEvents();
        Assert.Null(entry.AdjustCollisionArea);
        Assert.Equal(initial, properties.AdjustCollisionArea);
        Assert.False(document.IsDirty);
        document.History.Redo();
        Application.DoEvents();
        Assert.Equal(edited, properties.AdjustCollisionArea);

        properties.AdjustCollisionAreaByFrame = true;
        Application.DoEvents();
        Assert.Equal(edited, entry.AdjustCollisionArea);
        Assert.Equal(animated, properties.AdjustCollisionArea);
        property = InsetProperty();
        Assert.True(property.IsReadOnly);
        Assert.False(property.CanResetValue(properties));
        AssertEdges(property, readOnly: true);
        properties.AdjustCollisionArea = CollisionAdjust.None;
        Assert.Equal(edited, entry.AdjustCollisionArea);

        document.History.Undo();
        Application.DoEvents();
        Assert.False(InsetProperty().IsReadOnly);
        Assert.Equal(edited, properties.AdjustCollisionArea);
        document.History.Redo();
        Application.DoEvents();
        Assert.True(InsetProperty().IsReadOnly);
        properties.AdjustCollisionAreaByFrame = false;
        Application.DoEvents();
        Assert.Equal(edited, properties.AdjustCollisionArea);

        property = InsetProperty();
        property.ResetValue(properties);
        Application.DoEvents();
        Assert.Null(entry.AdjustCollisionArea);
        Assert.Equal(initial, properties.AdjustCollisionArea);
        document.History.Undo();
        Application.DoEvents();
        Assert.Equal(edited, entry.AdjustCollisionArea);

        context = new PropertyContext(properties, InsetProperty());
        Assert.Null(context.PropertyDescriptor.Converter.ConvertFrom(context, null, "Inherit frame"));

        PropertyDescriptor InsetProperty() => TypeDescriptor.GetProperties(properties)[nameof(SpriteProperties.AdjustCollisionArea)]!;

        GridItem InsetRow()
        {
            var root = grid.SelectedGridItem!;

            while (root.Parent is not null)
                root = root.Parent;

            return root.GridItems.Cast<GridItem>().Single(item => item.Label == "Collision")
                .GridItems.Cast<GridItem>().Single(item => item.PropertyDescriptor?.Name == nameof(SpriteProperties.AdjustCollisionArea));
        }

        void AssertEdges(PropertyDescriptor descriptor, bool readOnly)
        {
            var edgeContext = new PropertyContext(properties, descriptor);
            var value = descriptor.GetValue(properties);
            Assert.NotNull(value);
            var children = descriptor.Converter.GetProperties(edgeContext, value, null)!;
            Assert.Equal(new[] { "Top", "Right", "Bottom", "Left" },
                children.Cast<PropertyDescriptor>().Select(child => child.Name));
            Assert.All(children.Cast<PropertyDescriptor>(), child =>
            {
                Assert.Equal(readOnly, child.IsReadOnly);
                Assert.Contains("pixels", child.Description);
                Assert.Contains("negative expands", child.Description);
            });

            var row = InsetRow();
            Assert.True(row.Expandable);
            Assert.Equal(readOnly, row.PropertyDescriptor!.IsReadOnly);
            row.Expanded = true;
            Assert.Equal(new[] { "Top", "Right", "Bottom", "Left" },
                row.GridItems.Cast<GridItem>().Select(child => child.PropertyDescriptor!.Name));
            Assert.All(row.GridItems.Cast<GridItem>(), child => Assert.Equal(readOnly, child.PropertyDescriptor!.IsReadOnly));
        }
    });

    /// <summary>
    /// Verifies source trees assign selected entry and preview responds to properties.
    /// </summary>
    [Fact]
    public void SourceTreesAssignSelectedEntryAndPreviewRespondsToProperties() => Sta(directory =>
    {
        var imagePath = Path.Combine(directory, "actors.png");

        using (var bitmap = new Bitmap(32, 16))
        {
            using var graphics = Graphics.FromImage(bitmap);
            graphics.Clear(Color.Red);
            bitmap.Save(imagePath);
        }

        var gts = Path.Combine(directory, "actors.gts");

        TilesheetDefinitionSerializer.Instance.Save(
            gts,
            new TilesheetDefinition
            {
                Name = "actors",
                Image = new() { FilePath = "actors.png" },
                Regions =
                [
                    new()
                    {
                        Name = "default", Area = new Rectangle(
                            0,
                            0,
                            32,
                            16),
                        TileSize = new Size(16, 16)
                    }
                ]
            });

        var document = SpriteDocument.Create(directory);
        var entry = document.Definition;
        using var host = new Form { ShowInTaskbar = false, Opacity = 0, Size = new Size(1200, 800) };
        using var editor = new SpriteEditorControl(document);
        host.Controls.Add(editor);
        host.Show();
        Application.DoEvents();
        editor.AddTilesheetSources([gts]);
        entry.Visible = true;
        Assert.True(editor.ShowPane("Tilesheets"));
        Application.DoEvents();
        var browser = Descendants(editor).OfType<TilesheetSourceBrowser>().Single();
        var root = Assert.Single(browser.SourceTree.Nodes.Cast<TreeNode>());
        Assert.Equal("tilesheet", root.ImageKey);
        var region = Assert.Single(root.Nodes.Cast<TreeNode>());
        Assert.Empty(region.Nodes.Cast<TreeNode>());
        browser.SourceTree.SelectedNode = region;
        Assert.True(browser.Frames.VirtualMode);
        Assert.Equal(2, browser.Frames.VirtualListSize);
        Assert.Single(browser.Controls.OfType<Splitter>());

        var toolbar = Descendants(editor).OfType<ToolStrip>().Single(bar => bar.Name == "GsprGtsSourcesToolbar");
        Assert.Equal(
            ["Add GTS…", "Add from GAF…", "Remove"],
            toolbar.Items.OfType<ToolStripButton>().Select(button => Assert.IsType<string>(button.Text)).ToArray());

        Assert.True(browser.SelectFrame(1, 0));
        Assert.Null(entry.Frame);
        var payload = SpriteEditorControl.CreateSourceFrameDrag(browser.Frames.Items[1]);
        Assert.NotNull(payload);
        Assert.Equal(("actors", "default", 1, 0), (payload.Address.Member, payload.RegionName, payload.X, payload.Y));
        Assert.Equal(gts, payload.Address.Location.Path);

        typeof(ListView).GetMethod("OnItemActivate", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(browser.Frames, [EventArgs.Empty]);
        Assert.Equal(1, entry.Frame!.XTile);
        Assert.Equal("actors", entry.Frame.Tilesheet);
        var assigned = entry.Frame;
        document.History.Undo();
        Application.DoEvents();
        Assert.Null(entry.Frame);
        document.History.Redo();
        Application.DoEvents();
        Assert.Same(assigned, entry.Frame);
        var grid = Descendants(editor).OfType<PropertyGrid>().Single();
        var properties = Assert.IsType<SpriteProperties>(grid.SelectedObject);
        properties.NudgeX = 9;
        properties.AdjustCollisionArea = new Gondwana.Physics.Collisions.CollisionAdjust { Left = 2 };
        Assert.Equal(9, entry.NudgeX);
        Assert.Equal(2, entry.AdjustCollisionArea?.Left);
        document.History.Undo();
        document.History.Undo();
        Application.DoEvents();
        Assert.Equal(0, entry.NudgeX);
        Assert.Null(entry.AdjustCollisionArea);
        document.History.Redo();
        document.History.Redo();
        Application.DoEvents();
        Assert.Equal(9, entry.NudgeX);
        Assert.Equal(2, entry.AdjustCollisionArea?.Left);
        var preview = Descendants(editor).OfType<SpritePreviewControl>().Single();
        var canvas = preview.Controls.OfType<UserControl>().Single();
        using var before = new Bitmap(canvas.Width, canvas.Height);
        canvas.DrawToBitmap(before, canvas.ClientRectangle);
        entry.Visible = false;
        editor.ReloadSources();
        using var after = new Bitmap(canvas.Width, canvas.Height);
        canvas.DrawToBitmap(after, canvas.ClientRectangle);

        Point? FirstRedPixel(Bitmap bitmap)
        {
            for (int y = 0; y < bitmap.Height; y++)
                for (int x = 0; x < bitmap.Width; x++)
                {
                    var pixel = bitmap.GetPixel(x, y);

                    if (pixel.R > 200 && pixel.G < 30 && pixel.B < 30)
                        return new Point(x, y);
                }

            return null;
        }

        Assert.NotNull(FirstRedPixel(before));
        Assert.Null(FirstRedPixel(after));
        entry.Visible = true;
        entry.NudgeX = 24;
        editor.ReloadSources();
        using var moved = new Bitmap(canvas.Width, canvas.Height);
        canvas.DrawToBitmap(moved, canvas.ClientRectangle);
        Assert.NotNull(FirstRedPixel(moved));
        Assert.NotEqual(FirstRedPixel(before), FirstRedPixel(moved));
        var zoom = Descendants(preview).OfType<ToolStrip>().SelectMany(bar => bar.Items.OfType<ToolStripComboBox>()).Single();
        zoom.SelectedIndex = 0;
        Assert.Equal(.25f, preview.Zoom);
        Descendants(preview).OfType<ToolStrip>().SelectMany(bar => bar.Items.OfType<ToolStripButton>()).Single(button => button.Text == "Zoom in").PerformClick();
        Assert.Equal(.3125f, preview.Zoom);
        Descendants(preview).OfType<ToolStrip>().SelectMany(bar => bar.Items.OfType<ToolStripButton>()).Single(button => button.Text == "Zoom out").PerformClick();
        Assert.Equal(.25f, preview.Zoom);
        zoom.SelectedIndex = 5;
        Assert.True(preview.Zoom > 0);
        Assert.Empty(editor.UpdateValidation());
    });

    /// <summary>Sprite preview canvas zoom, buttons, and Fit synchronize with the selector.</summary>
    [Fact]
    public void SpriteZoomSelector_TracksPreviewAndFit() => Sta(_ =>
    {
        using var host = new Form { ShowInTaskbar = false, Opacity = 0, Size = new Size(700, 500) };
        using var preview = new SpritePreviewControl();
        host.Controls.Add(preview);
        host.Show();
        Application.DoEvents();

        var zoom = Descendants(preview).OfType<ToolStrip>().SelectMany(bar => bar.Items.OfType<ToolStripComboBox>()).Single();
        var canvas = preview.Controls.OfType<UserControl>().Single();
        var setZoom = canvas.GetType().GetMethod("SetZoom", BindingFlags.Instance | BindingFlags.Public)!;

        Assert.Equal("100%", zoom.Text);
        setZoom.Invoke(canvas, [1.25f]); // Ctrl+wheel and toolbar use this same path.
        Assert.Equal("125%", zoom.Text);
        Assert.Equal(1.25f, preview.Zoom, 3);
        Descendants(preview).OfType<ToolStrip>().SelectMany(bar => bar.Items.OfType<ToolStripButton>()).Single(button => button.Text == "Zoom out").PerformClick();
        Assert.Equal("100%", zoom.Text);
        zoom.SelectedItem = "Fit";
        Assert.Equal("Fit", zoom.Text);
        setZoom.Invoke(canvas, [.8f]);
        Assert.Equal("80%", zoom.Text);
        zoom.SelectedItem = "200%";
        Assert.Equal(2f, preview.Zoom);
        Assert.Equal("200%", zoom.Text);
        Assert.Equal(6, zoom.Items.Count);
    });

    /// <summary>
    /// Verifies GANI sources and sprite assignments match animation keys without regard to case.
    /// </summary>
    [Fact]
    public void AnimationSourcesResolveCaseInsensitiveKeys() => Sta(directory =>
    {
        var gani = Path.Combine(directory, "idle.gani");

        AnimationDefinitionSerializer.Instance.SaveAll(
            gani,
            [new AnimationDefinition { Key = "idle" }, new AnimationDefinition { Key = "(none)" }]);

        var document = SpriteDocument.Create(directory);
        var entry = document.Definition;
        entry.AnimationKey = "IDLE";
        using var host = new Form { ShowInTaskbar = false, Opacity = 0, Size = new Size(1200, 800) };
        using var editor = new SpriteEditorControl(document);
        host.Controls.Add(editor);
        host.Show();
        Application.DoEvents();
        editor.AddAnimationSources([gani]);
        editor.ReloadSources();

        var properties = Assert.IsType<SpriteProperties>(Descendants(editor).OfType<PropertyGrid>().Single().SelectedObject);
        var context = AnimationContext(properties);
        var converter = context.PropertyDescriptor.Converter;
        Assert.True(converter.GetStandardValuesSupported(context));
        Assert.True(converter.GetStandardValuesExclusive(context));
        Assert.Equal(new string?[] { null, "(none)", "idle" }, converter.GetStandardValues(context)!.Cast<string?>());
        Assert.Equal("IDLE", properties.AnimationKey);
        Assert.Equal("(none)", converter.ConvertTo(context, null, null, typeof(string)));
        Assert.Equal("\"(none)\"", converter.ConvertTo(context, null, "(none)", typeof(string)));
        context.PropertyDescriptor.SetValue(properties, converter.ConvertFrom(context, null, "\"(none)\""));
        Assert.Equal("(none)", entry.AnimationKey);
        entry.StartAnimation = true;
        properties.AnimationKey = null;
        Assert.Null(entry.AnimationKey);
        Assert.False(entry.StartAnimation);
        document.History.Undo();
        Assert.Equal("(none)", entry.AnimationKey);
        Assert.True(entry.StartAnimation);
        document.AssignAnimation(entry, "missing");
        Assert.Contains("missing", converter.GetStandardValues(context)!.Cast<string?>());
        editor.ReloadSources();
        Assert.Contains("GANI animation 'missing' has no loaded authoring source",
            Descendants(editor).OfType<ValidationTextBox>().Single().Text);

    });

    /// <summary>
    /// Verifies collection editing save as and preview do not pollute runtime.
    /// </summary>
    [Fact]
    public void CollectionEditingSaveAsAndPreviewDoNotPolluteRuntime() => Sta(directory =>
    {
        var sprites = SpriteManager.Instance.AllSprites.ToArray();
        var scenes = SceneManager.Instance.GetAll().ToArray();
        var sheets = TilesheetRegistry.Instance.GetAll().ToArray();
        var document = SpriteDocument.Create(directory);
        using var host = new Form { ShowInTaskbar = false, Opacity = 0, Width = 1200, Height = 800 };
        using var editor = new SpriteEditorControl(document);
        host.Controls.Add(editor);
        host.Show();
        Application.DoEvents();
        var first = document.Definition;
        var second = document.DuplicateDefinition();
        Assert.NotEqual(first.Key, second.Key);
        editor.SelectDefinition(second);
        Assert.Same(second, editor.SelectedTemplate);
        Assert.True(document.IsDirty);
        Assert.Empty(editor.UpdateValidation());
        second.StartAnimation = true;
        var path = Path.Combine(directory, "actors.gspr");
        Assert.Throws<InvalidDataException>(() => document.Save(path));
        second.StartAnimation = false;
        document.Save(path);
        Assert.False(document.IsDirty);
        var moved = Path.Combine(directory, "moved", "actors.gspr");
        document.Save(moved);
        using var reopened = SpriteDocument.Open(moved);
        Assert.Equal(new[] { first.Key, second.Key }, reopened.Definitions.Select(template => template.Key));
        Assert.True(document.RemoveDefinition(second));
        Assert.Single(document.Definitions);
        Assert.Equal(sprites, SpriteManager.Instance.AllSprites);
        Assert.Equal(scenes, SceneManager.Instance.GetAll());
        Assert.Equal(sheets, TilesheetRegistry.Instance.GetAll());
    });

    /// <summary>
    /// Verifies dock persistence recovery isolation and disposal.
    /// </summary>
    [Fact]
    public void DockPersistenceRecoveryIsolationAndDisposal() => Sta(directory =>
    {
        (Form Host, SpriteEditorControl Editor, DockPanel Dock) Open()
        {
            var host = new Form { Opacity = 0, ShowInTaskbar = false, Size = new Size(1200, 800) };
            var editor = new SpriteEditorControl(SpriteDocument.Create(directory));
            host.Controls.Add(editor);
            host.Show();
            Application.DoEvents();
            return (host, editor, Descendants(editor).OfType<DockPanel>().Single());
        }

        AppContext.SetData("Gondwana.Tooling.ApplicationId", "standalone-gspr");
        var first = Open();
        var panes = first.Dock.Contents.OfType<DockContent>().ToArray();
        Assert.Equal(5, panes.Length);

        Assert.All(
            panes,
            pane =>
            {
                Assert.Same(first.Dock, pane.DockPanel);
                Assert.Equal(DockAreas.Document, pane.DockAreas);
            });

        panes[1].Show(panes[0].Pane, DockAlignment.Right, .62);
        panes.Single(pane => pane.Text == "Validation").Hide();
        first.Host.Dispose();
        Assert.All(panes, pane => Assert.True(pane.IsDisposed));
        var second = Open();
        Assert.False(second.Editor.IsPaneVisible("Validation"));
        Assert.True(second.Editor.ShowPane("Validation"));
        second.Editor.ShowAllPanes();
        second.Dock.Contents.OfType<DockContent>().Single(pane => pane.Text == "Validation").Hide();
        second.Host.Dispose();
        AppContext.SetData("Gondwana.Tooling.ApplicationId", "studio");
        var studio = Open();
        Assert.True(studio.Editor.IsPaneVisible("Validation"));
        studio.Host.Dispose();
        AppContext.SetData("Gondwana.Tooling.ApplicationId", "standalone-gspr");
        var third = Open();
        Assert.False(third.Editor.IsPaneVisible("Validation"));
        third.Editor.ResetLayout();
        third.Host.Dispose();
        var fourth = Open();
        Assert.True(fourth.Editor.IsPaneVisible("Validation"));
        fourth.Host.Dispose();
    });

    [Fact]
    public void SourceReplayReplacesThumbnailsInsteadOfAccumulatingThem() => Sta(directory =>
    {
        using (var bitmap = new Bitmap(32, 16))
            bitmap.Save(Path.Combine(directory, "tiles.png"));

        var path = Path.Combine(directory, "tiles.gts");

        TilesheetDefinitionSerializer.Instance.Save(
            path,
            new TilesheetDefinition
            {
                Name = "tiles",
                Image = new() { FilePath = "tiles.png" },
                Regions =
                [
                    new()
                    {
                        Name = "frames", Area = new Rectangle(
                            0,
                            0,
                            32,
                            16),
                        TileSize = new Size(16, 16)
                    }
                ]
            });

        using var document = SpriteDocument.Create(directory);
        using var host = new Form { Opacity = 0, ShowInTaskbar = false, Size = new Size(1200, 800) };
        using var editor = new SpriteEditorControl(document);
        host.Controls.Add(editor);
        host.Show();
        Application.DoEvents();
        editor.AddTilesheetSources([path]);
        Application.DoEvents();
        Assert.True(editor.ShowPane("Tilesheets"));
        Application.DoEvents();
        var browser = Descendants(editor).OfType<TilesheetSourceBrowser>().Single();
        var tree = browser.SourceTree;
        var frames = browser.Frames;

        void AssertLoadedFrames()
        {
            var root = Assert.Single(tree.Nodes.Cast<TreeNode>());
            var region = Assert.Single(root.Nodes.Cast<TreeNode>());
            Assert.Empty(region.Nodes.Cast<TreeNode>());
            tree.SelectedNode = region;
            Assert.Equal(2, frames.VirtualListSize);
            Assert.Equal(new[] { 0, 1 }, Enumerable.Range(0, 2).Select(index => frames.Items[index].ImageIndex).Order());
            Assert.Equal(2, frames.LargeImageList!.Images.Count);
        }

        AssertLoadedFrames();

        for (int replay = 0; replay < 4; replay++)
        {
            document.History.Undo();
            Application.DoEvents();
            Assert.Empty(tree.Nodes);
            Assert.Equal(0, frames.VirtualListSize);
            Assert.Empty(frames.LargeImageList!.Images);
            document.History.Redo();
            Application.DoEvents();
            AssertLoadedFrames();
        }

        var toolbar = Descendants(editor).OfType<ToolStrip>().Single(bar => bar.Name == "GsprGtsSourcesToolbar");
        toolbar.Items.OfType<ToolStripButton>().Single(button => button.Text == "Remove").PerformClick();
        Application.DoEvents();
        Assert.Empty(document.Definition.TilesheetSources);
        Assert.Empty(tree.Nodes);
        Assert.Equal(0, frames.VirtualListSize);
        document.History.Undo();
        Application.DoEvents();
        AssertLoadedFrames();

        editor.SelectDefinition(document.AddDefinition());
        Application.DoEvents();
        Assert.Empty(tree.Nodes);
        Assert.Equal(0, frames.VirtualListSize);
        Assert.Null(browser.SelectedFrameTag);
    });

    /// <summary>Definition editing uses the shared modal rename button beside the selector.</summary>
    [Fact]
    public void DefinitionToolbarUsesModalRenameAfterSelector() => Sta(directory =>
    {
        using var document = SpriteDocument.Create(directory);
        document.History.ResetSaved();
        using var editor = new SpriteEditorControl(document);
        using var host = new Form
        {
            Size = new Size(1200, 800),
            Opacity = 0,
            ShowInTaskbar = false
        };

        host.Controls.Add(editor);
        host.Show();
        Application.DoEvents();

        var bar = Assert.Single(
            editor.Controls.OfType<ToolStrip>(),
            strip => strip.GetType().Name.StartsWith("DefinitionSelectionBar", StringComparison.Ordinal));

        Assert.Equal("Definition", bar.Items[0].Text);
        var selector = Assert.IsType<ToolStripComboBox>(bar.Items[1]);
        Assert.Equal(document.Definition.Key, selector.SelectedItem);
        Assert.Equal("RenameDefinition", bar.Items[2].Name);
        Assert.Empty(bar.Items.OfType<ToolStripTextBox>());
        Assert.Equal(
            ["RenameDefinition", "AddDefinition", "ImportDefinition", "DuplicateDefinition", "RemoveDefinition"],
            bar.Items.OfType<ToolStripButton>().Select(button => Assert.IsType<string>(button.Name)).ToArray());
        Assert.False(document.IsDirty);
    });

    private static IEnumerable<Control> Descendants(Control control)
    {
        foreach (Control child in control.Controls)
        {
            yield return child;

            foreach (var nested in Descendants(child))
                yield return nested;
        }
    }

    private static void Sta(Action<string> action)
    {
        Exception? error = null;
        var directory = Path.Combine(Path.GetTempPath(), "GsprTests-" + Guid.NewGuid());
        Directory.CreateDirectory(directory);

        var thread = new Thread(() =>
        {
            try
            {
                action(directory);
            }
            catch (Exception ex)
            {
                error = ex;
            }
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        Directory.Delete(directory, true);

        if (error is not null)
            ExceptionDispatchInfo.Capture(error).Throw();
    }
}
