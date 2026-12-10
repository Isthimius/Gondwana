using Gondwana.Assets;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Tooling.Animations.Editing;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Tilesheets.Sources;

namespace Gondwana.Tooling.Studio.Animations.WinForms;

/// <summary>Owns decoded sources independently of the short-lived dropdown snapshots.</summary>
internal sealed class AnimationNextCyclePreviewCache(AssetPackageCatalog packages) : IDisposable
{
    private readonly Dictionary<ResourceAddress, TilesheetSource?> _previews = [];
    private readonly List<TilesheetSource> _owned = [];
    private ResourceAddress? _documentAddress;
    private string? _baseDirectory;
    private bool _disposed;

    internal void Refresh(AnimationDocument document, IEnumerable<ResourceAddress> required, TilesheetSource[] borrowed)
    {
        var address = document.PackedLocation is { } packed
            ? new ResourceAddress(packed)
            : document.FilePath is { } path
                ? new ResourceAddress(new AuthoringResource(path, AssetTypes.AnimationDefinition))
                : null;

        if (_documentAddress != address || !string.Equals(_baseDirectory, document.BaseDirectory,
                OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
        {
            Clear();
            _documentAddress = address;
            _baseDirectory = document.BaseDirectory;
        }

        var addresses = required.ToHashSet();

        foreach (var (key, source) in _previews.ToArray())
        {
            if (!addresses.Contains(key) || source is not null && !_owned.Contains(source) && !borrowed.Contains(source))
                Remove(key);
        }

        foreach (var source in borrowed)
        {
            var key = new ResourceAddress(source.Resource, source.Definition.Name);

            if (!addresses.Contains(key) || _previews.TryGetValue(key, out var current) && ReferenceEquals(current, source))
                continue;

            Remove(key);
            _previews.Add(key, source);
        }
    }

    internal TilesheetSource? Find(ResourceAddress address) => _previews.GetValueOrDefault(address);

    internal void Prepare(ResourceAddress address, Func<bool> isCurrent)
    {
        if (_disposed || !isCurrent() || _previews.ContainsKey(address))
            return;

        TilesheetSource? loaded = null;

        try
        {
            loaded = TilesheetSource.LoadResource(address.Resource, address.Member, packages);

            if (_disposed || !isCurrent())
                return;

            _previews.Add(address, loaded);
            _owned.Add(loaded);
            loaded = null;
        }
        catch (Exception ex) when (AnimationNextCyclePropertySource.IsPreviewException(ex))
        {
            if (!_disposed && isCurrent())
                _previews.Add(address, null);
        }
        finally
        {
            loaded?.Dispose();
        }
    }

    private void Remove(ResourceAddress address)
    {
        if (_previews.Remove(address, out var source) && source is not null && _owned.Remove(source))
            source.Dispose();
    }

    private void Clear()
    {
        _previews.Clear();

        foreach (var source in _owned)
            source.Dispose();

        _owned.Clear();
    }

    public void Dispose()
    {
        _disposed = true;
        Clear();
    }
}

/// <summary>First-frame previews for logical members of one currently open GANI document.</summary>
internal sealed class AnimationNextCyclePropertySource : IDisposable
{
    internal sealed record Member(AnimationDefinition Definition, string Key,
        AnimationFrameDefinition? Frame, ResourceAddress? Tilesheet);

    private readonly AnimationDocument _document;
    private readonly AnimationNextCyclePreviewCache _cache;
    private readonly Func<bool> _ownerIsCurrent;
    private readonly Member _self;
    private bool _invalid;

    internal Member[] Members { get; }
    internal string SourceText { get; }
    internal string SelfKey => _self.Key;
    internal bool IsCurrent => !_invalid && _ownerIsCurrent();

    internal AnimationNextCyclePropertySource(AnimationDocument document, AnimationNextCyclePreviewCache cache,
        TilesheetSource[] borrowed, Func<bool> ownerIsCurrent)
    {
        _document = document;
        _cache = cache;
        _ownerIsCurrent = ownerIsCurrent;
        _self = Describe(document.SelectedDefinition);
        Members = document.Definitions
            .Where(member => !string.IsNullOrWhiteSpace(member.Key) && member.Key == member.Key.Trim() &&
                             document.Definitions.Count(candidate => KeysEqual(candidate.Key, member.Key)) == 1)
            .OrderBy(member => member.Key, StringComparer.OrdinalIgnoreCase)
            .Select(Describe).ToArray();

        SourceText = document.PackedLocation is { } packed
            ? $"{Path.GetFileName(packed.Path)}/{packed.AssetEntryName}"
            : document.FilePath is { } path ? Path.GetFileName(path) : "current document";

        cache.Refresh(document, Members.Prepend(_self).Select(member => member.Tilesheet).OfType<ResourceAddress>(), borrowed);
        document.Changed += DocumentChanged;
    }

    internal ThumbnailChoices Choices(string? current)
    {
        Prepare(_self);

        foreach (var member in Members)
        {
            if (!IsCurrent)
                break;

            Prepare(member);
        }

        return new AnimationNextCycleChoices(this, current);
    }

    internal void PreparePreview(string? key)
    {
        if (Find(key) is { } member)
            Prepare(member);
    }

    internal FramePreview? Preview(string? key) => Find(key) is { } member ? Preview(member) : null;

    internal FramePreview? Preview(Member member)
    {
        if (!IsCurrent || member.Frame is not { } frame || member.Tilesheet is not { } address ||
            _cache.Find(address) is not { Image: { } image } source)
            return null;

        try
        {
            return source.TryResolve(frame, out _, out var bounds) && bounds.Width > 0 && bounds.Height > 0 &&
                   new Rectangle(Point.Empty, image.Size).Contains(bounds)
                ? new FramePreview(image, bounds)
                : null;
        }
        catch (OverflowException)
        {
            return null;
        }
    }

    internal bool IsAmbiguous(string key) => _document.Definitions.Count(member => KeysEqual(member.Key, key)) > 1;

    internal static bool KeysEqual(string? left, string? right) => StringComparer.OrdinalIgnoreCase.Equals(left, right);

    private Member? Find(string? key) => string.IsNullOrWhiteSpace(key)
        ? _self
        : Members.FirstOrDefault(member => KeysEqual(member.Key, key));

    private Member Describe(AnimationDefinition definition)
    {
        var first = definition.Frames.FirstOrDefault();
        var frame = first is null ? null : new AnimationFrameDefinition
        {
            Tilesheet = first.Tilesheet,
            RegionName = first.RegionName,
            XTile = first.XTile,
            YTile = first.YTile
        };

        ResourceAddress? address = null;

        if (frame is not null)
        {
            var references = definition.TilesheetSources.Where(source => source.Tilesheet == frame.Tilesheet)
                .Take(2).ToArray();

            if (references.Length == 1)
            {
                try
                {
                    address = new ResourceAddress(AuthoringResourceResolver.TilesheetSource(references[0], _document.BaseDirectory),
                        frame.Tilesheet);
                }
                catch (Exception ex) when (IsPreviewException(ex))
                {
                    // Incomplete authoring sources remain editable logical choices.
                }
            }
        }

        return new(definition, definition.Key, frame, address);
    }

    private void Prepare(Member member)
    {
        if (member.Tilesheet is { } address)
            _cache.Prepare(address, () => IsCurrent);
    }

    private void DocumentChanged(object? sender, EventArgs e) => _invalid = true;

    public void Dispose()
    {
        _invalid = true;
        _document.Changed -= DocumentChanged;
    }

    internal static bool IsPreviewException(Exception exception) => exception is IOException or InvalidDataException
        or ArgumentException or InvalidOperationException or NotSupportedException or UnauthorizedAccessException
        or OperationCanceledException or System.Runtime.InteropServices.ExternalException;
}

internal sealed class AnimationNextCycleChoices : ThumbnailChoices
{
    private readonly AnimationNextCyclePropertySource _source;
    private readonly string? _unavailable;
    internal override int Count => _source.Members.Length + 1 + (_unavailable is null ? 0 : 1);

    internal AnimationNextCycleChoices(AnimationNextCyclePropertySource source, string? current)
    {
        _source = source;

        if (!string.IsNullOrWhiteSpace(current) && !source.Members.Any(member =>
                AnimationNextCyclePropertySource.KeysEqual(member.Key, current)))
            _unavailable = current;
    }

    internal override ThumbnailChoice this[int index]
    {
        get
        {
            if (index == 0)
                return new(string.Empty, $"(self) — {_source.SelfKey} (clear key)",
                    _source.Preview(string.Empty), _source.IsCurrent);

            if (index == _source.Members.Length + 1 && _unavailable is not null)
            {
                string reason = _source.IsAmbiguous(_unavailable) ? "ambiguous" : "unavailable";
                return new(_unavailable, $"{_unavailable} ({reason})", null, CanSelect: false);
            }

            var member = _source.Members[index - 1];
            return new(member.Key, member.Key + " — " + _source.SourceText, _source.Preview(member), _source.IsCurrent);
        }
    }

    internal override int IndexOf(object? value)
    {
        if (value is not string key || string.IsNullOrWhiteSpace(key))
            return 0;

        int index = Array.FindIndex(_source.Members, member => AnimationNextCyclePropertySource.KeysEqual(member.Key, key));
        return index >= 0 ? index + 1 : AnimationNextCyclePropertySource.KeysEqual(key, _unavailable)
            ? _source.Members.Length + 1
            : -1;
    }
}
