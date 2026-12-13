using System.ComponentModel;
using Gondwana.Drawing.Sprites.GSPR;

namespace Gondwana.Tooling.Studio.Sprites.WinForms.Tests;

/// <summary>Guards the help shown for authored sprite properties.</summary>
public sealed class PropertyHelpTests
{
    [Fact]
    public void TemplatesSuggestBuiltInProfilesAndAcceptSceneNamesOrManagerDefault()
    {
        var model = new SpriteProperties(new SpriteDefinition());
        var field = TypeDescriptor.GetProperties(model)[nameof(model.CollisionProfileName)]!;
        Assert.True(field.Converter.GetStandardValuesSupported());
        Assert.False(field.Converter.GetStandardValuesExclusive());
        Assert.Equal(["World", "Actor", "Projectile", "Sensor"], field.Converter.GetStandardValues()!.Cast<string>());
        field.SetValue(model, "EnemySensor");
        Assert.Equal("EnemySensor", model.CollisionProfileName);
        field.SetValue(model, "");
        Assert.Null(model.CollisionProfileName);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SpritePropertiesHaveDescriptions(bool followFrame)
    {
        var model = new SpriteProperties(new SpriteDefinition { AdjustCollisionAreaByFrame = followFrame });

        foreach (PropertyDescriptor property in TypeDescriptor.GetProperties(model))
        {
            if (property.IsBrowsable)
                Assert.False(
                    string.IsNullOrWhiteSpace(property.Description),
                    $"SpriteProperties.{property.Name} must explain its effect.");
        }

        var properties = TypeDescriptor.GetProperties(model);
        Assert.Null(properties["RequireRegisteredTypes"]);
        Assert.Equal(followFrame, properties[nameof(SpriteProperties.AdjustCollisionArea)]!.IsReadOnly);
        Assert.Contains("pixels", properties[nameof(SpriteProperties.NudgeX)]!.Description);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SpritePropertiesAreGroupedByPurpose(bool followFrame)
    {
        var properties = TypeDescriptor.GetProperties(
            new SpriteProperties(new SpriteDefinition { AdjustCollisionAreaByFrame = followFrame }));

        foreach (PropertyDescriptor property in properties)
            if (property.IsBrowsable)
                Assert.NotEqual("Misc", property.Category);

        Assert.Equal("Identity", properties[nameof(SpriteProperties.Key)]!.Category);
        Assert.Equal("Source", properties[nameof(SpriteProperties.Frame)]!.Category);
        Assert.Equal("Animation", properties[nameof(SpriteProperties.AnimationKey)]!.Category);
        Assert.Equal("Rendering", properties[nameof(SpriteProperties.Rotation)]!.Category);
        Assert.Equal("Alignment", properties[nameof(SpriteProperties.NudgeX)]!.Category);
        Assert.Equal("Collision", properties[nameof(SpriteProperties.CollisionType)]!.Category);
    }
}
