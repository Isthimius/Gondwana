using System.Runtime.CompilerServices;

namespace Gondwana.Tooling.Studio.Shared.WinForms.Theming;

/// <summary>Meaning of a message, independent of its wording, theme or control.</summary>
public enum MessageSeverity { Normal, Info, Success, Warning, Error }

/// <summary>Shared message colors for Studio, its plugins and the standalone editors.</summary>
public static class MessageColors
{
    // Remember severity across first theme application and parent Enabled changes without
    // taking over a control's Tag, background, child controls or lifetime.
    private sealed record Style(MessageSeverity Severity);
    private static readonly ConditionalWeakTable<object, Style> Styles = new();
    private static readonly ConditionalWeakTable<ListBox, Func<int, MessageSeverity>> ListStyles = new();

    /// <summary>Returns the foreground for the running application's theme.</summary>
    public static Color For(MessageSeverity severity) => severity == MessageSeverity.Normal
        ? ToolingAppearance.Palette.Foreground
        : For(severity, ToolingAppearance.Current);

    /// <summary>Returns a foreground readable on both the background and surface of the specified theme.</summary>
    public static Color For(MessageSeverity severity, ToolingTheme theme)
    {
        bool light = theme == ToolingTheme.Light;

        return severity switch
        {
            MessageSeverity.Success => light ? Color.FromArgb(0, 116, 48) : Color.FromArgb(112, 214, 134),
            MessageSeverity.Info => light ? Color.FromArgb(0, 86, 173) : Color.FromArgb(114, 186, 255),
            MessageSeverity.Warning => light ? Color.FromArgb(143, 95, 0) : Color.FromArgb(255, 206, 99),
            MessageSeverity.Error => light ? Color.FromArgb(178, 34, 34) : Color.FromArgb(255, 111, 112),
            _ => ToolingPalette.For(theme).Foreground
        };
    }

    /// <summary>Styles a single message while retaining ordinary disabled-state theming.</summary>
    public static void SetSeverity(Control control, MessageSeverity severity)
    {
        Remember(control, severity);
        control.ForeColor = Foreground(control);
    }

    /// <summary>Styles a status or toolbar item, including items created before theming.</summary>
    public static void SetSeverity(ToolStripItem item, MessageSeverity severity)
    {
        Remember(item, severity);
        item.ForeColor = For(severity);
    }

    /// <summary>Sets the normal, unselected text color of a tree node.</summary>
    public static void SetSeverity(TreeNode node, MessageSeverity severity) =>
        node.ForeColor = severity == MessageSeverity.Normal ? Color.Empty : For(severity);

    /// <summary>Supplies the severity of a themed list row by current item index.</summary>
    public static void SetItemSeverity(ListBox list, Func<int, MessageSeverity> severity)
    {
        ListStyles.AddOrUpdate(list, severity);
        list.Invalidate();
    }

    private static void Remember(object target, MessageSeverity severity)
    {
        if (severity == MessageSeverity.Normal)
            Styles.Remove(target);
        else
            Styles.AddOrUpdate(target, new Style(severity));
    }

    internal static Color Foreground(Control control) => !control.Enabled
        ? ToolingAppearance.Palette.DisabledForeground
        : StyledColor(control, ToolingAppearance.Palette.Foreground);

    internal static Color StyledColor(object target, Color fallback) =>
        Styles.TryGetValue(target, out var style) ? For(style.Severity) : fallback;

    internal static Color ListForeground(ListBox list, int index) =>
        index >= 0 && index < list.Items.Count && ListStyles.TryGetValue(list, out var severity)
            ? For(severity(index)) : ToolingAppearance.Palette.Foreground;
}
