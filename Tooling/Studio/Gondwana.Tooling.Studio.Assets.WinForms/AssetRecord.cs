using Gondwana.Assets;
using Gondwana.Audio.GSND;
using Gondwana.Drawing.Animation;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Studio.Shared.WinForms.Dpi;
using Gondwana.Video.GVID;

namespace Gondwana.Tooling.Studio.Assets.WinForms;

internal sealed class AssetRecord
{
    /// <summary>Gets or sets the typed archive category of this row.</summary>
    public AssetTypes AssetType { get; set; }

    /// <summary>Gets or sets the exact archive entry name within its asset type.</summary>
    public string AssetName { get; set; } = string.Empty;

    /// <summary>Gets or sets the uncompressed entry length in bytes.</summary>
    public long SizeBytes { get; set; }

    /// <summary>Gets the entry length formatted with up to two decimal places and a base-1024 B, KB, MB, or GB suffix.</summary>
    public string DisplaySize => Parent is null ? FormatSize(SizeBytes) : string.Empty;

    public string DisplayType => _memberType ?? FormatType(AssetType);
    public string DisplayName => _memberName ?? AssetName;

    // Only keep labels and indexes. The preview loader owns its own parsed documents.
    private readonly string? _memberName;
    private readonly string? _memberType;
    private List<AssetRecord>? _children;

    internal AssetRecord? Parent { get; }
    internal int Depth => Parent is null ? 0 : Parent.Depth + 1;
    internal int DefinitionIndex { get; }
    internal int ResourceIndex { get; private init; }
    internal ToolbarGlyphs.EditingCommand? Glyph { get; }
    internal bool CanExpand => _children?.Count > 0 || (_children is null && Parent is null && PackDefinitionDocument.IsNative(AssetType));
    internal (AssetTypes Type, string File, string? Member) ExpansionKey => (AssetType, AssetName, _memberName);

    internal AssetRecord() { }

    private AssetRecord(AssetRecord parent, string name, string type, int definitionIndex, ToolbarGlyphs.EditingCommand? glyph = null)
    {
        Parent = parent;
        AssetName = parent.AssetName;
        AssetType = parent.AssetType;
        _memberName = name;
        _memberType = type;
        DefinitionIndex = definitionIndex;
        Glyph = glyph;
    }

    internal bool Matches(AssetRecord row) =>
        AssetType == row.AssetType && AssetName == row.AssetName && _memberType == row._memberType &&
        _memberName == row._memberName && Parent?._memberName == row.Parent?._memberName;

    internal IReadOnlyList<AssetRecord> Children(AssetsFile archive)
    {
        if (_children is not null)
            return _children;

        _children = [];

        if (!PackDefinitionDocument.IsNative(AssetType) || Parent is not null)
            return _children;

        try
        {
            using var stream = archive.Get(AssetType, AssetName)!;
            using var buffer = new MemoryStream();
            stream.CopyTo(buffer);
            var document = PackDefinitionDocument.Read(AssetType, buffer.ToArray(), AssetName)!;

            foreach (var (name, member) in document.Members())
            {
                // Match the preview selector's document order, including machines after animations.
                int index = _children.Count;
                var row = member switch
                {
                    AnimationDefinition => new AssetRecord(this, name, "Animation", index, ToolbarGlyphs.EditingCommand.Play),
                    AnimationStateMachineDefinition => new AssetRecord(this, name, "State machine", index, ToolbarGlyphs.EditingCommand.StateMachine),
                    AudioDefinition => new AssetRecord(this, name, "Sound group", index),
                    VideoDefinition => new AssetRecord(this, name, "Video collection", index),
                    _ => new AssetRecord(this, name, DisplayType, index)
                };
                row._children = member switch
                {
                    AnimationStateMachineDefinition machine => machine.States
                        .Select(state => new AssetRecord(row, state.Name, "State", index, ToolbarGlyphs.EditingCommand.State)).ToList(),
                    AudioDefinition audio => audio.Resources
                        .Select((sound, i) => new AssetRecord(row, sound.Key, "Sound", index) { ResourceIndex = i }).ToList(),
                    VideoDefinition video => video.Resources
                        .Select((clip, i) => new AssetRecord(row, clip.Key, "Video", index) { ResourceIndex = i }).ToList(),
                    _ => null
                };
                _children.Add(row);
            }
        }
        catch (Exception ex)
        {
            _children.Clear();
            _children.Add(new(this, ex.Message, "Read error", 0, ToolbarGlyphs.EditingCommand.Warning));
        }

        return _children;
    }

    internal static string FormatType(AssetTypes type) => type switch
    {
        AssetTypes.TilesheetDefinition => "Tilesheet",
        AssetTypes.AnimationDefinition => "Animation",
        AssetTypes.SceneDefinition => "Scene",
        AssetTypes.SpriteDefinition => "Sprite",
        AssetTypes.AudioDefinition => "Sound",
        AssetTypes.VideoDefinition => "Video definition",
        AssetTypes.Svg => "SVG",
        _ => type.ToString()
    };

    private static string FormatSize(long size)
    {
        string[] suffixes = ["B", "KB", "MB", "GB"];
        double value = size;
        int index = 0;

        while (value >= 1024 && index < suffixes.Length - 1)
        {
            value /= 1024;
            index++;
        }

        return $"{value:0.##} {suffixes[index]}";
    }
}
