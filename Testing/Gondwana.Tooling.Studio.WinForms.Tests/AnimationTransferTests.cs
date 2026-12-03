using System.Text.Json.Nodes;
using Gondwana.Assets;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Studio.Shared.WinForms;

namespace Gondwana.Tooling.Studio.WinForms.Tests;

public sealed partial class CompositionTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("animations/nested/torch.gani")]
    public void AnimationTransferRetainsExactAddressIdentityAndSourceVersion(string? entry) => RunSta(root =>
    {
        string path = Path.Combine(root, entry is null ? "torch.gani" : "assets.gaf");
        File.WriteAllText(path, "source at drag start");
        var payload = new AnimationDrag(new(new AssetLocation(AssetTypes.AnimationDefinition, path, entry), "torch.burn"));
        var source = new ResourceDragData<AnimationDrag>(payload);
        Assert.Same(source, ResourceDragData.Read(source));
        Assert.True(source.TryGetData<string>(ResourceDragData.AnimationTransferFormat, out var json));

        var external = new DataObject(ResourceDragData.AnimationTransferFormat, json);
        var imported = Assert.IsType<ResourceDragData<AnimationDrag>>(ResourceDragData.Read(external));
        Assert.Equal(payload, imported.Payload);
        Assert.Same(imported, ResourceDragData.Read(external));
        imported.BeginRead().Verify();

        var release = ResourceDragData.Read(new DataObject(ResourceDragData.AnimationTransferFormat, json));
        Assert.NotSame(imported, release);
        Assert.True(imported.Matches(release));

        var anotherDrag = new ResourceDragData<AnimationDrag>(payload);
        Assert.True(anotherDrag.TryGetData<string>(ResourceDragData.AnimationTransferFormat, out var differentJson));
        Assert.False(imported.Matches(ResourceDragData.Read(new DataObject(ResourceDragData.AnimationTransferFormat, differentJson))));
        Assert.False(source.Matches(anotherDrag));

        // Import after the file changes must still use the sender's stamp, not the receiver's current file.
        File.AppendAllText(path, " changed before entering the target");
        var late = Assert.IsType<ResourceDragData<AnimationDrag>>(
            ResourceDragData.Read(new DataObject(ResourceDragData.AnimationTransferFormat, json)));

        Assert.Throws<InvalidDataException>(() => imported.BeginRead());
        Assert.Throws<InvalidDataException>(() => late.BeginRead());
    });

    [Fact]
    public void AnimationTransferRejectsMalformedAndUnrelatedExternalData() => RunSta(root =>
    {
        string path = Path.Combine(root, "torch.gani");
        File.WriteAllText(path, "source");
        var source = new ResourceDragData<AnimationDrag>(
            new(new(new AssetLocation(AssetTypes.AnimationDefinition, path), "torch.burn")));

        Assert.True(source.TryGetData<string>(ResourceDragData.AnimationTransferFormat, out var json));

        foreach (var (name, value) in new (string, string?)[]
                 {
                     ("Path", "relative.gani"), ("Path", null), ("Member", ""), ("Entry", ""),
                     ("Modified", "not a date")
                 })
        {
            var modified = JsonNode.Parse(json)!;
            modified[name] = value;
            Assert.Null(ResourceDragData.Read(new DataObject(ResourceDragData.AnimationTransferFormat, modified.ToJsonString())));
        }

        foreach (string invalid in new[] { "{", "null", "{}", new string(' ', 65537) })
            Assert.Null(ResourceDragData.Read(new DataObject(ResourceDragData.AnimationTransferFormat, invalid)));

        Assert.Null(ResourceDragData.Read(new DataObject(DataFormats.UnicodeText, json)));
        Assert.Null(ResourceDragData.Read(new DataObject(ResourceDragData.AnimationTransferFormat, 42)));
        Assert.Null(ResourceDragData.Read(new DataObject(DataFormats.FileDrop, new[] { path })));
    });
}
