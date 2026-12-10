using System.Reflection;
using Gondwana.Drawing.Direct;
using Gondwana.Drawing.Sprites;
using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Physics.Collisions;
using Gondwana.Scenes.GSCN;
using Gondwana.Widgets.Hud;
using Gondwana.WinForms.Rendering;
using SkiaSharp;
using Xunit.Abstractions;

namespace Gondwana.Tooling.Studio.SceneViewer.WinForms.Tests;

/// <summary>Opt-in, process-isolated Scene Viewer run using the actual Engine and platform paint loop.</summary>
/// <param name="output">The output value for this test case.</param>
public sealed class SceneViewerSnapshotDogfoodTests(ITestOutputHelper output)
{
    private sealed class DogfoodFactAttribute : FactAttribute
    {
        /// <summary>
        /// Initializes a new instance of the <c>DogfoodFactAttribute</c> class.
        /// </summary>
        public DogfoodFactAttribute()
        {
            if (Environment.GetEnvironmentVariable("GONDWANA_VIEWER_DOGFOOD") != "1")
                Skip = "Run alone with GONDWANA_VIEWER_DOGFOOD=1 and GONDWANA_VIEWER_SCENE set to island.gscn.";
        }
    }

    /// <summary>
    /// Verifies GPU pixels and running/paused states with inherited and overridden template placements.
    /// </summary>
    /// <returns>A task that represents completion of the operation.</returns>
    [DogfoodFact]
    public async Task IslandRunningAndPaused()
    {
        var scene = Environment.GetEnvironmentVariable("GONDWANA_VIEWER_SCENE")!;
        Assert.True(File.Exists(scene));
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var thread = new Thread(() =>
        {
            var directory = Path.Combine(Path.GetTempPath(), "viewer-dogfood-" + Guid.NewGuid());

            try
            {
                Directory.CreateDirectory(directory);

                try
                {
                    Run(CreateSpriteRegressionScene(scene, directory), Path.GetDirectoryName(Path.GetFullPath(scene))!);
                }
                finally
                {
                    Directory.Delete(directory, recursive: true);
                }

                completion.SetResult();
            }
            catch (Exception exception)
            {
                completion.SetException(exception);
            }
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        await completion.Task.WaitAsync(TimeSpan.FromSeconds(60));
    }

    private static string CreateSpriteRegressionScene(string scene, string directory)
    {
        // Keep the input scene intact. A 50px frame with 10px insets must retain
        // proportional collisions when placed at 16px, both inherited and overridden.
        var definition = SceneDefinitionSerializer.Instance.Load(scene);
        const string sheet = "viewer-collision-regression";
        using var bitmap = new SKBitmap(50, 50);
        bitmap.Erase(SKColors.Magenta);
        using var image = bitmap.Encode(SKEncodedImageFormat.Png, 100);

        using (var file = File.Create(Path.Combine(directory, "sprite.png")))
            image.SaveTo(file);

        var sheetPath = Path.Combine(directory, "sprite.gts");
        TilesheetDefinitionSerializer.Instance.Save(sheetPath, new TilesheetDefinition
        {
            Name = sheet,
            Image = new TilesheetImageDefinition { FilePath = "sprite.png" },
            Regions =
            [
                new TilesheetRegionDefinition
                {
                    Area = new Rectangle(0, 0, 50, 50),
                    TileSize = new Size(50, 50),
                    CollisionAdjust = new CollisionAdjust(10, 10, 0, 0),
                    CollisionType = TileCollisionType.Blocking
                }
            ]
        });
        definition.TilesheetSources.Add(SceneTilesheetSourceDefinition.Loose(sheet, sheetPath));
        var template = new SpriteDefinition
        {
            Key = "viewer-collision-regression",
            Frame = new SpriteFrameDefinition { Tilesheet = sheet },
            Visible = true,
            RenderSize = new Size(16, 16)
        };
        var templatePath = Path.Combine(directory, "sprite.gspr");
        var largerTemplate = new SpriteDefinition
        {
            Key = "viewer-collision-regression-large",
            Frame = new SpriteFrameDefinition { Tilesheet = sheet },
            Visible = true,
            RenderSize = new Size(32, 32)
        };
        SpriteDefinitionSerializer.Instance.SaveAll(templatePath, [template, largerTemplate]);
        definition.SpriteSources.Add(SceneSpriteSourceDefinition.Loose(template.Key, templatePath));
        definition.SpriteSources.Add(SceneSpriteSourceDefinition.Loose(largerTemplate.Key, templatePath));
        var layer = definition.Layers.Last();
        layer.Sprites.Add(new SpritePlacementDefinition
        {
            Nickname = "dogfood-template",
            TemplateKey = template.Key,
            Position = new PointF(2, 2)
        });
        layer.Sprites.Add(new SpritePlacementDefinition
        {
            Nickname = "dogfood-overridden",
            TemplateKey = largerTemplate.Key,
            Overrides = new SpriteOverrideDefinition { RenderSize = new Size(16, 16) },
            Position = new PointF(4, 2)
        });
        var path = Path.Combine(directory, "island-with-sprites.gscn");
        SceneDefinitionSerializer.Instance.Save(path, definition);
        return path;
    }

    private void Run(string scene, string contentRoot)
    {
        using var form = new Form()
        {
            ClientSize = new Size(1024, 768),
            ShowInTaskbar = false,
            StartPosition = FormStartPosition.Manual,
            Location = new Point(-10000, -10000)
        };

        using var surface = new WinFormGpuRenderSurfaceControl { Dock = DockStyle.Fill };
        form.Controls.Add(surface);
        SceneViewerGameHost? gameHost = null;
        Action? takeSample = null;

        using var timer = new System.Threading.Timer(
            _ => takeSample?.Invoke(),
            null,
            Timeout.Infinite,
            Timeout.Infinite);

        string running = "", paused = "", stalled = "";
        bool captured = false;
        int phase = -1;
        int nonBlackPixels = 0;
        bool verifiedPixels = false;
        long publishedSnapshots = 0;
        int replayedCommands = 0;
        float zoomBeforeDiagnosticsScroll = 0;
        Exception? failure = null;
        using var watchdog = new System.Windows.Forms.Timer { Interval = 250 };

        form.Shown += (_, _) =>
        {
            SceneViewerGameHost host;

            try
            {
                surface.Host.GpuRenderSynchronizationDiagnosticsCalculated += diagnostics =>
                {
                    publishedSnapshots = diagnostics.PublishedSnapshots;
                    replayedCommands = diagnostics.SnapshotCommandCount;
                };

                host = gameHost = new SceneViewerGameHost(surface, scene, contentRoot: contentRoot);
                host.InitializeWithConfigurationStore(new SceneViewerGameHost.ViewerConfiguration());
                Assert.Contains(surface.Host, Engine.Instance.Managers.RenderSurfaces.All);
                Assert.Same(host.Scene, surface.Host.Scene);
                Assert.Single(surface.Host.ViewManager.Views);
                Assert.NotNull(SpriteManager.Instance.GetSpriteByID("dogfood-template")!.Template);
                Assert.NotNull(SpriteManager.Instance.GetSpriteByID("dogfood-overridden")!.Template);
                Assert.Same(SpriteManager.Instance.GetTemplate("viewer-collision-regression"),
                    SpriteManager.Instance.GetSpriteByID("dogfood-template")!.Template);
                Assert.Same(SpriteManager.Instance.GetTemplate("viewer-collision-regression-large"),
                    SpriteManager.Instance.GetSpriteByID("dogfood-overridden")!.Template);
                Assert.Equal(new Size(32, 32), SpriteManager.Instance.GetTemplate("viewer-collision-regression-large")!.RenderSize);

                foreach (string nickname in new[] { "dogfood-template", "dogfood-overridden" })
                {
                    var sprite = SpriteManager.Instance.GetSpriteByID(nickname)!;
                    Assert.Equal(new CollisionAdjust(10, 10, 0, 0), sprite.AdjustCollisionArea);
                    Assert.Equal(new Size(16, 10), sprite.CollisionArea.Size);
                }
            }
            catch (Exception exception)
            {
                failure = exception;
                form.Close();
                return;
            }

            var cycleTask = (Task)typeof(Engine).GetField(
                "_cycleTask", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(Engine.Instance)!;
            var started = System.Diagnostics.Stopwatch.StartNew();
            watchdog.Tick += (_, _) =>
            {
                // This must run independently of the Engine dispatcher: a faulted cycle
                // can no longer drain posted assertions or close the form itself.
                if (cycleTask.IsFaulted || started.Elapsed > TimeSpan.FromSeconds(45))
                {
                    failure = (Exception?)cycleTask.Exception ?? new TimeoutException("Viewer stopped making progress.");
                    form.Close();
                }
            };
            watchdog.Start();

            Action configureDiagnostics = () => Engine.Instance.EngineDispatcher.Post(() =>
            {
                surface.Host.ViewManager.Views[0].Viewport.Zoom = .125f;
                using var applicationRequest = Engine.Instance.Profiler.Start();

                var toggle = typeof(SceneViewerGameHost).GetMethod(
                    "ToggleDiagnostics",
                    BindingFlags.Instance | BindingFlags.NonPublic)!;

                toggle.Invoke(host, null);
                toggle.Invoke(host, null);
                Assert.True(Engine.Instance.Profiler.IsCollecting);

                typeof(SceneViewerGameHost).GetMethod(
                    "ToggleDiagnostics",
                    BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(host, null);

                var diagnosticsWidget = (ProfilerWidget)typeof(SceneViewerGameHost)
                    .GetField("_diagnosticsWidget", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(host)!;

                TextBlock diagnosticsText = diagnosticsWidget.Display.TextBlock;

                var background = (global::SkiaSharp.SKColor)typeof(TextBlock)
                    .GetField("_backColor", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(diagnosticsText)!;

                Assert.Equal(102, background.Alpha);
                Assert.Equal(ProfilerContextInfo.All, diagnosticsWidget.ContextInfo);
                Assert.NotNull(diagnosticsWidget.AdditionalLinesProvider);
                Assert.Equal(ProfilerMeasurementVisibilityMode.Selected, diagnosticsWidget.MeasurementVisibilityMode);
                Assert.True(diagnosticsWidget.IsMeasurementVisible("Render surface", "build.cpu.ms"));
                Assert.False(diagnosticsWidget.IsMeasurementVisible("Render surface", "presentation.count"));
                Assert.False(diagnosticsWidget.IsMeasurementVisible("Render surface", "layer.0.query.cpu.ms"));

                var onMouse = typeof(SceneViewerGameHost)
                    .GetMethod("OnMouse", BindingFlags.Instance | BindingFlags.NonPublic)!;

                var view = surface.Host.ViewManager.Views[0];
                zoomBeforeDiagnosticsScroll = view.Viewport.Zoom;

                var noButtons = new Dictionary<
                    Gondwana.Input.Mouse.MouseButton,
                    Gondwana.Input.Mouse.MouseButtonState>();

                onMouse.Invoke(
                    host,
                    [
                        new Gondwana.Input.Mouse.MouseEventArgs(
                            new Gondwana.Input.Mouse.MouseEventConfiguration(false),
                            Gondwana.Input.Keyboard.KeyboardModifierState.None,
                            noButtons,
                            new Point(20, 20),
                            new Point(20, 20),
                            120,
                            0)
                    ]);

                Assert.Equal(zoomBeforeDiagnosticsScroll, view.Viewport.Zoom);

                onMouse.Invoke(
                    host,
                    [
                        new Gondwana.Input.Mouse.MouseEventArgs(
                            new Gondwana.Input.Mouse.MouseEventConfiguration(false),
                            Gondwana.Input.Keyboard.KeyboardModifierState.None,
                            noButtons,
                            new Point(900, 700),
                            new Point(900, 700),
                            120,
                            0)
                    ]);
                Volatile.Write(ref phase, 0);
            });

            surface.Adapter.FrameDiagnosticsCalculated += _ =>
            {
                if (Volatile.Read(ref phase) == -1 && !verifiedPixels)
                {
                    try
                    {
                        // Read back the real GPU destination after platform blit/flush, before
                        // enabling the HUD so diagnostic text cannot satisfy the pixel check.
                        using var frame = surface.Host.GlSnapshotCurrentFrame();

                        if (frame is null)
                            return;

                        using var pixels = SKBitmap.FromImage(frame);
                        nonBlackPixels = pixels.Pixels.Count(color =>
                            color.Alpha != 0 && (color.Red != 0 || color.Green != 0 || color.Blue != 0));

                        if (nonBlackPixels == 0)
                            return;

                        Assert.True(frame.IsTextureBacked);
                        Assert.True(publishedSnapshots > 0);
                        Assert.True(replayedCommands > 0);
                        verifiedPixels = true;
                        output.WriteLine($"GPU scene before HUD: {nonBlackPixels:N0} non-black pixels of {pixels.Width * pixels.Height:N0}.");
                        output.WriteLine($"Mailbox publications: {publishedSnapshots}; replayed commands: {replayedCommands}.");

                        var sceneCapturePath = Environment.GetEnvironmentVariable("GONDWANA_GPU_CAPTURE");

                        if (sceneCapturePath is not null)
                        {
                            using var encoded = frame.Encode(SKEncodedImageFormat.Png, 100);
                            using var file = File.Create(Path.ChangeExtension(sceneCapturePath, ".scene.png"));
                            encoded.SaveTo(file);
                        }

                        configureDiagnostics();
                        timer.Change(6000, 6000);
                    }
                    catch (Exception exception)
                    {
                        failure = exception;
                        form.BeginInvoke(() => form.Close());
                    }
                }

                if (Volatile.Read(ref phase) == 2)
                    Thread.Sleep(100); // deliberate slow consumer

                var capturePath = Environment.GetEnvironmentVariable("GONDWANA_GPU_CAPTURE");

                if (!captured && Volatile.Read(ref phase) == 1 && capturePath is not null)
                {
                    using var image = surface.Host.GlSnapshotCurrentFrame();
                    using var encoded = image!.Encode(global::SkiaSharp.SKEncodedImageFormat.Png, 100);
                    using var file = File.Create(capturePath);
                    encoded.SaveTo(file);
                    captured = true;
                }
            };

            takeSample = () =>
            {
                // Capture the Scene Viewer F3 ProfilerWidget text on its owner thread before changing phase.
                Engine.Instance.EngineDispatcher.Post(() =>
                {
                    try
                    {
                        var widget = (ProfilerWidget)typeof(SceneViewerGameHost)
                            .GetField("_diagnosticsWidget", BindingFlags.Instance | BindingFlags.NonPublic)!
                            .GetValue(host)!;

                        TextBlock text = widget.Display.TextBlock;

                        if (phase == 0)
                        {
                            // Zoom uses a timed transition; the sampling delay lets it complete.
                            Assert.NotEqual(zoomBeforeDiagnosticsScroll, surface.Host.ViewManager.Views[0].Viewport.Zoom);
                            running = text.Text;

                            typeof(SceneViewerGameHost).GetMethod(
                                "ToggleAnimations",
                                BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(host, null);

                            Volatile.Write(ref phase, 1);
                        }
                        else if (phase == 1)
                        {
                            paused = text.Text;
                            Volatile.Write(ref phase, 2);
                        }
                        else
                        {
                            stalled = text.Text;
                            form.BeginInvoke(() => form.Close());
                        }
                    }
                    catch (Exception exception)
                    {
                        failure = exception;
                        form.BeginInvoke(() => form.Close());
                    }
                });
            };
        };

        try
        {
            Application.Run(form);
        }
        finally
        {
            gameHost?.Dispose();
        }

        if (failure is not null)
            throw failure;

        Assert.True(verifiedPixels, "No non-black scene pixels were presented by the GPU.");
        Assert.True(nonBlackPixels > 0);
        output.WriteLine("RUNNING\n" + running);
        output.WriteLine("PAUSED\n" + paused);
        output.WriteLine("STALLED GL (100 ms/callback)\n" + stalled);
        Assert.Contains("Scene:", running);
        Assert.Contains("Animations: running", running);
        Assert.Contains("GPU FPS (presentation.count):", running);
        Assert.Contains("Camera:", running);
        Assert.Contains("Layers / grid cells:", running);
        Assert.Contains("MSAA requested / actual / max:", running);
        Assert.Contains("PAUSED", paused);
        Assert.Contains("build.cpu.ms", paused);
    }
}
