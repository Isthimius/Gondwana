using Gondwana.Assets;
using Gondwana.Tooling.Assets;

namespace Gondwana.Tests.Cli;

public sealed class AssetPackRequirementTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("asset-pack-query-").FullName;

    [Fact]
    public void WholeArchiveQueriesSeparateDeclaredPinsFromMemberReferences()
    {
        var consumer = Save("maps", requires: ["art", "sound", "fonts", "tiles"]);
        var art = Save("art");
        var sound = Save("sound", version: "1.2.0");
        Save("fonts", id: "other");
        var scan = DefinitionReferenceDiscovery.Inspect(_root);
        var query = new DefinitionReferenceQuery(scan);
        var requirements = query.Requires(consumer);

        Assert.Equal(4, requirements.Count);
        var resolved = Assert.Single(query.RequiredBy(art));
        Assert.Null(resolved.Problem);
        Assert.Equal(consumer.Location.Path, resolved.Consumer.Path);
        Assert.Equal(resolved.Requested, resolved.Found);

        var mismatch = Assert.Single(query.RequiredBy(sound));
        Assert.Equal("1.0.0", mismatch.Requested.Version);
        Assert.Equal("1.2.0", mismatch.Found!.Version);
        Assert.Equal(ReferenceProblemKind.Invalid, mismatch.Problem);
        Assert.Contains("Version mismatch", mismatch.Status);
        Assert.Contains(requirements, r => r.Requested.Id == "fonts" && r.Found?.Id == "other" && r.Problem == ReferenceProblemKind.Invalid);
        Assert.Contains(requirements, r => r.Requested.Id == "tiles" && r.Problem == ReferenceProblemKind.Missing);
        Assert.Contains(ProjectContentDiagnostics.Scan(_root).Problems, p => p.Message.Contains("tiles.gaf", StringComparison.Ordinal));
        Assert.Empty(query.Dependencies(consumer));
        Assert.Empty(query.Dependents(art));
        Assert.Empty(query.Requires(consumer with { Member = "maps.castle" }));
        Assert.Empty(query.RequiredBy(new ResourceAddress(new AssetLocation(AssetTypes.Misc, art.Location.Path, AssetPackManifest.EntryName))));
        Assert.Empty(DefinitionReferenceDiscovery.Scan(_root).PackRequirements);
    }

    [Fact]
    public void LockedAndMissingPinsKeepResolvedRowsAndChangeOnlyAfterRescan()
    {
        var consumer = Save("maps", requires: ["art", "locked", "tiles"]);
        var art = Save("art");
        var locked = Save("locked", password: "pw");
        var scan = DefinitionReferenceDiscovery.Inspect(_root);
        var query = new DefinitionReferenceQuery(scan);
        Assert.False(scan.IsComplete);
        Assert.Null(Assert.Single(query.RequiredBy(art)).Problem);
        Assert.Equal(ReferenceProblemKind.Authentication, Assert.Single(query.RequiredBy(locked)).Problem);

        var tiles = Save("tiles");
        var refreshed = DefinitionReferenceDiscovery.Inspect(_root, path => path == locked.Location.Path ? "pw" : null);
        Assert.True(refreshed.IsComplete, string.Join(Environment.NewLine, refreshed.Problems));
        var current = new DefinitionReferenceQuery(refreshed);
        Assert.Equal(3, current.Requires(consumer).Count);
        Assert.All(current.Requires(consumer), r => Assert.Null(r.Problem));
        Assert.Equal(ReferenceProblemKind.Missing, Assert.Single(query.RequiredBy(tiles)).Problem);
        Assert.Equal(ReferenceProblemKind.Authentication, Assert.Single(query.RequiredBy(locked)).Problem);
    }

    [Fact]
    public void DirectoryScanReusesProviderBytesWithoutSharingRootResolution()
    {
        var art = Save("art");
        var maps = Save("maps", requires: ["art"]);
        var ships = Save("ships", requires: ["art"]);
        var scan = new AssetPackValidator.DirectoryScan();
        Assert.True(scan.Validate(maps.Location.Path).IsValid);
        File.Delete(art.Location.Path);
        Save("art", version: "2.0.0");

        var report = scan.Validate(ships.Location.Path);
        Assert.True(report.IsValid);
        Assert.Equal(["art", "ships"], report.LoadOrder.Select(pack => pack.Id));
        Assert.Equal("1.0.0", report.LoadOrder[0].Version);
        var refreshed = new AssetPackValidator.DirectoryScan();
        Assert.False(refreshed.Validate(ships.Location.Path).IsValid);
    }

    [Fact]
    public void SingleArchiveScansRespectScopeAndCancellation()
    {
        var consumer = Save("maps", requires: ["art"]);
        Save("art");
        var scan = DefinitionReferenceDiscovery.Inspect(consumer.Location.Path);
        Assert.Equal(ReferenceProblemKind.Inaccessible, Assert.Single(scan.PackRequirements).Problem);
        Assert.Equal(consumer.Location.Path, Assert.Single(scan.InspectedFiles));
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var cancelled = DefinitionReferenceDiscovery.Inspect(_root, cancellation: cancellation.Token);
        Assert.True(cancelled.IsCancelled);
        Assert.Empty(cancelled.PackRequirements);
    }

    private ResourceAddress Save(string name, string? id = null, string version = "1.0.0", string? password = null, params string[] requires)
    {
        var path = Path.Combine(_root, name + ".gaf");
        using var archive = AssetsFile.LoadOrCreate(path, password, password is not null, register: false);
        AssetPackManifestEditor.Write(archive, new AssetPackManifest
        {
            Id = id ?? name,
            DisplayName = name,
            Version = version,
            Dependencies = requires.Select(key => new AssetPackDependency { Id = key, Version = "1.0.0" }).ToList()
        });
        archive.Save();
        return new ResourceAddress(new AssetLocation(AssetTypes.Misc, path));
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);
}
