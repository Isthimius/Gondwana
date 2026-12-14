using System.ComponentModel;
using System.Globalization;
using Gondwana.Scenes.GSCN;
using Gondwana.Tooling.Scenes.Editing;

namespace Gondwana.Tooling.Studio.Scenes.WinForms;

/// <summary>Scene assignments use the current scene's names. Empty is a choice only on tiles and sprites.</summary>
internal sealed class SceneProfileConverter(SceneDefinition? scene, SceneLayerDefinition? tileLayer) : StringConverter
{
    public SceneProfileConverter() : this(null, null) { }

    private (SceneDefinition Scene, string? EmptyLabel) Choices(ITypeDescriptorContext? context)
    {
        object? instance = context?.Instance is object[] selection ? selection.FirstOrDefault() : context?.Instance;
        if (instance is SpritePlacementProperties sprite)
            return (sprite.Scene, "Use sprite manager default");

        var (definition, layer) = instance switch
        {
            TilePropertyAdapter tile => tile.ProfileContext,
            BulkTilePropertiesDialog.Values bulk => bulk.ProfileContext,
            _ => (scene, tileLayer)
        };
        return (definition ?? new SceneDefinition(), layer is null ? null : $"Use layer default ({layer.DefaultTileCollisionProfile})");
    }

    public override bool GetStandardValuesSupported(ITypeDescriptorContext? context) => true;
    public override bool GetStandardValuesExclusive(ITypeDescriptorContext? context) => true;

    public override StandardValuesCollection GetStandardValues(ITypeDescriptorContext? context)
    {
        var (definition, emptyLabel) = Choices(context);
        var profiles = SceneCollisionRules.Profiles(definition);
        return new((emptyLabel is null ? profiles : profiles.Prepend(string.Empty)).ToArray());
    }

    public override object? ConvertTo(ITypeDescriptorContext? context, CultureInfo? culture, object? value, Type destinationType)
    {
        if (destinationType == typeof(string) && string.IsNullOrWhiteSpace(value as string))
        {
            if (value is null && context?.Instance is BulkTilePropertiesDialog.Values bulk &&
                bulk.Mixed.Contains(nameof(TilePropertyAdapter.CollisionProfileName)) &&
                !bulk.Edits.ContainsKey(nameof(TilePropertyAdapter.CollisionProfileName)))
                return string.Empty;

            return Choices(context).EmptyLabel ?? string.Empty;
        }
        return base.ConvertTo(context, culture, value, destinationType);
    }

    public override object? ConvertFrom(ITypeDescriptorContext? context, CultureInfo? culture, object value) =>
        value is string text && text == Choices(context).EmptyLabel ? string.Empty : base.ConvertFrom(context, culture, value);
}
