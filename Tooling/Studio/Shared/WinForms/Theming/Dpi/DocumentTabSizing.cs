namespace Gondwana.Tooling.Studio.Shared.WinForms.Dpi;

/// <summary>Logical dimensions for outer document tabs, independent of editor pane tabs and navigation preferences.</summary>
public static class DocumentTabSizing
{
    public const int TabHeight = 32;
    public const int MaximumTabWidth = 300;
    public const int FileIconSize = 16;
    public const int IconTextGap = 6;
    public const int HorizontalPadding = 8;
    public const int CloseIconSize = 12;
    public const string FontFamilyName = "Segoe UI";
    public const float FontPoints = 11f;

    /// <summary>Converts each logical dimension directly to device pixels at the effective control DPI.</summary>
    /// <remarks>Font size remains in points and must not be scaled a second time.</remarks>
    public static DocumentTabMetrics ForDpi(int dpi) => new(
        ToolbarSizing.Pixels(TabHeight, dpi),
        ToolbarSizing.Pixels(MaximumTabWidth, dpi),
        ToolbarSizing.Pixels(FileIconSize, dpi),
        ToolbarSizing.Pixels(IconTextGap, dpi),
        ToolbarSizing.Pixels(HorizontalPadding, dpi),
        ToolbarSizing.Pixels(CloseIconSize, dpi));
}

/// <summary>Device-pixel geometry for the outer document tab renderer.</summary>
public readonly record struct DocumentTabMetrics(
    int TabHeight,
    int MaximumTabWidth,
    int FileIconSize,
    int IconTextGap,
    int HorizontalPadding,
    int CloseIconSize);
