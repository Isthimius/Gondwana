using System.Reflection;
using System.Runtime.ExceptionServices;
using Gondwana.Assets;
using Gondwana.Audio.GSND;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Logging;
using Gondwana.Scenes.GSCN;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Studio.Plugin.ProjectDiagnostics;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;
using Microsoft.Extensions.Logging;

namespace Gondwana.Tooling.Studio.WinForms.Tests;

/// <summary>
/// Represents project diagnostics global state collection.
/// </summary>
[CollectionDefinition("Project diagnostics global state", DisableParallelization = true)]
public sealed class ProjectDiagnosticsGlobalStateCollection
{
}

/// <summary>
/// Contains regression tests for project diagnostics.
/// </summary>
[Collection("Project diagnostics global state")]
public sealed class ProjectDiagnosticsTests : IDisposable
{
    private readonly string _root = Path.Combine(
        Path.GetTempPath(),
        "GondwanaDiagnostics-" + Guid.NewGuid().ToString("N"));

    /// <summary>
    /// Initializes a new instance of the <c>ProjectDiagnosticsTests</c> class.
    /// </summary>
    public ProjectDiagnosticsTests() => Directory.CreateDirectory(_root);

    /// <inheritdoc/>
    public void Dispose() => Directory.Delete(_root, recursive: true);

    private string FilePath(string name) => Path.Combine(_root, name);

    private void WriteTemplate(string name) =>
        SpriteDefinitionSerializer.Instance.Save(FilePath(name), new SpriteDefinition { Key = "player" });

    /// <summary>
    /// Verifies discovers all formats and ignores build directories.
    /// </summary>
    [Fact]
    public void DiscoversAllFormatsAndIgnoresBuildDirectories()
    {
        foreach (var extension in new[] { "gts", "GANI", "gsnd", "gscn" })
            File.WriteAllText(FilePath("definition." + extension), "{}");

        WriteTemplate("definition.gspr");

        using (var assets = AssetsFile.LoadOrCreate(
                   FilePath("assets.gaf"),
                   null,
                   false,
                   register: false))
            assets.Save();

        foreach (var directory in new[] { "bin", "OBJ", ".git", "nested/bin" })
        {
            Directory.CreateDirectory(FilePath(directory));
            File.WriteAllText(FilePath(directory + "/ignored.gts"), "bad");
        }

        File.WriteAllText(FilePath("ignored.txt"), "bad");
        var result = new ProjectDiagnosticsScanner().Scan(_root);
        Assert.Equal(6, result.Definitions.Count);
        Assert.All(result.Definitions, definition => Assert.True(definition.Loaded));
        Assert.DoesNotContain(result.Problems, problem => problem.Property == "Load");
    }

    /// <summary>
    /// Verifies reports malformed files and continues scanning.
    /// </summary>
    [Fact]
    public void ReportsMalformedFilesAndContinuesScanning()
    {
        File.WriteAllText(FilePath("bad.gts"), "not json");
        File.WriteAllText(FilePath("bad.gaf"), "not an archive");
        WriteTemplate("good.gspr");
        var result = new ProjectDiagnosticsScanner().Scan(_root);
        Assert.Equal(2, result.Definitions.Count(d => !d.Loaded));
        Assert.Contains(result.Problems, p => p.SourcePath == "bad.gts" && p.Property == "Load");
        Assert.Contains(result.Definitions, d => d.RelativePath == "good.gspr" && d.Loaded);
    }

    /// <summary>
    /// Verifies resolves actual definition relationships relative to containing file.
    /// </summary>
    [Fact]
    public void ResolvesActualDefinitionRelationshipsRelativeToContainingFile()
    {
        Directory.CreateDirectory(FilePath("nested"));
        TilesheetDefinitionSerializer.Instance.Save(FilePath("tiles.gts"), new TilesheetDefinition { Name = "tiles" });

        AnimationDefinitionSerializer.Instance.Save(
            FilePath("nested/walk.gani"),
            new AnimationDefinition
            {
                Key = "walk",
                TilesheetSources = [AnimationTilesheetSourceDefinition.Loose("tiles", "../tiles.gts")]
            });

        SceneDefinitionSerializer.Instance.Save(
            FilePath("scene.gscn"),
            new SceneDefinition
            {
                TilesheetSources = [SceneTilesheetSourceDefinition.Loose("tiles", "tiles.gts")],
                AnimationSources = [SceneAnimationSourceDefinition.Loose("walk", "nested/walk.gani")],
                SpriteSources = [SceneSpriteSourceDefinition.Loose("player", "player.gspr")]
            });

        SpriteDefinitionSerializer.Instance.Save(
            FilePath("player.gspr"),
            new SpriteDefinition
            {
                Key = "player",
                TilesheetSources = [SpriteTilesheetSourceDefinition.Loose("tiles", "tiles.gts")]
            });

        var result = new ProjectDiagnosticsScanner().Scan(_root);
        var references = result.Definitions.SelectMany(d => d.References).ToArray();
        Assert.Equal(5, references.Length);
        Assert.All(references, reference => Assert.Null(reference.Problem));

        Assert.Contains(
            references,
            reference => reference.Value == "../tiles.gts" && reference.ResolvedPath == FilePath("tiles.gts"));
    }

    /// <summary>
    /// Verifies reports missing malformed and unsupported references.
    /// </summary>
    [Fact]
    public void ReportsMissingMalformedAndUnsupportedReferences()
    {
        AnimationDefinitionSerializer.Instance.Save(
            FilePath("walk.gani"),
            new AnimationDefinition
            {
                Key = "walk",
                TilesheetSources =
                [
                    AnimationTilesheetSourceDefinition.Loose("missing", "missing.gts"),
                    AnimationTilesheetSourceDefinition.Loose("malformed", "bad\0path"),
                    new() { Tilesheet = "unknown", Kind = (AnimationTilesheetSourceKind)123 }
                ]
            });

        var result = new ProjectDiagnosticsScanner().Scan(_root);
        Assert.True(Assert.Single(result.Definitions).Loaded);
        Assert.Equal(3, result.Definitions[0].References.Count);
        Assert.All(result.Definitions[0].References, reference => Assert.NotNull(reference.Problem));

        Assert.Contains(
            result.Problems,
            p => p.Property.EndsWith(" :: TilesheetSources[0].GtsPath", StringComparison.Ordinal) &&
                 p.Reason.Contains("not found"));

        Assert.Contains(
            result.Problems,
            p => p.Property.EndsWith(" :: TilesheetSources[2].Kind", StringComparison.Ordinal) &&
                 p.Reason.Contains("Unsupported"));
    }

    /// <summary>
    /// Verifies checks packed entries and media without registering assets.
    /// </summary>
    [Fact]
    public void ChecksPackedEntriesAndMediaWithoutRegisteringAssets()
    {
        using (var assets = AssetsFile.LoadOrCreate(
                   FilePath("assets.gaf"),
                   null,
                   false,
                   register: false))
        {
            using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes("{}"));
            assets.Add(AssetTypes.TilesheetDefinition, "tiles", stream);
            assets.Save();
        }

        AnimationDefinitionSerializer.Instance.Save(
            FilePath("walk.gani"),
            new AnimationDefinition
            {
                Key = "walk",
                TilesheetSources =
                [
                    AnimationTilesheetSourceDefinition.Packed("tiles", "assets.gaf", "tiles"),
                    AnimationTilesheetSourceDefinition.Packed("missing", "assets.gaf", "missing")
                ]
            });

        AudioDefinitionSerializer.Instance.Save(
            FilePath("sound.gsnd"),
            new AudioDefinition
            {
                Resources =
                [
                    new() { Key = "sound", FilePath = "missing.wav" },
                    new()
                    {
                        Key = "remote", SourceKind = AudioResourceSourceKind.Uri,
                        SourceUri = "https://example.invalid/sound.ogg"
                    },
                    new()
                    {
                        Key = "relative-uri", SourceKind = AudioResourceSourceKind.Uri, SourceUri = "audio/sound.ogg"
                    }
                ]
            });

        var result = new ProjectDiagnosticsScanner().Scan(_root);
        var animation = result.Definitions.Single(d => d.Format == "GANI");
        Assert.Null(animation.References[0].Problem);
        Assert.Contains("entry not found", animation.References[1].Problem);
        Assert.DoesNotContain(AssetManager.Instance.GetAll(), a => a.FilePath == FilePath("assets.gaf"));
        var audio = result.Definitions.Single(d => d.Format == "GSND");
        Assert.Contains("not found", audio.References[0].Problem);
        Assert.Null(audio.References[1].Problem);
        Assert.Null(audio.References[2].Problem);
        Assert.Single(result.Problems, p => p.SourcePath == "sound.gsnd");
    }

    /// <summary>
    /// Verifies reuses loaded packed archive across references within scan.
    /// </summary>
    [Fact]
    public void ReusesLoadedPackedArchiveAcrossReferencesWithinScan()
    {
        using (var assets = AssetsFile.LoadOrCreate(
                   FilePath("assets.gaf"),
                   null,
                   false,
                   register: false))
        {
            using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes("{}"));
            assets.Add(AssetTypes.TilesheetDefinition, "tiles-1", stream);

            assets.Add(
                AssetTypes.TilesheetDefinition,
                "tiles-2",
                () => new MemoryStream(System.Text.Encoding.UTF8.GetBytes("{}")));

            assets.Save();
        }

        AnimationDefinitionSerializer.Instance.Save(
            FilePath("walk.gani"),
            new AnimationDefinition
            {
                Key = "walk",
                TilesheetSources =
                [
                    AnimationTilesheetSourceDefinition.Packed("tiles-1", "assets.gaf", "tiles-1"),
                    AnimationTilesheetSourceDefinition.Packed("tiles-2", "assets.gaf", "tiles-2"),
                    AnimationTilesheetSourceDefinition.Packed("missing", "assets.gaf", "missing")
                ]
            });

        using var logging = new EngineLoggerCaptureScope();

        var result = new ProjectDiagnosticsScanner().Scan(_root);

        Assert.Single(logging.Messages, message => message == "Reading assets file index.");
        Assert.DoesNotContain("Loading assets file.", logging.Messages);

        Assert.Contains(
            result.Problems,
            p => p.Property.EndsWith(" :: TilesheetSources[2].AssetsFilePath", StringComparison.Ordinal));
    }

    [Fact]
    public void OrdinaryEncryptedArchiveIsProbedByMetadataButReferencesRequireAuthentication()
    {
        using (var archive = AssetsFile.LoadOrCreate(FilePath("art.gaf"), "pw", true, register: false))
        {
            archive.Add(AssetTypes.TilesheetDefinition, "tiles.gts", () => new MemoryStream("{}"u8.ToArray()));
            archive.Save();
        }

        var scanner = new ProjectDiagnosticsScanner();
        var plain = scanner.Scan(_root);
        Assert.True(Assert.Single(plain.Definitions).Loaded);
        Assert.Empty(plain.Problems);
        AnimationDefinitionSerializer.Instance.Save(FilePath("walk.gani"), new AnimationDefinition
        {
            Key = "walk",
            TilesheetSources = [AnimationTilesheetSourceDefinition.Packed("tiles", "art.gaf", "tiles.gts")],
            Frames = [new() { Tilesheet = "tiles" }],
            ThrottleTime = 0.1
        });

        var referenced = scanner.Scan(_root);
        Assert.Contains(referenced.Problems, issue => issue.SourcePath == "walk.gani" &&
            issue.Property.EndsWith("TilesheetSources[0].AssetsFilePath", StringComparison.Ordinal));
        Assert.DoesNotContain(referenced.Problems, issue => issue.SourcePath == "art.gaf");
    }

    [Fact]
    public void SharedProvidersAreLoadedOncePerScan()
    {
        foreach (var id in new[] { "maps", "ships", "art" })
        {
            using var archive = AssetsFile.LoadOrCreate(FilePath(id + ".gaf"), null, false, register: false);
            AssetPackManifestEditor.Write(archive, new AssetPackManifest
            {
                Id = id,
                Version = "1.0.0",
                DisplayName = id,
                Dependencies = id == "art" ? [] : [new() { Id = "art", Version = "1.0.0" }]
            });
            archive.Save();
        }

        using var logging = new EngineLoggerCaptureScope();
        var result = new ProjectDiagnosticsScanner().Scan(_root);
        Assert.Empty(result.Problems);
        Assert.Equal(3, logging.Messages.Count(message => message == "Loading assets file."));
        Assert.Equal(2, result.Definitions.Sum(definition => definition.References.Count));
    }

    /// <summary>
    /// Verifies rescan replaces results and supports cancellation.
    /// </summary>
    [Fact]
    public void RescanReplacesResultsAndSupportsCancellation()
    {
        WriteTemplate("first.gspr");
        var scanner = new ProjectDiagnosticsScanner();
        var first = scanner.Scan(_root);
        File.Delete(FilePath("first.gspr"));
        WriteTemplate("second.gspr");
        Assert.Equal("second.gspr", Assert.Single(scanner.Scan(_root).Definitions).RelativePath);
        Assert.Equal("first.gspr", Assert.Single(first.Definitions).RelativePath);
        Assert.Throws<OperationCanceledException>(() => scanner.Scan(_root, new CancellationToken(true)));
    }

    /// <summary>
    /// Verifies studio discovers deployed plugin and hosts its dock and menu.
    /// </summary>
    [Fact]
    public void StudioDiscoversDeployedPluginAndHostsItsDockAndMenu() => RunSta(() =>
    {
        WriteTemplate("sample.gspr");
        using var studio = new Gondwana.Tooling.Studio.WinForms.MainForm();
        studio.SetWorkingDirectory(_root);

        var tool = Assert.Single(
            studio.Workspace.Contents.OfType<WeifenLuo.WinFormsUI.Docking.DockContent>(),
            content => content.Text == "Project Diagnostics");

        var menu = (ToolStripMenuItem)studio.MainMenuStrip!.Items["PluginsMenu"]!;

        var pluginMenu = Assert.Single(
            menu.DropDownItems.OfType<ToolStripMenuItem>(),
            item => item.Text == "Project Diagnostics");

        Assert.Equal("Rescan", pluginMenu.DropDownItems[0].Text);
        var tree = Descendants(tool).OfType<TreeView>().Single();
        PumpUntil(() => tree.Nodes.Count == 1);
        Assert.Contains("sample.gspr", tree.Nodes[0].Text);
        Assert.Same(studio.Workspace, tool.DockPanel);
    });

    /// <summary>
    /// Verifies plugin panel menu and lifecycle replace and clear results.
    /// </summary>
    [Fact]
    public void PluginPanelMenuAndLifecycleReplaceAndClearResults() => RunSta(() =>
    {
        WriteTemplate("first.gspr");
        var plugin = new ProjectDiagnosticsPlugin();
        Assert.IsAssignableFrom<Gondwana.Tooling.Studio.Core.Extensibility.IStudioPlugin>(plugin);
        Assert.Equal("Project Diagnostics", plugin.Name);
        using var panel = plugin.CreatePanel();
        using var menu = plugin.CreateMenuItem();
        var tree = Descendants(panel).OfType<TreeView>().Single();
        plugin.OnProjectOpened(_root);
        PumpUntil(() => tree.Nodes.Count == 1);
        Assert.Contains("first.gspr", tree.Nodes[0].Text);
        File.Delete(FilePath("first.gspr"));
        WriteTemplate("second.gspr");
        ((ToolStripMenuItem)menu.DropDownItems[0]).PerformClick();
        Assert.Empty(tree.Nodes.Cast<TreeNode>());
        PumpUntil(() => tree.Nodes.Count == 1);
        Assert.Contains("second.gspr", tree.Nodes[0].Text);
        plugin.OnProjectClosed();
        Assert.Empty(tree.Nodes.Cast<TreeNode>());
        var other = Directory.CreateDirectory(FilePath("other")).FullName;
        plugin.OnProjectOpened(_root);
        plugin.OnProjectOpened(other);
        PumpUntil(() => Descendants(panel).OfType<Label>().Any(l => l.Text.StartsWith("0 definitions")));
        Assert.Empty(tree.Nodes.Cast<TreeNode>());
        plugin.OnProjectOpened(_root);
        panel.Dispose(); // Closing while a scan is active must not marshal to a dead control.
        Application.DoEvents();
    });

    [Fact]
    public void ScanColorsDistinguishBrokenReferencesFromDiscoveryWarningsAndResetOnRescan() => RunSta(() =>
    {
        AnimationDefinitionSerializer.Instance.Save(
            FilePath("walk.gani"),
            new AnimationDefinition
            {
                Key = "walk",
                TilesheetSources = [AnimationTilesheetSourceDefinition.Loose("missing", "missing.gts")]
            });
        File.WriteAllText(FilePath("bad.gts"), "{");
        var plugin = new ProjectDiagnosticsPlugin();
        using var panel = plugin.CreatePanel();
        ToolingAppearance.Apply(panel);
        var status = panel.Controls.OfType<Label>().Single();
        var tree = Descendants(panel).OfType<TreeView>().Single();
        var problems = Descendants(panel).OfType<ListBox>().Single();
        plugin.OnProjectOpened(_root);
        Assert.Equal(MessageColors.For(MessageSeverity.Info), status.ForeColor);
        PumpUntil(() => tree.Nodes.Count == 2);
        var error = MessageColors.For(MessageSeverity.Error);
        Assert.Equal(error, status.ForeColor);
        Assert.All(tree.Nodes.Cast<TreeNode>(), node => Assert.Equal(error, node.ForeColor));
        var broken = Assert.Single(tree.Nodes.Cast<TreeNode>().SelectMany(node => node.Nodes.Cast<TreeNode>()));
        Assert.Equal(error, broken.ForeColor);
        Assert.Contains("Loaded with errors", broken.Parent!.Text);
        Assert.Equal(error, MessageColors.ListForeground(problems, 0));

        plugin.OnProjectOpened(FilePath("not-found"));
        PumpUntil(() => problems.Items.Count == 1);
        Assert.Contains("Incomplete scan", status.Text);
        Assert.Equal(MessageColors.For(MessageSeverity.Warning), status.ForeColor);
        Assert.Equal(status.ForeColor, MessageColors.ListForeground(problems, 0));

        var clean = Directory.CreateDirectory(FilePath("clean")).FullName;
        plugin.OnProjectOpened(clean);
        PumpUntil(() => status.Text.StartsWith("0 definitions"));
        Assert.Equal(MessageColors.For(MessageSeverity.Success), status.ForeColor);
        plugin.OnProjectClosed();
        Assert.Equal(ToolingAppearance.Palette.Foreground, status.ForeColor);
    });

    private static IEnumerable<Control> Descendants(Control root) =>
        root.Controls.Cast<Control>().SelectMany(control => new[] { control }.Concat(Descendants(control)));

    private static void PumpUntil(Func<bool> done)
    {
        var timeout = DateTime.UtcNow.AddSeconds(10);

        while (!done() && DateTime.UtcNow < timeout)
        {
            Application.DoEvents();
            Thread.Sleep(10);
        }

        Assert.True(done(), "UI did not receive scan results before timeout.");
    }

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

    private sealed class EngineLoggerCaptureScope : IDisposable
    {
        private static readonly FieldInfo LoggerFactoryField =
            typeof(EngineLogger).GetField("_loggerFactory", BindingFlags.Static | BindingFlags.NonPublic)!;

        private static readonly FieldInfo ExternalFactoryField =
            typeof(EngineLogger).GetField("_usingExternalLoggerFactory", BindingFlags.Static | BindingFlags.NonPublic)!;

        private static readonly FieldInfo LoggerCacheField =
            typeof(EngineLogger).GetField("_loggerCache", BindingFlags.Static | BindingFlags.NonPublic)!;

        private readonly object? _originalFactory = LoggerFactoryField.GetValue(null);
        private readonly bool _originalExternalFactory = (bool)ExternalFactoryField.GetValue(null)!;
        private readonly EngineLoggingMode _originalMode = EngineLogger.Mode;

        /// <summary>
        /// Gets the messages.
        /// </summary>
        public List<string> Messages { get; } = [];

        /// <summary>
        /// Initializes a new instance of the <c>EngineLoggerCaptureScope</c> class.
        /// </summary>
        public EngineLoggerCaptureScope()
        {
            EngineLogger.SwitchToSyncAndFlush();
            LoggerFactoryField.SetValue(null, new CapturingLoggerFactory(Messages));
            ExternalFactoryField.SetValue(null, true);

            LoggerCacheField.GetValue(null)!.GetType()
                .GetMethod(nameof(System.Collections.IDictionary.Clear))!
                .Invoke(LoggerCacheField.GetValue(null), null);
        }

        /// <inheritdoc/>
        public void Dispose()
        {
            LoggerFactoryField.SetValue(null, _originalFactory);
            ExternalFactoryField.SetValue(null, _originalExternalFactory);

            LoggerCacheField.GetValue(null)!.GetType()
                .GetMethod(nameof(System.Collections.IDictionary.Clear))!
                .Invoke(LoggerCacheField.GetValue(null), null);

            EngineLogger.Mode = _originalMode;
        }
    }

    private sealed class CapturingLoggerFactory(List<string> messages) : ILoggerFactory
    {
        /// <inheritdoc/>
        public void AddProvider(ILoggerProvider provider)
        {
        }

        /// <inheritdoc/>
        public ILogger CreateLogger(string categoryName) => new CapturingLogger(messages);

        /// <inheritdoc/>
        public void Dispose()
        {
        }
    }

    private sealed class CapturingLogger(List<string> messages) : ILogger
    {
        /// <inheritdoc/>
        public IDisposable BeginScope<TState>(TState state)
            where TState : notnull =>
            NoOpScope.Instance;

        /// <inheritdoc/>
        public bool IsEnabled(LogLevel logLevel) => true;

        /// <inheritdoc/>
        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            messages.Add(formatter(state, exception));
        }
    }

    private sealed class NoOpScope : IDisposable
    {
        /// <summary>
        /// Gets the shared instance.
        /// </summary>
        public static NoOpScope Instance { get; } = new();

        /// <inheritdoc/>
        public void Dispose()
        {
        }
    }

    /// <summary>Every member is inspected while a shared physical document is discovered only once.</summary>
    [Fact]
    public void SharedDocumentReportsEveryMember()
    {
        AnimationDefinitionSerializer.Instance.SaveAll(
            FilePath("shared.gani"),
            [
                new AnimationDefinition
                {
                    Key = "walk",
                    TilesheetSources = [AnimationTilesheetSourceDefinition.Loose("terrain", "missing-a.gts")]
                },
                new AnimationDefinition
                {
                    Key = "run",
                    TilesheetSources = [AnimationTilesheetSourceDefinition.Loose("terrain", "missing-b.gts")]
                }
            ]);

        var result = new ProjectDiagnosticsScanner().Scan(_root);
        Assert.Single(result.Definitions);

        Assert.Contains(
            result.Problems,
            problem => problem.Property.StartsWith("walk :: TilesheetSources[0]", StringComparison.Ordinal));

        Assert.Contains(
            result.Problems,
            problem => problem.Property.StartsWith("run :: TilesheetSources[0]", StringComparison.Ordinal));
    }
}
