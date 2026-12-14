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
