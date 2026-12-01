using System.ComponentModel;
using Gondwana.Assets;
using Gondwana.Audio.GSND;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Scenes.GSCN;
using Gondwana.Tooling.Assets;
using Spectre.Console;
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
                AnsiConsole.WriteLine($"Document: {location}");

                foreach (var (identity, member) in members)
                    PrintMember(identity, member);
            }

            SemanticPackPlan.Discover(
                location,
                bytes,
                (target, type, selector) => reader.Resolve(location, target, type, selector),
                reference =>
                {
                    if (ShowInfo)
                        AnsiConsole.WriteLine($"Reference: {reference.Member} -> {reference.Target} ({reference.Selector ?? "physical resource"})");
                },
                cancellationToken,
                (_, error) => errors.Add(error.Message),
                (member, uri, field) =>
                {
                    if (ShowInfo)
                        AnsiConsole.WriteLine($"External URI: {member} {field} -> {uri} (not fetched)");
                });

            foreach (var error in errors)
                AnsiConsole.WriteLine($"Fail: {error}");

            if (errors.Count == 0)
                AnsiConsole.WriteLine($"OK: {members.Length} definition(s) validated.");

            return errors.Count == 0 ? 0 : 1;
        }
        catch (Exception ex)
        {
            AnsiConsole.WriteLine($"Fail: {ex.Message}");
            return 1;
        }
    }

    private static void PrintMember(string identity, object member)
    {
        switch (member)
        {
            case AnimationDefinition animation:
                AnsiConsole.WriteLine(
                    $"Animation: {identity}; cycle {animation.CycleType}; throttle {animation.ThrottleTime}s; frames {animation.Frames.Count}; tilesheet sources {animation.TilesheetSources.Count}");
                AnsiConsole.WriteLine($"  Next cycle: {animation.NextCycleKey ?? "(none)"}; hide on end: {animation.HideTileOnCycleEnd}");

                foreach (var frame in animation.Frames)
                    AnsiConsole.WriteLine($"  Frame: {frame.Tilesheet}/{frame.RegionName} ({frame.XTile}, {frame.YTile}); duration {frame.DurationSeconds?.ToString() ?? "default"}");

                break;
            case SceneDefinition scene:
                AnsiConsole.WriteLine(
                    $"Scene: {identity}; layers {scene.Layers.Count}; tilesheet sources {scene.TilesheetSources.Count}; animation sources {scene.AnimationSources.Count}; collision groups {scene.CollisionGroups.Count}; profiles {scene.CollisionProfiles.Count}");

                foreach (var layer in scene.Layers)
                    AnsiConsole.WriteLine(
                        $"  Layer: {layer.ID}; {layer.CoordinateSystemType}; grid {layer.Columns} x {layer.Rows}; tile {layer.TileWidth} x {layer.TileHeight}; placements {layer.Tiles.Count}; z-order {layer.ZOrder}; parallax {layer.Parallax}; visible {layer.Visible}");

                break;
            case SpriteDefinition sprites:
                AnsiConsole.WriteLine(
                    $"Sprite definition: {identity}; sprites {sprites.Sprites.Count}; scene sources {sprites.SceneSources.Count}; tilesheet sources {sprites.TilesheetSources.Count}; animation sources {sprites.AnimationSources.Count}");

                foreach (var sprite in sprites.Sprites)
                    AnsiConsole.WriteLine(
                        $"  Sprite: {sprite.Nickname ?? sprite.Id.ToString()}; scene {sprite.SceneId}/{sprite.SceneLayerId}; position {sprite.Position}; animation {sprite.AnimationKey ?? "(none)"}");

                break;
            case AudioDefinition audio:
                AnsiConsole.WriteLine($"Audio definition: {identity}; resources {audio.Resources.Count}");

                foreach (var resource in audio.Resources)
                    AnsiConsole.WriteLine(
                        $"  Resource: {resource.Key}; {resource.SourceKind}; volume {resource.Volume}; pan {resource.Pan}; speed {resource.PlaybackSpeed}; loop {resource.IsLooping}");

                break;
        }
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
