namespace Gondwana.Tooling.Studio.Shared.WinForms;

/// <summary>Provides shared product names and artwork for Gondwana editor windows and dialogs.</summary>
public static class ToolingBranding
{
    internal const string GaniDisplayName = "Animations & State Machines";
    internal const string GaniFileFilter = GaniDisplayName + " (*.gani)|*.gani";

    // WinForms menus reserve a single ampersand for a keyboard mnemonic.
    internal static readonly string GaniMenuText = GaniDisplayName.Replace("&", "&&");

    private const string ResourceName = "Gondwana.Tooling.BrandingIcon";

    /// <summary>Creates a form-owned icon without accessing loose runtime files.</summary>
    public static Icon CreateIcon()
    {
        using var stream = typeof(ToolingBranding).Assembly.GetManifestResourceStream(ResourceName)
                           ?? throw new InvalidOperationException(
                               $"Missing embedded Gondwana icon resource: {ResourceName}.");

        return new Icon(stream);
    }
}
