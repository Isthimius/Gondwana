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

/// <summary>Converts one actor's bound AnimationPlayer, sprite sheet and state graph.</summary>
internal sealed class GodotActorImporter(ImportPlan plan, string source, IReadOnlyList<GodotResourceSection> sections, bool godot3)
{
    private readonly GodotActorResourceFile _scene = new(source, sections, plan);
    private readonly string _name = ImportNaming.Sanitize(Path.GetFileNameWithoutExtension(source));

    internal void Build(CancellationToken token)
    {
        var nodes = sections.Where(s => s.Kind == "node").ToDictionary(NodeAddress, StringComparer.Ordinal);
        var trees = nodes.Where(pair => Type(pair.Value) == "AnimationTree").ToArray();

        if (trees.Length != 1)
            throw new InvalidDataException("Import a standalone actor scene containing exactly one AnimationTree.");

        var (treePath, tree) = trees[0];
        string playerPath = JoinNode(treePath, NodePath(Get(tree.Properties, "anim_player")));

        if (!nodes.TryGetValue(playerPath, out var player) || Type(player) != "AnimationPlayer")
            throw new InvalidDataException($"AnimationTree does not reference an AnimationPlayer at '{playerPath}'.");

        string root = JoinNode(playerPath, NodePath(Get(player.Properties, "root_node", "NodePath(\"..\")")));
        var (graphFile, graph) = _scene.Resolve(Get(tree.Properties, "tree_root"), "AnimationNodeStateMachine");
        var animations = PlayerAnimations(player);
        var machine = new AnimationStateMachineDefinition { Key = _name + ".movement" };
        var clips = new Dictionary<string, AnimationDefinition>(StringComparer.Ordinal);
        var nativeKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string? spritePath = null;
        int columns = 0, frameCount = 0;

        foreach (var (field, reference) in graph.Properties.Where(p => p.Key.StartsWith("states/", StringComparison.Ordinal) && p.Key.EndsWith("/node", StringComparison.Ordinal)))
        {
            token.ThrowIfCancellationRequested();
            var (_, leaf) = graphFile.Resolve(reference, "AnimationNodeAnimation");
            if (Get(leaf.Properties, "play_mode", "0") != "0" || Get(leaf.Properties, "use_custom_timeline", "false") == "true")
                throw new InvalidDataException("Reversed or custom animation timelines require baking before import.");

            string animation = Name(Get(leaf.Properties, "animation"));

            if (!clips.TryGetValue(animation, out var cycle))
            {
                if (!animations.TryGetValue(animation, out var address))
                    throw new InvalidDataException($"State references animation '{animation}' outside the selected player.");

                var (_, clip) = address.File.Resolve(address.Reference, "Animation");
                string key = _name + "." + ImportNaming.Sanitize(animation);

                if (!nativeKeys.Add(key))
                    throw new InvalidDataException($"Animation names collide at generated cycle key '{key}'.");

                var (track, node) = GodotActorClip.FrameTrack(clip, root, plan, animation);

                if (!nodes.TryGetValue(node, out var sprite) || Type(sprite) != (godot3 ? "Sprite" : "Sprite2D"))
                    throw new InvalidDataException($"Frame track '{node}:frame' does not target a sprite in the actor scene.");

                if (spritePath is null)
                {
                    spritePath = node;
                    (columns, frameCount) = AddSheet(sprite);
                }
                else if (spritePath != node)
                    throw new InvalidDataException("The state machine animates multiple sprite nodes.");

                cycle = GodotActorClip.Convert(clip, track, key, _name, columns, frameCount, token);
                clips.Add(animation, cycle);
                plan.Add(_name + ".gani", cycle);
            }

            machine.States.Add(new() { Name = field[7..^5], AnimationKey = cycle.Key });
        }

        if (spritePath is null)
            throw new InvalidDataException("The actor has no supported named animation states.");

        AddTransitions(machine, graphFile, graph);

        if (!machine.States.Any(s => s.Name == machine.DefaultState))
            throw new InvalidDataException("Set an explicit starting animation state in Godot before importing.");

        foreach (var parameter in machine.Parameters)
            if (Get(tree.Properties, "parameters/conditions/" + parameter.Name, "false") == "true")
                plan.Report(ExternalImportSeverity.Warning, "godot.actor.input", $"Initialize Boolean input '{parameter.Name}' to true on each sprite to match this scene.");

        plan.Add(_name + ".gani", machine);
        var sourceRef = SpriteAnimationSourceDefinition.Loose(machine.Key, _name + ".gani");
        sourceRef.IsStateMachine = true;
        var spriteProps = nodes[spritePath].Properties;
        int frame = Integer(Get(spriteProps, "frame", "0"));

        if (frame < 0 || frame >= frameCount)
            throw new InvalidDataException("The initial sprite frame lies outside the sheet.");

        plan.Add(_name + ".gspr", new SpriteDefinition
        {
            Key = _name,
            Frame = new() { Tilesheet = _name, RegionName = "default", XTile = frame % columns, YTile = frame / columns },
            TilesheetSources = [SpriteTilesheetSourceDefinition.Loose(_name, _name + ".gts")],
            AnimationStateMachineKey = machine.Key,
            AnimationSources = [sourceRef],
            StartAnimation = StartsActive(tree),
            Visible = Get(spriteProps, "visible", "true") == "true"
        });

        plan.Report(ExternalImportSeverity.Warning, "godot.actor.scope",
            "Imported sprite artwork, state cycles and transitions. Scene transforms, scripts, gameplay nodes and travel routing are omitted. Call SetState for direct state changes.");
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

    private (int Columns, int Count) AddSheet(GodotResourceSection sprite)
    {
        var fields = sprite.Properties;

        if (Get(fields, "region_enabled", "false") == "true")
            throw new InvalidDataException("Region-enabled sprite sheets require baking before import.");

        int columns = Integer(Get(fields, "hframes", "1"));
        int rows = Integer(Get(fields, "vframes", "1"));
        string path = _scene.ExternalPath(Get(fields, "texture"), "Texture", "Texture2D", "CompressedTexture2D", "StreamTexture");
        using var input = File.OpenRead(path);
        using var codec = SKCodec.Create(input) ?? throw new InvalidDataException($"Cannot decode sprite sheet '{path}'.");
        var image = codec.Info;

        if (columns <= 0 || rows <= 0 || image.Width % columns != 0 || image.Height % rows != 0)
            throw new InvalidDataException($"Image {image.Width}×{image.Height} cannot be divided into {columns}×{rows} whole cells.");

        plan.Add(_name + ".gts", new TilesheetDefinition
        {
            Name = _name,
            Image = new() { FilePath = ImportNaming.RelativePath(plan.Request.OutputDirectory, path) },
            Regions = [new() { Name = "default", Area = new Rectangle(0, 0, image.Width, image.Height), TileSize = new Size(image.Width / columns, image.Height / rows) }]
        });
        return (columns, checked(columns * rows));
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
