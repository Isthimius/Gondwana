using System.Drawing;
using System.Globalization;
using Gondwana.Drawing.Animation;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Drawing.Tilesheets.GTS;
using SkiaSharp;
using static Gondwana.Tooling.Importers.GodotActorResourceFile;
using static Gondwana.Tooling.Importers.GodotTilesetImporter;

namespace Gondwana.Tooling.Importers;

/// <summary>Converts a standalone AnimatedSprite or AnimatedSprite2D and its SpriteFrames library.</summary>
internal sealed class GodotSpriteFramesImporter(ImportPlan plan, string actor, bool godot3)
{
    private sealed record Sheet(TilesheetDefinition Definition, Size Size)
    {
        internal Dictionary<Rectangle, string> Regions { get; } = [];
    }

    private readonly Dictionary<string, Sheet> _sheets = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (string Sheet, string Region)> _textures = new(StringComparer.Ordinal);
    private Size? _frameSize;

    internal SpriteDefinition Build(GodotActorResourceFile scene, GodotResourceSection sprite, CancellationToken token)
    {
        var props = sprite.Properties;
        var (file, library) = scene.Resolve(Get(props, godot3 ? "frames" : "sprite_frames"), "SpriteFrames");
        string selected = Name(Get(props, "animation", "\"default\""));
        string autoplay = godot3
            ? (Get(props, "playing", "false") == "true" ? selected : "")
            : Name(Get(props, "autoplay", "\"\""));
        int index = int.Parse(Get(props, "frame", "0"), CultureInfo.InvariantCulture);
        double scale = GodotActorClip.Number(Get(props, "speed_scale", "1"));
        var template = new SpriteDefinition
        {
            Key = actor,
            Visible = Get(props, "visible", "true") == "true",
            StartAnimation = autoplay.Length != 0
        };
        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        bool foundSelection = false;
        bool foundPlayback = false;

        foreach (string raw in Items(Get(library.Properties, "animations"), '[', ']'))
        {
            token.ThrowIfCancellationRequested();
            var fields = Fields(raw);
            string name = Name(Get(fields, "name"));
            string key = actor + "." + ImportNaming.Sanitize(name);

            if (string.IsNullOrWhiteSpace(name) || !keys.Add(key))
                throw new InvalidDataException($"Empty or duplicate SpriteFrames cycle key '{key}'.");

            var cycle = ConvertCycle(file, fields, key, scale, token);
            plan.Add(actor + ".gani", cycle);
            template.AnimationSources.Add(SpriteAnimationSourceDefinition.Loose(key, actor + ".gani"));

            // Godot 4 can autoplay a different clip from the pose saved in the editor.
            if (name == selected)
            {
                if (index < 0 || index >= cycle.Frames.Count)
                    throw new InvalidDataException($"Saved frame {index} lies outside animation '{name}'.");

                var pose = cycle.Frames[index];
                template.Frame = new() { Tilesheet = pose.Tilesheet, RegionName = pose.RegionName, XTile = 0, YTile = 0 };
                foundSelection = true;
            }

            if (name == (template.StartAnimation ? autoplay : selected))
            {
                template.AnimationKey = key;
                foundPlayback = true;
            }
        }

        if (!foundSelection || !foundPlayback)
            throw new InvalidDataException($"SpriteFrames is missing animation '{(!foundSelection ? selected : autoplay)}'.");

        foreach (var sheet in _sheets.Values)
        {
            plan.Add(actor + ".gts", sheet.Definition);
            template.TilesheetSources.Add(SpriteTilesheetSourceDefinition.Loose(sheet.Definition.Name, actor + ".gts"));
        }

        return template;
    }

    private AnimationDefinition ConvertCycle(GodotActorResourceFile file, Dictionary<string, string> fields,
        string key, double scale, CancellationToken token)
    {
        double fps = GodotActorClip.Number(Get(fields, "speed")) * scale;
        string loop = Get(fields, "loop", "true");
        var frames = Items(Get(fields, "frames"), '[', ']');

        if (scale <= 0 || fps <= 0 || !double.IsFinite(fps) || frames.Length == 0)
            throw new InvalidDataException($"Animation '{key}' requires frames, positive FPS and a positive speed_scale.");

        var cycle = new AnimationDefinition
        {
            Key = key,
            CycleType = loop switch
            {
                "true" or "1" => CycleType.Repeating,
                "false" or "0" => CycleType.Simple,
                "2" when !godot3 => CycleType.PingPong,
                _ => throw new InvalidDataException($"Invalid loop setting for '{key}'.")
            }
        };
        var sources = new HashSet<string>(StringComparer.Ordinal);

        foreach (string raw in frames)
        {
            token.ThrowIfCancellationRequested();
            string texture = raw;
            double duration = 1;

            if (!godot3)
            {
                var frame = Fields(raw);
                texture = Get(frame, "texture");
                duration = GodotActorClip.Number(Get(frame, "duration", "1"));
            }

            double seconds = duration / fps;
            if (!AnimationTransitionDefinition.IsPlayableDuration(seconds))
                throw new InvalidDataException($"Invalid frame duration in '{key}'.");

            if (!_textures.TryGetValue(texture, out var cell))
            {
                cell = ResolveTexture(file, texture);
                _textures.Add(texture, cell);
            }

            if (sources.Add(cell.Sheet))
                cycle.TilesheetSources.Add(AnimationTilesheetSourceDefinition.Loose(cell.Sheet, actor + ".gts"));

            cycle.Frames.Add(new() { Tilesheet = cell.Sheet, RegionName = cell.Region, XTile = 0, YTile = 0, DurationSeconds = seconds });
        }

        return cycle;
    }

    private (string Sheet, string Region) ResolveTexture(GodotActorResourceFile file, string texture)
    {
        if (texture.StartsWith("ExtResource(", StringComparison.Ordinal))
        {
            string path = file.ExternalPath(texture, "Texture", "Texture2D", "CompressedTexture2D", "StreamTexture", "AtlasTexture");

            if (!string.Equals(Path.GetExtension(path), ".tres", StringComparison.OrdinalIgnoreCase))
                return Cell(path, null);

            return Atlas(file.ReadExternal(path, "AtlasTexture"));
        }

        return Atlas(file.Resolve(texture, "AtlasTexture"));
    }

    private (string Sheet, string Region) Atlas((GodotActorResourceFile File, GodotResourceSection Section) atlas)
    {
        var props = atlas.Section.Properties;
        string path = atlas.File.ExternalPath(Get(props, "atlas"), "Texture", "Texture2D", "CompressedTexture2D", "StreamTexture");

        if (props.TryGetValue("margin", out var margin) && Geometry(margin, "Rect2", 4).Any(value => value != 0))
            throw new InvalidDataException("Bake AtlasTexture margins into the image before importing.");

        return Cell(path, props.GetValueOrDefault("region"));
    }

    private (string Sheet, string Region) Cell(string path, string? region)
    {
        if (!_sheets.TryGetValue(path, out var sheet))
        {
            using var input = File.OpenRead(path);
            using var codec = SKCodec.Create(input) ?? throw new InvalidDataException($"Cannot decode texture '{path}'.");
            var definition = new TilesheetDefinition
            {
                Name = _sheets.Count == 0 ? actor : $"{actor}_{_sheets.Count + 1}",
                Image = new() { FilePath = ImportNaming.RelativePath(plan.Request.OutputDirectory, path) }
            };
            sheet = new Sheet(definition, new Size(codec.Info.Width, codec.Info.Height));
            _sheets.Add(path, sheet);
        }

        var area = region is null ? new Rectangle(Point.Empty, sheet.Size) : TextureRegion(region, sheet.Size, "AtlasTexture", atlasDefaults: true);

        // Sprite fixes its natural render size from the initial pose, even across cycle changes.
        _frameSize ??= area.Size;
        if (area.Size != _frameSize.Value)
            throw new InvalidDataException("SpriteFrames must use a common frame size. Pad each image to the same canvas before importing.");

        if (!sheet.Regions.TryGetValue(area, out var name))
        {
            name = sheet.Regions.Count == 0 ? "default" : $"frame_{sheet.Regions.Count}";
            sheet.Regions.Add(area, name);
            sheet.Definition.Regions.Add(new() { Name = name, Area = area, TileSize = area.Size });
        }

        return (sheet.Definition.Name, name);
    }
}
