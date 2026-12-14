using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Scenes.GSCN;
using Gondwana.Tooling.Scenes.Editing;

namespace Gondwana.Tooling.Studio.Scenes.WinForms.Tests;

public sealed partial class SceneEditorTests
{
    [Fact]
    public void SwitchingBetweenInheritedMachineLocalStatesAndCycleKeepsPlacementPlayable()
    {
        using var doc = SceneDocument.Create(Path.GetTempPath());
        var layer = doc.AddLayer();
        var template = new SpriteDefinition { Key = "rooster", AnimationStateMachineKey = "movement", StartAnimation = true };
        var placement = new SpritePlacementDefinition { TemplateKey = template.Key, Overrides = new() { CurrentState = "Walk", StartAnimation = true } };
        layer.Sprites.Add(placement);
        var properties = new SpritePlacementProperties(doc, layer, placement, template);

        properties.AnimationKey = "peck";
        Assert.Null(properties.Effective.AnimationStateMachineKey);
        Assert.Null(properties.Effective.CurrentState);
        properties.ApplyStates(new(null, true, null, null, true));
        Assert.Equal("movement", properties.Effective.AnimationStateMachineKey);
        Assert.Null(properties.Effective.AnimationKey);
        properties.ApplyStates(new(null, false, ["Idle"], "Idle", false));
        Assert.False(properties.Effective.StartAnimation);
        Assert.Equal("Idle", properties.Effective.CurrentState);
        doc.History.Undo();
        Assert.Equal("movement", properties.Effective.AnimationStateMachineKey);
        Assert.True(properties.Effective.StartAnimation);
    }

    [Fact]
    public void EditingOtherPlacementPropertiesPreservesExplicitNullStateOverridesAndLocalNames()
    {
        var original = new SpritePlacementDefinition
        {
            TemplateKey = "actor",
            Overrides = new()
            { AnimationStateMachineKey = null, CurrentState = null, ValidStates = ["Idle"] }
        };
        var copy = SpritePlacementProperties.Clone(original);
        Assert.True(copy.Overrides!.AnimationStateMachineKeySpecified);
        Assert.True(copy.Overrides.CurrentStateSpecified);
        Assert.Null(copy.Overrides.AnimationStateMachineKey);
        Assert.Null(copy.Overrides.CurrentState);
        copy.Overrides.ValidStates!.Add("Run");
        Assert.Equal(["Idle"], original.Overrides.ValidStates);
    }
}
