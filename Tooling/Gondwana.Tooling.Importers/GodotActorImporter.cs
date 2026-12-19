using System.Drawing;
using System.Globalization;
using Gondwana.Drawing.Animation;
using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Drawing.Tilesheets.GTS;
using SkiaSharp;
using static Gondwana.Tooling.Importers.GodotActorResourceFile;
using static Gondwana.Tooling.Importers.GodotTilesetImporter;

namespace Gondwana.Tooling.Importers;

/// <summary>Converts one sprite actor and its optional animation player and state graph.</summary>
internal sealed class GodotActorImporter(ImportPlan plan, string source, IReadOnlyList<GodotResourceSection> sections, bool godot3)
{
    private readonly GodotActorResourceFile _scene = new(source, sections, plan);
    private readonly string _name = ImportNaming.Sanitize(Path.GetFileNameWithoutExtension(source));

    private readonly Dictionary<string, GodotResourceSection> _nodes = sections.Where(s => s.Kind == "node")
        .ToDictionary(NodeAddress, StringComparer.Ordinal);

    private string SpriteType => godot3 ? "Sprite" : "Sprite2D";

    internal void Build(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var trees = _nodes.Where(pair => Type(pair.Value) == "AnimationTree").ToArray();
        SpriteDefinition template;

        if (trees.Length > 1)
            throw new InvalidDataException("Import a standalone actor scene containing at most one AnimationTree.");

        if (trees.Length == 1)
        {
            var (treePath, tree) = trees[0];
            string playerPath = JoinNode(treePath, NodePath(Get(tree.Properties, "anim_player")));

            if (!_nodes.TryGetValue(playerPath, out var player) || Type(player) != "AnimationPlayer")
                throw new InvalidDataException($"AnimationTree does not reference an AnimationPlayer at '{playerPath}'.");

            template = ImportPlayer(playerPath, player, tree, token);
        }
        else
        {
            var players = _nodes.Where(pair => Type(pair.Value) == "AnimationPlayer").ToArray();

            if (players.Length > 1)
                throw new InvalidDataException("This actor has multiple AnimationPlayers. Isolate one actor or bind the intended player to an AnimationTree.");

            string animatedType = godot3 ? "AnimatedSprite" : "AnimatedSprite2D";
            var sprites = _nodes.Where(pair => Type(pair.Value) == SpriteType || Type(pair.Value) == animatedType).ToArray();

            if (sprites.Length == 1 && Type(sprites[0].Value) == animatedType)
            {
                if (players.Length == 1)
                    CheckAuxiliaryPlayer(players[0].Key, players[0].Value, sprites[0].Key, token);

                template = new GodotSpriteFramesImporter(plan, _name, godot3).Build(_scene, sprites[0].Value, token);
            }
            else if (players.Length == 1)
            {
                var (path, player) = players[0];
                template = ImportPlayer(path, player, null, token);
            }
            else
            {
                if (sprites.Length != 1)
                    throw new InvalidDataException($"Isolate one {SpriteType} or {animatedType} to import.");

                template = CreateSprite(sprites[0].Value).Template;
            }
        }

        plan.Add(_name + ".gspr", template);
        plan.Report(ExternalImportSeverity.Warning, "godot.actor.scope",
            trees.Length == 1
                ? "Imported sprite artwork, state cycles and transitions. Scene transforms, scripts, gameplay nodes and travel routing are omitted. Call SetState for direct state changes."
                : "Imported the sprite artwork. Scene transforms, scripts, gameplay, and collision nodes are omitted.");
    }

    private void CheckAuxiliaryPlayer(string playerPath, GodotResourceSection player, string spritePath, CancellationToken token)
    {
        string autoplay = Name(Get(player.Properties, "autoplay", "\"\""));
        string root = NodePath(Get(player.Properties, "root_node", "NodePath(\"..\")"));

        foreach (var (name, address) in PlayerAnimations(player))
        {
            token.ThrowIfCancellationRequested();

            // Match standalone AnimationPlayer handling of the editor's reset pose.
            if (name == "RESET" && autoplay != name)
                continue;

            var (_, clip) = address.File.Resolve(address.Reference, "Animation");
            foreach (var (_, type, path) in GodotActorClip.EnabledTracks(clip))
            {
                int separator = path.IndexOf(':');
                if (separator >= 0 && type is "value" or "bezier")
                {
                    string property = path[(separator + 1)..].Split(':')[0];
                    if (property is "frame" or "frame_progress" or "animation" or "playing" or "speed_scale" or "frames" or "sprite_frames" &&
                        AuxiliaryTarget(playerPath, root, path[..separator]) == spritePath)
                        throw new InvalidDataException($"AnimationPlayer clip '{name}' controls '{path}' on the animated sprite. " +
                            "Bake playback into SpriteFrames or disable the conflicting track before importing.");
                }

                plan.Report(ExternalImportSeverity.Warning, "godot.actor.track",
                    $"Imported SpriteFrames without AnimationPlayer clip '{name}' {type} track '{path}'.");
            }
        }
    }

    // Auxiliary tracks can point outside the imported actor. Do not relax JoinNode for imported tracks.
    private string? AuxiliaryTarget(string playerPath, string root, string target)
    {
        if (root.StartsWith('/') || target.StartsWith('/'))
            return null;

        var parts = playerPath.Split('/', StringSplitOptions.RemoveEmptyEntries).ToList();
        foreach (string part in root.Split('/').Concat(target.Split('/')))
        {
            if (part is "" or ".")
                continue;

            if (part == "..")
            {
                if (parts.Count == 0)
                    return null;

                parts.RemoveAt(parts.Count - 1);
            }
            else if (part.StartsWith('%'))
            {
                // A scene-unique name resolves from the owner, independent of the current parent.
                var matches = _nodes.Where(pair => Get(pair.Value.Properties, "unique_name_in_owner", "false") == "true" &&
                    Name(Get(pair.Value.Attributes, "name")) == part[1..]).ToArray();

                if (matches.Length == 0)
                    return null;

                if (matches.Length > 1)
                    throw new InvalidDataException($"Ambiguous scene-unique name '{part}' in AnimationPlayer target.");

                parts = matches[0].Key.Split('/', StringSplitOptions.RemoveEmptyEntries).ToList();
            }
            else
                parts.Add(part);
        }

        return string.Join('/', parts);
    }

    private SpriteDefinition ImportPlayer(string playerPath, GodotResourceSection player, GodotResourceSection? tree, CancellationToken token)
    {
        string root = JoinNode(playerPath, NodePath(Get(player.Properties, "root_node", "NodePath(\"..\")")));
        var animations = PlayerAnimations(player);
        IEnumerable<string> names = animations.Keys;
        AnimationStateMachineDefinition? machine = null;
        string autoplay = Name(Get(player.Properties, "autoplay", "\"\""));

        if (tree is not null)
            (machine, names) = ReadMachine(tree, token);

        var nativeKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        SpriteDefinition? template = null;
        string? spritePath = null;
        int columns = 0, frameCount = 0;

        foreach (string name in names.Distinct(StringComparer.Ordinal))
        {
            token.ThrowIfCancellationRequested();

            // Godot uses the default library's RESET clip to restore editor property values.
            if (tree is null && name == "RESET" && autoplay != name)
                continue;

            if (!animations.TryGetValue(name, out var address))
                throw new InvalidDataException($"State references animation '{name}' outside the selected player.");

            var (_, clip) = address.File.Resolve(address.Reference, "Animation");
            var track = GodotActorClip.FrameTrack(clip, root, plan, name);

            if (track is null)
            {
                if (tree is not null || name == autoplay)
                    throw new InvalidDataException($"Animation '{name}' needs an enabled sprite frame track.");

                plan.Report(ExternalImportSeverity.Warning, "godot.actor.clip", $"Skipped animation '{name}' because it has no enabled sprite frame track.");
                continue;
            }

            var (frameTrack, node) = track.Value;

            if (!_nodes.TryGetValue(node, out var sprite) || Type(sprite) != SpriteType)
                throw new InvalidDataException($"Frame track '{node}:frame' does not target a {SpriteType} in the actor scene.");

            if (template is null)
            {
                (template, columns, frameCount) = CreateSprite(sprite);
                spritePath = node;
            }
            else if (spritePath != node)
                throw new InvalidDataException("The animations target multiple sprite nodes. Import one actor per scene.");

            string key = CycleKey(name);

            if (!nativeKeys.Add(key))
                throw new InvalidDataException($"Animation names collide at generated cycle key '{key}'.");

            var cycle = GodotActorClip.Convert(clip, frameTrack, key, _name, columns, frameCount, token);
            plan.Add(_name + ".gani", cycle);

            if (tree is null)
            {
                template.AnimationSources.Add(SpriteAnimationSourceDefinition.Loose(key, _name + ".gani"));

                if (name == autoplay)
                {
                    template.AnimationKey = key;
                    template.StartAnimation = Get(player.Properties, "active", Get(player.Properties, "playback_active", "true")) == "true";
                }
            }
        }

        if (template is null)
            throw new InvalidDataException("The actor has no supported sprite frame animations.");

        if (machine is not null)
        {
            var sourceRef = SpriteAnimationSourceDefinition.Loose(machine.Key, _name + ".gani");
            sourceRef.IsStateMachine = true;
            template.AnimationSources.Add(sourceRef);
            template.AnimationStateMachineKey = machine.Key;
            template.StartAnimation = StartsActive(tree!);
            plan.Add(_name + ".gani", machine);
        }
        else if (autoplay.Length > 0 && template.AnimationKey is null)
            throw new InvalidDataException($"AnimationPlayer autoplay '{autoplay}' does not name an imported cycle.");

        return template;
    }

    private string CycleKey(string animation) => _name + "." + ImportNaming.Sanitize(animation);

    private (AnimationStateMachineDefinition Machine, List<string> Names) ReadMachine(GodotResourceSection tree, CancellationToken token)
    {
        var (graphFile, graph) = _scene.Resolve(Get(tree.Properties, "tree_root"), "AnimationNodeStateMachine");
        var machine = new AnimationStateMachineDefinition { Key = _name + ".movement" };
        var names = new List<string>();

        foreach (var (field, reference) in graph.Properties.Where(p => p.Key.StartsWith("states/", StringComparison.Ordinal) && p.Key.EndsWith("/node", StringComparison.Ordinal)))
        {
            token.ThrowIfCancellationRequested();
            var (_, leaf) = graphFile.Resolve(reference, "AnimationNodeAnimation");

            if (Get(leaf.Properties, "play_mode", "0") != "0" || Get(leaf.Properties, "use_custom_timeline", "false") == "true")
                throw new InvalidDataException("Reversed or custom animation timelines require baking before import.");

            string animation = Name(Get(leaf.Properties, "animation"));
            names.Add(animation);
            machine.States.Add(new() { Name = field[7..^5], AnimationKey = CycleKey(animation) });
        }

        if (names.Count == 0)
            throw new InvalidDataException("The actor has no supported named animation states.");

        AddTransitions(machine, graphFile, graph);

        if (!machine.States.Any(s => s.Name == machine.DefaultState))
            throw new InvalidDataException("Set an explicit starting animation state in Godot before importing.");

        foreach (var parameter in machine.Parameters)
            if (Get(tree.Properties, "parameters/conditions/" + parameter.Name, "false") == "true")
                plan.Report(ExternalImportSeverity.Warning, "godot.actor.input", $"Initialize Boolean input '{parameter.Name}' to true on each sprite to match this scene.");

        return (machine, names);
    }

    private bool StartsActive(GodotResourceSection tree)
    {
        if (tree.Properties.TryGetValue("active", out var active))
            return active == "true";

        if (godot3)
            return false;

        // AnimationTree inherited AnimationMixer's active-by-default behavior in Godot 4.2.
        string project = ResolvePath(source, "res://project.godot");
        if (File.Exists(project))
        {
            plan.Dependencies.Add(project);
            foreach (string line in File.ReadLines(project))
            {
                if (!line.TrimStart().StartsWith("config/features", StringComparison.Ordinal))
                    continue;

                foreach (string feature in line.Split('"'))
                    if (Version.TryParse(feature, out var version) && version.Major == 4)
                        return version.Minor >= 2;
            }
        }

        plan.Report(ExternalImportSeverity.Warning, "godot.actor.active",
            "AnimationTree.active is omitted and the Godot minor version is unknown. Using the Godot 4.2+ active default. Check StartAnimation on the template.");
        return true;
    }

    private static string NodeAddress(GodotResourceSection node) =>
        node.Attributes.TryGetValue("parent", out var parent)
            ? JoinNode(Name(parent), Name(Get(node.Attributes, "name"))) : "";

    private Dictionary<string, (GodotActorResourceFile File, string Reference)> PlayerAnimations(GodotResourceSection player)
    {
        var result = new Dictionary<string, (GodotActorResourceFile, string)>(StringComparer.Ordinal);

        if (godot3)
        {
            foreach (var (key, reference) in player.Properties.Where(p => p.Key.StartsWith("anims/", StringComparison.Ordinal)))
                result.Add(key[6..], (_scene, reference));
        }
        else
        {
            // Godot 4 saves library slots either in a dictionary or as libraries/<name> properties.
            var libraries = player.Properties.TryGetValue("libraries", out var raw) ? Fields(raw) : [];

            foreach (var (key, reference) in player.Properties.Where(p => p.Key.StartsWith("libraries/", StringComparison.Ordinal)))
                libraries.Add(key[10..], reference);

            foreach (var (name, reference) in libraries)
            {
                var (file, library) = _scene.Resolve(reference, "AnimationLibrary");

                foreach (var (key, clip) in Fields(Get(library.Properties, "_data")))
                    result.Add(name.Length == 0 ? key : name + "/" + key, (file, clip));
            }
        }

        return result;
    }

    private (SpriteDefinition Template, int Columns, int Count) CreateSprite(GodotResourceSection sprite)
    {
        var fields = sprite.Properties;
        int columns = Integer(Get(fields, "hframes", "1"));
        int rows = Integer(Get(fields, "vframes", "1"));
        string path = _scene.ExternalPath(Get(fields, "texture"), "Texture", "Texture2D", "CompressedTexture2D", "StreamTexture");
        using var input = File.OpenRead(path);
        using var codec = SKCodec.Create(input) ?? throw new InvalidDataException($"Cannot decode sprite sheet '{path}'.");
        var size = new Size(codec.Info.Width, codec.Info.Height);
        var area = Get(fields, "region_enabled", "false") == "true"
            ? TextureRegion(Get(fields, "region_rect"), size, "Sprite")
            : new Rectangle(Point.Empty, size);

        if (columns <= 0 || rows <= 0 || area.Width % columns != 0 || area.Height % rows != 0)
            throw new InvalidDataException($"Sprite area {area.Width}×{area.Height} cannot be divided into {columns}×{rows} whole cells.");

        int count = checked(columns * rows);
        int frame = Integer(Get(fields, "frame", "0"));

        if (frame < 0 || frame >= count)
            throw new InvalidDataException("The initial sprite frame lies outside the sheet.");

        plan.Add(_name + ".gts", new TilesheetDefinition
        {
            Name = _name,
            Image = new() { FilePath = ImportNaming.RelativePath(plan.Request.OutputDirectory, path) },
            Regions = [new() { Name = "default", Area = area, TileSize = new Size(area.Width / columns, area.Height / rows) }]
        });

        var template = new SpriteDefinition
        {
            Key = _name,
            Frame = new() { Tilesheet = _name, RegionName = "default", XTile = frame % columns, YTile = frame / columns },
            TilesheetSources = [SpriteTilesheetSourceDefinition.Loose(_name, _name + ".gts")],
            Visible = Get(fields, "visible", "true") == "true"
        };
        return (template, columns, count);
    }

    private void AddTransitions(AnimationStateMachineDefinition machine, GodotActorResourceFile file, GodotResourceSection graph)
    {
        if (graph.Properties.TryGetValue("start_node", out var start))
            machine.DefaultState = Name(start);

        var items = Items(Get(graph.Properties, "transitions", "[]"), '[', ']');

        if (items.Length % 3 != 0)
            throw new InvalidDataException("Expected transition triples of source, destination and resource.");

        for (int i = 0; i < items.Length; i += 3)
        {
            string from = Name(items[i]), to = Name(items[i + 1]);
            var (_, edge) = file.Resolve(items[i + 2], "AnimationNodeStateMachineTransition");
            var props = edge.Properties;
            string condition = Name(Get(props, "advance_condition", "\"\""));
            int mode = Integer(Get(props, "advance_mode", "1"));

            if (godot3)
            {
                bool automatic = Get(props, "auto_advance", "false") == "true";
                mode = automatic || condition.Length > 0 ? 2 : 1;

                // Godot 3 takes an auto-advance edge even when a named condition is false.
                if (automatic)
                    condition = string.Empty;

                if (Get(props, "disabled", "false") == "true")
                    mode = 0;
            }

            if (mode == 0)
                continue;

            if (mode is not (1 or 2))
                throw new InvalidDataException($"Unknown advance mode on '{from}' to '{to}'.");

            if (Get(props, "advance_expression", "\"\"") != "\"\"" || GodotActorClip.Number(Get(props, "xfade_time", "0")) != 0)
                throw new InvalidDataException($"Transition '{from}' to '{to}' uses an advance expression or crossfade. Bake or simplify it before importing.");

            if (Get(props, "reset", "true") == "false")
                throw new InvalidDataException($"Transition '{from}' to '{to}' resumes the destination playhead. Enable reset before importing.");

            if (!godot3 && from == "Start")
            {
                if (machine.DefaultState.Length > 0 || condition.Length > 0 || mode != 2)
                    throw new InvalidDataException("A Godot 4 actor needs one unconditional automatic Start transition.");

                machine.DefaultState = to;
                continue;
            }

            if (!godot3 && to == "End")
                throw new InvalidDataException($"Transition '{from}' to the graph's End node has no sprite state destination.");

            int switching = Integer(Get(props, "switch_mode", "0"));

            if (switching is not (0 or 2) || (mode == 1 && switching == 2))
                throw new InvalidDataException($"Unsupported synchronized or deferred travel on '{from}' to '{to}'.");

            var transition = new AnimationTransitionDefinition
            {
                From = from,
                To = to,
                Priority = checked(-Integer(Get(props, "priority", "1"))),
                Timing = mode != 2 ? AnimationTransitionTiming.Conditional :
                    switching == 2 ? AnimationTransitionTiming.OnCycleEnd : AnimationTransitionTiming.Automatic
            };

            if (mode == 2 && condition.Length != 0)
            {
                if (!machine.Parameters.Any(p => p.Name == condition))
                    machine.Parameters.Add(new() { Name = condition, Kind = AnimationParameterKind.Boolean });

                transition.Conditions.Add(new() { Parameter = condition, Comparison = AnimationComparison.IsTrue });
            }

            machine.Transitions.Add(transition);
        }

        // At equal priority Godot chooses the last declared edge. Gondwana chooses the first.
        machine.Transitions.Reverse();
    }

    private static int Integer(string raw) => int.Parse(raw, CultureInfo.InvariantCulture);
}
