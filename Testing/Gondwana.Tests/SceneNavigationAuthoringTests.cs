using Gondwana.Scenes.GSCN;
using Gondwana.Tooling.Scenes.Editing;

namespace Gondwana.Tests;

public sealed class SceneNavigationAuthoringTests
{
    [Fact]
    public void RenameUpdatesOnlyExplicitProfileReferencesAsOneUndoStep()
    {
        using var document = SceneDocument.Create(Path.GetTempPath());
        var layer = document.AddLayer();
        var rules = new SceneNavigationRules(document, key => key == "scout" ? "Infantry" : null);
        var profile = rules.Add(" Infantry ");
        var explicitUse = new SpriteOverrideDefinition { NavigationProfileName = "INFANTRY" };
        var cleared = new SpriteOverrideDefinition { NavigationProfileName = null };
        layer.Sprites.Add(new() { TemplateKey = "archer", Overrides = explicitUse });
        layer.Sprites.Add(new() { TemplateKey = "scout", Overrides = cleared });
        document.History.ResetSaved();

        Assert.Throws<ArgumentException>(() => rules.Add("inFANtry"));
        Assert.Throws<ArgumentException>(() => rules.Add("  "));
        Assert.Throws<InvalidOperationException>(() => rules.Remove(profile));
        Assert.False(document.IsDirty);

        rules.Rename(profile, "Guard");
        Assert.Equal("Guard", profile.Name);
        Assert.Equal("Guard", explicitUse.NavigationProfileName);
        Assert.True(cleared.NavigationProfileNameSpecified);
        Assert.Null(cleared.NavigationProfileName);
        document.History.Undo();
        Assert.Equal("Infantry", profile.Name);
        Assert.Equal("INFANTRY", explicitUse.NavigationProfileName);
        Assert.False(document.IsDirty);

        layer.Sprites.Add(new() { TemplateKey = "scout" });
        Assert.Contains("scout", Assert.Throws<InvalidOperationException>(() => rules.Rename(profile, "Guard")).Message);
        Assert.Equal("Infantry", profile.Name);
        Assert.Equal("INFANTRY", explicitUse.NavigationProfileName);
        Assert.Null(layer.Sprites[^1].Overrides);
        Assert.False(document.IsDirty);
        Assert.Empty(rules.InheritedPlacementErrors());

        var missing = new SceneNavigationRules(document, _ => "Unknown");
        Assert.Contains("inherits unknown navigation profile 'Unknown'", Assert.Single(missing.InheritedPlacementErrors()));
    }

    [Fact]
    public void RulesIgnoreCaseAndUndoRestoresAccessAndCostTogether()
    {
        using var document = SceneDocument.Create(Path.GetTempPath());
        var rules = new SceneNavigationRules(document);
        var profile = rules.Add("Scout");
        rules.SetRule(profile, " Mud ", blocked: false, cost: 2.5);
        document.History.ResetSaved();

        Assert.Throws<ArgumentException>(() => rules.SetRule(profile, "", blocked: true));
        Assert.Throws<ArgumentException>(() => rules.SetRule(profile, "Mud", blocked: false, cost: 0.75));
        Assert.Throws<ArgumentException>(() => rules.SetRule(profile, "Mud", blocked: false, cost: double.NaN));
        Assert.False(document.IsDirty);
        rules.SetRule(profile, "MUD", blocked: true);
        var rule = Assert.Single(profile.Rules);
        Assert.True(rule.Blocked);
        Assert.Equal("Mud", rule.Terrain);

        document.History.Undo();
        Assert.False(rule.Blocked);
        Assert.Equal(2.5, rule.Cost);
        Assert.False(document.IsDirty);
        document.History.Redo();
        Assert.True(rule.Blocked);

        rules.ClearRule(profile, "mud");
        Assert.Empty(profile.Rules);
        document.History.Undo();
        Assert.Same(rule, Assert.Single(profile.Rules));
        rules.Remove(profile);
        Assert.Empty(document.Definition.NavigationProfiles);
        document.History.Undo();
        Assert.Same(profile, Assert.Single(document.Definition.NavigationProfiles));

        document.AddDefinition();
        Assert.Throws<InvalidOperationException>(() => rules.Rename(profile, "Wrong scene"));
        Assert.Empty(document.Definition.NavigationProfiles);
        Assert.Equal("Scout", profile.Name);
    }
}
