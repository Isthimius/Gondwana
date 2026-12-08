using System.ComponentModel;
using System.Globalization;
using System.Text.Json;

namespace Gondwana.Tooling.Studio.Shared.WinForms;

internal interface IAnimationKeySource
{
    IEnumerable<string> AnimationKeys { get; }
}

/// <summary>Nullable logical keys shared by scene and sprite property adapters.</summary>
internal sealed class AnimationKeyConverter : StringConverter
{
    public override bool GetStandardValuesSupported(ITypeDescriptorContext? context) => true;

    public override bool GetStandardValuesExclusive(ITypeDescriptorContext? context) => true;

    public override StandardValuesCollection GetStandardValues(ITypeDescriptorContext? context)
    {
        var keys = (context?.Instance as IAnimationKeySource)?.AnimationKeys ?? [];
        var current = context?.Instance is { } instance
            ? context.PropertyDescriptor?.GetValue(instance) as string
            : null;

        // Keep unresolved assignments selectable and visible until the author clears them.
        return new(new string?[] { null }.Concat(keys.Append(current)
            .Where(key => !string.IsNullOrWhiteSpace(key))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase)).ToArray());
    }

    public override object? ConvertFrom(ITypeDescriptorContext? context, CultureInfo? culture, object value)
    {
        if (value is string text)
        {
            if (string.IsNullOrWhiteSpace(text) || text == "(none)")
                return null;

            if (text.StartsWith('"'))
                return JsonSerializer.Deserialize<string>(text);
        }

        return base.ConvertFrom(context, culture, value);
    }

    public override object? ConvertTo(ITypeDescriptorContext? context, CultureInfo? culture, object? value, Type destinationType)
    {
        if (destinationType == typeof(string))
        {
            if (value is null)
                return "(none)";

            // Quoting is reversible even for keys which themselves begin with a quote.
            if (value is string text && (text == "(none)" || text.StartsWith('"')))
                return JsonSerializer.Serialize(text);
        }

        return base.ConvertTo(context, culture, value, destinationType);
    }
}
