using System.Drawing;
using System.Numerics;
using System.Text;
using Gondwana.Assets;
using Gondwana.Drawing.Sprites;
using Gondwana.Drawing.Tilesheets;
using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Scenes;
using SkiaSharp;

namespace Gondwana.Tests;

[Collection("Global engine state")]
public sealed class AssetPackSessionTests : IDisposable
{
    // The public engine exposes one facade for its lifetime. Give each test a fresh lifetime.
    private readonly EngineSerializers _serializers = new();
    private readonly SpriteManager _sprites = SpriteManager.Instance;
    private readonly AssetPackSession _session;

    public AssetPackSessionTests()
    {
        _session = _serializers.CreatePackSession();
    }

    [Fact]
    public void UnusedTemplatesCanBeReloadedWithoutClosingTheArchiveOrRemovingOtherRegistrations()
    {
        using var archive = Pack("lifetime.base");
        using var scene = new Scene();
        var layer = scene.AddLayer(2, 2, 16, 16);
        var retained = _sprites.CreateTemplate("lifetime.retained");
        var content = _session.LoadPack(archive, trackProvenance: false);
        var original = Assert.Single(content.SpriteTemplates);
        Assert.Null(original.DefinitionProvenance);

        // Hostile edits to a mutable result view must never change the ownership proof.
        if (content.SpriteTemplates is IList<SpriteTemplate> { IsReadOnly: false } view)
            view[0] = retained;

        Assert.True(_session.TryUnloadTemplates("lifetime.base", out var reason), reason);
        Assert.Null(reason);
        Assert.Null(_sprites.GetTemplate(original.Key));
        Assert.True(_sprites.ContainsTemplate(retained));
        Assert.False(_session.TryUnloadTemplates("lifetime.base", out reason));
        Assert.Contains("not owned", reason);
        Assert.Equal("lifetime.base", AssetPackManifest.Read(archive)!.Id);
        var replacement = Assert.Single(_session.LoadPack(archive).SpriteTemplates);
        Assert.NotSame(original, replacement);
        Assert.True(_sprites.ContainsTemplate(replacement));
        Assert.Throws<InvalidOperationException>(() => _sprites.CreateSprite(original, layer, Vector2.Zero));
    }

    [Fact]
    public void RemovingTemplatesLeavesBorrowedArtworkUsableForReload()
    {
        using var artwork = Pack("lifetime.art");
        using var actors = Pack("lifetime.actors", "lifetime.art");
        using var bitmap = new SKBitmap(16, 16);
        using var image = SKImage.FromBitmap(bitmap);
        using var png = image.Encode(SKEncodedImageFormat.Png, 100);
        using var media = new MemoryStream(png.ToArray());
        artwork.Add(AssetTypes.Image, "art.png", media);
        Add(artwork, AssetTypes.TilesheetDefinition, "art.gts", _serializers.Tilesheets.ToJson(new TilesheetDefinition
        {
            Name = "lifetime.sheet",
            Image = new() { AssetEntryName = "art.png" },
            Regions = [new() { Name = "default", Area = new Rectangle(0, 0, 16, 16), TileSize = new Size(16, 16) }]
        }));
        Add(actors, AssetTypes.SpriteDefinition, "actors.gspr", """
            {"Key":"lifetime.actors.actor","Frame":{"Tilesheet":"lifetime.sheet"}}
            """);
        var sheet = Assert.Single(_session.LoadPack(artwork).Tilesheets);

        try
        {
            var actor = Assert.Single(_session.LoadPack(actors).SpriteTemplates);
            Assert.Same(sheet, actor.Frame.Tilesheet);
            Assert.True(_session.TryUnloadTemplates("lifetime.actors", out var reason), reason);
            Assert.False(_session.TryUnloadTemplates("lifetime.art", out reason));
            Assert.Contains("teardown", reason);
            var reloaded = Assert.Single(_session.LoadPack(actors).SpriteTemplates);
            Assert.Equal(sheet.GetFrame(0, 0), reloaded.Frame);
            Assert.True(_session.TryUnloadTemplates("lifetime.actors", out reason), reason);
        }
        finally
        {
            TilesheetRegistry.Instance.Remove(sheet.Name, sheet, dispose: true);
        }
    }

    [Fact]
    public void DependentsMustReleaseFirstEvenAfterTheCallerEditsTheirManifest()
    {
        using var provider = Pack("lifetime.base");
        using var consumer = Pack("lifetime.addon", "lifetime.base");
        Assert.Throws<InvalidDataException>(() => _session.LoadPack(consumer));
        Assert.Null(_sprites.GetTemplate("lifetime.addon.actor"));
        var template = Assert.Single(_session.LoadPack(provider).SpriteTemplates);
        _session.LoadPack(consumer);
        consumer.Remove(AssetTypes.Misc, AssetPackManifest.EntryName);

        Assert.False(_session.TryUnloadTemplates("lifetime.base", out var reason));
        Assert.Contains("lifetime.addon", reason);
        Assert.True(_sprites.ContainsTemplate(template));
        Assert.True(_session.TryUnloadTemplates("lifetime.addon", out reason), reason);
        Assert.True(_session.TryUnloadTemplates("lifetime.base", out reason), reason);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MissingOrReplacedRegistrationLeavesTheWholeBatchIntact(bool replace)
    {
        using var archive = Pack("lifetime.base");
        Add(archive, AssetTypes.SpriteDefinition, "z.gspr", """{"Key":"lifetime.second"}""");
        var templates = _session.LoadPack(archive).SpriteTemplates;
        Assert.True(_sprites.RemoveTemplate(templates[1]));
        var replacement = replace ? _sprites.CreateTemplate("LIFETIME.SECOND") : null;

        Assert.False(_session.TryUnloadTemplates("lifetime.base", out var reason));
        Assert.Contains("lifetime.second", reason);
        Assert.True(_sprites.ContainsTemplate(templates[0]));
        Assert.Same(replacement, _sprites.GetTemplate("lifetime.second"));
    }

    [Fact]
    public void LiveClonesAndPendingDisposalsBlockTheWholePack()
    {
        using var archive = Pack("lifetime.base");
        Add(archive, AssetTypes.SpriteDefinition, "z.gspr", """{"Key":"lifetime.second"}""");
        using var scene = new Scene();
        var layer = scene.AddLayer(2, 2, 16, 16);
        var templates = _session.LoadPack(archive).SpriteTemplates;
        var source = _sprites.CreateSprite(templates[1], layer, Vector2.Zero);
        var clone = _sprites.CloneSprite(source);
        _sprites.RemoveImmediately(source);

        Assert.False(_session.TryUnloadTemplates("lifetime.base", out var reason));
        Assert.Contains(clone.Id.ToString(), reason);
        clone.Dispose();
        Assert.False(_session.TryUnloadTemplates("lifetime.base", out reason));
        Assert.Contains("lifetime.second", reason);
        Assert.All(templates, template => Assert.True(_sprites.ContainsTemplate(template)));
        _sprites.RemoveImmediately(clone);
        Assert.True(_session.TryUnloadTemplates("lifetime.base", out reason), reason);
    }

    [Fact]
    public void MixedPacksStayRegisteredEvenWhenTheResultAndArchiveAreEdited()
    {
        using var archive = Pack("lifetime.mixed");
        Add(archive, AssetTypes.SceneDefinition, "main.gscn", """{"ID":"lifetime.main","Layers":[]}""");
        var content = _session.LoadPack(archive);
        using var scene = content.Scenes["lifetime.main"];
        archive.Remove(AssetTypes.SceneDefinition, "main.gscn");

        if (content.Scenes is IDictionary<string, Scene> { IsReadOnly: false } view)
            view.Clear();

        Assert.False(_session.TryUnloadTemplates("lifetime.mixed", out var reason));
        Assert.Contains("teardown", reason);
        Assert.True(_sprites.ContainsTemplate(Assert.Single(content.SpriteTemplates)));
        Assert.Same(scene, SceneManager.Instance.Get(scene.ID));
    }

    [Fact]
    public void DeclaredLicenseAndPreviewAreAllowedButOtherMediaStaySessionScoped()
    {
        using var templates = Pack("lifetime.templates");
        var manifest = AssetPackManifest.Read(templates)!;
        manifest.LicenseEntry = "license.txt";
        manifest.ThumbnailEntry = "preview.png";
        Add(templates, AssetTypes.Misc, manifest.LicenseEntry, "CC0");
        Add(templates, AssetTypes.Image, manifest.ThumbnailEntry, "preview");
        Add(templates, AssetTypes.Misc, AssetPackManifest.EntryName, manifest.ToJson());
        _session.LoadPack(templates);
        Assert.True(_session.TryUnloadTemplates(manifest.Id, out var reason), reason);

        Add(templates, AssetTypes.Audio, "voice.wav", "media");
        var template = Assert.Single(_session.LoadPack(templates).SpriteTemplates);
        Assert.False(_session.TryUnloadTemplates(manifest.Id, out reason));
        Assert.Contains("teardown", reason);
        Assert.True(_sprites.ContainsTemplate(template));
    }

    [Fact]
    public void ForeignThreadCannotMutateTheSession()
    {
        using var archive = Pack("lifetime.base");
        var template = Assert.Single(_session.LoadPack(archive).SpriteTemplates);
        string? blocker = null;
        var thread = new Thread(() => _session.TryUnloadTemplates("lifetime.base", out blocker));
        thread.Start();
        thread.Join();
        Assert.Contains("thread", blocker);
        Assert.True(_sprites.ContainsTemplate(template));
        Assert.True(_session.TryUnloadTemplates("lifetime.base", out var reason), reason);
    }

    [Fact]
    public void ASecondSessionCannotAdoptOrExtendAnEarlierLoad()
    {
        var competing = _serializers.CreatePackSession();
        using var first = Pack("lifetime.base");
        using var next = Pack("lifetime.next");
        var template = Assert.Single(_session.LoadPack(first).SpriteTemplates);
        Assert.False(competing.TryUnloadTemplates("lifetime.base", out var reason));
        Assert.Contains("outside", reason);
        Assert.Throws<InvalidOperationException>(() => competing.LoadPack(next));
        Assert.Throws<InvalidOperationException>(() => _serializers.CreatePackSession().LoadPack(next));
        Assert.Null(_sprites.GetTemplate("lifetime.next.actor"));
        Assert.True(_sprites.ContainsTemplate(template));
        Assert.True(_session.TryUnloadTemplates("lifetime.base", out reason), reason);
    }

    [Fact]
    public void DetachedExternalDependencyPreventsUnloadEvenWithoutAnyNewRegistration()
    {
        using var provider = Pack("lifetime.base");
        using var external = Pack("lifetime.external", "lifetime.base");
        var template = Assert.Single(_session.LoadPack(provider).SpriteTemplates);
        external.Remove(AssetTypes.SpriteDefinition, "actors.gspr");
        Assert.DoesNotContain(external, AssetManager.Instance.GetAll());
        Assert.Empty(_serializers.LoadAll(external).SpriteTemplates);

        Assert.False(_session.TryUnloadTemplates("lifetime.base", out var reason));
        Assert.Contains("outside", reason);
        Assert.True(_sprites.ContainsTemplate(template));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ASceneLoadCannotUnloadTemplatesFromItsSpriteCallback(bool direct)
    {
        using var provider = Pack("lifetime.base");
        using var game = Pack("lifetime.game", "lifetime.base");
        Add(game, AssetTypes.SceneDefinition, "main.gscn", """
            { "ID": "lifetime.game", "Layers": [{ "ID": "objects", "Columns": 1, "Rows": 1,
              "Sprites": [{ "TemplateKey": "lifetime.game.actor" }] }] }
            """);
        var template = Assert.Single(_session.LoadPack(provider).SpriteTemplates);
        string? blocker = null;

        void OnSpriteCreated(Sprite sprite)
        {
            Assert.False(_session.TryUnloadTemplates("lifetime.base", out blocker));
        }

        _sprites.SpriteCreated += OnSpriteCreated;

        try
        {
            var content = direct ? _serializers.LoadAll(game) : _session.LoadPack(game);
            using var scene = content.Scenes["lifetime.game"];
            Assert.Contains(direct ? "outside" : "progress", blocker);
            Assert.False(_session.TryUnloadTemplates("lifetime.base", out var reason));
            Assert.Contains(direct ? "outside" : "lifetime.game", reason);
            Assert.True(_sprites.ContainsTemplate(template));
        }
        finally
        {
            _sprites.SpriteCreated -= OnSpriteCreated;
        }
    }

    [Fact]
    public void FailedMaterializationClosesTheSessionWithoutUnregisteringEarlierPacks()
    {
        using var provider = Pack("lifetime.base");
        using var broken = Pack("lifetime.broken");
        Add(broken, AssetTypes.SpriteDefinition, "actors.gspr", """{"Key":"lifetime.base.actor"}""");
        var template = Assert.Single(_session.LoadPack(provider).SpriteTemplates);
        Assert.Throws<InvalidDataException>(() => _session.LoadPack(broken));
        Assert.False(_session.TryUnloadTemplates("lifetime.base", out var reason));
        Assert.Contains("failed", reason);
        Assert.True(_sprites.ContainsTemplate(template));
    }

    private static AssetsFile Pack(string id, string? dependency = null)
    {
        var archive = AssetsFile.LoadOrCreate(Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.gaf"),
            null, false, register: false);
        var manifest = new AssetPackManifest { Id = id, DisplayName = id, Version = "1.0.0" };

        if (dependency is not null)
            manifest.Dependencies.Add(new() { Id = dependency, Version = "1.0.0" });

        Add(archive, AssetTypes.Misc, AssetPackManifest.EntryName, manifest.ToJson());
        Add(archive, AssetTypes.SpriteDefinition, "actors.gspr", $$"""{"Key":"{{id}}.actor"}""");
        return archive;
    }

    private static void Add(AssetsFile archive, AssetTypes type, string name, string json) =>
        archive.Add(type, name, () => new MemoryStream(Encoding.UTF8.GetBytes(json)));

    public void Dispose()
    {
        foreach (var sprite in _sprites.AllSprites)
        {
            if (sprite.Template?.Key.StartsWith("lifetime.", StringComparison.OrdinalIgnoreCase) == true)
                _sprites.RemoveImmediately(sprite);
        }

        foreach (var template in _sprites.AllTemplates)
        {
            if (template.Key.StartsWith("lifetime.", StringComparison.OrdinalIgnoreCase))
                _sprites.RemoveTemplate(template);
        }
    }
}
