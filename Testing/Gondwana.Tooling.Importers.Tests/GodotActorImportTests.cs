using System.Drawing;
using Gondwana.Drawing.Animation;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Drawing.Tilesheets.GTS;

namespace Gondwana.Tooling.Importers.Tests;

public sealed class GodotActorImportTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));

    public GodotActorImportTests()
    {
        Directory.CreateDirectory(_root);
        string fixtures = Path.Combine(AppContext.BaseDirectory, "Fixtures");
        foreach (string path in Directory.GetFiles(Path.Combine(fixtures, "GodotActors")))
            File.Copy(path, Path.Combine(_root, Path.GetFileName(path)));

        foreach (string file in new[] { "project.godot", "atlas.png" })
            File.Copy(Path.Combine(fixtures, "Godot4", file), Path.Combine(_root, file));
    }

    public void Dispose() => Directory.Delete(_root, true);

    private ExternalImportRequest Request(int version) => new(Path.Combine(_root, $"actor{version}.tscn"), Path.Combine(_root, "out"));

    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    public void ActorRoundTripsThroughGroupedNativeDocuments(int version)
    {
        var request = Request(version);
        var importer = Assert.Single(ExternalImporterRegistry.CreateProviders(), provider => provider.CanImport(request.SourcePath));
        var analysis = importer.Analyze(request);
        Assert.True(analysis.CanImport, string.Join(Environment.NewLine, analysis.Diagnostics));
        Assert.False(Directory.Exists(request.OutputDirectory));
        Assert.Contains(Path.Combine(_root, "atlas.png"), analysis.Dependencies);
        if (version == 4)
            Assert.Contains(Path.Combine(_root, "moves.tres"), analysis.Dependencies);

        var result = importer.Import(request);
        Assert.Equal(3, result.WrittenFiles.Count);
        string name = $"actor{version}";
        string Output(string extension) => Path.Combine(request.OutputDirectory, name + extension);
        var sheet = Assert.Single(TilesheetDefinitionSerializer.Instance.LoadAll(Output(".gts")));
        Assert.Equal(new Size(16, 16), Assert.Single(sheet.Regions).TileSize);
        var animations = AnimationDefinitionSerializer.Instance.LoadDocument(Output(".gani"));
        var machine = Assert.Single(animations.StateMachines);
        Assert.Equal("idle", machine.DefaultState);
        var swing = Assert.Single(machine.States, state => state.Name == "swing");
        var cycle = Assert.Single(animations.Definitions, clip => clip.Key == swing.AnimationKey);
        Assert.Equal(CycleType.Simple, cycle.CycleType);
        Assert.Equal(new[] { 0, 1, 2, 3 }, cycle.Frames.Select(f => f.XTile));
        Assert.All(cycle.Frames, frame => Assert.Equal(.125, frame.DurationSeconds!.Value, 8));
        var strike = Assert.Single(machine.Transitions, t => t.To == "swing");
        Assert.Equal(AnimationTransitionTiming.Automatic, strike.Timing);
        Assert.Equal("hit", Assert.Single(strike.Conditions).Parameter);
        Assert.Equal(AnimationTransitionTiming.OnCycleEnd, Assert.Single(machine.Transitions, t => t.From == "swing").Timing);
        var template = Assert.Single(SpriteDefinitionSerializer.Instance.LoadDocument(Output(".gspr")).Definitions);
        Assert.Equal(machine.Key, template.AnimationStateMachineKey);
        Assert.True(template.StartAnimation);
        var source = Assert.Single(template.AnimationSources);
        Assert.True(source.IsStateMachine);
        Assert.Equal(name + ".gani", source.GaniPath);
    }

    [Theory]
    [InlineData(3, null, true)]
    [InlineData(3, "swing", true)]
    [InlineData(4, null, true)]
    [InlineData(4, "moves/swing", true)]
    [InlineData(4, "moves/swing", false)]
    public void AnimationPlayerImportsCyclesAndKeepsTheAuthoredPose(int version, string? autoplay, bool active)
    {
        var request = Request(version);
        string scene = File.ReadAllText(request.SourcePath);
        scene = scene[..scene.IndexOf("[node name=\"Tree\"", StringComparison.Ordinal)];
        scene = scene.Replace("vframes = 2", "vframes = 2\nframe = 5");

        if (autoplay is not null)
            scene += $"\nautoplay = \"{autoplay}\"\n";

        if (!active)
            scene += "\nactive = false\n";

        File.WriteAllText(request.SourcePath, scene);
        var importer = new GodotSceneImporter();
        var analysis = importer.Analyze(request);
        Assert.True(analysis.CanImport, string.Join(Environment.NewLine, analysis.Diagnostics));
        Assert.False(Directory.Exists(request.OutputDirectory));
        var result = importer.Import(request);
        Assert.Equal(3, result.WrittenFiles.Count);
        string prefix = $"actor{version}." + (version == 4 ? "moves-" : "");
        var gani = AnimationDefinitionSerializer.Instance.LoadDocument(Path.Combine(request.OutputDirectory, $"actor{version}.gani"));
        Assert.Empty(gani.StateMachines);
        Assert.Equal(new[] { prefix + "idle", prefix + "swing" }, gani.Definitions.Select(c => c.Key).Order());
        var sprite = Assert.Single(SpriteDefinitionSerializer.Instance.LoadDocument(Path.Combine(request.OutputDirectory, $"actor{version}.gspr")).Definitions);
        Assert.Null(sprite.AnimationStateMachineKey);
        Assert.Equal(autoplay is null ? null : prefix + "swing", sprite.AnimationKey);
        Assert.Equal(autoplay is not null && active, sprite.StartAnimation);
        Assert.Equal((1, 1), (sprite.Frame!.XTile, sprite.Frame.YTile));
        Assert.Equal(gani.Definitions.Select(c => c.Key).Order(), sprite.AnimationSources.Select(s => s.AnimationKey).Order());
        Assert.All(sprite.AnimationSources, s =>
        {
            Assert.False(s.IsStateMachine);
            Assert.Equal($"actor{version}.gani", s.GaniPath);
        });
    }

    [Fact]
    public void PlayerSkipsEditorResetAndNonvisualClipsButRejectsUnplayableAutoplay()
    {
        var request = Request(3);
        string scene = File.ReadAllText(request.SourcePath);
        scene = scene[..scene.IndexOf("[node name=\"Tree\"", StringComparison.Ordinal)];
        scene = scene.Insert(scene.IndexOf("[node ", StringComparison.Ordinal),
            "[sub_resource type=\"Animation\" id=99]\ntracks/0/type = \"value\"\ntracks/0/path = NodePath(\"Art:visible\")\n\n");
        scene += "\nanims/RESET = SubResource(1)\nanims/blink = SubResource(99)\n";
        File.WriteAllText(request.SourcePath, scene);
        var importer = new GodotSceneImporter();
        var analysis = importer.Analyze(request);
        Assert.True(analysis.CanImport, string.Join(Environment.NewLine, analysis.Diagnostics));
        var gani = Assert.Single(analysis.Artifacts, a => a.Kind == "GANI");
        Assert.Equal(new[] { "actor3.idle", "actor3.swing" }, gani.LogicalKeys.Order());
        Assert.Contains(analysis.Diagnostics, d => d.Code == "godot.actor.clip" && d.Message.Contains("blink"));

        File.AppendAllText(request.SourcePath, "autoplay = \"blink\"\n");
        var result = importer.Import(request);
        Assert.False(result.Analysis.CanImport);
        Assert.Contains(result.Analysis.Diagnostics, d => d.Severity == ExternalImportSeverity.Error && d.Message.Contains("blink"));
        Assert.Empty(result.WrittenFiles);
    }

    [Fact]
    public void StaticSpriteUsesItsTextureRegionWithoutGeneratingAnimations()
    {
        var request = Request(4);
        File.WriteAllText(request.SourcePath, """
            [gd_scene format=3]
            [ext_resource type="Texture2D" path="res://atlas.png" id="sheet"]
            [node name="Chest" type="Sprite2D"]
            texture = ExtResource("sheet")
            region_enabled = true
            region_rect = Rect2(4, 8, 17, 13)
            [node name="Notifier" type="VisibleOnScreenNotifier2D" parent="."]
            """);
        var importer = new GodotSceneImporter();
        var result = importer.Import(request);
        Assert.True(result.Analysis.CanImport, string.Join(Environment.NewLine, result.Analysis.Diagnostics));
        Assert.Equal(2, result.WrittenFiles.Count);
        var sheet = Assert.Single(TilesheetDefinitionSerializer.Instance.LoadAll(Path.Combine(request.OutputDirectory, "actor4.gts")));
        var region = Assert.Single(sheet.Regions);
        Assert.Equal(new Rectangle(4, 8, 17, 13), region.Area);
        Assert.Equal(new Size(17, 13), region.TileSize);
        var sprite = Assert.Single(SpriteDefinitionSerializer.Instance.LoadDocument(Path.Combine(request.OutputDirectory, "actor4.gspr")).Definitions);
        Assert.Equal(sheet.Name, sprite.Frame!.Tilesheet);
        Assert.Empty(sprite.AnimationSources);
        Assert.False(sprite.StartAnimation);
        Assert.False(File.Exists(Path.Combine(request.OutputDirectory, "actor4.gani")));
    }

    [Theory]
    [InlineData("Area2D")]
    [InlineData("Node2D")]
    public void ScenesWithoutArtworkGetOneActionableDiagnostic(string root)
    {
        var request = Request(4);
        File.WriteAllText(request.SourcePath, $"[gd_scene format=3]\n[node name=\"Root\" type=\"{root}\"]\n");
        var result = new GodotSceneImporter().Import(request);
        Assert.False(result.Analysis.CanImport);
        var diagnostic = Assert.Single(result.Analysis.Diagnostics);
        Assert.Contains("no importable sprite artwork or tile layers", diagnostic.Message);
        Assert.Empty(result.WrittenFiles);
        Assert.False(Directory.Exists(request.OutputDirectory));
    }

    [Theory]
    [InlineData("4.1", false)]
    [InlineData("4.2", true)]
    public void OmittedActiveUsesProjectVersion(string version, bool expected)
    {
        var request = Request(4);
        File.WriteAllText(request.SourcePath, File.ReadAllText(request.SourcePath).Replace("active = true", ""));
        File.AppendAllText(Path.Combine(_root, "project.godot"), $"\n[application]\nconfig/features=PackedStringArray(\"{version}\", \"GL Compatibility\")\n");
        var result = new GodotSceneImporter().Import(request);
        Assert.True(result.Analysis.CanImport, string.Join(Environment.NewLine, result.Analysis.Diagnostics));
        Assert.Contains(Path.Combine(_root, "project.godot"), result.Analysis.Dependencies);
        var sprite = Assert.Single(SpriteDefinitionSerializer.Instance.LoadDocument(Path.Combine(request.OutputDirectory, "actor4.gspr")).Definitions);
        Assert.Equal(expected, sprite.StartAnimation);
    }

    [Fact]
    public void ExistingMachineKeyIsCheckedIndependentlyOfCycleKeys()
    {
        var request = Request(3);
        Directory.CreateDirectory(request.OutputDirectory);
        string other = Path.Combine(request.OutputDirectory, "other.gani");
        AnimationDefinitionSerializer.Instance.SaveDocument(other, new()
        {
            StateMachines = [new() { Key = "ACTOR3.MOVEMENT", DefaultState = "waiting", States = [new() { Name = "waiting" }] }]
        });
        var analysis = new GodotSceneImporter().Analyze(request);
        Assert.Contains(analysis.Diagnostics, d => d.Code == "key.exists");
    }

    [Fact]
    public void GodotThreeAutoAdvanceIgnoresAnAdditionalFalseCondition()
    {
        var request = Request(3);
        File.WriteAllText(request.SourcePath, File.ReadAllText(request.SourcePath).Replace("auto_advance = true", "auto_advance = true\nadvance_condition = \"unused\""));
        var result = new GodotSceneImporter().Import(request);
        Assert.True(result.Analysis.CanImport, string.Join(Environment.NewLine, result.Analysis.Diagnostics));
        var document = AnimationDefinitionSerializer.Instance.LoadDocument(Path.Combine(request.OutputDirectory, "actor3.gani"));
        Assert.Empty(Assert.Single(Assert.Single(document.StateMachines).Transitions, t => t.From == "swing").Conditions);
    }

    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    public void CrossfadesBlockTheWholeConversion(int version)
    {
        var request = Request(version);
        File.WriteAllText(request.SourcePath, File.ReadAllText(request.SourcePath).Replace("switch_mode = 2", "switch_mode = 2\nxfade_time = 0.25"));
        var result = new GodotSceneImporter().Import(request);
        Assert.False(result.Analysis.CanImport);
        Assert.Contains(result.Analysis.Diagnostics, d => d.Message.Contains("crossfade", StringComparison.Ordinal));
        Assert.Empty(result.WrittenFiles);
        Assert.False(Directory.Exists(request.OutputDirectory));
    }
}
