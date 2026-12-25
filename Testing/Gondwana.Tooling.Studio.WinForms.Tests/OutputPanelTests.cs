using System.Globalization;
using System.Runtime.ExceptionServices;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;
using Gondwana.Tooling.Studio.ViewModels;
using Gondwana.Tooling.Studio.WinForms.Panels;

namespace Gondwana.Tooling.Studio.WinForms.Tests;

/// <summary>Regression tests for Output severity detection and RichTextBox rendering.</summary>
public sealed class OutputPanelTests
{
    [Theory]
    [InlineData("13:14:15 Error: Cannot save.", "Error")]
    [InlineData("13:14:15 [ERROR] Cannot save.", "Error")]
    [InlineData("13:14:15 Fatal: Cannot load.", "Error")]
    [InlineData("13:14:15 CRITICAL: Cannot load.", "Error")]
    [InlineData("13:14:15 Warning: Missing reference.", "Warning")]
    [InlineData("13:14:15 [WARN] Missing reference.", "Warning")]
    [InlineData("13:14:15   warn: Indented warning.", "Warning")]
    [InlineData("13:14:15 Info: Validation passed.", "Info")]
    [InlineData("13:14:15 [IMPORTANT] Working directory changed.", "Info")]
    [InlineData("13:14:15 Success: Saved project.", "Success")]
    [InlineData("13:14:15 [SUCCESS] Exported file.", "Success")]
    [InlineData("13:14:15 Saved success.gscn", "Normal")]
    [InlineData("13:14:15 Opened errors.gscn", "Normal")]
    [InlineData("13:14:15 Imported warning-texture.png", "Normal")]
    [InlineData("13:14:15 Validation passed.", "Normal")]
    public void RecognizesOnlyLeadingSeverityMarkers(string line, string expected) =>
        Assert.Equal(expected, OutputPanel.Classify(line).ToString());

    [Theory]
    [InlineData(".")]
    [InlineData("::")]
    public void RecognizesTimestampsUsingCurrentCultureSeparator(string separator)
    {
        var previousCulture = CultureInfo.CurrentCulture;
        var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        culture.DateTimeFormat.TimeSeparator = separator;

        try
        {
            CultureInfo.CurrentCulture = culture;
            var vm = new OutputViewModel();
            vm.Log("Error: Unable to save");
            var line = Assert.Single(vm.Lines);
            var timestamp = line[..line.IndexOf(' ')];
            Assert.Equal(3, timestamp.Split(separator, StringSplitOptions.None).Length);
            Assert.EndsWith(" Error: Unable to save", line);
            Assert.Equal(MessageSeverity.Error, OutputPanel.Classify(line));
            // Previously logged colon-based lines remain recognizable even after changing culture.
            Assert.Equal(MessageSeverity.Warning, OutputPanel.Classify("13:14:15 Warning: Missing reference."));
        }
        finally
        {
            CultureInfo.CurrentCulture = previousCulture;
        }
    }

    [Theory]
    [InlineData(ToolingTheme.Dark)]
    [InlineData(ToolingTheme.DarkBlue)]
    [InlineData(ToolingTheme.Light)]
    public void SeverityColorsRemainLegibleInAllThemes(ToolingTheme theme)
    {
        var palette = ToolingPalette.For(theme);
        Assert.Equal(palette.Foreground, MessageColors.For(MessageSeverity.Normal, theme));

        foreach (var severity in new[] { MessageSeverity.Warning, MessageSeverity.Error, MessageSeverity.Info, MessageSeverity.Success })
        {
            var color = MessageColors.For(severity, theme);
            Assert.NotEqual(palette.Foreground, color);
            Assert.True(Contrast(color, palette.Background) >= 4.5, $"{theme} {severity} background contrast");
            Assert.True(Contrast(color, palette.Surface) >= 4.5, $"{theme} {severity} surface contrast");
        }
    }

    [Fact]
    public void ExistingAndAppendedLinesGetIndependentColorsAndResetsRebuildThem() => Sta(() =>
    {
        var vm = new OutputViewModel();
        vm.Log("Normal message");
        vm.Log("Warning: Preview incomplete");
        using var panel = new OutputPanel(vm);
        var box = Assert.IsType<RichTextBox>(Assert.Single(panel.Controls));

        AssertLineColor("Normal message", MessageSeverity.Normal);
        AssertLineColor("Warning: Preview incomplete", MessageSeverity.Warning);

        vm.Log("Error: Unable to save");
        vm.Log("Info: Scan completed");
        AssertLineColor("Error: Unable to save", MessageSeverity.Error);
        AssertLineColor("Info: Scan completed", MessageSeverity.Info);
        AssertLineColor("Normal message", MessageSeverity.Normal);

        // An insertion in the middle must repaint subsequent entries instead of appending.
        vm.Lines.Insert(1, "12:00:00 [WARN] Inserted warning");
        AssertLineColor("Inserted warning", MessageSeverity.Warning);
        AssertLineColor("Error: Unable to save", MessageSeverity.Error);

        vm.Lines.Clear();
        vm.Log("Error: Fresh state");
        Assert.DoesNotContain("Preview incomplete", box.Text);
        AssertLineColor("Fresh state", MessageSeverity.Error);

        void AssertLineColor(string needle, MessageSeverity severity)
        {
            int index = box.Text.IndexOf(needle, StringComparison.Ordinal);
            Assert.True(index >= 0, $"Missing: {needle}");
            box.Select(index, needle.Length);
            Assert.Equal(MessageColors.For(severity, ToolingAppearance.Current), box.SelectionColor);
        }
    });

    [Fact]
    public void SeverityColorsSurviveThemingAndOwnerDisableEnableCycle() => Sta(() =>
    {
        var vm = new OutputViewModel();
        List<(string Message, MessageSeverity Severity)> messages =
        [
            ("Opened island.gscn", MessageSeverity.Normal),
            ("Info: Working directory selected", MessageSeverity.Info),
            ("Warning: Preview incomplete", MessageSeverity.Warning),
            ("Success: Saved island.gscn", MessageSeverity.Success),
            ("Error: Unable to load source", MessageSeverity.Error)
        ];

        foreach (var message in messages)
            vm.Log(message.Message);

        using var owner = new Form();
        using var panel = new OutputPanel(vm);
        owner.Controls.Add(panel);
        var box = Assert.IsType<RichTextBox>(Assert.Single(panel.Controls));
        _ = owner.Handle;
        _ = box.Handle;
        ToolingAppearance.Apply(owner);
        AssertTextAndColors();

        // Workspace startup and refresh disable the shell while output continues.
        owner.Enabled = false;
        Assert.False(box.Enabled);
        messages.Add(("Warning: Dependency unavailable during loading", MessageSeverity.Warning));
        vm.Log(messages[^1].Message);
        owner.Enabled = true;
        Assert.True(box.Enabled);
        messages.Add(("Info: Refresh completed", MessageSeverity.Info));
        vm.Log(messages[^1].Message);
        ToolingAppearance.Apply(owner);
        AssertTextAndColors();

        void AssertTextAndColors()
        {
            Assert.Equal(string.Join("\n", vm.Lines) + "\n", box.Text.ReplaceLineEndings("\n"));

            foreach (var message in messages)
            {
                int index = box.Text.IndexOf(message.Message, StringComparison.Ordinal);
                Assert.True(index >= 0, $"Missing: {message.Message}");
                box.Select(index, message.Message.Length);
                Assert.Equal(MessageColors.For(message.Severity, ToolingAppearance.Current), box.SelectionColor);
            }
        }
    });

    [Fact]
    public void MultipleQueuedWorkerAddsDoNotDuplicateRenderedLines() => Sta(() =>
    {
        var vm = new OutputViewModel();
        using var panel = new OutputPanel(vm);
        var box = Assert.IsType<RichTextBox>(Assert.Single(panel.Controls));
        _ = box.Handle; // Force a UI-thread handle before posting from another thread.
        vm.Log("Info: Existing line");

        // Block the UI thread until both callbacks have been posted, then pump them together.
        Task.Run(() =>
        {
            vm.Log("Warning: First queued line");
            vm.Log("Error: Second queued line");
        }).GetAwaiter().GetResult();

        Application.DoEvents();

        // Compare entire line sequences, not just occurrence counts: stale callbacks used
        // to append the second line twice after the first callback rebuilt the full view.
        var displayed = box.Text.Replace("\r\n", "\n", StringComparison.Ordinal)
            .TrimEnd('\n').Split('\n');

        Assert.Equal(vm.Lines, displayed);
        int warning = box.Text.IndexOf("Warning:", StringComparison.Ordinal);
        int error = box.Text.IndexOf("Error:", StringComparison.Ordinal);
        Assert.True(warning >= 0);
        Assert.True(error > warning);
        box.Select(warning, "Warning:".Length);
        Assert.Equal(MessageColors.For(MessageSeverity.Warning, ToolingAppearance.Current), box.SelectionColor);
        box.Select(error, "Error:".Length);
        Assert.Equal(MessageColors.For(MessageSeverity.Error, ToolingAppearance.Current), box.SelectionColor);
    });

    private static double Contrast(Color a, Color b)
    {
        static double L(Color c)
        {
            static double F(byte v)
            {
                double n = v / 255d;
                return n <= .04045 ? n / 12.92 : Math.Pow((n + .055) / 1.055, 2.4);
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
