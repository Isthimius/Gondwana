using System.ComponentModel;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;

namespace Gondwana.Tooling.Studio.WinForms.Tests;

public sealed partial class CompositionTests
{
    [Fact]
    public void MessageColorsSurviveInitialThemingAndParentEnableChanges() => RunSta(_ =>
    {
        using var parent = new Panel();
        var marker = new object();
        var label = new Label { Text = "Failure", Tag = marker };
        parent.Controls.Add(label);
        MessageColors.SetSeverity(label, MessageSeverity.Error);
        ToolingAppearance.Apply(parent);
        Assert.Equal(MessageColors.For(MessageSeverity.Error), label.ForeColor);
        parent.Enabled = false;
        Assert.Equal(ToolingAppearance.Palette.DisabledForeground, label.ForeColor);
        MessageColors.SetSeverity(label, MessageSeverity.Info);
        parent.Enabled = true;
        Assert.Equal(MessageColors.For(MessageSeverity.Info), label.ForeColor);
        MessageColors.SetSeverity(label, MessageSeverity.Normal);
        Assert.Equal(ToolingAppearance.Palette.Foreground, label.ForeColor);
        Assert.Same(marker, label.Tag);
    });

    [Fact]
    public void StatusResultsSurvivePollingAndResetWhenSwitchingEditors() => RunSta(_ =>
    {
        using var editor = new MessageTestEditor();
        Control? active = editor;
        using var bar = new ApplicationStatusBar(() => active);
        bar.RefreshStatus();
        ToolingAppearance.Apply(bar);
        var message = bar.Items[0];
        var context = bar.Items[1];
        Assert.Equal(MessageColors.For(MessageSeverity.Warning), message.ForeColor);
        Assert.Equal(ToolingAppearance.Palette.Foreground, context.ForeColor);
        Assert.Equal("3 assets", context.Text);

        bar.Report("Saved: error.gaf");
        bar.RefreshStatus();
        Assert.Equal(MessageColors.For(MessageSeverity.Success), message.ForeColor);
        bar.Report("Error: Save failed");
        Assert.Equal(MessageColors.For(MessageSeverity.Error), message.ForeColor);
        bar.Report("error.gaf");
        Assert.Equal(ToolingAppearance.Palette.Foreground, message.ForeColor);

        editor.Severity = MessageSeverity.Error;
        bar.RefreshStatus();
        Assert.Equal(MessageColors.For(MessageSeverity.Error), message.ForeColor);
        active = null;
        bar.RefreshStatus();
        Assert.Equal("Ready", message.Text);
        Assert.Equal(ToolingAppearance.Palette.Foreground, message.ForeColor);
        Assert.Equal(string.Empty, context.Text);
    });

    private sealed class MessageTestEditor : Control, IEditorStatusSource
    {
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        internal MessageSeverity Severity { get; set; } = MessageSeverity.Warning;
        public string StatusContext => "3 assets";
        public string StatusMessage => "Review diagnostics";
        public MessageSeverity StatusSeverity => Severity;
    }
}
