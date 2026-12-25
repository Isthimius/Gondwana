using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Text.Json;
using Gondwana.Assets;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Studio.Core.Commands;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;
using Gondwana.Tooling.Studio.WinForms.Panels;

namespace Gondwana.Tooling.Studio.WinForms.Tests;

public sealed class CommandConsolePanelTests
{
    [Fact]
    public void TranscriptUsesPlanAndExitSeveritiesWithoutOverridingAnsiOrOrdinaryText() => Sta(() =>
    {
        using var panel = new CommandConsolePanel(() => false);
        var transcript = Transcript(panel);
        panel.ClearTranscript();
        panel.AppendCommand("assets delete");
        panel.QueueOutput(new(CliOutputStream.StandardOutput, "Delete: warning.png\r\nWILL BR"));
        panel.DrainOutput();
        panel.QueueOutput(new(CliOutputStream.StandardOutput, "EAK: wall.gscn\nInfo: scan\nOpened error.gaf\n"));
        panel.QueueOutput(new(CliOutputStream.StandardOutput, "\u001b[35mError: styled\u001b[0m\n"));
        panel.QueueOutput(new(CliOutputStream.StandardError, "unmarked stderr\nError: failed\n"));
        panel.DrainOutput();
        panel.ReportExit(2, TimeSpan.Zero, "test");
        panel.AppendCommand("scene info");
        panel.QueueOutput(new(CliOutputStream.StandardOutput, "Delete: ordinary text\n"));
        panel.DrainOutput();
        panel.ReportExit(0, TimeSpan.Zero, "test");
        ToolingAppearance.Apply(panel);

        AssertColor("Delete: warning.png", MessageColors.For(MessageSeverity.Warning));
        AssertColor("WILL BREAK: wall.gscn", MessageColors.For(MessageSeverity.Error));
        AssertColor("Info: scan", MessageColors.For(MessageSeverity.Info));
        AssertColor("Opened error.gaf", MessageColors.For(MessageSeverity.Normal));
        AssertColor("Error: styled", CommandConsolePanel.ResolveColor(new AnsiColor(5, false), ToolingAppearance.Current));
        AssertColor("unmarked stderr", MessageColors.For(MessageSeverity.Warning));
        AssertColor("Error: failed", MessageColors.For(MessageSeverity.Error));
        AssertColor("Process exited with code 2", MessageColors.For(MessageSeverity.Error));
        AssertColor("Delete: ordinary text", MessageColors.For(MessageSeverity.Normal));
        AssertColor("Process exited with code 0", MessageColors.For(MessageSeverity.Success));

        void AssertColor(string text, Color expected)
        {
            int start = transcript.Text.IndexOf(text, StringComparison.Ordinal);
            Assert.True(start >= 0, $"Missing: {text}");
            transcript.Select(start, text.Length);
            Assert.Equal(expected.ToArgb(), transcript.SelectionColor.ToArgb());
        }
    });

    [Fact]
    public void ClearKeepsIncompleteAnsiSequenceAndEstablishedStyle() => Sta(() =>
    {
        using var panel = new CommandConsolePanel(() => false);
        var transcript = Transcript(panel);
        panel.QueueOutput(new(CliOutputStream.StandardOutput, "\u001b[38;2;"));
        panel.ClearTranscript();
        panel.QueueOutput(new(CliOutputStream.StandardOutput, "12;34;56mfirst"));
        panel.DrainOutput();
        Assert.Equal("first", transcript.Text);
        transcript.Select(0, 5);
        var color = transcript.SelectionColor;

        panel.ClearTranscript();
        panel.QueueOutput(new(CliOutputStream.StandardOutput, "second"));
        panel.DrainOutput();
        Assert.Equal("second", transcript.Text);
        transcript.Select(0, 6);
        Assert.Equal(color, transcript.SelectionColor);
    });

    [Fact]
    public void BacklogOverflowPreservesAnsiAndOscParsingState() => Sta(() =>
    {
        using var panel = new CommandConsolePanel(() => false);
        var transcript = Transcript(panel);
        panel.ClearTranscript();
        panel.QueueOutput(new(CliOutputStream.StandardOutput, "\u001b[31m"));
        panel.QueueOutput(new(CliOutputStream.StandardOutput, new string('a', 128_000)));
        panel.QueueOutput(new(CliOutputStream.StandardOutput, "\u001b]0;discarded title"));
        panel.QueueOutput(new(CliOutputStream.StandardOutput, "\a"));
        panel.QueueOutput(new(CliOutputStream.StandardOutput, "retained"));
        panel.DrainOutput();
        Assert.Contains("some output was discarded", transcript.Text);
        Assert.EndsWith("retained", transcript.Text);
        Assert.DoesNotContain("discarded title", transcript.Text);
        Assert.DoesNotContain('\u001b', transcript.Text);
        transcript.Select(transcript.TextLength - 8, 8);
        Assert.Equal(CommandConsolePanel.ResolveColor(new AnsiColor(1, false),
            Gondwana.Tooling.Studio.Shared.WinForms.Theming.ToolingAppearance.Current), transcript.SelectionColor);
    });

    [Fact]
    public void AppendingWhileScrolledUpPreservesViewport() => Sta(() =>
    {
        using var host = new Form { Size = new Size(900, 600), Opacity = 0, ShowInTaskbar = false };
        using var panel = new CommandConsolePanel(() => false) { Dock = DockStyle.Fill };
        host.Controls.Add(panel);
        host.Show();
        Application.DoEvents();
        var transcript = Transcript(panel);
        panel.ClearTranscript();
        panel.QueueOutput(new(CliOutputStream.StandardOutput,
            string.Concat(Enumerable.Range(0, 150).Select(i => $"line {i}\n"))));
        panel.DrainOutput();
        transcript.Select(transcript.TextLength, 0);
        transcript.ScrollToCaret();
        Application.DoEvents();

        // Scroll without moving the caret, as with the scrollbar or mouse wheel.
        SendMessage(transcript.Handle, 0x115, 6, 0);
        Application.DoEvents();
        int first = transcript.GetCharIndexFromPosition(new Point(4, 4));
        Assert.True(first < transcript.TextLength / 2);
        Assert.Equal(transcript.TextLength, transcript.SelectionStart);

        panel.QueueOutput(new(CliOutputStream.StandardOutput, "more output\n"));
        panel.DrainOutput();
        panel.AppendNotice("finished");
        Application.DoEvents();

        Assert.Equal(first, transcript.GetCharIndexFromPosition(new Point(4, 4)));
    });

    [Fact]
    public void HistoryRecallsUniqueCommandsAndRestoresDraft() => Sta(() =>
    {
        using var panel = new CommandConsolePanel(() => false);
        var input = panel.Controls.Find("CommandInput", true).OfType<TextBox>().Single();
        panel.RecordHistory(["scene", "info", "My Game.gscn"]);
        panel.RecordHistory(["help"]);
        panel.RecordHistory(["scene", "info", "My Game.gscn"]);
        input.Text = "draft";
        panel.BrowseHistory(1);
        Assert.Equal("scene info \"My Game.gscn\"", input.Text);
        panel.BrowseHistory(1);
        Assert.Equal("help", input.Text);
        panel.BrowseHistory(1);
        Assert.Equal("help", input.Text);
        panel.BrowseHistory(-1);
        Assert.Equal("scene info \"My Game.gscn\"", input.Text);
        panel.BrowseHistory(-1);
        Assert.Equal("draft", input.Text);
    });

    [Fact]
    public void HistoryRecallCancelsPendingCompletion() => Sta(() =>
    {
        using var panel = new CommandConsolePanel(() => false);
        var input = panel.Controls.Find("CommandInput", true).OfType<TextBox>().Single();
        panel.RecordHistory(["help"]);
        input.Text = "draft";
        Assert.True(panel.CompletionRequested);
        panel.BrowseHistory(1);
        Assert.Equal("help", input.Text);
        Assert.False(panel.CompletionRequested);
        panel.BrowseHistory(-1);
        Assert.Equal("draft", input.Text);
        Assert.False(panel.CompletionRequested);
    });

    [Fact]
    public void UnmatchedHistorySearchCannotOverwriteDraft() => Sta(() =>
    {
        using var panel = new CommandConsolePanel(() => false);
        var input = panel.Controls.Find("CommandInput", true).OfType<TextBox>().Single();
        panel.RecordHistory(["help"]);
        input.Text = "original draft";
        panel.BeginHistorySearch();
        input.Text = "no matching history";
        panel.BrowseHistory(1);
        panel.BrowseHistory(-1);
        Assert.Equal("no matching history", input.Text);
        panel.DismissCompletion();
        Assert.Equal("original draft", input.Text);
        Assert.False(panel.CompletionRequested);
    });

    [Fact]
    public void BuilderUpdatesPreviewAndEnforcesDraftAndExecutionGates() => Sta(() =>
    {
        using var json = JsonDocument.Parse("""
            {
              "groups": [],
              "commands": [
                {
                  "name": "inspect", "description": "Inspect files", "effect": "readOnly", "studioAllowed": true,
                  "arguments": [
                    {"name":"file","template":"<file>","description":"File","position":0,"required":true,
                     "takesValue":true,"valueOptional":false,"repeatable":false,"sensitive":false,
                     "kind":"file","valueType":"string","choices":[],"extensions":[".gaf"],"defaultValue":null}
                  ],
                  "options": [
                    {"name":"--password","template":"--password","description":"Password","position":null,
                     "required":false,"takesValue":true,"valueOptional":false,"repeatable":false,"sensitive":true,
                     "kind":"secret","valueType":"string","aliases":["--password"],"choices":[],"extensions":[],"defaultValue":null}
                  ]
                },
                {"name":"modify","description":"Modify files","effect":"mutating","studioAllowed":false,"arguments":[],"options":[]},
                {"name":"save","description":"Save files","effect":"mutating","studioAllowed":true,"arguments":[],"options":[]}
              ]
            }
            """);
        var catalog = new CliCatalogSnapshot("test", 1, json.RootElement.Clone());
        using var builder = new CommandBuilderForm(Path.GetTempPath(), "inspect", _ => Task.FromResult(catalog));
        builder.SetCatalog(catalog, "inspect");
        var preview = builder.Controls.Find("CommandBuilderPreview", true).OfType<TextBox>().Single();
        var command = builder.Controls.Find("CommandBuilderCommand", true).OfType<ComboBox>().Single();
        var insert = builder.Controls.Find("CommandBuilderInsert", true).OfType<Button>().Single();
        var execute = builder.Controls.Find("CommandBuilderExecute", true).OfType<Button>().Single();
        var feedback = builder.Controls.Find("CommandBuilderFeedback", true).OfType<Label>().Single();
        var edit = builder.Controls.Find("CommandBuilderEdit", true).OfType<CheckBox>().Single();
        Assert.False(insert.Enabled);
        Assert.False(execute.Enabled);
        Assert.Empty(builder.Controls.Find("--password", true));
        var file = builder.Controls.Find("file", true).OfType<TextBox>().Single();
        file.Text = "My Game.gaf";
        Assert.Equal("inspect \"My Game.gaf\"", preview.Text);
        Assert.True(insert.Enabled);
        Assert.True(execute.Enabled);
        Assert.Equal(MessageColors.For(MessageSeverity.Info), feedback.ForeColor);
        edit.Checked = true;
        preview.Text = "inspect file.gaf --password secret";
        Assert.Equal(MessageColors.For(MessageSeverity.Error), feedback.ForeColor);
        Assert.False(insert.Enabled);
        Assert.False(execute.Enabled);
        preview.Text = "save";
        Assert.True(execute.Enabled);
        Assert.Equal(MessageColors.For(MessageSeverity.Warning), feedback.ForeColor);
        preview.Text = "modify";
        Assert.Equal(MessageColors.For(MessageSeverity.Warning), feedback.ForeColor);
        Assert.True(insert.Enabled);
        Assert.False(execute.Enabled);
        command.SelectedIndex = 1;
        Assert.Equal("modify", preview.Text);
        Assert.True(preview.ReadOnly);
        Assert.True(insert.Enabled);
        Assert.False(execute.Enabled);
    });

    [Fact]
    public void ResourceDraftsPreserveExactPackedIdentityAndNeverCommit()
    {
        string directory = Path.GetTempPath();
        string archive = Path.Combine(directory, "my game.gaf");
        var location = new AssetLocation(AssetTypes.SceneDefinition, archive, "world one");
        Assert.Equal(new[] { "scene", "info", archive, "--entry", "world one", "--root", directory },
            ConsoleResourceCommands.Create(location, directory, "Inspect"));
        Assert.Equal(new[] { "assets", "references", "--scope", directory, "--target", archive,
            "--entry", "world one", "--type", "SceneDefinition" },
            ConsoleResourceCommands.Create(location, directory, "References"));
        Assert.Equal(new[] { "assets", "diagnostics", "--scope", directory, "--target", archive,
            "--entry", "world one", "--type", "SceneDefinition" },
            ConsoleResourceCommands.Create(location, directory, "Diagnostics"));
        Assert.Equal(new[] { "assets", "diagnostics", "--scope", directory },
            ConsoleResourceCommands.Create(location, directory, "Project diagnostics"));
        var deletion = ConsoleResourceCommands.Create(location, directory, "Delete preview");
        Assert.Equal(new[] { "assets", "delete", archive, "--scope", directory,
            "--source-entry", "world one", "--type", "SceneDefinition" }, deletion);
        Assert.DoesNotContain("--commit", deletion);
        var loose = new AssetLocation(AssetTypes.Misc, Path.Combine(directory, "image.png"));
        Assert.Equal("delete", ConsoleResourceCommands.Create(loose, directory, "Delete preview")[1]);
    }

    [Fact]
    public void WholeArchiveReferencesUseArchiveScope()
    {
        string directory = Path.GetTempPath();
        string archive = Path.Combine(directory, "my game.gaf");
        var location = new AssetLocation(AssetTypes.Misc, archive);
        Assert.Equal(new[] { "assets", "references", "--scope", archive },
            ConsoleResourceCommands.Create(location, directory, "References"));
        Assert.Equal(new[] { "assets", "diagnostics", "--scope", directory, "--target", archive },
            ConsoleResourceCommands.Create(location, directory, "Diagnostics"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ResourceTransfersDraftExactInspectCommandsWithoutExecuting(bool packed) => Sta(() =>
    {
        string directory = Path.Combine(Path.GetTempPath(), "ConsoleTransfer-" + Guid.NewGuid());
        Directory.CreateDirectory(directory);

        try
        {
            using var panel = new CommandConsolePanel(() => false);
            panel.SetWorkingDirectory(directory);
            var input = panel.Controls.Find("CommandInput", true).OfType<TextBox>().Single();
            var transcript = Transcript(panel);
            string originalTranscript = transcript.Text;

            foreach (var (type, extension) in new[]
                     {
                         (AssetTypes.TilesheetDefinition, "gts"),
                         (AssetTypes.AnimationDefinition, "gani"),
                         (AssetTypes.SpriteDefinition, "gspr")
                     })
            {
                string path = Path.Combine(directory, packed ? "resources.gaf" : "resource." + extension);
                File.WriteAllText(path, "saved content");
                var location = new AssetLocation(type, path, packed ? "nested/member." + extension : null);
                var address = new ResourceAddress(location, "selected.member");

                ResourceDragData source = type switch
                {
                    AssetTypes.TilesheetDefinition => new ResourceDragData<TilesheetFrameDrag>(new(address, "region", 1, 2)),
                    AssetTypes.AnimationDefinition => new ResourceDragData<AnimationDrag>(new(address)),
                    _ => new ResourceDragData<SpriteTemplateDrag>(new(address, new object(), 0), allowSavedTemplateTransfer: true)
                };

                string format = type == AssetTypes.AnimationDefinition
                    ? ResourceDragData.AnimationTransferFormat
                    : ResourceDragData.ResourceTransferFormat;
                Assert.True(source.TryGetData<string>(format, out var json));

                foreach (Control target in new Control[] { panel, input, transcript })
                {
                    input.Text = "untouched draft";

                    foreach (string phase in new[] { "Enter", "Over", "Drop" })
                    {
                        var args = new DragEventArgs(new DataObject(format, json), 0, 0, 0,
                            DragDropEffects.Copy, DragDropEffects.None);
                        typeof(Control).GetMethod("OnDrag" + phase,
                            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                            .Invoke(target, [args]);
                        Assert.Equal(DragDropEffects.Copy, args.Effect);
                    }

                    Assert.Equal(string.Join(' ', ConsoleResourceCommands.Create(location, directory, "Inspect")
                        .Select(ConsoleCompletion.Quote)), input.Text);
                    Assert.Equal(originalTranscript, transcript.Text);

                    var rejected = new DragEventArgs(new DataObject(format, json), 0, 0, 0,
                        DragDropEffects.Move, DragDropEffects.None);
                    input.Text = "retain this draft";
                    typeof(Control).GetMethod("OnDragDrop",
                        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                        .Invoke(target, [rejected]);
                    Assert.Equal(DragDropEffects.None, rejected.Effect);
                    Assert.Equal("retain this draft", input.Text);
                }
            }
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    });

    [Fact]
    public void NativeDraftsUseWorkingRootOnlyForContainedSupportedDocuments()
    {
        string directory = Path.Combine(Path.GetTempPath(), "project");
        string nested = Path.Combine(directory, "audio", "music.gsnd");
        string outside = Path.Combine(Path.GetTempPath(), "project-other", "music.gsnd");
        string tilesheet = Path.Combine(directory, "tiles.gts");
        Assert.Equal(new[] { "audio", "validate", nested, "--root", directory },
            ConsoleResourceCommands.Create(new AssetLocation(AssetTypes.AudioDefinition, nested), directory, "Validate"));
        Assert.Equal(new[] { "audio", "info", outside },
            ConsoleResourceCommands.Create(new AssetLocation(AssetTypes.AudioDefinition, outside), directory, "Inspect"));
        Assert.Equal(new[] { "tilesheet", "validate", tilesheet },
            ConsoleResourceCommands.Create(new AssetLocation(AssetTypes.TilesheetDefinition, tilesheet), directory, "Validate"));
        Assert.Equal(new[] { "assets", "diagnostics", "--scope", directory, "--target", nested },
            ConsoleResourceCommands.Create(new AssetLocation(AssetTypes.AudioDefinition, nested), directory, "Diagnostics"));
        Assert.Equal(new[] { "assets", "diagnostics", "--scope", Path.GetDirectoryName(outside)!, "--target", outside },
            ConsoleResourceCommands.Create(new AssetLocation(AssetTypes.AudioDefinition, outside), directory, "Diagnostics"));
        Assert.False(ConsoleResourceCommands.SupportsDiagnostics(new(AssetTypes.Image, Path.Combine(directory, "image.png"))));
    }

    private static RichTextBox Transcript(Control control) =>
        control.Controls.Find("CommandTranscript", true).OfType<RichTextBox>().Single();

    [DllImport("user32.dll", EntryPoint = "SendMessageW")]
    private static extern nint SendMessage(nint window, int message, nint wParam, nint lParam);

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
        })
        { IsBackground = true };

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(30)), "Console UI test timed out.");

        if (error is not null)
            ExceptionDispatchInfo.Capture(error).Throw();
    }
}
