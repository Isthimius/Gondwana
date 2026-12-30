using System.ComponentModel;
using Gondwana.Assets;
using Gondwana.Audio.GSND;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Scenes.GSCN;
using Gondwana.Tooling.Assets;
using Spectre.Console.Cli;

namespace Gondwana.Cli.Commands.Definitions;

/// <summary>Options for inspecting a loose document or an exact typed archive entry.</summary>
internal sealed class NativeDefinitionSettings : CommandSettings
{
    [CommandArgument(0, "<file>")]
    public string File { get; init; } = "";

    [CommandOption("--entry")]
    [Description("Exact entry name when file identifies an archive.")]
    public string? Entry { get; init; }

    [CommandOption("-p|--password")]
    [Description("Password for the input archive.")]
    public string? Password { get; init; }

    [CommandOption("--root")]
    [Description("Authorized local dependency root; defaults to the input file directory.")]
    public string? Root { get; init; }

    [CommandOption("--credentials")]
    [Description("JSON map of absolute dependency archive paths to passwords.")]
    public string? Credentials { get; init; }
}

internal abstract class NativeDefinitionCommand : Command<NativeDefinitionSettings>
{
    protected abstract AssetTypes Type { get; }
    protected abstract bool ShowInfo { get; }

    /// <inheritdoc/>
    public override int Execute(CommandContext context, NativeDefinitionSettings settings, CancellationToken cancellationToken)
    {
        try
        {
            using var reader = new NativeDefinitionReader(settings, cancellationToken);
            var location = reader.Input(Type);
            var bytes = reader.Read(location);
            var errors = new HashSet<string>(StringComparer.Ordinal);
            var document = PackDefinitionDocument.Read(Type, bytes, location.AssetEntryName ?? location.Path)
                           ?? throw new InvalidDataException("Expected a native definition document.");
            document.Validate(location.ToString());
            var members = document.Members().ToArray();

            if (ShowInfo)
            {
                DefinitionConsole.Heading($"Document: {location}");
                if (document.SharedAnimationSources is { } sources)
                    DefinitionConsole.Summary(("Shared animation sources", sources.Count));

                foreach (var (identity, member) in members)
                    PrintMember(identity, member);
            }

            var references = DefinitionConsole.Table("Member", "Type", "Path / Entry", "Selector");
            var external = DefinitionConsole.Table("Member", "Field", "URI (not fetched)");
            int referenceCount = 0;
            int externalCount = 0;

            SemanticPackPlan.Discover(
                location,
                bytes,
                (target, type, selector, stateMachine) => reader.Resolve(location, target, type, selector, stateMachine),
                reference =>
                {
                    if (ShowInfo)
                    {
                        DefinitionConsole.Row(
                            references,
                            reference.Member,
                            reference.Target.AssetType,
                            reference.Target.AssetEntryName is null
                                ? reference.Target.Path
                                : $"{reference.Target.Path} :: {reference.Target.AssetEntryName}",
                            reference.Selector);
                        referenceCount++;
                    }
                },
                cancellationToken,
                (_, error) => errors.Add(error.Message),
                (member, uri, field) =>
                {
                    if (ShowInfo)
                    {
                        DefinitionConsole.Row(external, member, field, uri);
                        externalCount++;
                    }
                },
                missingNavigationProfile: message => errors.Add(message));

            if (referenceCount > 0)
            {
                DefinitionConsole.Heading("Resolved dependencies");
                DefinitionConsole.Write(references);
            }

            if (externalCount > 0)
            {
                DefinitionConsole.Heading("External URIs");
                DefinitionConsole.Write(external);
            }

            foreach (var error in errors)
                DefinitionConsole.Error(error);

            DefinitionConsole.Result(errors.Count == 0, members.Length);

            return errors.Count == 0 ? 0 : 1;
        }
        catch (Exception ex)
        {
            DefinitionConsole.Error(ex.Message);
            return 1;
        }
    }

    private static void PrintMember(string identity, object member)
    {
        switch (member)
        {
            case Gondwana.Drawing.Animation.AnimationStateMachineDefinition machine:
                DefinitionConsole.Heading($"State machine: {identity}");
                DefinitionConsole.Summary(("Default state", machine.DefaultState), ("States", machine.States.Count),
                    ("Transitions", machine.Transitions.Count));
                break;
            case AnimationDefinition animation:
                PrintAnimation(identity, animation);
                break;
            case SceneDefinition scene:
                PrintScene(identity, scene);
                break;
            case SpriteDefinition sprites:
                PrintSprites(identity, sprites);
                break;
            case AudioDefinition audio:
                PrintAudio(identity, audio);
                break;
        }
    }

    private static void PrintAnimation(string identity, AnimationDefinition animation)
    {
        DefinitionConsole.Heading($"Animation: {identity}");
        DefinitionConsole.Summary(
            ("Cycle", animation.CycleType),
            ("Throttle (s)", animation.ThrottleTime),
            ("Frames", animation.Frames.Count),
            ("Tilesheet sources", animation.TilesheetSources.Count),
            ("Hide on end", animation.HideTileOnCycleEnd));
        var table = DefinitionConsole.Table("#", "Tilesheet", "Region", "Frame (X, Y)", "Duration (s)");

        for (int i = 0; i < animation.Frames.Count; i++)
        {
            var frame = animation.Frames[i];
            DefinitionConsole.Row(
                table,
                i,
                frame.Tilesheet,
                frame.RegionName,
                $"({frame.XTile}, {frame.YTile})",
                frame.DurationSeconds?.ToString() ?? "Default");
        }

        DefinitionConsole.Heading("Frames");
        DefinitionConsole.Write(table);
    }

    private static void PrintScene(string identity, SceneDefinition scene)
    {
        DefinitionConsole.Heading($"Scene: {identity}");
        DefinitionConsole.Summary(
            ("Layers", scene.Layers.Count),
            ("Sprite placements", scene.Layers.Sum(layer => (long)layer.Sprites.Count)),
            ("Sprite template sources", scene.SpriteSources.Count),
            ("Tile placements", scene.Layers.Sum(layer => (long)layer.Tiles.Count)),
            ("Tilesheet sources", scene.TilesheetSources.Count),
            ("Animation sources", scene.AnimationSources.Count),
            ("Collision groups", scene.CollisionGroups.Count),
            ("Collision profiles", scene.CollisionProfiles.Count));
        var table = DefinitionConsole.Table(
            "Layer", "Coordinates", "Grid", "Tile size", "Tiles", "Sprites", "Z", "Parallax", "Visible");

        foreach (var layer in scene.Layers)
        {
            DefinitionConsole.Row(
                table,
                layer.ID,
                layer.CoordinateSystemType,
                $"{layer.Columns} x {layer.Rows}",
                $"{layer.TileWidth} x {layer.TileHeight}",
                layer.Tiles.Count,
                layer.Sprites.Count,
                layer.ZOrder,
                layer.Parallax,
                layer.Visible ? "Yes" : "No");
        }

        DefinitionConsole.Heading("Scene layers");
        DefinitionConsole.Write(table);
    }

    private static void PrintSprites(string identity, SpriteDefinition sprites)
    {
        DefinitionConsole.Heading($"Sprite template: {identity}");
        DefinitionConsole.Summary(
            ("Tilesheet", sprites.Frame?.Tilesheet),
            ("Animation", sprites.AnimationKey),
            ("Visible", sprites.Visible),
            ("Render size", sprites.RenderSize),
            ("Tilesheet sources", sprites.TilesheetSources.Count),
            ("Animation sources", sprites.AnimationSources.Count));
    }

    private static void PrintAudio(string identity, AudioDefinition audio)
    {
        DefinitionConsole.Heading($"Audio definition: {identity}");
        DefinitionConsole.Summary(("Resources", audio.Resources.Count));
        var table = DefinitionConsole.Table("Resource", "Source", "Volume", "Pan", "Speed", "Loop");

        foreach (var resource in audio.Resources)
        {
            DefinitionConsole.Row(
                table,
                resource.Key,
                resource.SourceKind,
                resource.Volume,
                resource.Pan,
                resource.PlaybackSpeed,
                resource.IsLooping ? "Yes" : "No");
        }

        DefinitionConsole.Heading("Audio resources");
        DefinitionConsole.Write(table);
    }
}

internal sealed class AnimationInfoCommand : NativeDefinitionCommand
{
    protected override AssetTypes Type => AssetTypes.AnimationDefinition;
    protected override bool ShowInfo => true;
}

internal sealed class AnimationValidateCommand : NativeDefinitionCommand
{
    protected override AssetTypes Type => AssetTypes.AnimationDefinition;
    protected override bool ShowInfo => false;
}

internal sealed class SceneInfoCommand : NativeDefinitionCommand
{
    protected override AssetTypes Type => AssetTypes.SceneDefinition;
    protected override bool ShowInfo => true;
}

internal sealed class SceneValidateCommand : NativeDefinitionCommand
{
    protected override AssetTypes Type => AssetTypes.SceneDefinition;
    protected override bool ShowInfo => false;
}

internal sealed class SpriteInfoCommand : NativeDefinitionCommand
{
    protected override AssetTypes Type => AssetTypes.SpriteDefinition;
    protected override bool ShowInfo => true;
}

internal sealed class SpriteValidateCommand : NativeDefinitionCommand
{
    protected override AssetTypes Type => AssetTypes.SpriteDefinition;
    protected override bool ShowInfo => false;
}

internal sealed class AudioInfoCommand : NativeDefinitionCommand
{
    protected override AssetTypes Type => AssetTypes.AudioDefinition;
    protected override bool ShowInfo => true;
}

internal sealed class AudioValidateCommand : NativeDefinitionCommand
{
    protected override AssetTypes Type => AssetTypes.AudioDefinition;
    protected override bool ShowInfo => false;
}
