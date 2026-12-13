using System.Drawing;
using Gondwana.Assets;
using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Scenes.GSCN;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Scenes.Editing;
using Gondwana.Tooling.Tilesheets.Sources;

namespace Gondwana.Tests;

public sealed class SceneSpriteSourceHistoryTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "SceneSpriteSources_" + Guid.NewGuid().ToString("N"));

    public SceneSpriteSourceHistoryTests() => Directory.CreateDirectory(_root);

    public void Dispose() => Directory.Delete(_root, true);

    [Fact]
    public void SourceBatchPersistsWithoutPlacementsAndReplaysAsOneOperation()
    {
        using var document = SceneDocument.Create(_root);
        var loose = Address("actors.gspr", "guard");
        var packed = Address("actors.gaf", "scout", "nested/actors.gspr");
        document.History.ResetSaved();
        int changes = 0;
        document.Changed += (_, _) => changes++;

        Assert.Equal(2, document.AddSpriteSources([loose, packed, loose with { Member = "GUARD", FieldPath = "Frame" }]));
        Assert.Equal(1, changes);
        Assert.True(document.IsDirty);
        Assert.Empty(document.Definition.Layers.SelectMany(layer => layer.Sprites));
        var sources = document.Definition.SpriteSources.ToArray();
        Assert.Equal([loose, packed], sources.Select(source => AuthoringResourceResolver.SceneSpriteSource(source, _root)));
        document.History.Undo();
        Assert.Empty(document.Definition.SpriteSources);
        Assert.False(document.IsDirty);
        document.History.Redo();
        Assert.Equal(sources, document.Definition.SpriteSources);

        string scenePath = Path.Combine(_root, "scene.gscn");
        document.Save(scenePath);
        using var reopened = SceneDocument.Open(scenePath);
        Assert.Equal([loose, packed], reopened.Definition.SpriteSources.Select(source =>
            AuthoringResourceResolver.SceneSpriteSource(source, reopened.BaseDirectory)));
        Assert.Empty(reopened.Definition.Layers.SelectMany(layer => layer.Sprites));
        Assert.False(document.AddSpriteSource(loose with { Member = "GUARD" }));
        Assert.False(document.IsDirty);
    }

    [Fact]
    public void ConflictingOrInvalidBatchDoesNotPartiallyRegisterSources()
    {
        using var document = SceneDocument.Create(_root);
        var existing = Address("actors.gaf", "guard", "first.gspr");
        Assert.True(document.AddSpriteSource(existing));
        document.History.ResetSaved();
        var previous = Assert.Single(document.Definition.SpriteSources);
        var added = Address("other.gspr", "scout");
        var conflict = Address("actors.gaf", "GUARD", "second.gspr");

        Assert.Throws<InvalidDataException>(() => document.AddSpriteSources([added, conflict]));
        Assert.Throws<InvalidDataException>(() => document.AddSpriteSources([added, added with
        {
            Location = new AssetLocation(AssetTypes.SpriteDefinition, Path.Combine(_root, "different.gspr"))
        }]));
        Assert.Throws<ArgumentException>(() => document.AddSpriteSources([added, new ResourceAddress(
            new AssetLocation(AssetTypes.AnimationDefinition, Path.Combine(_root, "wrong.gani")), "walk")]));
        Assert.Throws<ArgumentException>(() => document.AddSpriteSource(existing with { Member = null }));
        Assert.Same(previous, Assert.Single(document.Definition.SpriteSources));
        Assert.False(document.IsDirty);
        Assert.False(document.History.CanUndo);
    }

    [Fact]
    public void RemovalCountsHiddenLayersAndNeverRemovesPlacementsOrSourceFiles()
    {
        using var document = SceneDocument.Create(_root);
        var visible = document.AddLayer();
        var hidden = document.AddLayer();
        hidden.Visible = false;
        var address = Address("actors.gspr", "guard");
        File.WriteAllText(address.Location.Path, "source content");
        var first = document.PlaceTemplate(visible, address, new(1, 2));
        var second = document.PlaceTemplate(hidden, address with { Member = "GUARD" }, new(3, 4));
        document.History.ResetSaved();

        Assert.Equal(2, document.SpriteSourceUseCount("Guard"));
        Assert.Throws<InvalidOperationException>(() => document.RemoveSpriteSource("gUaRd"));
        Assert.Same(first, Assert.Single(visible.Sprites));
        Assert.Same(second, Assert.Single(hidden.Sprites));
        Assert.False(document.IsDirty);
        Assert.False(document.History.CanUndo);
        Assert.True(document.RemovePlacement(visible, first));
        Assert.Throws<InvalidOperationException>(() => document.RemoveSpriteSource("guard"));
        Assert.True(document.RemovePlacement(hidden, second));
        var source = Assert.Single(document.Definition.SpriteSources);
        document.History.ResetSaved();

        Assert.True(document.RemoveSpriteSource("guard"));
        Assert.Empty(document.Definition.SpriteSources);
        Assert.Equal("source content", File.ReadAllText(address.Location.Path));
        document.History.Undo();
        Assert.Same(source, Assert.Single(document.Definition.SpriteSources));
        Assert.False(document.IsDirty);
        Assert.False(document.RemoveSpriteSource("absent"));
    }

    [Fact]
    public void FirstPlacementSharesSourceUndoWhilePreviouslyAddedSourceSurvivesPlacementUndo()
    {
        using var document = SceneDocument.Create(_root);
        var layer = document.AddLayer();
        var address = Address("actors.gspr", "guard");
        document.History.ResetSaved();
        var first = document.PlaceTemplate(layer, address, PointF.Empty);
        var source = Assert.Single(document.Definition.SpriteSources);
        document.History.Undo();
        Assert.Empty(layer.Sprites);
        Assert.Empty(document.Definition.SpriteSources);
        Assert.False(document.IsDirty);
        document.History.Redo();
        Assert.Same(first, Assert.Single(layer.Sprites));
        Assert.Same(source, Assert.Single(document.Definition.SpriteSources));
        document.RemovePlacement(layer, first);
        document.History.ResetSaved();

        document.PlaceTemplate(layer, address, new(2, 3));
        document.History.Undo();
        Assert.Empty(layer.Sprites);
        Assert.Same(source, Assert.Single(document.Definition.SpriteSources));
        Assert.False(document.IsDirty);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DuplicateHasFreshIdentityAndIndependentOverridePresence(bool hasOverrides)
    {
        using var document = SceneDocument.Create(_root);
        var layer = document.AddLayer();
        var otherLayer = document.AddLayer();
        var original = document.PlaceTemplate(layer, Address("actors.gspr", "guard"), new(1, 2));
        original.Nickname = "sentry";
        original.Overrides = hasOverrides ? new SpriteOverrideDefinition
        {
            Frame = new SpriteFrameDefinition { Tilesheet = "actors", RegionName = "idle", XTile = 2, YTile = 3 },
            AnimationKey = null,
            Visible = false,
            NudgeX = 0
        } : null;
        var source = Assert.Single(document.Definition.SpriteSources);
        document.History.ResetSaved();

        var duplicate = document.DuplicatePlacement(layer, original, new(4.5f, 5.25f));
        Assert.NotEqual(Guid.Empty, duplicate.Id);
        Assert.NotEqual(original.Id, duplicate.Id);
        Assert.Equal("guard", duplicate.TemplateKey);
        Assert.Equal("sentry", duplicate.Nickname);
        Assert.Equal(new PointF(4.5f, 5.25f), duplicate.Position);
        Assert.Equal([original, duplicate], layer.Sprites);
        Assert.Empty(otherLayer.Sprites);
        Assert.Same(source, Assert.Single(document.Definition.SpriteSources));

        if (hasOverrides)
        {
            var values = Assert.IsType<SpriteOverrideDefinition>(duplicate.Overrides);
            Assert.NotSame(original.Overrides, values);
            Assert.NotSame(original.Overrides!.Frame, values.Frame);
            Assert.Equal(original.Overrides.Frame, values.Frame);
            Assert.True(values.FrameSpecified);
            Assert.True(values.AnimationKeySpecified);
            Assert.Null(values.AnimationKey);
            Assert.False(values.CollisionProfileNameSpecified);
            Assert.False(values.AdjustCollisionAreaSpecified);
            Assert.False(values.CollisionsEnabledSpecified);
            Assert.False(values.Visible);
            Assert.Equal(0, values.NudgeX);
            Assert.Null(values.Rotation);
            values.Frame!.XTile = 9;
            Assert.Equal(2, original.Overrides.Frame!.XTile);
        }
        else
        {
            Assert.Null(duplicate.Overrides);
        }

        document.History.Undo();
        Assert.Same(original, Assert.Single(layer.Sprites));
        Assert.False(document.IsDirty);
        document.History.Redo();
        Assert.Same(duplicate, layer.Sprites[1]);
        document.History.ResetSaved();
        Assert.Throws<ArgumentException>(() => document.DuplicatePlacement(otherLayer, original, PointF.Empty));
        Assert.Throws<ArgumentException>(() => document.DuplicatePlacement(layer, original, new(float.NaN, 0)));
        Assert.False(document.IsDirty);
    }

    [Fact]
    public void SourceRemovedBeforeSaveAsRetainsItsPhysicalIdentityWhenRestored()
    {
        using var document = SceneDocument.Create(_root);
        var address = Address("actors.gaf", "guard", "nested/actors.gspr");
        document.AddSpriteSource(address);
        document.Save(Path.Combine(_root, "scene.gscn"));
        var source = Assert.Single(document.Definition.SpriteSources);
        document.RemoveSpriteSource("guard");
        string destination = Directory.CreateDirectory(Path.Combine(_root, "moved")).FullName;
        document.Save(Path.Combine(destination, "scene.gscn"));

        document.History.Undo();
        Assert.Same(source, Assert.Single(document.Definition.SpriteSources));
        Assert.Equal(address, AuthoringResourceResolver.SceneSpriteSource(source, document.BaseDirectory));
        Assert.True(document.IsDirty);
        document.History.Redo();
        Assert.Empty(document.Definition.SpriteSources);
        Assert.False(document.IsDirty);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ChangeSourceRepairsAnInUseTemplateAndReplaysAcrossSaveAs(bool packed)
    {
        using var document = SceneDocument.Create(_root);
        using var packages = new AssetPackageCatalog();
        var original = Address("missing.gspr", "guard");
        var layer = document.AddLayer();
        var placement = document.PlaceTemplate(layer, original, new(2, 4));
        placement.Overrides = new() { Visible = false };
        document.AddSpriteSource(Address("missing.gspr", "scout"));
        var other = document.Definition.SpriteSources[1];
        var loose = Address("replacement.gspr", "GUARD");
        var address = packed ? Address("characters.gaf", "GUARD", "roles.gspr") : loose;
        SpriteDefinitionSerializer.Instance.SaveAll(loose.Location.Path, [new() { Key = "other" }, new() { Key = "GUARD" }]);

        if (packed)
        {
            using var archive = AssetsFile.LoadOrCreate(address.Location.Path, null, false, register: false);
            using var input = File.OpenRead(loose.Location.Path);
            archive.Add(AssetTypes.SpriteDefinition, "roles.gspr", input);
            archive.Save();
        }

        document.History.ResetSaved();
        Assert.Throws<InvalidDataException>(() =>
            document.ChangeSpriteSource("scout", address with { Member = "scout" }, packages, () => true));
        Assert.Throws<InvalidOperationException>(() =>
            document.ChangeSpriteSource("guard", address, packages, () => false));
        Assert.False(document.IsDirty);

        Assert.True(document.ChangeSpriteSource("guard", address, packages, () => true));
        Assert.False(document.ChangeSpriteSource("guard", address, packages, () => true));
        Assert.Same(other, document.Definition.SpriteSources[1]);
        Assert.Equal("guard", document.Definition.SpriteSources[0].TemplateKey);
        Assert.Same(placement, Assert.Single(layer.Sprites));
        var destination = Directory.CreateDirectory(Path.Combine(_root, "moved"));
        var path = Path.Combine(destination.FullName, "scene.gscn");
        document.Save(path);
        using var reopened = SceneDocument.Open(path);
        Assert.Equal(address, AuthoringResourceResolver.SceneSpriteSource(reopened.Definition.SpriteSources[0], reopened.BaseDirectory));
        Assert.False(Assert.Single(reopened.Definition.Layers[0].Sprites).Overrides!.Visible);
        document.History.Undo();
        Assert.Equal(original, AuthoringResourceResolver.SceneSpriteSource(document.Definition.SpriteSources[0], document.BaseDirectory));
        document.History.Redo();
        Assert.Equal(address, AuthoringResourceResolver.SceneSpriteSource(document.Definition.SpriteSources[0], document.BaseDirectory));
        Assert.False(document.IsDirty);
    }

    private ResourceAddress Address(string file, string member, string? entry = null) =>
        new(new AssetLocation(AssetTypes.SpriteDefinition, Path.Combine(_root, file), entry), member);
}
