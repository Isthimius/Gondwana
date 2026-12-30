using System.ComponentModel;
using System.Globalization;
using System.Text.Json;

namespace Gondwana.Tooling.Studio.Scenes.WinForms;

/// <summary>Placement choices come from the active scene. Reset remains distinct from an explicit clear.</summary>
internal sealed class SceneNavigationProfileConverter : StringConverter
{
    private const string NoProfile = "(No profile)";

    public override bool GetStandardValuesSupported(ITypeDescriptorContext? context) => true;
    public override bool GetStandardValuesExclusive(ITypeDescriptorContext? context) => true;

    public override StandardValuesCollection GetStandardValues(ITypeDescriptorContext? context)
    {
        var instance = context?.Instance is object[] selection ? selection.FirstOrDefault() : context?.Instance;
        var names = new List<string> { string.Empty };

        if (instance is SpritePlacementProperties sprite)
        {
            foreach (var profile in sprite.Scene.NavigationProfiles)
            {
                if (!string.IsNullOrWhiteSpace(profile.Name))
                    names.Add(profile.Name);
            }
        }

        return new StandardValuesCollection(names);
    }

    // A real profile may be named "(No profile)". Quote it like other optional
    // keys in Studio, so the display label for clearing remains unambiguous.
    internal static string DisplayName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return NoProfile;

        return name == NoProfile || name.StartsWith('"') ? JsonSerializer.Serialize(name) : name;
    }

    public override object? ConvertTo(ITypeDescriptorContext? context, CultureInfo? culture, object? value, Type destinationType)
    {
        if (destinationType == typeof(string))
            return DisplayName(value as string);

        return base.ConvertTo(context, culture, value, destinationType);
    }

    public override object? ConvertFrom(ITypeDescriptorContext? context, CultureInfo? culture, object value)
    {
        if (value is string text)
        {
            if (text == NoProfile)
                return string.Empty;

            if (text.StartsWith('"'))
                return JsonSerializer.Deserialize<string>(text);
        }

        return base.ConvertFrom(context, culture, value);
    }
}
