using System.Runtime.ExceptionServices;
using Gondwana.Assets;
using Gondwana.Tooling.Animations.Editing;
using Gondwana.Tooling.Studio.Animations.WinForms;
using Gondwana.Tooling.Studio.Assets.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.Tilesheets.WinForms.Editing;
using WeifenLuo.WinFormsUI.Docking;

namespace Gondwana.Tooling.Studio.Tilesheets.WinForms.Tests;

// Run all three public controls through the same embedding contract in the
// existing Windows CI suite. Production editors do not reference one another.
/// <summary>
/// Contains regression tests for nested editor docking.
/// </summary>
[Collection("WinForms interaction")]
public sealed class NestedEditorDockingTests
{
    /// <summary>
    /// Verifies panes stay local and hidden contents are disposed with outer document.
    /// </summary>
    /// <param name="kind">The kind value for this test case.</param>
    [Theory]
    [InlineData("GTS")]
    [InlineData("GAF")]
    [InlineData("GANI")]
    public void PanesStayLocalAndHiddenContentsAreDisposedWithOuterDocument(string kind) => RunSta(() =>
    {
        string directory = Path.Combine(Path.GetTempPath(), "GondwanaDocking-" + Guid.NewGuid());
        Directory.CreateDirectory(directory);

        try
        {
            using var assets = AssetsFile.LoadOrCreate(Path.Combine(directory, "test.gaf"));
            var tilesheet = TilesheetDocument.Create(directory);
            var animation = AnimationDocument.Create(directory);

            UserControl CreateEditor() => kind switch
            {
                "GTS" => new TilesheetEditorControl(tilesheet),
                "GAF" => new AssetEditorControl(assets),
                _ => new AnimationEditorControl(animation)
            };

            string[] expected = kind switch
            {
                "GTS" => ["Image", "Preview", "Definition", "Region", "Frame", "Validation"],
                "GAF" => ["Assets", "Preview", "Validation"],
                _ => ["Tilesheets", "Animations", "State machines", "Preview", "Animation frames", "Animation", "Frame", "Validation"]
            };

            // Construction/disposal must also work without ever attaching a host.
            using (var unhosted = CreateEditor())
                Assert.Equal(expected.Length, InnerDock(unhosted).Contents.Count);

            using var theme = new VS2015DarkTheme();
            using var host = new Form { Size = new Size(1400, 900), Opacity = 0, ShowInTaskbar = false };

            using var outer = new DockPanel
            {
                Dock = DockStyle.Fill,
                Theme = theme,
                DocumentStyle = DocumentStyle.DockingWindow
            };

            host.Controls.Add(outer);
            using var browser = new DockContent { Text = "Working directory" };
            browser.Show(outer, DockState.DockLeft);
            using var sibling = new DockContent { Text = "Another document" };
            using var siblingEditor = CreateEditor();
            sibling.Controls.Add(siblingEditor);
            sibling.Show(outer, DockState.Document);
            host.Show();

            // Explicitly reset each fresh editor for the default-placement/isolation checks.
            // Persistence across instances is covered by DockLayoutTests.
            for (int attempt = 0; attempt < 2; attempt++)
            {
                using var document = new DockContent { Text = kind };
                using var editor = CreateEditor();
                editor.GetType().GetMethod("ResetLayout")!.Invoke(editor, null);
                document.Controls.Add(editor);
                document.Show(outer, DockState.Document);
                Application.DoEvents();
                var inner = InnerDock(editor);
                var panes = inner.Contents.Cast<DockContent>().ToArray();
                Assert.Equal(expected.Order(), panes.Select(pane => pane.Text).Order());
                Assert.NotSame(outer, inner);
                Assert.NotSame(InnerDock(siblingEditor), inner);
                Assert.Equal(3, outer.Contents.Count);

                Assert.All(
                    panes,
                    pane =>
                    {
                        Assert.Same(inner, pane.DockPanel);
                        Assert.DoesNotContain(pane, outer.Contents.Cast<IDockContent>());
                        Assert.False(pane.IsHidden);
                        if (pane == pane.Pane.ActiveContent)
                            Assert.True(pane.Visible);
                        Assert.True(pane.HideOnClose);
                        Assert.False(pane.DockHandler.IsDockStateValid(DockState.Float));
                        Assert.True(pane.AllowEndUserDocking);
                        Assert.True(pane.ClientSize.Width > 0 && pane.ClientSize.Height > 0);
                    });

                Assert.Empty(inner.FloatWindows);
                AssertDefaultPlacement(kind, panes);

                // Exercise pairwise docking below from a common one-content-per-pane baseline.
                if (kind == "GANI")
                {
                    var animations = panes.Single(pane => pane.Text == "Animations");
                    var tilesheets = panes.Single(pane => pane.Text == "Tilesheets");
                    var machines = panes.Single(pane => pane.Text == "State machines");
                    Assert.Same(tilesheets.Pane, animations.Pane);
                    Assert.Same(animations.Pane, machines.Pane);
                    machines.Show(tilesheets.Pane, DockAlignment.Right, .4);
                    animations.Show(tilesheets.Pane, DockAlignment.Bottom, .4);
                }
                else if (kind == "GAF")
                {
                    var preview = panes.Single(pane => pane.Text == "Preview");
                    var validation = panes.Single(pane => pane.Text == "Validation");
                    Assert.Same(preview.Pane, validation.Pane);
                    validation.Show(preview.Pane, DockAlignment.Bottom, .4);
                }

                var children = panes.SelectMany(pane => Descendants(pane)).ToArray();

                var first = panes[0];
                var last = panes[^1];

                if (panes.Length > 1)
                {
                    // Exercise the same fill-drop path as dragging onto each pane,
                    // including GANI sources and GTS inspectors.
                    foreach (var target in panes.Reverse())
                    {
                        var source = panes.First(pane => pane != target);
                        source.DockHandler.DockTo(target.Pane, DockStyle.Fill, -1);
                        Application.DoEvents();
                        Assert.Same(target.Pane, source.Pane);
                        Assert.Equal(2, target.Pane.DisplayingContents.Count);
                        Assert.False(target.IsHidden);
                        Assert.False(source.IsHidden);
                        Assert.Equal(DockPane.AppearanceStyle.Document, target.Pane.Appearance);
                        var strip = Assert.Single(target.Pane.Controls.OfType<DockPaneStripBase>());
                        Assert.True(strip.Visible && strip.Height > 0);
                        Assert.True(strip.Bottom <= source.Top, "Merged panes must expose their tabs above the content.");
                        target.Activate();
                        Assert.Same(target, target.Pane.ActiveContent);
                        Assert.True(target.Visible);
                        source.Activate();
                        Assert.Same(source, source.Pane.ActiveContent);
                        Assert.True(source.Visible);
                        source.Show(target.Pane, DockAlignment.Bottom, .3);
                    }

                    last.Show(first.Pane, first);
                    Assert.Same(first.Pane, last.Pane);
                    last.Show(first.Pane, DockAlignment.Bottom, .3);
                    Assert.NotSame(first.Pane, last.Pane);
                    Assert.All(panes, pane => Assert.Same(inner, pane.DockPanel));
                    Assert.Throws<ArgumentException>(() => last.DockHandler.DockTo(outer, DockStyle.Right));

                    Assert.Throws<ArgumentException>(() => last.DockHandler.DockTo(
                        InnerDock(siblingEditor),
                        DockStyle.Right));
                }

                last.Activate();
                Application.DoEvents();
                Assert.Same(document, outer.ActiveDocument);
                // Follow the caption/tab close button path, which honors HideOnClose.
                var hiddenPane = last.Pane;
                last.Pane.CloseActiveContent();
                Assert.True(last.IsHidden);
                Assert.False(last.IsDisposed);
                Assert.False(editor.IsDisposed);
                Assert.False(document.IsDisposed);

                bool IsPaneVisible(string paneName) => kind switch
                {
                    "GTS" => ((TilesheetEditorControl)editor).IsPaneVisible(paneName),
                    "GAF" => ((AssetEditorControl)editor).IsPaneVisible(paneName),
                    _ => ((AnimationEditorControl)editor).IsPaneVisible(paneName)
                };

                bool ShowPane(string paneName) => kind switch
                {
                    "GTS" => ((TilesheetEditorControl)editor).ShowPane(paneName),
                    "GAF" => ((AssetEditorControl)editor).ShowPane(paneName),
                    _ => ((AnimationEditorControl)editor).ShowPane(paneName)
                };

                void ShowAllPanes()
                {
                    switch (kind)
                    {
                        case "GTS":
                            ((TilesheetEditorControl)editor).ShowAllPanes();
                            break;
                        case "GAF":
                            ((AssetEditorControl)editor).ShowAllPanes();
                            break;
                        default:
                            ((AnimationEditorControl)editor).ShowAllPanes();
                            break;
                    }
                }

                Assert.False(IsPaneVisible(last.Text));
                Assert.True(ShowPane(last.Text));
                Application.DoEvents();
                Assert.False(last.IsHidden);
                Assert.True(IsPaneVisible(last.Text));
                if (panes.Length > 1)
                    Assert.Same(hiddenPane, last.Pane);

                Assert.False(ShowPane("Not a real pane"));

                first.Activate();
                first.Pane.CloseActiveContent();
                Application.DoEvents();
                Assert.True(first.IsHidden);

                ShowAllPanes();
                Application.DoEvents();
                Assert.All(panes, pane => Assert.False(pane.IsHidden));

                document.Close();
                Application.DoEvents();
                Assert.True(editor.IsDisposed);
                Assert.True(inner.IsDisposed);
                Assert.All(panes, pane => Assert.True(pane.IsDisposed));
                Assert.All(children, child => Assert.True(child.IsDisposed));
                Assert.Equal(2, outer.Contents.Count);
                Assert.False(siblingEditor.IsDisposed);
                Assert.Equal(expected.Length, InnerDock(siblingEditor).Contents.Count);
                // Closed controls must have unsubscribed from their model.
                tilesheet.MarkChanged();
                animation.MarkChanged();
                Application.DoEvents();
            }
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    });

    /// <summary>
    /// Verifies asset filters, selection, save, and the fixed status bar.
    /// </summary>
    [Fact]
    public void AssetFiltersSelectionAndSaveWorkWithFixedStatusBar() => RunSta(() =>
    {
        string directory = Path.Combine(Path.GetTempPath(), "GondwanaDocking-" + Guid.NewGuid());
        Directory.CreateDirectory(directory);

        try
        {
            string path = Path.Combine(directory, "test.gaf");

            using (var assets = AssetsFile.LoadOrCreate(path))
            {
                assets.Add(AssetTypes.Misc, "notes", new MemoryStream([1, 2, 3]));
                assets.Add(AssetTypes.Image, "sprite", new MemoryStream([4, 5]));
                using var host = new Form { Size = new Size(1100, 750), Opacity = 0, ShowInTaskbar = false };
                using var editor = new AssetEditorControl(assets);
                using var status = new ApplicationStatusBar(() => editor);
                host.Controls.Add(editor);
                host.Controls.Add(status);
                host.Show();
                Application.DoEvents();
                var grid = Assert.Single(Descendants(editor).OfType<DataGridView>());

                var items = Descendants(editor).OfType<ToolStrip>()
                    .SelectMany(strip => strip.Items.Cast<ToolStripItem>()).ToArray();

                var type = Assert.Single(items.OfType<ToolStripComboBox>(), item => item.AccessibleName == "Asset type");
                var search = Assert.Single(items.OfType<ToolStripTextBox>());
                Assert.Equal(2, grid.Rows.Count);
                var dock = InnerDock(editor);
                Assert.Equal(new[] { "Assets", "Preview", "Validation" }, dock.Contents.Cast<DockContent>().Select(pane => pane.Text).Order(StringComparer.Ordinal).ToArray());
                Assert.Empty(editor.Controls.OfType<StatusStrip>());
                Assert.Equal(DockStyle.Bottom, status.Dock);
                Assert.False(status.SizingGrip);
                Assert.Equal(host.ClientSize.Height, status.Bottom);
                Assert.Equal(status.Top, editor.Bottom);
                Assert.False(editor.ShowPane("Status"));
                Assert.False(editor.IsPaneVisible("Status"));
                type.SelectedItem = AssetTypes.Misc;
                Assert.Single(grid.Rows.Cast<DataGridViewRow>());
                Assert.Equal("notes", grid.Rows[0].Cells["Name"].Value);
                type.SelectedIndex = 0;
                search.Text = "sprite";
                Assert.Single(grid.Rows.Cast<DataGridViewRow>());
                grid.Rows[0].Selected = true;
                Assert.True(items.Single(item => item.Text == "Replace").Enabled);
                search.Text = "missing";
                Assert.Empty(grid.Rows.Cast<DataGridViewRow>());
                Assert.False(items.Single(item => item.Text == "Replace").Enabled);
                search.Text = "";
                int changed = 0;
                editor.WorkspaceChanged = () => changed++;
                items.Single(item => item.Text == "Save").PerformClick();
                Assert.Equal(1, changed);
                status.RefreshStatus();
                Assert.Contains("Saved:", status.Items[0].Text);
                Assert.Contains("2 asset(s)", status.Items[1].Text);
            }

            using var reopened = AssetsFile.LoadOrCreate(path);
            using var reopenedEditor = new AssetEditorControl(reopened);
            Assert.Equal(2, Assert.Single(Descendants(reopenedEditor).OfType<DataGridView>()).Rows.Count);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    });

    [Fact]
    public void AssetGridSortsNaturallyAndPreviewsSelectedImage() => RunSta(() =>
    {
        string directory = Path.Combine(Path.GetTempPath(), "GondwanaDocking-" + Guid.NewGuid());
        Directory.CreateDirectory(directory);

        try
        {
            using var assets = AssetsFile.LoadOrCreate(Path.Combine(directory, "sort.gaf"));
            using var small = new MemoryStream([1, 2]);
            using var large = new MemoryStream(new byte[1024]);
            using var bitmap = new Bitmap(8, 6);
            using var image = new MemoryStream();
            bitmap.SetPixel(0, 0, Color.LimeGreen);
            bitmap.Save(image, System.Drawing.Imaging.ImageFormat.Png);
            image.Position = 0;
            assets.Add(AssetTypes.Misc, "tile-2.txt", small);
            assets.Add(AssetTypes.Misc, "tile-10.txt", large);
            assets.Add(AssetTypes.Image, "tile-3.png", image);
            using var host = new Form { Size = new Size(1400, 900), Opacity = 0, ShowInTaskbar = false };
            using var editor = new AssetEditorControl(assets);
            editor.ResetLayout();
            host.Controls.Add(editor);
            host.Show();
            Application.DoEvents();
            var grid = Assert.Single(Descendants(editor).OfType<DataGridView>());
            Assert.False(grid.RowHeadersVisible);
            Assert.Equal(new[] { "Icon", "Type", "Size", "Name" }, grid.Columns.Cast<DataGridViewColumn>().Select(column => column.Name));

            string[] Names() => grid.Rows.Cast<DataGridViewRow>()
                .Select(row => Assert.IsType<string>(row.Cells["Name"].Value)).ToArray();

            void ClickHeader(string name)
            {
                var method = typeof(DataGridView).GetMethod(
                    "OnColumnHeaderMouseClick",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
                method.Invoke(grid, [new DataGridViewCellMouseEventArgs(
                    Assert.IsAssignableFrom<DataGridViewColumn>(grid.Columns[name]).Index, -1, 0, 0, new MouseEventArgs(MouseButtons.Left, 1, 0, 0, 0))]);
            }

            Assert.Equal(new[] { "tile-2.txt", "tile-3.png", "tile-10.txt" }, Names());
            grid.CurrentCell = grid.Rows[1].Cells["Name"];
            ClickHeader("Name");
            Assert.Equal(new[] { "tile-10.txt", "tile-3.png", "tile-2.txt" }, Names());
            Assert.Equal("tile-3.png", grid.CurrentRow!.Cells["Name"].Value);
            ClickHeader("Size");
            Assert.Equal(new[] { "tile-2.txt", "tile-3.png", "tile-10.txt" }, Names());
            ClickHeader("Size");
            Assert.Equal(new[] { "tile-10.txt", "tile-3.png", "tile-2.txt" }, Names());
            ClickHeader("Type");
            Assert.Equal("tile-3.png", Names()[0]);
            Assert.Equal("tile-3.png", grid.CurrentRow!.Cells["Name"].Value);

            var previewPane = InnerDock(editor).Contents.OfType<DockContent>().Single(pane => pane.Text == "Preview");
            Assert.True(SpinWait.SpinUntil(() =>
            {
                Application.DoEvents();
                return Descendants(previewPane).OfType<PictureBox>().Any(preview => preview.Image is not null);
            }, TimeSpan.FromSeconds(3)));
            var preview = Assert.Single(Descendants(previewPane).OfType<PictureBox>());
            Assert.Equal(new Size(8, 6), preview.Image!.Size);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    });

    private static void AssertDefaultPlacement(string kind, DockContent[] panes)
    {
        Point At(string name) => panes.Single(pane => pane.Text == name).PointToScreen(Point.Empty);

        if (kind == "GTS")
        {
            Assert.True(At("Image").Y < At("Preview").Y);
            Assert.True(At("Preview").Y < At("Validation").Y);
            Assert.True(At("Definition").X > At("Image").X);
            Assert.True(At("Definition").Y < At("Region").Y);
            Assert.True(At("Region").Y < At("Frame").Y);
            Assert.True(At("Validation").Y > At("Image").Y);
        }
        else if (kind == "GANI")
        {
            Assert.True(At("Tilesheets").X < At("Preview").X);
            Assert.True(At("Preview").Y < At("Animation frames").Y);
            Assert.True(At("Animation frames").X < At("Animation").X);
            Assert.True(At("Animation").Y < At("Validation").Y);
        }
        else
            Assert.True(At("Assets").X < At("Preview").X);
    }

    private static DockPanel InnerDock(Control editor) => Assert.Single(Descendants(editor).OfType<DockPanel>());

    private static IEnumerable<Control> Descendants(Control parent)
    {
        foreach (Control child in parent.Controls)
        {
            yield return child;

            foreach (var descendant in Descendants(child))
                yield return descendant;
        }
    }

    private static void RunSta(Action test)
    {
        Exception? error = null;

        var thread = new Thread(() =>
            {
                try
                {
                    Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException, threadScope: true);
                    test();
                }
                catch (Exception ex)
                {
                    error = ex;
                }
            })
        { IsBackground = true };

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(60)), "Nested docking test timed out.");

        if (error is not null)
            ExceptionDispatchInfo.Capture(error).Throw();
    }
}
