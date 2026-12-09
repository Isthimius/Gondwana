using System.Text.Json.Nodes;
using Gondwana.Assets;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Tilesheets.Sources;

namespace Gondwana.Tooling.Studio.WinForms.Tests;

public sealed partial class CompositionTests
{
    [Theory]
    [InlineData("frame", null)]
    [InlineData("frame", "tilesheets/nested/atlas.gts")]
    [InlineData("source", null)]
    [InlineData("source", "tilesheets/nested/atlas.gts")]
    [InlineData("template", null)]
    [InlineData("template", "sprites/nested/actors.gspr")]
    public void ResourceTransferRetainsTypedMemberFrameAndSourceVersion(string kind, string? entry) => RunSta(root =>
    {
        string path = Path.Combine(root, entry is null ? "source.def" : "assets.gaf");
        File.WriteAllText(path, "saved source at drag start");
        var type = kind == "template" ? AssetTypes.SpriteDefinition : AssetTypes.TilesheetDefinition;
        var address = new ResourceAddress(new AssetLocation(type, path, entry), "selected.member");
        var source = CreateResourceTransfer(kind, address);
        Assert.Same(source, ResourceDragData.Read(source));
        Assert.False(source.IsImported);
        Assert.True(source.TryGetData<string>(ResourceDragData.ResourceTransferFormat, out var json));

        var external = new DataObject(ResourceDragData.ResourceTransferFormat, json);
        var imported = Assert.IsAssignableFrom<ResourceDragData>(ResourceDragData.Read(external));
        Assert.Equal(address, imported.Address);
        Assert.True(imported.IsImported);
        Assert.Same(imported, ResourceDragData.Read(external));
        imported.BeginRead().Verify();

        if (kind == "template")
        {
            var original = Assert.IsType<ResourceDragData<SpriteTemplateDrag>>(source).Payload!;
            var template = Assert.IsType<ResourceDragData<SpriteTemplateDrag>>(imported).Payload!;
            Assert.Equal(address, template.Address);
            Assert.NotSame(original.Session, template.Session);
            Assert.Equal(0, template.Revision);
            Assert.DoesNotContain("Session", json);
            Assert.DoesNotContain("Revision", json);
        }
        else if (kind == "frame")
        {
            var tilesheet = Assert.IsType<ResourceDragData<TilesheetFrameDrag>>(imported);
            Assert.True(tilesheet.CanResolvePayload);
            var frame = tilesheet.Payload!;
            Assert.Equal(new TilesheetFrameDrag(address, "body", 3, 2), frame);
        }
        else
        {
            using var owner = new Form();
            using var packages = new AssetPackageCatalog();
            var resolver = new AuthoringResourceResolver(packages);
            var tilesheet = Assert.IsType<ResourceDragData<TilesheetFrameDrag>>(imported);
            Assert.Null(tilesheet.Payload);
            Assert.False(tilesheet.CanResolvePayload);
            Assert.False(Assert.IsType<ResourceDragData<TilesheetFrameDrag>>(source).CanResolvePayload);
            Assert.Equal(address, tilesheet.ResolveMember(owner, resolver));
            Assert.Null(tilesheet.Resolve(owner, resolver));
        }

        var release = ResourceDragData.Read(new DataObject(ResourceDragData.ResourceTransferFormat, json));
        Assert.NotSame(imported, release);
        Assert.True(imported.Matches(release));
        var another = CreateResourceTransfer(kind, address);
        Assert.True(another.TryGetData<string>(ResourceDragData.ResourceTransferFormat, out var differentJson));
        Assert.False(imported.Matches(ResourceDragData.Read(new DataObject(ResourceDragData.ResourceTransferFormat, differentJson))));
        Assert.False(source.Matches(another));

        // The source stamp comes from the sender, even if the receiving process enters after a save.
        File.AppendAllText(path, " changed during drag");
        var late = Assert.IsAssignableFrom<ResourceDragData>(
            ResourceDragData.Read(new DataObject(ResourceDragData.ResourceTransferFormat, json)));

        Assert.Throws<InvalidDataException>(() => imported.BeginRead());
        Assert.Throws<InvalidDataException>(() => late.BeginRead());
    });

    [Fact]
    public void DeferredFramePickerRemainsAnAssignmentDragWithoutExportingItsCallback() => RunSta(root =>
    {
        string path = Path.Combine(root, "atlas.gts");
        File.WriteAllText(path, "source");
        var address = new ResourceAddress(new AssetLocation(AssetTypes.TilesheetDefinition, path), "atlas");
        var deferred = new ResourceDragData<TilesheetFrameDrag>(address, (_, _) => new(address, "body", 1, 0));
        Assert.True(deferred.CanResolvePayload);
        Assert.Null(deferred.Payload);
        Assert.False(deferred.GetDataPresent(ResourceDragData.ResourceTransferFormat, autoConvert: false));
    });

    [Fact]
    public void LiveTemplateDragRequiresExplicitOptInBeforeExportingSavedContent() => RunSta(root =>
    {
        string path = Path.Combine(root, "actors.gspr");
        File.WriteAllText(path, "saved content");
        var payload = new SpriteTemplateDrag(
            new ResourceAddress(new AssetLocation(AssetTypes.SpriteDefinition, path), "actor"),
            new object(),
            12);

        var live = new ResourceDragData<SpriteTemplateDrag>(payload);
        Assert.Same(payload, live.Payload);
        Assert.False(live.GetDataPresent(ResourceDragData.ResourceTransferFormat, autoConvert: false));
        Assert.Same(live, ResourceDragData.Read(live));
        var saved = new ResourceDragData<SpriteTemplateDrag>(payload, allowSavedTemplateTransfer: true);
        Assert.Same(payload, saved.Payload);
        Assert.False(saved.IsImported);
        Assert.True(saved.TryGetData<string>(ResourceDragData.ResourceTransferFormat, out _));
    });

    [Fact]
    public void ResourceTransferRejectsMalformedCoordinatesIdentityAndUnrelatedExternalData() => RunSta(root =>
    {
        string path = Path.Combine(root, "atlas.gts");
        File.WriteAllText(path, "source");
        var address = new ResourceAddress(new AssetLocation(AssetTypes.TilesheetDefinition, path), "atlas");
        var source = CreateResourceTransfer("frame", address);
        Assert.True(source.TryGetData<string>(ResourceDragData.ResourceTransferFormat, out var json));

        foreach (var (name, value) in new (string, string?)[]
                 {
                     ("Path", "relative.gts"), ("Path", null), ("Member", ""), ("Entry", ""),
                     ("Modified", "not a date"), ("Id", Guid.Empty.ToString())
                 })
        {
            var modified = JsonNode.Parse(json)!;
            modified[name] = value;
            Assert.Null(ReadModifiedResourceTransfer(modified));
        }

        var unsupported = JsonNode.Parse(json)!;
        unsupported["Type"] = (int)AssetTypes.SceneDefinition;
        Assert.Null(ReadModifiedResourceTransfer(unsupported));
        var negativeLength = JsonNode.Parse(json)!;
        negativeLength["Length"] = -1;
        Assert.Null(ReadModifiedResourceTransfer(negativeLength));
        var templateWithFrame = JsonNode.Parse(json)!;
        templateWithFrame["Type"] = (int)AssetTypes.SpriteDefinition;
        Assert.Null(ReadModifiedResourceTransfer(templateWithFrame));

        foreach (string coordinate in new[] { "X", "Y" })
        {
            var modified = JsonNode.Parse(json)!;
            modified["Frame"]![coordinate] = -1;
            Assert.Null(ReadModifiedResourceTransfer(modified));
        }

        var emptyRegion = JsonNode.Parse(json)!;
        emptyRegion["Frame"]!["Region"] = "";
        Assert.Null(ReadModifiedResourceTransfer(emptyRegion));

        foreach (string invalid in new[] { "{", "null", "{}", new string(' ', 65537) })
            Assert.Null(ResourceDragData.Read(new DataObject(ResourceDragData.ResourceTransferFormat, invalid)));

        Assert.Null(ResourceDragData.Read(new DataObject(ResourceDragData.ResourceTransferFormat, 42)));
        Assert.Null(ResourceDragData.Read(new DataObject(DataFormats.UnicodeText, json)));
        Assert.Null(ResourceDragData.Read(new DataObject(DataFormats.FileDrop, new[] { path })));

        // A repeated drag id cannot change the frame between Enter and Drop.
        var initial = Assert.IsAssignableFrom<ResourceDragData>(
            ResourceDragData.Read(new DataObject(ResourceDragData.ResourceTransferFormat, json)));
        var changedFrame = JsonNode.Parse(json)!;
        changedFrame["Frame"]!["X"] = 4;
        Assert.False(initial.Matches(ReadModifiedResourceTransfer(changedFrame)));
    });

    private static ResourceDragData CreateResourceTransfer(string kind, ResourceAddress address) => kind switch
    {
        "frame" => new ResourceDragData<TilesheetFrameDrag>(new(address, "body", 3, 2)),
        "source" => ResourceDragData.CreateTilesheetSource(address),
        "template" => new ResourceDragData<SpriteTemplateDrag>(
            new(address, new object(), 12),
            allowSavedTemplateTransfer: true),
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    private static ResourceDragData? ReadModifiedResourceTransfer(JsonNode transfer) =>
        ResourceDragData.Read(new DataObject(ResourceDragData.ResourceTransferFormat, transfer.ToJsonString()));
}
