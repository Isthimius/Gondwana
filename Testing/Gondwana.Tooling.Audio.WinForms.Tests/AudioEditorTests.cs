using System.Runtime.ExceptionServices;
using Gondwana.Audio.GSND;
using Gondwana.Tooling.Audio.Editing;
using WeifenLuo.WinFormsUI.Docking;

namespace Gondwana.Tooling.Audio.WinForms.Tests;

/// <summary>
/// Contains regression tests for audio editor.
/// </summary>
public sealed partial class AudioEditorTests
{
    /// <summary>
    /// Verifies document save as rebases loose audio references.
    /// </summary>
    [Fact]
    public void DocumentSaveAsRebasesLooseAudioReferences()
    {
        var root = Path.Combine(Path.GetTempPath(), "GondwanaGsndEditor-" + Guid.NewGuid());
        var first = Path.Combine(root, "first");
        var second = Path.Combine(root, "second");
        var media = Path.Combine(root, "media");
        Directory.CreateDirectory(first);
        Directory.CreateDirectory(second);
        Directory.CreateDirectory(media);

        try
        {
            var audioPath = Path.Combine(media, "tone.wav");
            File.WriteAllBytes(audioPath, [1, 2, 3]);

            var document = AudioDocument.Create(first);
            document.AddLooseFile(audioPath);
            var firstPath = Path.Combine(first, "audio.gsnd");
            document.Save(firstPath);

            var firstReference = Assert.Single(document.Definition.Resources).FilePath!;
            Assert.False(Path.IsPathRooted(firstReference));

            Assert.Equal(
                Path.GetFullPath(audioPath),
                Path.GetFullPath(firstReference, first));

            var secondPath = Path.Combine(second, "copy.gsnd");
            document.Save(secondPath);

            var secondReference = Assert.Single(document.Definition.Resources).FilePath!;
            Assert.False(Path.IsPathRooted(secondReference));

            Assert.Equal(
                Path.GetFullPath(audioPath),
                Path.GetFullPath(secondReference, second));

            Assert.False(document.IsDirty);
            Assert.Equal(Path.GetFullPath(secondPath), document.FilePath);
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>
    /// Verifies editor uses local docking and adds loose files.
    /// </summary>
    [Fact]
    public void EditorUsesLocalDockingAndAddsLooseFiles() => RunSta(() =>
    {
        var root = Path.Combine(Path.GetTempPath(), "GondwanaGsndEditor-" + Guid.NewGuid());
        Directory.CreateDirectory(root);

        try
        {
            var audioPath = Path.Combine(root, "tone.wav");
            File.WriteAllBytes(audioPath, [1, 2, 3]);

            var document = AudioDocument.Create(root);
            using var editor = new AudioEditorControl(document);

            using var host = new Form
            {
                Size = new Size(1100, 760),
                Opacity = 0,
                ShowInTaskbar = false
            };

            host.Controls.Add(editor);
            host.Show();
            Application.DoEvents();

            var dock = Assert.Single(Descendants(editor).OfType<DockPanel>());
            var panes = dock.Contents.Cast<DockContent>().ToArray();

            Assert.Equal(
                ["Audio resources", "Preview", "Properties", "Validation"],
                panes.Select(pane => pane.Text).Order().ToArray());

            Assert.All(
                panes,
                pane =>
                {
                    Assert.Same(dock, pane.DockPanel);
                    Assert.True(pane.HideOnClose);
                    Assert.False(pane.DockHandler.IsDockStateValid(DockState.Float));
                });

            editor.AddLooseFiles([audioPath]);
            var resource = Assert.Single(document.Definition.Resources);
            Assert.Equal("tone", resource.Key);
            Assert.Equal(AudioResourceSourceKind.LooseFile, resource.SourceKind);
            Assert.True(document.IsDirty);

            var resourcesPane = panes.Single(pane => pane.Text == "Audio resources");
            var propertiesPane = panes.Single(pane => pane.Text == "Properties");
            propertiesPane.Show(resourcesPane.Pane, DockAlignment.Bottom, .4);
            Application.DoEvents();
            Assert.Same(dock, propertiesPane.DockPanel);

            var hiddenPane = propertiesPane.Pane;
            propertiesPane.Activate();
            propertiesPane.Pane.CloseActiveContent();
            Application.DoEvents();

            Assert.True(propertiesPane.IsHidden);
            Assert.False(editor.IsPaneVisible("Properties"));

            Assert.True(editor.ShowPane("Properties"));
            Application.DoEvents();

            Assert.False(propertiesPane.IsHidden);
            Assert.True(editor.IsPaneVisible("Properties"));
            Assert.Same(hiddenPane, propertiesPane.Pane);
            Assert.False(editor.ShowPane("Not a real pane"));

            resourcesPane.Activate();
            resourcesPane.Pane.CloseActiveContent();
            Application.DoEvents();
            Assert.True(resourcesPane.IsHidden);

            editor.ShowAllPanes();
            Application.DoEvents();
            Assert.All(panes, pane => Assert.False(pane.IsHidden));
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    });

    /// <summary>Definition editing uses the shared modal rename button beside the selector.</summary>
    [Fact]
    public void DefinitionToolbarUsesModalRenameAfterSelector() => RunSta(() =>
    {
        var document = AudioDocument.Create(Path.GetTempPath());
        document.History.ResetSaved();
        using var editor = new AudioEditorControl(document);
        using var host = new Form
        {
            Size = new Size(1100, 760),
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

    /// <summary>Owner-DPI-scaled URI prompts reserve room for both inputs and complete buttons.</summary>
    [Theory]
    [InlineData(96)]
    [InlineData(144)]
    [InlineData(192)]
    public void UriPromptLayoutKeepsInputsAndButtonsUnclipped(int dpi) => RunSta(() =>
    {
        using var dialog = new UriPrompt(dpi);
        dialog.PerformLayout();

        var layout = Assert.Single(dialog.Controls.OfType<TableLayoutPanel>());
        layout.PerformLayout();

        var inputs = layout.Controls.OfType<TextBox>().OrderBy(input => input.Top).ToArray();
        Assert.Equal(2, inputs.Length);
        var cancel = Assert.IsType<Button>(dialog.CancelButton);
        var add = Assert.IsType<Button>(dialog.AcceptButton);

        Assert.Equal(DialogResult.Cancel, cancel.DialogResult);
        Assert.Equal(DialogResult.OK, add.DialogResult);
        Assert.Equal(AutoScaleMode.None, dialog.AutoScaleMode);
        Assert.Equal(new Size(560 * dpi / 96, 218 * dpi / 96), dialog.ClientSize);

        foreach (Control control in layout.Controls)
            Assert.True(layout.ClientRectangle.Contains(control.Bounds));

        Assert.True(inputs[0].Bottom < inputs[1].Top);
        Assert.True(inputs[1].Bottom < Math.Min(cancel.Top, add.Top));
        Assert.Equal(inputs[0].Left, inputs[1].Left);
        Assert.Equal(inputs[0].Width, inputs[1].Width);
        Assert.True(cancel.Right < add.Left);
        Assert.Equal(cancel.Top, add.Top);
        Assert.Equal(40 * dpi / 96, add.Height);
        Assert.Equal(add.Size, cancel.Size);

        inputs[0].Text = "  music  ";
        inputs[1].Text = "  https://example.com/music.ogg  ";
        Assert.Equal("music", dialog.ResourceKey);
        Assert.Equal("https://example.com/music.ogg", dialog.SourceUri);
    });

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
                Application.SetUnhandledExceptionMode(
                    UnhandledExceptionMode.ThrowException,
                    threadScope: true);

                test();
            }
            catch (Exception ex)
            {
                error = ex;
            }
        })
        {
            IsBackground = true
        };

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();

        Assert.True(
            thread.Join(TimeSpan.FromSeconds(30)),
            "GSND WinForms test timed out.");

        if (error is not null)
            ExceptionDispatchInfo.Capture(error).Throw();
    }
}
