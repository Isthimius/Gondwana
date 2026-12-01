using Gondwana.Assets;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Scenes.GSCN;
using SkiaSharp;

namespace Gondwana.Tooling.Assets;

/// <summary>Read-only inventory and diagnostics for a declared authoring scope.</summary>
public sealed record ProjectContentReport(
    string Scope,
    int ArchiveCount,
    int DefinitionDocumentCount,
    int ValidatedMemberCount,
    int InspectedFileCount,
    int ReferenceCount,
    IReadOnlyList<ProjectExternalReference> ExternalReferences,
    IReadOnlyList<ReferenceScanProblem> Problems,
    bool IsCancelled)
{
    /// <summary>Whether all checks completed without reported failures.</summary>
    public bool IsValid => !IsCancelled && Problems.Count == 0;
}

/// <summary>An authored URI that was recorded but never fetched.</summary>
public sealed record ProjectExternalReference(string Source, string Uri);

/// <summary>Extends semantic reference discovery with project-wide content checks.</summary>
public sealed class ProjectContentDiagnostics
{
    private int _archives;
    private int _documents;
    private int _members;
    private readonly List<ReferenceScanProblem> _problems = [];
    private readonly Dictionary<string, PackDefinitionDocument> _parsed = new(StringComparer.Ordinal);

    private ProjectContentDiagnostics()
    {
    }

    /// <summary>Inspects loose and packed definitions without modifying content or registering runtime assets.</summary>
    public static ProjectContentReport Scan(
        string scope,
        Func<string, string?>? credentials = null,
        CancellationToken cancellation = default)
    {
        var project = new ProjectContentDiagnostics();
        var scan = DefinitionReferenceDiscovery.InspectCore(scope, credentials, cancellation, project);
        var problems = scan.Problems.Concat(project._problems)
            .Distinct()
            .OrderBy(p => p.Source, StringComparer.Ordinal)
            .ThenBy(p => p.Message, StringComparer.Ordinal)
            .ToArray();
        var external = scan.ExternalReferences
            .Select(reference => new ProjectExternalReference(reference.Source.ToString(), reference.Uri))
            .Distinct()
            .OrderBy(reference => reference.Source, StringComparer.Ordinal)
            .ThenBy(reference => reference.Uri, StringComparer.Ordinal)
            .ToArray();

        return new(
            scan.Scope,
            project._archives,
            project._documents,
            project._members,
            scan.InspectedFiles.Count,
            scan.References.Count,
            external,
            problems,
            scan.IsCancelled);
    }

    internal void CaptureInventory(DefinitionReferenceDiscovery scan, IEnumerable<string> scopeFiles)
    {
        _archives = scopeFiles.Count(AssetArchiveFormat.IsArchive);
        _documents = scan.Included.Count(key => PackDefinitionDocument.IsNative(scan.Contents[key].Location.AssetType));
    }

    internal void CheckDocument(
        DefinitionReferenceDiscovery scan,
        DefinitionReferenceDiscovery.Content content,
        CancellationToken cancellation)
    {
        if (content.Document is null)
            return;

        foreach (var (identity, member) in content.Document.Members())
        {
            cancellation.ThrowIfCancellationRequested();
            _members++;

            try
            {
                switch (member)
                {
                    case TilesheetDefinition sheet:
                        CheckImage(scan, content.Location, sheet);
                        break;
                    case AnimationDefinition animation:
                        if (!string.IsNullOrWhiteSpace(animation.NextCycleKey) &&
                            !StringComparer.OrdinalIgnoreCase.Equals(animation.NextCycleKey, animation.Key))
                        {
                            var next = scan.Resolve(null, AssetTypes.AnimationDefinition, animation.NextCycleKey);
                            ReadDocument(next).Validate(next.Location.ToString());
                        }

                        foreach (var frame in animation.Frames)
                        {
                            cancellation.ThrowIfCancellationRequested();
                            CheckFrame(scan, content.Location, identity, frame.Tilesheet, frame.RegionName, frame.XTile, frame.YTile);
                        }

                        break;
                    case SceneDefinition scene:
                        foreach (var layer in scene.Layers)
                        {
                            foreach (var tile in layer.Tiles)
                            {
                                cancellation.ThrowIfCancellationRequested();

                                if (tile.Frame is { } frame)
                                    CheckFrame(scan, content.Location, identity, frame.Tilesheet, frame.RegionName, frame.XTile, frame.YTile);
                            }
                        }

                        break;
                    case SpriteDefinition sprites:
                        foreach (var sprite in sprites.Sprites)
                        {
                            cancellation.ThrowIfCancellationRequested();

                            if (sprite.Frame is { } frame)
                                CheckFrame(scan, content.Location, identity, frame.Tilesheet, frame.RegionName, frame.XTile, frame.YTile);
                        }

                        break;
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _problems.Add(new(
                    content.Location.ToString(),
                    $"Member '{identity}': {ex.Message}",
                    Kind: DefinitionReferenceDiscovery.Classify(ex)));
            }
        }
    }

    private void CheckImage(
        DefinitionReferenceDiscovery scan,
        AssetLocation owner,
        TilesheetDefinition sheet)
    {
        var reference = scan.References.FirstOrDefault(r =>
            DefinitionReferenceDiscovery.Same(r.Document, owner) &&
            r.Member == sheet.Name && r.Target.AssetType == AssetTypes.Image);

        // Unresolved references already carry semantic discovery diagnostics.
        if (reference is null)
            return;

        var image = scan.Resolve(reference.Target, AssetTypes.Image, null);
        using var stream = new MemoryStream(image.Bytes, writable: false);
        using var codec = SKCodec.Create(stream);

        if (codec is null)
            throw new InvalidDataException("Source image is unreadable or has an unsupported format.");

        foreach (var error in TilesheetDefinitionValidator.Validate(sheet, codec.Info.Width, codec.Info.Height))
        {
            _problems.Add(new(
                owner.ToString(),
                $"Tilesheet '{sheet.Name}': {error}",
                reference));
        }
    }

    private void CheckFrame(
        DefinitionReferenceDiscovery scan,
        AssetLocation owner,
        string member,
        string tilesheet,
        string regionName,
        int x,
        int y)
    {
        var reference = scan.References.FirstOrDefault(r =>
            DefinitionReferenceDiscovery.Same(r.Document, owner) &&
            r.Member == member &&
            r.Target.AssetType == AssetTypes.TilesheetDefinition &&
            StringComparer.Ordinal.Equals(r.Selector, tilesheet));

        if (reference is null)
            return;

        var target = scan.Resolve(reference.Target, AssetTypes.TilesheetDefinition, tilesheet);
        var sheet = (TilesheetDefinition)ReadDocument(target).Members()
            .Single(m => StringComparer.Ordinal.Equals(m.Identity, tilesheet)).Member;
        var region = sheet.Regions.FirstOrDefault(r =>
            StringComparer.OrdinalIgnoreCase.Equals(r.Name, regionName));

        if (region is null)
        {
            _problems.Add(new(
                owner.ToString(),
                $"Member '{member}': missing region '{regionName}' in tilesheet '{tilesheet}'.",
                reference,
                ReferenceProblemKind.Missing));
            return;
        }

        var (columns, rows) = TilesheetDefinitionValidator.GridSize(region);

        if (x < 0 || y < 0 || x >= columns || y >= rows)
        {
            _problems.Add(new(
                owner.ToString(),
                $"Member '{member}': frame ({x}, {y}) is outside tilesheet '{tilesheet}' region '{regionName}' ({columns} x {rows}).",
                reference));
        }
    }

    private PackDefinitionDocument ReadDocument(DefinitionReferenceDiscovery.Content content)
    {
        var key = DefinitionReferenceDiscovery.Key(content.Location);

        if (_parsed.TryGetValue(key, out var existing))
            return existing;

        var document = PackDefinitionDocument.Read(
            content.Location.AssetType,
            content.Bytes,
            content.Location.AssetEntryName ?? content.Location.Path)
            ?? throw new InvalidDataException($"Expected a native document: {content.Location}.");
        _parsed.Add(key, document);
        return document;
    }
}
