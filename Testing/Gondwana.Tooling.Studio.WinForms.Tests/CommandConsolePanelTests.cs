using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using Gondwana.Tooling.Studio.Core.Commands;
using Gondwana.Tooling.Studio.WinForms.Panels;

namespace Gondwana.Tooling.Studio.WinForms.Tests;

public sealed class CommandConsolePanelTests
{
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
