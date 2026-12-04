using System.Diagnostics;
using System.IO.Compression;
using System.Text.Json;
using Gondwana.Assets;
using Gondwana.Cli.Commands.Assets;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Tooling.Assets;
using Spectre.Console.Cli;

namespace Gondwana.Tests.Cli;

public sealed partial class SemanticAssetPackTests
{
    private static int RunDiagnostics(params string[] args)
    {
        var app = new CommandApp();
        app.Configure(config => config.AddCommand<AssetsDiagnosticsCommand>("diagnostics"));
        return app.Run(args);
    }

    /// <summary>Inspects every member in loose documents and protected packed documents without writes.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ProjectDiagnosticsValidContent(bool legacy)
    {
        Content(true, legacy);
        var originals = Directory.GetFiles(Source).ToDictionary(path => path, File.ReadAllBytes);
        var report = ProjectContentDiagnostics.Scan(Source);
        Assert.True(report.IsValid, string.Join(Environment.NewLine, report.Problems.Select(p => p.Message)));
        Assert.Equal(5, report.DefinitionDocumentCount);
        Assert.Equal(legacy ? 5 : 10, report.ValidatedMemberCount);
        Assert.Equal(0, RunDiagnostics("diagnostics", "--scope", Source));

        foreach (var pair in originals)
            Assert.Equal(pair.Value, File.ReadAllBytes(pair.Key));

        Assert.Equal(0, Run("assets", "pack", Source, Output, "--password", "secret", "--encrypt"));
        Directory.Delete(Source, true);
        var original = File.ReadAllBytes(Output);
        Assert.False(ProjectContentDiagnostics.Scan(Output).IsValid);
        report = ProjectContentDiagnostics.Scan(Output, _ => "secret");
        Assert.True(report.IsValid, string.Join(Environment.NewLine, report.Problems.Select(p => p.Message)));
        Assert.Equal(1, report.ArchiveCount);
        Assert.Equal(5, report.DefinitionDocumentCount);
        Assert.Equal(legacy ? 5 : 10, report.ValidatedMemberCount);
        Assert.Equal(original, File.ReadAllBytes(Output));
    }

    /// <summary>Reports cross-document errors while continuing to inspect other documents.</summary>
    [Fact]
    public void ProjectDiagnosticsReportsBrokenFramesAndLinks()
    {
        Content(true, false);
        var path = Path.Combine(Source, "cycles.gani");
        var document = AnimationDefinitionSerializer.Instance.LoadDocument(path);
        document.Definitions[0].NextCycleKey = "missing-cycle";
        document.Definitions[1].Frames[0].XTile = 999;
        File.WriteAllText(path, AnimationDefinitionSerializer.Instance.ToDocumentJson(document));
        File.WriteAllText(Path.Combine(Source, "broken.gspr"), "not JSON");
        File.Delete(Path.Combine(Source, "sound0.wav"));
        var ignored = Path.Combine(Source, "obj");
        Directory.CreateDirectory(ignored);
        File.WriteAllText(Path.Combine(ignored, "ignored.gani"), "not JSON");
        var report = ProjectContentDiagnostics.Scan(Source);
        Assert.False(report.IsValid);
        Assert.Contains(report.Problems, p => p.Message.Contains("missing-cycle"));
        Assert.Contains(report.Problems, p => p.Message.Contains("outside tilesheet"));
        Assert.Contains(report.Problems, p => p.Source.Contains("broken.gspr"));
        Assert.Contains(report.Problems, p => p.Message.Contains("sound0.wav"));
        Assert.DoesNotContain(report.Problems, p => p.Source.Contains("ignored.gani"));
        Assert.Equal(1, RunDiagnostics("diagnostics", "--scope", Source));
    }

    /// <summary>Reports unreadable source image metadata without initializing rendering.</summary>
    [Fact]
    public void ProjectDiagnosticsRejectsUnreadableImage()
    {
        Content(true, false);
        File.WriteAllText(Path.Combine(Source, "art0.png"), "not an image");
        var report = ProjectContentDiagnostics.Scan(Source);
        Assert.False(report.IsValid);
        Assert.Contains(report.Problems, p => p.Message.Contains("Source image is unreadable"));
    }

    /// <summary>Runs the actual CLI startup path and verifies stdout is JSON even when archive parsing logs a warning.</summary>
    [Fact]
    public async Task ProjectDiagnosticsJsonKeepsEngineWarningsOffStdout()
    {
        var malformed = Path.Combine(Source, "bad.gaf");

        using (var zip = ZipFile.Open(malformed, ZipArchiveMode.Create))
        {
            using var stream = zip.CreateEntry("bad").Open();
            stream.WriteByte(1);
        }

        var cliAssembly = typeof(AssetsDiagnosticsCommand).Assembly.Location;
        var testAssembly = typeof(SemanticAssetPackTests).Assembly.Location;
        var start = new ProcessStartInfo("dotnet")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        string[] args =
        [
            "exec",
            "--runtimeconfig", Path.ChangeExtension(testAssembly, ".runtimeconfig.json"),
            "--depsfile", Path.ChangeExtension(testAssembly, ".deps.json"),
            cliAssembly, "assets", "diagnostics", "--scope", Source, "--json"
        ];

        foreach (var arg in args)
            start.ArgumentList.Add(arg);

        using var process = Process.Start(start) ?? throw new InvalidOperationException("Could not launch the CLI.");
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));

        try
        {
            await process.WaitForExitAsync(timeout.Token);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            throw;
        }

        var error = await stderr;
        Assert.Equal(1, process.ExitCode);
        using var json = JsonDocument.Parse(await stdout);
        Assert.False(json.RootElement.GetProperty("isValid").GetBoolean());
        Assert.NotEmpty(json.RootElement.GetProperty("problems").EnumerateArray());
        Assert.Contains("Invalid entry format", error);
    }

    /// <summary>Indexes case-insensitive cycle identities while preserving missing and ambiguous link diagnostics.</summary>
    [Fact]
    public void ProjectDiagnosticsReportsAmbiguousNextCycle()
    {
        Content(true, false);
        var path = Path.Combine(Source, "cycles.gani");
        var document = AnimationDefinitionSerializer.Instance.LoadDocument(path);
        document.Definitions[0].NextCycleKey = "WALK1";
        File.WriteAllText(path, AnimationDefinitionSerializer.Instance.ToDocumentJson(document));
        var duplicate = Path.Combine(Source, "duplicate.gani");
        File.WriteAllText(duplicate, AnimationDefinitionSerializer.Instance.ToJson(document.Definitions[1]));
        var report = ProjectContentDiagnostics.Scan(Source);
        Assert.Contains(report.Problems, p => p.Kind == ReferenceProblemKind.Ambiguous && p.Message.Contains("WALK1"));
    }

    /// <summary>Checks only the selected document and reachable definitions while retaining the scope inventory.</summary>
    [Fact]
    public void TargetDiagnosticsTraverseDependenciesButIgnoreUnrelatedDefinitionErrors()
    {
        Content(true, false);
        string path = Path.Combine(Source, "cycles.gani");
        var location = new AssetLocation(AssetTypes.AnimationDefinition, path);
        File.WriteAllText(Path.Combine(Source, "broken.gspr"), "not JSON");
        var report = ProjectContentDiagnostics.ScanTarget(Source, location);
        Assert.True(report.IsValid, string.Join(Environment.NewLine, report.Problems.Select(p => p.Message)));
        Assert.Equal(6, report.DefinitionDocumentCount);
        Assert.Equal(2, report.CheckedDocumentCount);
        Assert.Equal(4, report.ValidatedMemberCount);
        Assert.Equal(location.ToString(), report.Target);
        Assert.False(ProjectContentDiagnostics.Scan(Source).IsValid);
        Assert.Equal(0, RunDiagnostics("diagnostics", "--scope", Source, "--target", path));

        File.WriteAllText(Path.Combine(Source, "art0.png"), "not an image");
        report = ProjectContentDiagnostics.ScanTarget(Source, location);
        Assert.False(report.IsValid);
        Assert.Contains(report.Problems, p => p.Message.Contains("Source image is unreadable"));
        Assert.DoesNotContain(report.Problems, p => p.Source.Contains("broken.gspr"));
        Assert.Equal(1, RunDiagnostics("diagnostics", "--scope", Source, "--target", path));
    }

    [Fact]
    public void TargetDiagnosticsFollowNextCycleAcrossFilesWithoutRepeatingDocuments()
    {
        Content(true, false);
        string path = Path.Combine(Source, "cycles.gani");
        var original = AnimationDefinitionSerializer.Instance.LoadDocument(path);
        File.WriteAllText(path, AnimationDefinitionSerializer.Instance.ToJson(original.Definitions[0]));
        File.WriteAllText(Path.Combine(Source, "next.gani"), AnimationDefinitionSerializer.Instance.ToJson(original.Definitions[1]));
        var report = ProjectContentDiagnostics.ScanTarget(Source, new(AssetTypes.AnimationDefinition, path));
        Assert.True(report.IsValid, string.Join(Environment.NewLine, report.Problems.Select(p => p.Message)));
        Assert.Equal(3, report.CheckedDocumentCount);
        original.Definitions[1].NextCycleKey = "missing-next";
        File.WriteAllText(Path.Combine(Source, "next.gani"), AnimationDefinitionSerializer.Instance.ToJson(original.Definitions[1]));
        report = ProjectContentDiagnostics.ScanTarget(Source, new(AssetTypes.AnimationDefinition, path));
        Assert.Contains(report.Problems, p => p.Message.Contains("missing-next"));
    }

    [Fact]
    public void TargetDiagnosticsSupportExactPackedEntriesAndRejectInvalidSelectors()
    {
        Content(true, false);
        Assert.Equal(0, Run("assets", "pack", Source, Output));
        var bytes = File.ReadAllBytes(Output);
        var location = new AssetLocation(AssetTypes.AnimationDefinition, Output, "cycles.gani");
        var report = ProjectContentDiagnostics.ScanTarget(Output, location);
        Assert.True(report.IsValid, string.Join(Environment.NewLine, report.Problems.Select(p => p.Message)));
        Assert.Equal(2, report.CheckedDocumentCount);
        Assert.Equal(0, RunDiagnostics("diagnostics", "--scope", Output, "--target", Output,
            "--entry", "cycles.gani", "--type", "AnimationDefinition"));
        Assert.Equal(1, RunDiagnostics("diagnostics", "--scope", Output, "--target", Output,
            "--entry", "cycles.gani", "--type", "SceneDefinition"));
        Assert.Equal(1, RunDiagnostics("diagnostics", "--scope", Output, "--target", Output,
            "--entry", "cycles.gani"));
        Assert.Equal(1, RunDiagnostics("diagnostics", "--scope", Output, "--entry", "cycles.gani",
            "--type", "AnimationDefinition"));
        Assert.Equal(1, RunDiagnostics("diagnostics", "--scope", Source, "--target", Output));
        Assert.Equal(bytes, File.ReadAllBytes(Output));
    }

    /// <summary>Missing scope and cancellation cannot produce successful diagnostics.</summary>
    [Fact]
    public void ProjectDiagnosticsRejectsMissingScopeAndCancellation()
    {
        Assert.Equal(1, RunDiagnostics("diagnostics"));
        Assert.Equal(1, RunDiagnostics("diagnostics", "--scope", Path.Combine(Source, "missing")));
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Content(true, false);
        var report = ProjectContentDiagnostics.Scan(Source, cancellation: cancellation.Token);
        Assert.True(report.IsCancelled);
        Assert.False(report.IsValid);
    }
}
