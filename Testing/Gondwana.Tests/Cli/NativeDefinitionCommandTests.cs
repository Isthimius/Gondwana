using System.Text;
using Gondwana.Assets;
using Gondwana.Audio.GSND;
using Gondwana.Cli.Commands.Definitions;
using Spectre.Console;
using Spectre.Console.Cli;

namespace Gondwana.Tests.Cli;

public sealed partial class SemanticAssetPackTests
{
    private static int RunDefinition(params string[] args)
    {
        var app = new CommandApp();

        app.Configure(config =>
        {
            config.AddCommand<AnimationInfoCommand>("animation-info");
            config.AddCommand<AnimationValidateCommand>("animation-validate");
            config.AddCommand<SceneInfoCommand>("scene-info");
            config.AddCommand<SceneValidateCommand>("scene-validate");
            config.AddCommand<SpriteInfoCommand>("sprite-info");
            config.AddCommand<SpriteValidateCommand>("sprite-validate");
            config.AddCommand<AudioInfoCommand>("audio-info");
            config.AddCommand<AudioValidateCommand>("audio-validate");
        });

        return app.Run(args);
    }

    /// <summary>Scene inspection resolves an implicit packed sprite template using its registry key semantics.</summary>
    [Fact]
    public void NativeSceneInspectionMatchesImplicitPackedTemplateWithoutRegardToCase()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Output)!);

        using (var archive = AssetsFile.LoadOrCreate(Output, null, false, register: false))
        {
            using var templates = new MemoryStream(Encoding.UTF8.GetBytes(
                """{"Definitions":[{"Key":"Decoy"},{"Key":"Guard","Visible":true}]}"""));
            using var scene = new MemoryStream(Encoding.UTF8.GetBytes(
                """{"Definitions":[{"ID":"map","Layers":[{"ID":"actors","Columns":2,"Rows":2,"Sprites":[{"TemplateKey":"GUARD"}]}]}]}"""));
            archive.Add(AssetTypes.SpriteDefinition, "characters.gspr", templates);
            archive.Add(AssetTypes.SceneDefinition, "map.gscn", scene);
            archive.Save();
        }

        Assert.Equal(0, RunDefinition("scene-validate", Output, "--entry", "map.gscn"));
    }

    /// <summary>All four formats support loose and encrypted packed multi-member inspection.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NativeDefinitionInspectionIsReadOnly(bool legacy)
    {
        Content(true, legacy);
        (string Command, string File)[] documents =
        [
            ("animation", "cycles.gani"),
            ("scene", "worlds.gscn"),
            ("sprite", "actors.gspr"),
            ("audio", "sounds.gsnd")
        ];
        var originals = Directory.GetFiles(Source).ToDictionary(path => path, File.ReadAllBytes);

        foreach (var (command, file) in documents)
        {
            var path = Path.Combine(Source, file);
            Assert.Equal(0, RunDefinition(command + "-info", path));
            Assert.Equal(0, RunDefinition(command + "-validate", path));
        }

        foreach (var pair in originals)
            Assert.Equal(pair.Value, File.ReadAllBytes(pair.Key));

        Assert.Equal(0, Run("assets", "pack", Source, Output, "--password", "secret", "--encrypt"));
        Directory.Delete(Source, true);
        var archive = File.ReadAllBytes(Output);

        foreach (var (command, file) in documents)
        {
            Assert.Equal(0, RunDefinition(command + "-info", Output, "--entry", file, "--password", "secret"));
            Assert.Equal(0, RunDefinition(command + "-validate", Output, "--entry", file, "--password", "secret"));
        }

        Assert.Equal(1, RunDefinition("audio-validate", Output, "--entry", "sounds", "--password", "secret"));
        Assert.Equal(1, RunDefinition("audio-validate", Output, "--entry", "sounds.gsnd", "--password", "wrong"));
        Assert.Equal(archive, File.ReadAllBytes(Output));
    }

    /// <summary>Malformed input and missing direct dependencies fail validation.</summary>
    [Fact]
    public void NativeDefinitionInspectionRejectsInvalidInput()
    {
        Content(true, false);
        var animation = Path.Combine(Source, "cycles.gani");
        var scene = Path.Combine(Source, "worlds.gscn");
        var sprite = Path.Combine(Source, "actors.gspr");
        var audio = Path.Combine(Source, "sounds.gsnd");

        File.Delete(Path.Combine(Source, "tiles.gts"));
        Assert.Equal(1, RunDefinition("animation-validate", animation));
        Assert.Equal(1, RunDefinition("scene-validate", scene));
        Assert.Equal(1, RunDefinition("sprite-validate", sprite));
        Assert.Equal(1, RunDefinition("animation-info", audio));
        File.Delete(Path.Combine(Source, "sound0.wav"));
        Assert.Equal(1, RunDefinition("audio-validate", audio));
        File.WriteAllText(scene, "not JSON");
        Assert.Equal(1, RunDefinition("scene-info", scene));
    }

    /// <summary>Recognized native documents cannot be read as incompatible loose media dependencies.</summary>
    [Fact]
    public void NativeDefinitionInspectionRejectsMismatchedLooseDependency()
    {
        Content(true, false);
        var audio = Path.Combine(Source, "sounds.gsnd");
        var document = new AudioDefinitionDocument
        {
            Definitions =
            [
                new()
                {
                    Key = "sounds",
                    Resources = [new() { Key = "wrong-type", FilePath = "cycles.gani" }]
                }
            ]
        };
        File.WriteAllText(audio, AudioDefinitionSerializer.Instance.ToDocumentJson(document));
        Assert.Equal(1, RunDefinition("audio-validate", audio));
        Assert.Equal(1, RunDefinition("audio-info", audio));
    }

    /// <summary>Authored square brackets render literally rather than being interpreted as markup.</summary>
    [Fact]
    public void NativeInspectionTablesEscapeAuthoredText()
    {
        var audio = Path.Combine(Source, "[sounds].gsnd");
        var document = new AudioDefinitionDocument
        {
            Definitions =
            [
                new()
                {
                    Key = "sounds[one]",
                    Resources =
                    [
                        new()
                        {
                            Key = "remote[one]",
                            SourceKind = AudioResourceSourceKind.Uri,
                            SourceUri = "https://example.invalid/sound.wav"
                        }
                    ]
                }
            ]
        };
        File.WriteAllText(audio, AudioDefinitionSerializer.Instance.ToDocumentJson(document));
        var original = AnsiConsole.Console;
        using var output = new StringWriter();
        AnsiConsole.Console = AnsiConsole.Create(new AnsiConsoleSettings
        {
            Ansi = AnsiSupport.No,
            ColorSystem = ColorSystemSupport.NoColors,
            Out = new AnsiConsoleOutput(output)
        });

        try
        {
            Assert.Equal(0, RunDefinition("audio-info", audio));
            var text = output.ToString();
            Assert.Contains("sounds[one]", text);
            Assert.Contains("remote[one]", text);
            Assert.Contains("Audio resources", text);
            Assert.Contains("External URIs", text);
        }
        finally
        {
            AnsiConsole.Console = original;
        }
    }

    /// <summary>Outside dependencies require explicit root authorization; URIs are never fetched.</summary>
    [Fact]
    public void NativeDefinitionInspectionBoundsLocalReads()
    {
        var media = Path.Combine(_root, "sound.wav");
        File.WriteAllBytes(media, [1, 2, 3]);
        var audio = Path.Combine(Source, "sounds.gsnd");
        var document = new AudioDefinitionDocument
        {
            Definitions =
            [
                new()
                {
                    Key = "sounds",
                    Resources =
                    [
                        new() { Key = "local", FilePath = "../sound.wav" },
                        new()
                        {
                            Key = "remote",
                            SourceKind = AudioResourceSourceKind.Uri,
                            SourceUri = "https://example.invalid/sound.wav"
                        }
                    ]
                }
            ]
        };
        File.WriteAllText(audio, AudioDefinitionSerializer.Instance.ToDocumentJson(document));
        Assert.Equal(1, RunDefinition("audio-validate", audio));
        Assert.Equal(0, RunDefinition("audio-validate", audio, "--root", _root));
    }
}
