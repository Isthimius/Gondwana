using System.Runtime.ExceptionServices;
using Gondwana.Tooling.Importers;
using Gondwana.Tooling.Studio.Core.Extensibility;
using Gondwana.Tooling.Studio.Plugin.ExternalImport;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;
using SkiaSharp;

namespace Gondwana.Tooling.Studio.WinForms.Tests;

/// <summary>
/// Contains regression tests for external import.
/// </summary>
public sealed class ExternalImportTests
{
    private sealed class Host(string directory) : IStudioPluginHostServices
    {
        /// <inheritdoc/>
        public string CurrentWorkingDirectory => directory;

        /// <summary>
        /// The refreshes.
        /// </summary>
        public int Refreshes;

        /// <summary>
        /// The opened.
        /// </summary>
        public List<string> Opened = [];

        /// <summary>
        /// The messages.
        /// </summary>
        public List<string> Messages = [];

        /// <inheritdoc/>
        public void Log(string message) => Messages.Add(message);

        /// <inheritdoc/>
        public void RefreshWorkingDirectory() => Refreshes++;

        /// <inheritdoc/>
        public void OpenDocument(string path) => Opened.Add(path);
    }

    /// <summary>
    /// Verifies discovers external plugin alongside diagnostics.
    /// </summary>
    [Fact]
    public void DiscoversExternalPluginAlongsideDiagnostics()
    {
        var host = new Gondwana.Tooling.Studio.WinForms.Extensibility.StudioPluginHost(_ => { });
        host.DiscoverAndLoad();
        Assert.Contains(host.Plugins, p => p.Name == "External Asset Importer");
        Assert.Contains(host.Plugins, p => p.Name == "Project Diagnostics");
        Assert.Equal(2, host.Discovery.Count);

        Assert.All(
            host.Discovery,
            row =>
            {
                Assert.Equal(PluginCompatibility.Compatible, row.Compatibility);
                Assert.Equal(PluginLoadStatus.Loaded, row.Status);
                Assert.Equal("1.0.0", row.Version);
                Assert.True(File.Exists(Path.Combine(row.SourceDirectory, "plugin.json")));
            });

        host.DiscoverAndLoad();
        Assert.Equal(2, host.Plugins.Count);
    }

    /// <summary>
    /// Verifies panel analysis import overwrite and host services.
    /// </summary>
    [Fact]
    public void PanelAnalysisImportOverwriteAndHostServices() => RunSta(() =>
    {
        string directory = Path.Combine(Path.GetTempPath(), "StudioImport-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);

        try
        {
            using var image = new SKBitmap(2, 2);
            image.Erase(SKColors.Red);
            using var png = image.Encode(SKEncodedImageFormat.Png, 100);
            File.WriteAllBytes(Path.Combine(directory, "atlas.png"), png.ToArray());
            string source = Path.Combine(directory, "tiles.tsx");

            File.WriteAllText(
                source,
                "<tileset name='tiles' tilewidth='2' tileheight='2' tilecount='1' columns='1'><image source='atlas.png'/></tileset>");

            var services = new Host(directory);
            var plugin = new ExternalImportPlugin();
            plugin.AttachHostServices(services);
            using var panel = (ExternalImportPanel)plugin.CreatePanel();
            plugin.OnProjectOpened(directory);
            Assert.Equal(directory, panel.OutputDirectory);
            Assert.Equal(6, panel.Formats.Count);
            Assert.False(panel.CanImport);
            panel.SourcePath = source;
            panel.Analyze();
            Wait(panel);
            Assert.True(panel.CanImport);
            Assert.Single(panel.Analysis!.Artifacts);
            panel.Import();
            Wait(panel);
            Assert.Single(services.Opened);
            Assert.Equal(1, services.Refreshes);
            Assert.Single(services.Messages);
            panel.Analyze();
            Wait(panel);
            Assert.False(panel.CanImport);
            panel.Overwrite = true;
            panel.Analyze();
            Wait(panel);
            Assert.True(panel.CanImport);
            panel.Import();
            Wait(panel);
            Assert.Equal(2, services.Refreshes);
            File.WriteAllText(source, "<tileset/>");
            panel.Analyze();
            Wait(panel);
            Assert.False(panel.CanImport);
            panel.Analyze();
            plugin.OnProjectClosed();
            Assert.Null(panel.Analysis);
            Assert.False(panel.CanImport);
            Assert.Equal("", panel.OutputDirectory);
            plugin.OnProjectOpened(directory);
            panel.Analyze();
            panel.Dispose();
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    });


    /// <summary>
    /// Verifies auto detect imports both godot generations.
    /// </summary>
    /// <param name="format">The format value for this test case.</param>
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public void AutoDetectImportsBothGodotGenerations(int format) => RunSta(() =>
    {
        string directory = Path.Combine(Path.GetTempPath(), "StudioGodotImport-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);

        try
        {
            using var image = new SKBitmap(2, 2);
            image.Erase(SKColors.Blue);
            using var png = image.Encode(SKEncodedImageFormat.Png, 100);
            File.WriteAllBytes(Path.Combine(directory, "atlas.png"), png.ToArray());
            string source = Path.Combine(directory, "tiles.tres");

            string resource = format == 2
                ? """
                  [ext_resource path="atlas.png" type="Texture" id=1]
                  [resource]
                  0/texture = ExtResource( 1 )
                  0/region = Rect2(0, 0, 2, 2)
                  0/tile_mode = 0
                  """
                : """
                  [ext_resource path="atlas.png" type="Texture2D" id="1"]
                  [sub_resource type="TileSetAtlasSource" id="atlas"]
                  texture = ExtResource("1")
                  texture_region_size = Vector2i(2, 2)
                  0:0/0 = 0
                  [resource]
                  tile_size = Vector2i(2, 2)
                  sources/0 = SubResource("atlas")
                  """;

            File.WriteAllText(source, $"[gd_resource type=\"TileSet\" format={format}]\n" + resource);
            var providers = ExternalImporterRegistry.CreateProviders();
            Assert.IsType<GodotTilesetImporter>(Assert.Single(providers, p => p.CanImport(source)));

            using var panel = new ExternalImportPanel(providers)
            { SourcePath = source, OutputDirectory = Path.Combine(directory, "output") };

            Assert.Equal("Auto-detect", panel.Formats[0]);
            Assert.Equal(2, panel.Formats.Count(f => f.StartsWith("Godot", StringComparison.Ordinal)));
            Assert.Contains("Godot 3 / 4 TileSet (.tres)", panel.Formats);
            panel.Analyze();
            Wait(panel);
            Assert.True(panel.CanImport, string.Join(";", panel.Analysis!.Diagnostics));
            Assert.Single(panel.Analysis.Artifacts);
            panel.Import();
            Wait(panel);
            Assert.True(File.Exists(Path.Combine(panel.OutputDirectory, "tiles.gts")));
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    });

    /// <summary>Godot scene auto-detection uses the same panel workflow and opens the generated GSCN.</summary>
    [Fact]
    public void AutoDetectImportsGodotSceneAndOpensGscn() => RunSta(() =>
    {
        string directory = Path.Combine(Path.GetTempPath(), "StudioGodotScene-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);

        try
        {
            foreach (string file in Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Godot4")))
                File.Copy(file, Path.Combine(directory, Path.GetFileName(file)));

            var services = new Host(Path.Combine(directory, "output"));
            var plugin = new ExternalImportPlugin();
            plugin.AttachHostServices(services);
            using var panel = (ExternalImportPanel)plugin.CreatePanel();
            plugin.OnProjectOpened(services.CurrentWorkingDirectory);
            panel.SourcePath = Path.Combine(directory, "layers.tscn");
            Assert.Contains("Godot 3 / 4 Actor or Godot 4 Tile Scene (.tscn)", panel.Formats);
            panel.Analyze();
            Wait(panel);
            Assert.True(panel.CanImport, string.Join(";", panel.Analysis!.Diagnostics));
            Assert.Single(panel.Analysis.Artifacts, a => a.Kind == "GTS");
            panel.Import();
            Wait(panel);
            Assert.Equal(Path.Combine(panel.OutputDirectory, "layers.gscn"), Assert.Single(services.Opened));
            Assert.Equal(1, services.Refreshes);
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    });

    [Fact]
    public void ImportDiagnosticsRetainSeverityAcrossAnalysisImportAndReset() => RunSta(() =>
    {
        using var panel = new ExternalImportPanel([new DiagnosticProvider()]);
        var box = Assert.Single(panel.Controls.OfType<TableLayoutPanel>()
            .SelectMany(layout => layout.Controls.OfType<ValidationTextBox>()));
        Assert.True(box.ReadOnly);
        Assert.False(box.DetectUrls);
        panel.Analyze();
        CheckColor("Choose a source", "WARNING:");
        panel.OutputDirectory = Path.GetTempPath();
        panel.SourcePath = "example.test";
        panel.Analyze();
        Wait(panel);
        Assert.True(panel.CanImport);
        Assert.DoesNotContain("Imported", box.Text);
        panel.Import();
        Wait(panel);
        ToolingAppearance.Apply(panel);
        CheckColor("Info: Profile omitted.", "INFO:");
        CheckColor("Warning: Unsupported layer.", "WARNING:");
        CheckColor("Error: part of the same warning.", "WARNING:");
        CheckColor("Imported 3 files.", "VALID:");
        panel.SourcePath = "invalid.test";
        Assert.Empty(box.Text);
        panel.Analyze();
        Wait(panel);
        Assert.False(panel.CanImport);
        CheckColor("Error: Invalid input.", "ERROR:");
        Assert.DoesNotContain("Imported", box.Text);

        void CheckColor(string message, string severity)
        {
            Assert.Contains(message, box.Text);
            box.Select(box.Text.IndexOf(message, StringComparison.Ordinal), message.Length);
            Assert.Equal(ValidationTextBox.ColorFor(severity, ToolingAppearance.Current), box.SelectionColor);
        }
    });

    private sealed class DiagnosticProvider : IExternalAssetImporter
    {
        public string Id => "diagnostics";
        public string DisplayName => "Diagnostics";
        public IReadOnlyList<string> SupportedExtensions => [".test"];
        public bool CanImport(string sourcePath) => true;

        public ExternalImportAnalysis Analyze(ExternalImportRequest request, CancellationToken cancellationToken = default) =>
            new(Id, [], [], request.SourcePath == "invalid.test"
                ? [new(ExternalImportSeverity.Error, "invalid", "Invalid input.")]
                : [
                    new(ExternalImportSeverity.Info, "profile", "Profile omitted."),
                    new(ExternalImportSeverity.Warning, "layer", "Unsupported layer.\r\nError: part of the same warning.")
                ]);

        public ExternalImportResult Import(ExternalImportRequest request, CancellationToken cancellationToken = default) =>
            new(Analyze(request, cancellationToken), ["art.png", "sprite.gts", "walk.gani"]);
    }

    private static void Wait(ExternalImportPanel panel)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();

        while (panel.IsBusy && clock.Elapsed < TimeSpan.FromSeconds(15))
        {
            panel.Poll();
            Thread.Sleep(10);
        }

        Assert.False(panel.IsBusy);
    }

    private sealed class DelayedProvider : IExternalAssetImporter, IDisposable
    {
        /// <inheritdoc/>
        public string Id => "delayed";

        /// <inheritdoc/>
        public string DisplayName => "Delayed";

        /// <inheritdoc/>
        public IReadOnlyList<string> SupportedExtensions => [".test"];

        /// <summary>
        /// The started,release,finished.
        /// </summary>
        public readonly ManualResetEventSlim Started = new(), Release = new(), Finished = new();

        /// <summary>
        /// The token.
        /// </summary>
        public CancellationToken Token;

        /// <inheritdoc/>
        public bool CanImport(string path) => true;

        /// <inheritdoc/>
        public ExternalImportAnalysis Analyze(
            ExternalImportRequest request,
            CancellationToken cancellationToken = default)
        {
            Token = cancellationToken;
            Started.Set();

            if (!Release.Wait(TimeSpan.FromSeconds(10), CancellationToken.None))
                throw new TimeoutException();

            Finished.Set();

            // Deliberately return a stale success to exercise the panel's abandoned-result handling.
            return new(
                Id,
                [],
                [new("GTS", "stale.gts", "stale") { LogicalKeys = ["stale", "second"] }],
                []);
        }

        /// <inheritdoc/>
        public ExternalImportResult Import(
            ExternalImportRequest request,
            CancellationToken cancellationToken = default) => throw new NotSupportedException();

        /// <inheritdoc/>
        public void Dispose()
        {
            Started.Dispose();
            Release.Dispose();
            Finished.Dispose();
        }
    }

    /// <summary>
    /// Verifies cancel or dispose discards delayed worker completion.
    /// </summary>
    /// <param name="dispose">The dispose value for this test case.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CancelOrDisposeDiscardsDelayedWorkerCompletion(bool dispose) => RunSta(() =>
    {
        using var provider = new DelayedProvider();

        using var panel = new ExternalImportPanel([provider])
        { SourcePath = "input.test", OutputDirectory = Path.GetTempPath() };

        panel.Analyze();
        Assert.True(provider.Started.Wait(TimeSpan.FromSeconds(5)));

        if (dispose)
            panel.Dispose();
        else
            panel.SourcePath = "changed.test";

        Assert.True(provider.Token.IsCancellationRequested);
        provider.Release.Set();
        Assert.True(provider.Finished.Wait(TimeSpan.FromSeconds(5)));
        panel.Poll();
        Assert.Null(panel.Analysis);
        Assert.False(panel.IsBusy);
        Assert.False(panel.CanImport);
    });

    /// <summary>Shows all logical identities beside a single physical document in the preview.</summary>
    [Fact]
    public void PreviewShowsEveryLogicalMember() => RunSta(() =>
    {
        using var provider = new DelayedProvider();
        provider.Release.Set();

        using var panel = new ExternalImportPanel([provider])
        { SourcePath = "input.test", OutputDirectory = Path.GetTempPath() };

        panel.Analyze();
        Wait(panel);

        static IEnumerable<Control> Descendants(Control parent) => parent.Controls.Cast<Control>()
            .SelectMany(child => new[] { child }.Concat(Descendants(child)));

        var list = Assert.Single(Descendants(panel).OfType<ListView>());
        Assert.Single(list.Items.Cast<ListViewItem>());
        Assert.Equal("stale.gts", list.Items[0].SubItems[1].Text);
        Assert.Equal("stale, second", list.Items[0].SubItems[2].Text);
    });

    private static void RunSta(Action action)
    {
        Exception? error = null;

        var thread = new Thread(() =>
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                error = ex;
            }
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        if (error is not null)
            ExceptionDispatchInfo.Capture(error).Throw();
    }
}
