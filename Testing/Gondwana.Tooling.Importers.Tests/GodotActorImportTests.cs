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

    private ExternalImportRequest MixedActor(int version, string type, string path)
    {
        var request = Request(version);
        string scene = version == 3
            ? """
              [gd_scene format=2]
              [ext_resource type="Texture" path="res://atlas.png" id=1]
              [sub_resource type="SpriteFrames" id=1]
              animations = [{"name": "run", "speed": 5, "loop": true, "frames": [ExtResource(1)]}]
              [sub_resource type="Animation" id=2]
              """
            : """
              [gd_scene format=3]
              [ext_resource type="Texture2D" path="res://atlas.png" id="sheet"]
              [sub_resource type="SpriteFrames" id="clips"]
              animations = [{"name": &"run", "speed": 5, "loop": true, "frames": [{"duration": 1, "texture": ExtResource("sheet")}] }]
              [sub_resource type="Animation" id="effect"]
              """;
        scene += $"""

            tracks/0/type = "{type}"
            tracks/0/path = NodePath("{path}")
            tracks/1/type = "value"
            tracks/1/path = NodePath("Art:frame")
            tracks/1/enabled = false

            """;
        scene += version == 3
            ? """
              [node name="Root" type="Node2D"]
              [node name="Art" type="AnimatedSprite" parent="."]
              frames = SubResource(1)
              animation = "run"
              playing = true
              [node name="Effects" type="AnimationPlayer" parent="."]
              anims/flash = SubResource(2)
              autoplay = "flash"
              """
            : """
              [sub_resource type="AnimationLibrary" id="lib"]
              _data = {&"flash": SubResource("effect")}
              [node name="Root" type="Node2D"]
              [node name="Art" type="AnimatedSprite2D" parent="."]
              unique_name_in_owner = true
              sprite_frames = SubResource("clips")
              animation = &"run"
              autoplay = "run"
              [node name="Other" type="Node2D" parent="."]
              unique_name_in_owner = true
              [node name="Effects" type="AnimationPlayer" parent="."]
              libraries = {&"": SubResource("lib")}
              autoplay = "flash"
              """;
        File.WriteAllText(request.SourcePath, scene);
        return request;
    }

    [Theory]
    [InlineData(3, "value", "Art:modulate")]
    [InlineData(4, "value", "Art:modulate")]
    [InlineData(4, "bezier", "Art:self_modulate:a")]
    [InlineData(4, "value", "Art:position")]
    [InlineData(4, "audio", "Sound")]
    [InlineData(4, "value", "Other:frame")]
    [InlineData(4, "value", "../Other:frame")]
    [InlineData(4, "value", "%Other:frame")]
    [InlineData(4, "value", "/root/Other:frame")]
    public void AuxiliaryPlayerKeepsSpriteFramesAndReportsOmittedTrack(int version, string type, string path)
    {
        var request = MixedActor(version, type, path);
        var result = new GodotSceneImporter().Import(request);
        Assert.True(result.Analysis.CanImport, string.Join(Environment.NewLine, result.Analysis.Diagnostics));
        var warning = Assert.Single(result.Analysis.Diagnostics, d => d.Code == "godot.actor.track");
        Assert.Equal(ExternalImportSeverity.Warning, warning.Severity);
        Assert.Contains("flash", warning.Message);
        Assert.Contains(path, warning.Message);
        string Output(string extension) => Path.Combine(request.OutputDirectory, $"actor{version}" + extension);
        var sheet = Assert.Single(TilesheetDefinitionSerializer.Instance.LoadAll(Output(".gts")));
        var cycle = Assert.Single(AnimationDefinitionSerializer.Instance.LoadDocument(Output(".gani")).Definitions);
        var sprite = Assert.Single(SpriteDefinitionSerializer.Instance.LoadDocument(Output(".gspr")).Definitions);
        Assert.Equal($"actor{version}.run", cycle.Key);
        Assert.Equal(sheet.Name, sprite.Frame!.Tilesheet);
        Assert.Equal(cycle.Key, sprite.AnimationKey);
        Assert.True(sprite.StartAnimation);
    }

    [Theory]
    [InlineData(3, "value", "Art:frame")]
    [InlineData(3, "value", "Art:playing")]
    [InlineData(4, "value", "Art:frame")]
    [InlineData(4, "value", "%Art:frame")]
    [InlineData(4, "value", "Art:animation")]
    [InlineData(4, "bezier", "Art:speed_scale")]
    [InlineData(4, "value", "Art:sprite_frames")]
    public void CompetingPlaybackTrackReportsClipAndTargetBeforeWriting(int version, string type, string path)
    {
        var request = MixedActor(version, type, path);
        var result = new GodotSceneImporter().Import(request);
        Assert.False(result.Analysis.CanImport);
        Assert.Contains(result.Analysis.Diagnostics, d => d.Severity == ExternalImportSeverity.Error &&
            d.Message.Contains("flash") && d.Message.Contains(path) && d.Message.Contains("SpriteFrames"));
        Assert.Empty(result.WrittenFiles);
        Assert.False(Directory.Exists(request.OutputDirectory));
    }

    [Fact]
    public void AnimatedSprite2DUsesSavedAtlasPoseAndIndependentAutoplay()
    {
        var request = Request(4);
        File.WriteAllText(request.SourcePath, """
            [gd_scene format=3]
            [ext_resource type="Texture2D" path="res://atlas.png" id="sheet"]
            [sub_resource type="AtlasTexture" id="left"]
            atlas = ExtResource("sheet")
            region = Rect2(0, 0, 16, 16)
            [sub_resource type="AtlasTexture" id="right"]
            atlas = ExtResource("sheet")
            region = Rect2(16, 0, 16, 16)
            [sub_resource type="SpriteFrames" id="clips"]
            animations = [{
            "frames": [{"duration": 1.0, "texture": SubResource("left")},
                       {"duration": 2.0, "texture": SubResource("right")}],
            "loop": true, "name": &"walk", "speed": 6.0
            }, {
            "frames": [{"duration": 1.0, "texture": SubResource("left")}],
            "loop": false, "name": &"idle", "speed": 5.0
            }]
            [node name="Body" type="CharacterBody2D"]
            [node name="Actor" type="AnimatedSprite2D" parent="."]
            sprite_frames = SubResource("clips")
            animation = &"walk"
            frame = 1
            autoplay = "idle"
            speed_scale = 2.0
            """);

        var result = new GodotSceneImporter().Import(request);
        Assert.True(result.Analysis.CanImport, string.Join(Environment.NewLine, result.Analysis.Diagnostics));
        Assert.Equal(3, result.WrittenFiles.Count);
        string Output(string extension) => Path.Combine(request.OutputDirectory, "actor4" + extension);
        var sheet = Assert.Single(TilesheetDefinitionSerializer.Instance.LoadAll(Output(".gts")));
        Assert.Equal(2, sheet.Regions.Count);
        var cycles = AnimationDefinitionSerializer.Instance.LoadDocument(Output(".gani")).Definitions;
        var walk = Assert.Single(cycles, c => c.Key == "actor4.walk");
        Assert.Equal(CycleType.Repeating, walk.CycleType);
        Assert.Equal(1d / 12, walk.Frames[0].DurationSeconds!.Value, 8);
        Assert.Equal(1d / 6, walk.Frames[1].DurationSeconds!.Value, 8);
        Assert.Equal(CycleType.Simple, Assert.Single(cycles, c => c.Key == "actor4.idle").CycleType);
        var sprite = Assert.Single(SpriteDefinitionSerializer.Instance.LoadDocument(Output(".gspr")).Definitions);
        Assert.True(sprite.StartAnimation);
        Assert.Equal("actor4.idle", sprite.AnimationKey);
        Assert.Equal(2, sprite.AnimationSources.Count);
        Assert.Equal(walk.Frames[1].RegionName, sprite.Frame!.RegionName);
        Assert.Equal(new Rectangle(16, 0, 16, 16), Assert.Single(sheet.Regions, r => r.Name == sprite.Frame!.RegionName).Area);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AnimatedSpriteReadsExternalLibraryWithLocalIdsAndMultipleImages(bool playing)
    {
        var request = Request(3);
        File.Copy(Path.Combine(_root, "atlas.png"), Path.Combine(_root, "other.png"));
        string library = Path.Combine(_root, "frames.tres");
        File.WriteAllText(library, """
            [gd_resource type="SpriteFrames" format=2]
            [ext_resource path="res://atlas.png" type="Texture" id=1]
            [ext_resource path="res://other.png" type="Texture" id=2]
            [resource]
            animations = [ {
            "frames": [ ExtResource( 1 ), ExtResource( 2 ), ExtResource( 1 ) ],
            "loop": true, "name": "default", "speed": 4.0
            } ]
            """);
        File.WriteAllText(request.SourcePath, $"""
            [gd_scene format=2]
            [ext_resource path="res://frames.tres" type="SpriteFrames" id=1]
            [node name="Actor" type="AnimatedSprite"]
            frames = ExtResource( 1 )
            frame = 1
            playing = {(playing ? "true" : "false")}
            """);

        var result = new GodotSceneImporter().Import(request);
        Assert.True(result.Analysis.CanImport, string.Join(Environment.NewLine, result.Analysis.Diagnostics));
        Assert.Contains(library, result.Analysis.Dependencies);
        string Output(string extension) => Path.Combine(request.OutputDirectory, "actor3" + extension);
        var sheets = TilesheetDefinitionSerializer.Instance.LoadAll(Output(".gts"));
        Assert.Equal(2, sheets.Count);
        var cycle = Assert.Single(AnimationDefinitionSerializer.Instance.LoadDocument(Output(".gani")).Definitions);
        Assert.Equal(2, cycle.TilesheetSources.Count);
        Assert.Equal(3, cycle.Frames.Count);
        Assert.Equal(.25, cycle.Frames[0].DurationSeconds!.Value, 8);
        Assert.NotEqual(cycle.Frames[0].Tilesheet, cycle.Frames[1].Tilesheet);
        Assert.Equal(cycle.Frames[0].Tilesheet, cycle.Frames[2].Tilesheet);
        var sprite = Assert.Single(SpriteDefinitionSerializer.Instance.LoadDocument(Output(".gspr")).Definitions);
        Assert.Equal(playing, sprite.StartAnimation);
        Assert.Equal(cycle.Key, sprite.AnimationKey);
        Assert.Equal(cycle.Frames[1].Tilesheet, sprite.Frame!.Tilesheet);
    }

    [Theory]
    [InlineData(0, CycleType.Simple)]
    [InlineData(1, CycleType.Repeating)]
    [InlineData(2, CycleType.PingPong)]
    public void AnimatedSprite2DResolvesExternalAtlasAndNumericLoopModes(int mode, CycleType expected)
    {
        var request = Request(4);
        string atlas = Path.Combine(_root, "cell.tres");
        File.WriteAllText(atlas, """
            [gd_resource type="AtlasTexture" format=3]
            [ext_resource type="Texture2D" path="res://atlas.png" id="image"]
            [resource]
            atlas = ExtResource("image")
            region = Rect2(1, 2, 12, 13)
            """);
        File.WriteAllText(request.SourcePath, $$"""
            [gd_scene format=3]
            [ext_resource type="Texture2D" path="res://cell.tres" id="image"]
            [ext_resource type="Texture2D" path="res://atlas.png" id="sheet"]
            [sub_resource type="AtlasTexture" id="second"]
            atlas = ExtResource("sheet")
            region = Rect2(16, 0, 12, 13)
            [sub_resource type="SpriteFrames" id="clips"]
            animations = [{"frames": [{"duration": 1, "texture": ExtResource("image")},
                {"duration": 1, "texture": SubResource("second")}],
                "loop": {{mode}}, "name": &"default", "speed": 6}]
            [node name="Actor" type="AnimatedSprite2D"]
            sprite_frames = SubResource("clips")
            """);

        var result = new GodotSceneImporter().Import(request);
        Assert.True(result.Analysis.CanImport, string.Join(Environment.NewLine, result.Analysis.Diagnostics));
        Assert.Contains(atlas, result.Analysis.Dependencies);
        string Output(string extension) => Path.Combine(request.OutputDirectory, "actor4" + extension);
        var sheet = Assert.Single(TilesheetDefinitionSerializer.Instance.LoadAll(Output(".gts")));
        Assert.Contains(sheet.Regions, r => r.Area == new Rectangle(1, 2, 12, 13));
        var cycle = Assert.Single(AnimationDefinitionSerializer.Instance.LoadDocument(Output(".gani")).Definitions);
        Assert.Equal(expected, cycle.CycleType);
        var sprite = Assert.Single(SpriteDefinitionSerializer.Instance.LoadDocument(Output(".gspr")).Definitions);
        Assert.False(sprite.StartAnimation);
        Assert.Equal(cycle.Key, sprite.AnimationKey);
    }

    [Theory]
    [InlineData("", true)]
    [InlineData("region = Rect2(0, 0, 0, 0)", true)]
    [InlineData("region = Rect2(0, 0, 12, 13)", false)]
    public void AtlasDefaultsMatchWholeImageAndMixedSizesFailAnalysis(string region, bool valid)
    {
        var request = Request(4);
        File.WriteAllText(request.SourcePath, $$"""
            [gd_scene format=3]
            [ext_resource type="Texture2D" path="res://atlas.png" id="sheet"]
            [sub_resource type="AtlasTexture" id="atlas"]
            atlas = ExtResource("sheet")
            {{region}}
            [sub_resource type="SpriteFrames" id="clips"]
            animations = [{"frames": [{"texture": SubResource("atlas")}, {"texture": ExtResource("sheet")}],
                "loop": true, "name": &"default", "speed": 6}]
            [node name="Actor" type="AnimatedSprite2D"]
            sprite_frames = SubResource("clips")
            """);
        var result = new GodotSceneImporter().Import(request);
        Assert.Equal(valid, result.Analysis.CanImport);

        if (!valid)
        {
            Assert.Contains(result.Analysis.Diagnostics, d => d.Message.Contains("common frame size"));
            Assert.Empty(result.WrittenFiles);
            Assert.False(Directory.Exists(request.OutputDirectory));
            return;
        }

        var sheet = Assert.Single(TilesheetDefinitionSerializer.Instance.LoadAll(Path.Combine(request.OutputDirectory, "actor4.gts")));
        Assert.Single(sheet.Regions);
    }

    [Theory]
    [InlineData("speed_scale = 0")]
    [InlineData("speed_scale = -1")]
    [InlineData("frame = 1")]
    [InlineData("autoplay = \"missing\"")]
    [InlineData("animation = &\"missing\"")]
    public void InvalidAnimatedSpriteFailsBeforeWriting(string property)
    {
        var request = Request(4);
        File.WriteAllText(request.SourcePath, $$"""
            [gd_scene format=3]
            [ext_resource type="Texture2D" path="res://atlas.png" id="sheet"]
            [sub_resource type="SpriteFrames" id="clips"]
            animations = [{"frames": [{"duration": 1, "texture": ExtResource("sheet")}],
                "loop": true, "name": &"default", "speed": 6}]
            [node name="Actor" type="AnimatedSprite2D"]
            sprite_frames = SubResource("clips")
            {{property}}
            """);
        var result = new GodotSceneImporter().Import(request);
        Assert.False(result.Analysis.CanImport);
        Assert.Empty(result.WrittenFiles);
        Assert.False(Directory.Exists(request.OutputDirectory));
    }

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
