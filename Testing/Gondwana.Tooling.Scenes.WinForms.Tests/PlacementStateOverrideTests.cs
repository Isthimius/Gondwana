using Gondwana.Scenes.GSCN;

namespace Gondwana.Tooling.Studio.Scenes.WinForms.Tests;

public sealed partial class SceneEditorTests
{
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
