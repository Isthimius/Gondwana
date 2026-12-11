using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Text;
using Gondwana.Tooling.Studio.Shared.WinForms.Dpi;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;
using WeifenLuo.WinFormsUI.Docking;

namespace Gondwana.Tooling.Studio.WinForms.Tests;

public sealed class ThemeTests
{
    [Fact]
    public void BuiltInsHaveStableNamesAndLegiblePalettes()
    {
        Assert.Equal(
            new[] { "Dark", "Dark Blue", "Light" },
            Enum.GetValues<ToolingTheme>().Select(ToolingPalette.Name));

        foreach (var theme in Enum.GetValues<ToolingTheme>())
        {
            var p = ToolingPalette.For(theme);
            Assert.True(Contrast(p.Foreground, p.Background) >= 7);
            Assert.True(Contrast(p.Foreground, p.Surface) >= 7);
            Assert.True(Contrast(p.SelectionForeground, p.Selection) >= 4.5);
            Assert.True(Contrast(p.DisabledForeground, p.Surface) >= 3);
        }

        Assert.True(ToolingPalette.For(ToolingTheme.DarkBlue).Surface.GetBrightness() < .25);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("{")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("{\"Theme\":\"unknown\"}")]
    [InlineData("{\"Theme\":999}")]
    [InlineData("{\"Theme\":\"999\"}")]
    public void MissingInvalidAndCorruptPreferencesFallBackToDark(string? json)
    {
        var store = new ThemePreferenceStore();

        if (json is not null)
            File.WriteAllText(store.FilePath, json);

        Assert.Equal(ToolingTheme.Dark, store.Read());
    }

    [Theory]
    [InlineData(ToolingTheme.Dark)]
    [InlineData(ToolingTheme.DarkBlue)]
    [InlineData(ToolingTheme.Light)]
    public void PreferenceIsSharedAcrossApplicationIds(ToolingTheme theme)
    {
        var studio = new ThemePreferenceStore();
        Assert.True(studio.Write(theme));

        foreach (var name in new[] { "Assets", "Tilesheets", "Animations", "Audio", "Scenes", "Sprites", "Studio" })
        {
            AppContext.SetData("Gondwana.Tooling.ApplicationId", name);
            var standalone = new ThemePreferenceStore();
            Assert.Equal(studio.FilePath, standalone.FilePath);
            Assert.Equal(theme, standalone.Read());
        }

        Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(studio.FilePath)!, "*.tmp"));
    }

    [Fact]
    public void UnwritableStoreReportsFailureWithoutThrowing()
    {
        var root = (string)AppContext.GetData("Gondwana.Tooling.SettingsRoot")!;
        var file = Path.Combine(root, "not-a-directory");
        File.WriteAllText(file, "blocked");
        var messages = new List<string>();
        Assert.False(new ThemePreferenceStore(file, messages.Add).Write(ToolingTheme.Light));
        Assert.NotEmpty(messages);
    }

    [Fact]
    public void MenuSelectionIsExclusiveAndDoesNotChangeLiveDockOrEditor() => Sta(() =>
    {
        using var owner = new Form();
        using var dockTheme = ToolingAppearance.CreateDockTheme();
        using var dock = new DockPanel { Theme = dockTheme, DocumentStyle = DocumentStyle.DockingWindow };
        owner.Controls.Add(dock);
        using var document = new DockContent { Text = "Unsaved *" };
        using var editor = new TextBox { Text = "unsaved content" };
        document.Controls.Add(editor);
        document.Show(dock, DockState.Document);
        var notices = new List<string>();
        using var menu = ToolingAppearance.CreateThemeMenu(owner, notify: notices.Add);

        foreach (ToolStripMenuItem item in menu.DropDownItems)
        {
            item.PerformClick();
            Assert.Single(menu.DropDownItems.Cast<ToolStripMenuItem>(), x => x.Checked);
            Assert.True(item.Checked);
            Assert.Same(dockTheme, dock.Theme);
            Assert.False(document.IsDisposed);
            Assert.Equal("unsaved content", editor.Text);
            Assert.Equal("Unsaved *", document.Text);
        }

        Assert.Contains(notices, n => n.Contains("Restart"));
    });

    [Fact]
    public void NestedAndDynamicControlsAreStyledWithoutChangingValues() => Sta(() =>
    {
        using var root = new UserControl();
        using var pane = new Panel();
        root.Controls.Add(pane);
        ToolingAppearance.Apply(root);
        var text = new TextBox { Text = "unchanged" };
        pane.Controls.Add(text);
        var grid = new PropertyGrid();
        pane.Controls.Add(grid);
        var context = new ContextMenuStrip();
        text.ContextMenuStrip = context;
        context.Items.Add("dynamic item");
        Assert.Equal(ToolingAppearance.Palette.Surface, text.BackColor);
        Assert.Equal("unchanged", text.Text);
        Assert.Equal(ToolingAppearance.Palette.Selection, grid.SelectedItemWithFocusBackColor);
        Assert.Equal(ToolingAppearance.Palette.Surface, context.BackColor);
        Assert.Equal(ToolingAppearance.Palette.Foreground, context.Items[0].ForeColor);
        ToolingAppearance.Apply(root); // Idempotent, no duplicate handlers.
        using var canvas = new Panel { BackColor = Color.Magenta };
        ToolingAppearance.PreserveColors(canvas);
        pane.Controls.Add(canvas);
        Assert.Equal(Color.Magenta, canvas.BackColor);
        context.Dispose();
    });

    [Fact]
    public void MessageDialogPreservesSafeDefaultAndCancelSemantics() => Sta(() =>
    {
        using var form = ThemedMessageBox.Create(
            "Save changes?",
            "Unsaved changes",
            MessageBoxButtons.YesNoCancel,
            MessageBoxIcon.Question,
            MessageBoxDefaultButton.Button3);

        Assert.Equal(DialogResult.Cancel, Assert.IsType<Button>(form.AcceptButton).DialogResult);
        Assert.Equal(DialogResult.Cancel, Assert.IsType<Button>(form.CancelButton).DialogResult);
        Assert.Equal(ToolingAppearance.Palette.Background, form.BackColor);

        using var yesNo = ThemedMessageBox.Create(
            "Proceed?",
            "Confirm",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Warning);

        Assert.False(yesNo.ControlBox);
        Assert.Null(yesNo.CancelButton);

        using var ok = ThemedMessageBox.Create(
            "Saved",
            "Information",
            MessageBoxButtons.OK,
            MessageBoxIcon.Information);

        Assert.Equal(DialogResult.OK, Assert.IsType<Button>(ok.CancelButton).DialogResult);
    });

    [Theory]
    [InlineData(16, 16)]
    [InlineData(22, 22)]
    [InlineData(24, 32)]
    [InlineData(32, 32)]
    [InlineData(48, 48)]
    [InlineData(64, 48)]
    public void OxygenNewSelectsNativeResolution(int pixels, int native)
    {
        var path = ToolingIconResources.FindOxygenIcon("document-new.png", pixels);
        Assert.NotNull(path);
        Assert.Equal($"{native}x{native}", Path.GetFileName(Path.GetDirectoryName(path)));

        using var image = ToolingIconResources.TryCreateOxygenBitmap("document-new.png", pixels);
        Assert.NotNull(image);
        Assert.Equal(new Size(pixels, pixels), image.Size);
        bool hasVisiblePixels = false;
        bool hasTransparentPixels = false;

        for (int y = 0; y < image.Height; y++)
        {
            for (int x = 0; x < image.Width; x++)
            {
                byte alpha = image.GetPixel(x, y).A;
                hasVisiblePixels |= alpha > 200;
                hasTransparentPixels |= alpha < 255;
            }
        }

        Assert.True(hasVisiblePixels);
        Assert.True(hasTransparentPixels);
    }

    [Fact]
    public void OxygenThemeOverridesAreIndependentAndFallBackToCommonArtwork()
    {
        string root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));

        try
        {
            const string fileName = "document-save.png";

            string AddArtwork(string relative)
            {
                string path = Path.Combine(root, relative, fileName);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, "test");
                return path;
            }

            string common16 = AddArtwork("16x16");
            string common32 = AddArtwork("32x32");
            string dark22 = AddArtwork(Path.Combine("themes", "Dark", "22x22"));
            string dark48 = AddArtwork(Path.Combine("themes", "Dark", "48x48"));
            string light32 = AddArtwork(Path.Combine("themes", "Light", "32x32"));

            Assert.Equal(dark22, ToolingIconResources.FindOxygenIcon(fileName, 16, ToolingTheme.Dark, root));
            Assert.Equal(dark22, ToolingIconResources.FindOxygenIcon(fileName, 22, ToolingTheme.Dark, root));
            Assert.Equal(dark48, ToolingIconResources.FindOxygenIcon(fileName, 24, ToolingTheme.Dark, root));
            Assert.Equal(dark48, ToolingIconResources.FindOxygenIcon(fileName, 64, ToolingTheme.Dark, root));
            Assert.Equal(light32, ToolingIconResources.FindOxygenIcon(fileName, 16, ToolingTheme.Light, root));
            Assert.Equal(common16, ToolingIconResources.FindOxygenIcon(fileName, 16, ToolingTheme.DarkBlue, root));
            Assert.Equal(common32, ToolingIconResources.FindOxygenIcon(fileName, 24, ToolingTheme.DarkBlue, root));
            Assert.Null(ToolingIconResources.FindOxygenIcon("missing.png", 16, ToolingTheme.Dark, root));
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }

    [Theory]
    [InlineData("open", "document-open.png")]
    [InlineData("save", "document-save.png")]
    [InlineData("save-all", "document-save-all.png")]
    [InlineData("save-as", "document-save-as.png")]
    [InlineData("folder", "folder-activities.png")]
    public void FileOperationGlyphUsesNativeArtworkAndPreservesText(string kind, string fileName) => Sta(() =>
    {
        using var item = new ToolStripMenuItem("Command");
        Gondwana.Tooling.Studio.Shared.WinForms.Dpi.ToolbarGlyphs.SetFileOperationGlyph(item, kind);
        Assert.Equal("Command", item.Text);
        using var expected = ToolingIconResources.TryCreateOxygenBitmap(fileName, 16);
        Assert.NotNull(expected);
        var actual = Assert.IsType<Bitmap>(item.Image);
        Assert.Equal(expected.Size, actual.Size);

        for (int y = 0; y < actual.Height; y++)
        {
            for (int x = 0; x < actual.Width; x++)
                Assert.Equal(expected.GetPixel(x, y), actual.GetPixel(x, y));
        }
    });

    [Theory]
    [InlineData(Gondwana.Tooling.Studio.Shared.WinForms.Dpi.ToolbarGlyphs.EditingCommand.Add, "list-add.png")]
    [InlineData(Gondwana.Tooling.Studio.Shared.WinForms.Dpi.ToolbarGlyphs.EditingCommand.Remove, "list-remove.png")]
    [InlineData(Gondwana.Tooling.Studio.Shared.WinForms.Dpi.ToolbarGlyphs.EditingCommand.Delete, "edit-delete.png")]
    [InlineData(Gondwana.Tooling.Studio.Shared.WinForms.Dpi.ToolbarGlyphs.EditingCommand.Duplicate, "edit-copy.png")]
    [InlineData(Gondwana.Tooling.Studio.Shared.WinForms.Dpi.ToolbarGlyphs.EditingCommand.Rename, "document-edit.png")]
    [InlineData(Gondwana.Tooling.Studio.Shared.WinForms.Dpi.ToolbarGlyphs.EditingCommand.Replace, "edit-find-replace.png")]
    [InlineData(Gondwana.Tooling.Studio.Shared.WinForms.Dpi.ToolbarGlyphs.EditingCommand.Prune, "edit-clear.png")]
    [InlineData(Gondwana.Tooling.Studio.Shared.WinForms.Dpi.ToolbarGlyphs.EditingCommand.Apply, "dialog-ok-apply.png")]
    [InlineData(Gondwana.Tooling.Studio.Shared.WinForms.Dpi.ToolbarGlyphs.EditingCommand.Cancel, "dialog-cancel.png")]
    [InlineData(Gondwana.Tooling.Studio.Shared.WinForms.Dpi.ToolbarGlyphs.EditingCommand.Select, "edit-select.png")]
    [InlineData(Gondwana.Tooling.Studio.Shared.WinForms.Dpi.ToolbarGlyphs.EditingCommand.Paint, "draw-brush.png")]
    [InlineData(Gondwana.Tooling.Studio.Shared.WinForms.Dpi.ToolbarGlyphs.EditingCommand.Erase, "draw-eraser.png")]
    [InlineData(Gondwana.Tooling.Studio.Shared.WinForms.Dpi.ToolbarGlyphs.EditingCommand.Fill, "fill-color.png")]
    [InlineData(Gondwana.Tooling.Studio.Shared.WinForms.Dpi.ToolbarGlyphs.EditingCommand.Grid, "view-grid.png")]
    [InlineData(Gondwana.Tooling.Studio.Shared.WinForms.Dpi.ToolbarGlyphs.EditingCommand.Properties, "document-properties.png")]
    [InlineData(Gondwana.Tooling.Studio.Shared.WinForms.Dpi.ToolbarGlyphs.EditingCommand.Image, "insert-image.png")]
    [InlineData(Gondwana.Tooling.Studio.Shared.WinForms.Dpi.ToolbarGlyphs.EditingCommand.Reload, "view-refresh.png")]
    [InlineData(Gondwana.Tooling.Studio.Shared.WinForms.Dpi.ToolbarGlyphs.EditingCommand.Up, "go-up.png")]
    [InlineData(Gondwana.Tooling.Studio.Shared.WinForms.Dpi.ToolbarGlyphs.EditingCommand.Down, "go-down.png")]
    [InlineData(Gondwana.Tooling.Studio.Shared.WinForms.Dpi.ToolbarGlyphs.EditingCommand.Play, "media-playback-start.png")]
    [InlineData(Gondwana.Tooling.Studio.Shared.WinForms.Dpi.ToolbarGlyphs.EditingCommand.Pause, "media-playback-pause.png")]
    [InlineData(Gondwana.Tooling.Studio.Shared.WinForms.Dpi.ToolbarGlyphs.EditingCommand.Restart, "media-skip-backward.png")]
    [InlineData(Gondwana.Tooling.Studio.Shared.WinForms.Dpi.ToolbarGlyphs.EditingCommand.Step, "media-skip-forward.png")]
    [InlineData(Gondwana.Tooling.Studio.Shared.WinForms.Dpi.ToolbarGlyphs.EditingCommand.Stop, "media-playback-stop.png")]
    [InlineData(Gondwana.Tooling.Studio.Shared.WinForms.Dpi.ToolbarGlyphs.EditingCommand.RotateLeft, "object-rotate-left.png")]
    [InlineData(Gondwana.Tooling.Studio.Shared.WinForms.Dpi.ToolbarGlyphs.EditingCommand.RotateRight, "object-rotate-right.png")]
    [InlineData(Gondwana.Tooling.Studio.Shared.WinForms.Dpi.ToolbarGlyphs.EditingCommand.FlipHorizontal, "object-flip-horizontal.png")]
    [InlineData(Gondwana.Tooling.Studio.Shared.WinForms.Dpi.ToolbarGlyphs.EditingCommand.FlipVertical, "object-flip-vertical.png")]
    [InlineData(Gondwana.Tooling.Studio.Shared.WinForms.Dpi.ToolbarGlyphs.EditingCommand.Show, "layer-visible-on.png")]
    [InlineData(Gondwana.Tooling.Studio.Shared.WinForms.Dpi.ToolbarGlyphs.EditingCommand.Hide, "layer-visible-off.png")]
    [InlineData(Gondwana.Tooling.Studio.Shared.WinForms.Dpi.ToolbarGlyphs.EditingCommand.Drag, "transform-move.png")]
    [InlineData(Gondwana.Tooling.Studio.Shared.WinForms.Dpi.ToolbarGlyphs.EditingCommand.Color, "preferences-desktop-color.png")]
    [InlineData(Gondwana.Tooling.Studio.Shared.WinForms.Dpi.ToolbarGlyphs.EditingCommand.Validate, "preflight-verifier.png")]
    [InlineData(Gondwana.Tooling.Studio.Shared.WinForms.Dpi.ToolbarGlyphs.EditingCommand.Analyze, "edit-find.png")]
    [InlineData(Gondwana.Tooling.Studio.Shared.WinForms.Dpi.ToolbarGlyphs.EditingCommand.Dependencies, "view-list-tree.png")]
    [InlineData(Gondwana.Tooling.Studio.Shared.WinForms.Dpi.ToolbarGlyphs.EditingCommand.Reference, "emblem-symbolic-link.png")]
    [InlineData(Gondwana.Tooling.Studio.Shared.WinForms.Dpi.ToolbarGlyphs.EditingCommand.Warning, "dialog-warning.png")]
    [InlineData(Gondwana.Tooling.Studio.Shared.WinForms.Dpi.ToolbarGlyphs.EditingCommand.Plugin, "preferences-plugin.png")]
    [InlineData(Gondwana.Tooling.Studio.Shared.WinForms.Dpi.ToolbarGlyphs.EditingCommand.Install, "archive-insert.png")]
    [InlineData(Gondwana.Tooling.Studio.Shared.WinForms.Dpi.ToolbarGlyphs.EditingCommand.Uninstall, "archive-remove.png")]
    public void EditingGlyphUsesAssignedArtwork(Gondwana.Tooling.Studio.Shared.WinForms.Dpi.ToolbarGlyphs.EditingCommand command, string fileName)
    {
        using var actual = Gondwana.Tooling.Studio.Shared.WinForms.Dpi.ToolbarGlyphs.CreateEditingBitmap(command, 32);
        using var expected = ToolingIconResources.TryCreateOxygenBitmap(fileName, 32);
        Assert.NotNull(actual);
        Assert.NotNull(expected);
        Assert.Equal(expected.Size, actual.Size);

        for (int y = 0; y < actual.Height; y++)
        {
            for (int x = 0; x < actual.Width; x++)
                Assert.Equal(expected.GetPixel(x, y), actual.GetPixel(x, y));
        }
    }

    [Theory]
    [InlineData(Gondwana.Tooling.Studio.Shared.WinForms.Dpi.ToolbarGlyphs.EditingCommand.GafImage, "icons8-unpack-luggage.png")]
    [InlineData(Gondwana.Tooling.Studio.Shared.WinForms.Dpi.ToolbarGlyphs.EditingCommand.ZoomOut, "icons8-zoom.png")]
    [InlineData(Gondwana.Tooling.Studio.Shared.WinForms.Dpi.ToolbarGlyphs.EditingCommand.ZoomIn, "icons8-zoom_1.png")]
    [InlineData(Gondwana.Tooling.Studio.Shared.WinForms.Dpi.ToolbarGlyphs.EditingCommand.Animation, "icons8-video.png")]
    [InlineData(Gondwana.Tooling.Studio.Shared.WinForms.Dpi.ToolbarGlyphs.EditingCommand.RectangleErase, "icons8-no-filling.png")]
    [InlineData(Gondwana.Tooling.Studio.Shared.WinForms.Dpi.ToolbarGlyphs.EditingCommand.RectanglePaint, "icons8-rectangle.png")]
    [InlineData(Gondwana.Tooling.Studio.Shared.WinForms.Dpi.ToolbarGlyphs.EditingCommand.Layers, "icons8-layers.png")]
    [InlineData(Gondwana.Tooling.Studio.Shared.WinForms.Dpi.ToolbarGlyphs.EditingCommand.Export, "icons8-export.png")]
    [InlineData(Gondwana.Tooling.Studio.Shared.WinForms.Dpi.ToolbarGlyphs.EditingCommand.AddUri, "icons8-add-link.png")]
    [InlineData(Gondwana.Tooling.Studio.Shared.WinForms.Dpi.ToolbarGlyphs.EditingCommand.Import, "icons8-import.png")]
    [InlineData(Gondwana.Tooling.Studio.Shared.WinForms.Dpi.ToolbarGlyphs.EditingCommand.Move, "icons8-move-to-folder.png")]
    public void EditingGlyphUsesSharedIcons8Artwork(Gondwana.Tooling.Studio.Shared.WinForms.Dpi.ToolbarGlyphs.EditingCommand command, string fileName)
    {
        using var actual = Gondwana.Tooling.Studio.Shared.WinForms.Dpi.ToolbarGlyphs.CreateEditingBitmap(command, 32);
        using var expected = ToolingIconResources.TryCreateBitmap(IconProvider.Icons8, fileName, 32);
        Assert.NotNull(actual);
        Assert.NotNull(expected);
        Assert.Equal(expected.Size, actual.Size);

        for (int y = 0; y < actual.Height; y++)
        {
            for (int x = 0; x < actual.Width; x++)
                Assert.Equal(expected.GetPixel(x, y), actual.GetPixel(x, y));
        }
    }

    [Fact]
    public void SharedResolverSupportsIcons8NativeSizesAndThemeFallback()
    {
        const string file = "icons8-unpack-luggage.png";
        var paths = new HashSet<string>
        {
            $"48x48/{file}",
            $"96x96/{file}",
            $"themes/Dark/64x64/{file}"
        };

        Assert.Equal($"48x48/{file}", ToolingIconResources.FindArtwork(file, 32, ToolingTheme.Light, paths.Contains));
        Assert.Equal($"96x96/{file}", ToolingIconResources.FindArtwork(file, 64, ToolingTheme.Light, paths.Contains));
        Assert.Equal($"96x96/{file}", ToolingIconResources.FindArtwork(file, 128, ToolingTheme.DarkBlue, paths.Contains));
        Assert.Equal($"themes/Dark/64x64/{file}", ToolingIconResources.FindArtwork(file, 32, ToolingTheme.Dark, paths.Contains));
        Assert.Null(ToolingIconResources.FindArtwork("missing.png", 32, ToolingTheme.Dark, paths.Contains));

        using var legacy = ToolingIconResources.CreateBitmap("icons8-unpack-luggage-96.png", 32);
        using var current = ToolingIconResources.CreateBitmap(IconProvider.Icons8, file, 32);

        for (int y = 0; y < current.Height; y++)
        {
            for (int x = 0; x < current.Width; x++)
                Assert.Equal(current.GetPixel(x, y), legacy.GetPixel(x, y));
        }
    }

    [Fact]
    public void AboutMenuAndDialogExposeSharedArtworkCredits() => Sta(() =>
    {
        using var owner = new Form { Text = "Gondwana Studio" };
        using var help = ToolingAbout.CreateHelpMenu(owner);
        Assert.Equal("&Help", help.Text);
        Assert.Equal("About", Assert.Single(help.DropDownItems.Cast<ToolStripItem>()).Name);

        using var dialog = ToolingAbout.CreateDialog(owner.Text);
        Assert.Equal("About Gondwana Studio", dialog.Text);
        var body = Assert.Single(dialog.Controls.OfType<Panel>(), panel => panel is not FlowLayoutPanel);
        var message = Assert.Single(body.Controls.OfType<TextBox>());
        Assert.Contains("MIT License", message.Text, StringComparison.Ordinal);
        var footer = Assert.Single(dialog.Controls.OfType<FlowLayoutPanel>());
        var credit = Assert.Single(footer.Controls.OfType<LinkLabel>());
        Assert.Equal("Icons by Icons8", credit.Text);
        Assert.Equal("https://icons8.com/", credit.AccessibleDescription);
        Assert.Contains("KDE Oxygen", message.Text, StringComparison.Ordinal);
        Assert.Contains("LGPL v3 or later", message.Text, StringComparison.Ordinal);
        Assert.Contains("THIRD-PARTY-NOTICES.md", message.Text, StringComparison.Ordinal);
        Assert.Equal(DialogResult.OK, Assert.IsType<Button>(dialog.AcceptButton).DialogResult);
    });

    [Theory]
    [InlineData(ToolingTheme.Dark)]
    [InlineData(ToolingTheme.DarkBlue)]
    [InlineData(ToolingTheme.Light)]
    public void OuterDocumentHostUsesCustomStripWithoutChangingNativeThemeFonts(ToolingTheme theme) => Sta(() =>
    {
        using var baseline = ToolingAppearance.CreateDockTheme(theme);
        using var outer = ToolingAppearance.CreateDocumentHostTheme(theme);
        using var nested = ToolingAppearance.CreateDockTheme(theme);
        Assert.Equal(baseline.Skin.DockPaneStripSkin.TextFont, outer.Skin.DockPaneStripSkin.TextFont);
        Assert.Equal(baseline.Skin.DockPaneStripSkin.TextFont, nested.Skin.DockPaneStripSkin.TextFont);
        Assert.Equal(baseline.Skin.AutoHideStripSkin.TextFont, outer.Skin.AutoHideStripSkin.TextFont);
        Assert.Equal(baseline.GetType(), outer.GetType());
        Assert.IsType<DocumentTabStripFactory>(outer.Extender.DockPaneStripFactory);
        Assert.Equal(baseline.Extender.DockPaneStripFactory.GetType(), nested.Extender.DockPaneStripFactory.GetType());
        Assert.Equal(baseline.Extender.DockPaneCaptionFactory.GetType(), outer.Extender.DockPaneCaptionFactory.GetType());
    });

    [Theory]
    [InlineData(ToolingTheme.Dark)]
    [InlineData(ToolingTheme.DarkBlue)]
    [InlineData(ToolingTheme.Light)]
    public void EditorPaneTabsFitTitlesAndKeepCompactNativeFonts(ToolingTheme theme) => Sta(() =>
    {
        using var dockTheme = ToolingAppearance.CreateEditorWorkspaceTheme(theme);
        using var form = new Form { Size = new Size(1400, 600), ShowInTaskbar = false, Opacity = 0 };
        using var dock = new DockPanel
        {
            Theme = dockTheme,
            Dock = DockStyle.Fill,
            DocumentStyle = DocumentStyle.DockingWindow,
            ShowDocumentIcon = false
        };
        form.Controls.Add(dock);
        using var preview = new DockContent { Text = "Paint source preview", HideOnClose = true };
        preview.Show(dock, DockState.Document);
        form.Show();
        Application.DoEvents();

        var strip = Assert.IsType<DocumentTabStrip>(preview.Pane.TabStripControl);
        var flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var font = Assert.IsType<Font>(typeof(DocumentTabStrip).GetProperty("TabFont", flags)!.GetValue(strip));
        Assert.Same(dockTheme.Skin.DockPaneStripSkin.TextFont, font);
        var metrics = DocumentTabSizing.ForDpi(strip.DeviceDpi);
        Assert.True(strip.Height < metrics.TabHeight);

        void AssertTitleFits()
        {
            var textFlags = TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter |
                TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
            // DockHandler resolves the form's Text when TabText has not been explicitly set.
            string title = preview.DockHandler.TabText;
            int textWidth = TextRenderer.MeasureText(title, font, new Size(int.MaxValue, int.MaxValue), textFlags).Width;
            var tab = strip.AccessibilityObject.GetChild(0)!;
            Assert.True(tab.Bounds.Width >= textWidth + metrics.CloseIconSize + metrics.HorizontalPadding * 3);
            Assert.Equal(title, tab.Name);
        }

        AssertTitleFits();
        preview.Text = "Paint source preview — " + new string('W', 50);
        preview.TabText = preview.Text;
        Application.DoEvents();
        AssertTitleFits();
        Assert.True(strip.AccessibilityObject.GetChild(0)!.Bounds.Width > metrics.MaximumTabWidth);

        form.Width = ToolbarSizing.Pixels(180, strip.DeviceDpi);
        Application.DoEvents();
        var clipped = strip.AccessibilityObject.GetChild(0)!;
        Assert.InRange(clipped.Bounds.Width, 1, strip.ClientSize.Width);
        Assert.Equal(preview.DockHandler.TabText, clipped.Name);
        // Exercise the tab close command: Form.Close bypasses DockPanel's HideOnClose behavior.
        var bounds = strip.RectangleToClient(clipped.Bounds);
        var mouse = new MouseEventArgs(MouseButtons.Left, 1,
            bounds.Right - metrics.HorizontalPadding - metrics.CloseIconSize / 2,
            bounds.Top + bounds.Height / 2, 0);
        typeof(DocumentTabStrip).GetMethod("OnMouseDown", flags)!.Invoke(strip, [mouse]);
        typeof(DocumentTabStrip).GetMethod("OnMouseUp", flags)!.Invoke(strip, [mouse]);
        Application.DoEvents();
        Assert.True(preview.IsHidden);
        Assert.False(preview.IsDisposed);
    });

    [Theory]
    [InlineData(ToolingTheme.Dark)]
    [InlineData(ToolingTheme.DarkBlue)]
    [InlineData(ToolingTheme.Light)]
    public void DockThemesAreIndependentlyOwnedAndSupportFloatingAndDisposal(ToolingTheme theme) => Sta(() =>
    {
        using var first = ToolingAppearance.CreateDockTheme(theme);
        using var second = ToolingAppearance.CreateDockTheme(theme);
        Assert.NotSame(first, second);
        using var form = new Form();
        using var dock = new DockPanel { Theme = first, DocumentStyle = DocumentStyle.DockingWindow };
        form.Controls.Add(dock);
        using var pane = new DockContent();
        pane.Show(dock, DockState.Document);
        pane.DockState = DockState.Float;
        Assert.Single(dock.FloatWindows);
        pane.DockState = DockState.Document;
        Assert.Same(first, dock.Theme);
        pane.Close();
        Assert.Empty(dock.Contents);
    });

    [Theory]
    [InlineData(ToolingTheme.Dark)]
    [InlineData(ToolingTheme.DarkBlue)]
    [InlineData(ToolingTheme.Light)]
    public void CustomTabStripSupportsDocumentAndToolWindowAppearances(ToolingTheme theme) => Sta(() =>
    {
        using var dockTheme = ToolingAppearance.CreateDocumentHostTheme(theme);
        using var form = new Form { Size = new Size(1000, 700), ShowInTaskbar = false, Opacity = 0 };
        using var dock = new DockPanel { Theme = dockTheme, Dock = DockStyle.Fill, DocumentStyle = DocumentStyle.DockingWindow };
        form.Controls.Add(dock);
        using var first = new DockContent { Text = "forest.gts" };
        using var second = new DockContent { Text = "beach_tileset.gts" };
        first.Show(dock, DockState.Document);
        second.Show(first.Pane, null);
        form.Show();
        Application.DoEvents();

        var strip = Assert.IsType<DocumentTabStrip>(first.Pane.TabStripControl);
        Assert.Equal(DocumentTabSizing.ForDpi(strip.DeviceDpi).TabHeight, strip.Height);
        Assert.Equal(2, strip.AccessibilityObject.GetChildCount());
        using (var outline = strip.GetOutline(0))
            Assert.True(outline.PointCount > 0);

        second.DockState = DockState.Float;
        Application.DoEvents();
        Assert.IsType<DocumentTabStrip>(second.Pane.TabStripControl);
        second.DockState = DockState.Document;
        Application.DoEvents();
        Assert.IsType<DocumentTabStrip>(second.Pane.TabStripControl);
        second.Close();
        first.Close();
        Assert.Empty(dock.Contents);
    });

    [Theory]
    [InlineData(ToolingTheme.Dark)]
    [InlineData(ToolingTheme.DarkBlue)]
    [InlineData(ToolingTheme.Light)]
    public void DocumentTabsMeasureHitTestReorderAndRevealOverflow(ToolingTheme theme) => Sta(() =>
    {
        using var dockTheme = ToolingAppearance.CreateDocumentHostTheme(theme);
        using var form = new Form { Size = new Size(700, 500), ShowInTaskbar = false, Opacity = 0 };
        using var dock = new DockPanel { Theme = dockTheme, Dock = DockStyle.Fill, DocumentStyle = DocumentStyle.DockingWindow, ShowDocumentIcon = true };
        form.Controls.Add(dock);
        var documents = Enumerable.Range(0, 8)
            .Select(index => new DockContent { Text = $"Long document {index} — {new string('x', 70)}.gts" })
            .ToArray();

        try
        {
            documents[0].Show(dock, DockState.Document);

            foreach (var document in documents.Skip(1))
                document.Show(documents[0].Pane, null);

            form.Show();
            Application.DoEvents();
            var pane = documents[0].Pane;
            var strip = Assert.IsType<DocumentTabStrip>(pane.TabStripControl);
            var metrics = DocumentTabSizing.ForDpi(strip.DeviceDpi);
            var accessible = strip.AccessibilityObject;
            Assert.Equal(documents.Length, accessible.GetChildCount());
            Assert.Equal(metrics.TabHeight, strip.Height);
            documents[0].Activate();
            Application.DoEvents();
            var first = accessible.GetChild(0)!;
            Assert.Equal(documents[0].Text, first.Name);
            Assert.Equal(metrics.MaximumTabWidth, first.Bounds.Width);
            Assert.Equal(metrics.TabHeight, first.Bounds.Height);
            Assert.Equal(first.Name, accessible.HitTest(first.Bounds.Left + 1, first.Bounds.Top + 1)!.Name);
            Assert.Contains(Enumerable.Range(0, documents.Length), index => accessible.GetChild(index)!.Bounds.Width == 0);

            // The actual overflow menu must expose every document, including off-screen tabs.
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            typeof(DocumentTabStrip).GetMethod("ShowWindowList", flags)!.Invoke(strip, null);
            var menu = Assert.IsType<ContextMenuStrip>(typeof(DocumentTabStrip).GetField("_windowList", flags)!.GetValue(strip));
            Assert.Equal(documents.Length, menu.Items.Count);
            var target = documents[^1];
            var targetItem = Assert.Single(menu.Items.OfType<ToolStripMenuItem>(), item => item.Text == target.Text);
            targetItem.PerformClick();
            menu.Close();
            Application.DoEvents();
            Assert.Same(target, pane.ActiveContent);
            int targetIndex = pane.DisplayingContents.IndexOf(target);
            Assert.True(accessible.GetChild(targetIndex)!.Bounds.Width > 0);

            // Reordering uses DockPanel Suite's own operation, not a renderer-owned list.
            pane.SetContentIndex(target, 0);
            target.Activate();
            Application.DoEvents();
            Assert.Equal(target.Text, accessible.GetChild(0)!.Name);
            Assert.True(accessible.GetChild(0)!.Bounds.Width > 0);

            target.Text = "Renamed.gts *";
            target.TabText = target.Text;
            Application.DoEvents();
            Assert.Equal("Renamed.gts *", accessible.GetChild(0)!.Name);
            Assert.InRange(accessible.GetChild(0)!.Bounds.Width, 1, metrics.MaximumTabWidth - 1);
        }
        finally
        {
            foreach (var document in documents)
                document.Dispose();
        }
    });

    [Fact]
    public void DocumentTabCloseUsesDockContentCancellationAndHideOnClose() => Sta(() =>
    {
        using var theme = ToolingAppearance.CreateDocumentHostTheme(ToolingTheme.Dark);
        using var form = new Form { Size = new Size(800, 500), ShowInTaskbar = false, Opacity = 0 };
        using var dock = new DockPanel { Theme = theme, Dock = DockStyle.Fill, DocumentStyle = DocumentStyle.DockingWindow };
        form.Controls.Add(dock);
        using var first = new DockContent { Text = "First.gts" };
        using var second = new DockContent { Text = "Second.gts *", HideOnClose = true };
        first.Show(dock, DockState.Document);
        second.Show(first.Pane, null);
        form.Show();
        second.Activate();
        Application.DoEvents();
        var strip = Assert.IsType<DocumentTabStrip>(second.Pane.TabStripControl);

        // Call the strip's guarded mouse handlers with coordinates from its own tab geometry.
        // This avoids moving the shared system cursor during an automated test.
        void ClickClose()
        {
            int index = second.Pane.DisplayingContents.IndexOf(second);
            var screen = strip.AccessibilityObject.GetChild(index)!.Bounds;
            var bounds = strip.RectangleToClient(screen);
            var metrics = DocumentTabSizing.ForDpi(strip.DeviceDpi);
            var mouse = new MouseEventArgs(MouseButtons.Left, 1,
                bounds.Right - metrics.HorizontalPadding - metrics.CloseIconSize / 2,
                bounds.Top + bounds.Height / 2, 0);
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            typeof(DocumentTabStrip).GetMethod("OnMouseDown", flags)!.Invoke(strip, [mouse]);
            typeof(DocumentTabStrip).GetMethod("OnMouseUp", flags)!.Invoke(strip, [mouse]);
            Application.DoEvents();
        }

        ClickClose();
        Assert.True(second.IsHidden);
        Assert.False(second.IsDisposed);
        second.Show(dock, DockState.Document);
        second.Activate();
        Application.DoEvents();
        second.HideOnClose = false;
        bool cancel = true;
        second.FormClosing += (_, args) => args.Cancel = cancel;
        ClickClose();
        Assert.False(second.IsDisposed);
        Assert.False(second.IsHidden);
        cancel = false;
        ClickClose();
        Assert.True(second.IsDisposed);
        Assert.Same(first, first.Pane.ActiveContent);
    });

    [Theory]
    [InlineData(ToolingTheme.Dark)]
    [InlineData(ToolingTheme.DarkBlue)]
    [InlineData(ToolingTheme.Light)]
    public void NativeSavedDockLayoutRestoresIntoCustomDocumentHost(ToolingTheme theme) => Sta(() =>
    {
        byte[] saved;

        using (var nativeTheme = ToolingAppearance.CreateDockTheme(theme))
        using (var form = new Form { Size = new Size(1000, 700), ShowInTaskbar = false, Opacity = 0 })
        using (var dock = new DockPanel { Theme = nativeTheme, Dock = DockStyle.Fill, DocumentStyle = DocumentStyle.DockingWindow })
        using (var first = new TabLayoutDocument("first"))
        using (var second = new TabLayoutDocument("second"))
        using (var utility = new TabLayoutDocument("utility"))
        using (var stream = new MemoryStream())
        {
            form.Controls.Add(dock);
            first.Show(dock, DockState.Document);
            second.Show(first.Pane, null);
            utility.Show(dock, DockState.DockLeft);
            form.Show();
            second.Activate();
            Application.DoEvents();
            // DockContentCollection hides Count and the indexer for displaying contents;
            // its inherited enumerator still reads the empty backing list.
            var displaying = first.Pane.DisplayingContents;
            Assert.Equal(2, displaying.Count);
            Assert.Same(first, displaying[0]);
            Assert.Same(second, displaying[1]);
            dock.SaveAsXml(stream, Encoding.UTF8);
            saved = stream.ToArray();
        }

        using var customTheme = ToolingAppearance.CreateDocumentHostTheme(theme);
        using var restoredForm = new Form { Size = new Size(1000, 700), ShowInTaskbar = false, Opacity = 0 };
        using var restored = new DockPanel { Theme = customTheme, Dock = DockStyle.Fill, DocumentStyle = DocumentStyle.DockingWindow };
        restoredForm.Controls.Add(restored);
        using var restoredFirst = new TabLayoutDocument("first");
        using var restoredSecond = new TabLayoutDocument("second");
        using var restoredUtility = new TabLayoutDocument("utility");
        using var input = new MemoryStream(saved);
        restored.LoadFromXml(input, key => key switch
        {
            "first" => restoredFirst,
            "second" => restoredSecond,
            "utility" => restoredUtility,
            _ => throw new InvalidOperationException(key)
        });

        restoredForm.Show();
        Application.DoEvents();
        Assert.Equal(DockState.Document, restoredFirst.DockState);
        Assert.Equal(DockState.Document, restoredSecond.DockState);
        Assert.Equal(DockState.DockLeft, restoredUtility.DockState);
        Assert.Same(restoredFirst.Pane, restoredSecond.Pane);
        var restoredDisplaying = restoredFirst.Pane.DisplayingContents;
        Assert.Equal(2, restoredDisplaying.Count);
        Assert.Same(restoredFirst, restoredDisplaying[0]);
        Assert.Same(restoredSecond, restoredDisplaying[1]);
        Assert.IsType<DocumentTabStrip>(restoredFirst.Pane.TabStripControl);
    });

    private sealed class TabLayoutDocument(string key) : DockContent
    {
        protected override string GetPersistString() => key;
    }

    private static double Contrast(Color a, Color b)
    {
        static double L(Color c)
        {
            static double F(byte b)
            {
                double v = b / 255d;
                return v <= .04045 ? v / 12.92 : Math.Pow((v + .055) / 1.055, 2.4);
            }

            return .2126 * F(c.R) + .7152 * F(c.G) + .0722 * F(c.B);
        }

        return (Math.Max(L(a), L(b)) + .05) / (Math.Min(L(a), L(b)) + .05);
    }

    private static void Sta(Action action)
    {
        Exception? error = null;

        var thread = new Thread(() =>
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                error = ex;
            }
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(30)), "UI test timed out.");

        if (error is not null)
            ExceptionDispatchInfo.Capture(error).Throw();
    }
}
