using Gondwana.Assets;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Sprites.Editing;

namespace Gondwana.Tooling.Studio.Sprites.WinForms.Tests;

public sealed class StateBindingTests
{
    [Fact]
    public void PackedMachineIdentityAndLocalStatesSurviveHistoryAndSaveAs()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            using var document = SpriteDocument.Create(root.FullName);
            document.Definition.Key = "rooster";
            document.ApplyStates(null, ["Idle", "Alert"], "Alert");
            var archive = Path.Combine(root.FullName, "actors.gaf");
            var machine = new StateMachineSource("movement", new(archive, AssetTypes.AnimationDefinition, "actors/rooster.gani"));
            document.ApplyStates(machine, [], "Walk");
            Assert.Equal("movement", document.Definition.AnimationStateMachineKey);
            Assert.Empty(document.Definition.ValidStates);
            document.History.Undo();
            Assert.Empty(document.Definition.AnimationSources);
            Assert.Equal(["Idle", "Alert"], document.Definition.ValidStates);
            Assert.Equal("Alert", document.Definition.CurrentState);
            document.History.Redo();
            var path = Path.Combine(root.FullName, "nested", "rooster.gspr");
            document.Save(path, allowInvalid: true);
            using var reopened = SpriteDocument.Open(path);
            var reference = Assert.Single(reopened.Definition.AnimationSources);
            Assert.True(reference.IsStateMachine);
            Assert.Equal(machine, StateMachineSource.From(reference, reopened.BaseDirectory));
            Assert.Equal("Walk", reopened.Definition.CurrentState);
            reopened.Definition.StartAnimation = true;
            reopened.ApplyStates(null, ["Idle"], "Idle");
            Assert.False(reopened.Definition.StartAnimation);
            reopened.History.Undo();
            Assert.True(reopened.Definition.StartAnimation);
            reopened.AssignAnimation(reopened.Definition, "peck");
            Assert.Null(reopened.Definition.AnimationStateMachineKey);
            reopened.History.Undo();
            Assert.Equal("movement", reopened.Definition.AnimationStateMachineKey);
        }
        finally { root.Delete(true); }
    }
}
