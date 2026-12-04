using System.Reflection;
using Gondwana.Configuration;

namespace Gondwana.Tests;

/// <summary>
/// Contains regression tests for engine initialization.
/// </summary>
[Collection("Global engine state")]
public sealed class EngineInitializationTests
{
    /// <summary>Engine metadata retains typed-key semantics without changing the singleton's lifecycle.</summary>
    [Fact]
    public void ValueBag_RetainsTypedKeysAndIsNotPersisted()
    {
        var engine = CreateEngineInstance();
        var key = new ValueKey<int>("score");

        try
        {
            Assert.Same(engine.ValueBag, engine.ValueBag);
            engine.ValueBag.Set(key, 42);
            Assert.True(engine.ValueBag.TryGet(new ValueKey<int>("score"), out var score));
            Assert.Equal(42, score);
            Assert.Throws<InvalidCastException>(() => engine.ValueBag.TryGet(new ValueKey<string>("score"), out _));
            Assert.DoesNotContain("score", Newtonsoft.Json.JsonConvert.SerializeObject(engine.ValueBag));
            Assert.NotSame(Engine.Instance.ValueBag, engine.ValueBag);
        }
        finally
        {
            engine.ValueBag.Clear();
            engine.Profiler.Dispose();
            GC.SuppressFinalize(engine);
        }
    }

    /// <summary>
    /// Verifies timer-driven simulation events carry fixed deltas and profiler counts steps independently of rendering.
    /// </summary>
    [Fact]
    public void TimerDrivenProfilerCountsSimulationStepsAndSingleForegroundIndependently()
    {
        var engine = CreateEngineInstance();

        try
        {
            engine.Configuration.LegacyCpsSamplingTime = 0;
            engine.Configuration.TargetFPS = 0;
            engine.Configuration.MaxTimerDrivenSimulationSteps = 3;
            engine.Configuration.TimerDrivenSimulationRate = 60;
            var deltas = new List<double>();
            engine.SimulationUpdating += deltas.Add;
            engine.EngineDispatcher.BindToCurrentThread();

            typeof(Engine).GetField("_isTimerDriven", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(
                engine,
                true);

            var steps = (Gondwana.Timers.FixedStepAccumulator)typeof(Engine)
                .GetField("_timerDrivenSteps", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(engine)!;

            steps.Reset(Gondwana.Timers.HighResTimer.GetCurrentTick() - Gondwana.Timers.HighResTimer.TicksPerSecond);
            SetIsRunning(engine, true);

            using (engine.Profiler.Start())
                engine.Tick();

            var history = engine.Profiler.GetHistory();
            Assert.Equal(3, deltas.Count);
            double tickTolerance = 1d / Gondwana.Timers.HighResTimer.TicksPerSecond;
            Assert.All(deltas, delta => Assert.InRange(delta, 1d / 60d - tickTolerance, 1d / 60d + tickTolerance));
            Assert.Equal(3, history.Sum(s => s.Sources[0].Metrics["cycle.cpu.ms"].Count));
            Assert.Equal(1, history.Sum(s => s.Sources[0].Metrics["foreground.cpu.ms"].Count));
        }
        finally
        {
            engine.Stop();
            engine.Profiler.Dispose();
            GC.SuppressFinalize(engine);
        }
    }

    /// <summary>
    /// Verifies profiler collects cycles when legacy cps notifications are disabled.
    /// </summary>
    [Fact]
    public void ProfilerCollectsCyclesWhenLegacyCpsNotificationsAreDisabled()
    {
        var engine = CreateEngineInstance();

        try
        {
            engine.Configuration.LegacyCpsSamplingTime = 0;
            engine.EngineDispatcher.BindToCurrentThread();

            using (engine.Profiler.Start())
                InvokeCycle(engine);

            var snapshot = engine.Profiler.GetLatestSnapshot()!;
            var source = Assert.Single(snapshot.Sources);
            Assert.Equal(1, source.Metrics["cycle.cpu.ms"].Count);
            Assert.Equal(1, source.Metrics["background.cpu.ms"].Count);
        }
        finally
        {
            engine.Profiler.Dispose();
            GC.SuppressFinalize(engine);
        }
    }

    /// <summary>
    /// Verifies initialize when initialization throws resets initialization state and signals completion.
    /// </summary>
    [Fact]
    public void Initialize_WhenInitializationThrows_ResetsInitializationStateAndSignalsCompletion()
    {
        var engine = CreateEngineInstance();
        var invalidConfigPath = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.json");
        File.WriteAllText(invalidConfigPath, "{");

        try
        {
            Assert.ThrowsAny<Exception>(() => engine.Initialize(configFileName: invalidConfigPath));

            Assert.False(engine.IsInitializing);
            Assert.False(engine.IsInitialized);
            Assert.True(GetInitDoneEvent(engine).IsSet);
        }
        finally
        {
            GC.SuppressFinalize(engine);
            File.Delete(invalidConfigPath);
        }
    }

    /// <summary>
    /// Verifies initialize when previous initialization failed can retry successfully.
    /// </summary>
    [Fact]
    public void Initialize_WhenPreviousInitializationFailed_CanRetrySuccessfully()
    {
        var engine = CreateEngineInstance();
        var invalidConfigPath = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.json");
        File.WriteAllText(invalidConfigPath, "{");

        try
        {
            Assert.ThrowsAny<Exception>(() => engine.Initialize(configFileName: invalidConfigPath));

            var missingConfigPath = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.json");
            engine.Initialize(configFileName: missingConfigPath);

            Assert.False(engine.IsInitializing);
            Assert.True(engine.IsInitialized);
        }
        finally
        {
            GC.SuppressFinalize(engine);
            File.Delete(invalidConfigPath);
        }
    }

    /// <summary>
    /// Verifies initialize with configuration store uses and persists supplied configuration.
    /// </summary>
    [Fact]
    public void Initialize_WithConfigurationStore_UsesAndPersistsSuppliedConfiguration()
    {
        var engine = CreateEngineInstance();

        var store = new TestConfigurationStore
        {
            AutoSave = true
        };

        store.Configuration.TargetFPS = 37;

        try
        {
            engine.InitializeWithConfigurationStore(store);

            Assert.Same(store.Configuration, engine.Configuration);
            Assert.Equal(37, engine.Configuration.TargetFPS);

            engine.Configuration.TargetFPS = 73;
            engine.SaveConfiguration();

            Assert.Equal(1, store.SaveCount);
            Assert.Equal(73, store.LastSavedTargetFps);
        }
        finally
        {
            engine.Dispose();
            Assert.True(store.IsDisposed);
            Assert.Equal(2, store.SaveCount);
            GC.SuppressFinalize(engine);
        }
    }

    /// <summary>
    /// Verifies initialize legacy metadata signature remains available.
    /// </summary>
    [Fact]
    public void Initialize_LegacyMetadataSignature_RemainsAvailable()
    {
        var method = typeof(Engine).GetMethod(
            nameof(Engine.Initialize),
            BindingFlags.Instance | BindingFlags.Public,
            binder: null,
            types:
            [
                typeof(string),
                typeof(bool?),
                typeof(Gondwana.Input.Keyboard.IKeyboardAdapter),
                typeof(Gondwana.Input.Mouse.IMouseAdapter),
                typeof(Gondwana.Input.Touch.ITouchAdapter),
                typeof(Gondwana.Input.Gamepad.IGamepadManager<Gondwana.Input.Gamepad.IGamepadAdapter>)
            ],
            modifiers: null);

        Assert.NotNull(method);
    }

    /// <summary>
    /// Verifies start when initialization in progress uses configured wait timeout.
    /// </summary>
    [Fact]
    public void Start_WhenInitializationInProgress_UsesConfiguredWaitTimeout()
    {
        var engine = CreateEngineInstance();

        try
        {
            engine.Configuration.StartInitializationWaitTimeout = 0.001f;
            SetInitializationState(engine, isInitializing: true, isInitialized: false);
            GetInitDoneEvent(engine).Reset();

            var exception = Assert.Throws<InvalidOperationException>(() => engine.Start(new SynchronizationContext()));

            Assert.Contains("did not complete within", exception.Message);

            var expectedSeconds = engine.Configuration.StartInitializationWaitTimeout
                .ToString("0.###", System.Globalization.CultureInfo.CurrentCulture);

            Assert.Contains($"{expectedSeconds} seconds", exception.Message);
        }
        finally
        {
            GC.SuppressFinalize(engine);
        }
    }

    /// <summary>
    /// Verifies dispose when called on engine thread does not wait for own cycle task.
    /// </summary>
    /// <returns>A task that represents completion of the operation.</returns>
    [Fact]
    public async Task Dispose_WhenCalledOnEngineThread_DoesNotWaitForOwnCycleTask()
    {
        var engine = CreateEngineInstance();
        Task? cycleTask = null;
        var disposeReturned = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        try
        {
            SetIsRunning(engine, true);

            cycleTask = Task.Run(() =>
            {
                Assert.True(SpinWait.SpinUntil(() => cycleTask is not null, TimeSpan.FromSeconds(1)));

                engine.EngineDispatcher.BindToCurrentThread();
                SetCycleTask(engine, cycleTask!);

                engine.Dispose();
                disposeReturned.SetResult();
            });

            await disposeReturned.Task.WaitAsync(TimeSpan.FromSeconds(2));
            await cycleTask.WaitAsync(TimeSpan.FromSeconds(2));
            Assert.True(SpinWait.SpinUntil(() => engine.IsDisposed, TimeSpan.FromSeconds(2)));
        }
        finally
        {
            GC.SuppressFinalize(engine);
        }
    }

    /// <summary>
    /// Verifies dispose when called inside cycle on engine thread defers managed cleanup until cycle returns.
    /// </summary>
    /// <returns>A task that represents completion of the operation.</returns>
    [Fact]
    public async Task Dispose_WhenCalledInsideCycleOnEngineThread_DefersManagedCleanupUntilCycleReturns()
    {
        var engine = CreateEngineInstance();
        var metadataKey = new ValueKey<int>("pending-disposal");
        engine.ValueBag.Set(metadataKey, 1);
        Task? cycleTask = null;

        var disposeObservedInsideCycle =
            new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        try
        {
            SetIsRunning(engine, true);
            engine.Configuration.LegacyCpsSamplingTime = 0;

            engine.BeforeBackgroundTasksExecute += () =>
            {
                engine.Dispose();
                Assert.True(engine.ValueBag.TryGet(metadataKey, out _));
                disposeObservedInsideCycle.SetResult(engine.IsDisposed);
            };

            cycleTask = Task.Run(() =>
            {
                Assert.True(SpinWait.SpinUntil(() => cycleTask is not null, TimeSpan.FromSeconds(1)));

                engine.EngineDispatcher.BindToCurrentThread();
                SetCycleTask(engine, cycleTask!);
                InvokeCycle(engine);
            });

            var wasDisposedInsideCycle = await disposeObservedInsideCycle.Task.WaitAsync(TimeSpan.FromSeconds(2));
            await cycleTask.WaitAsync(TimeSpan.FromSeconds(2));

            Assert.False(wasDisposedInsideCycle);
            Assert.True(SpinWait.SpinUntil(() => engine.IsDisposed, TimeSpan.FromSeconds(2)));
            Assert.False(engine.ValueBag.TryGet(metadataKey, out _));
        }
        finally
        {
            GC.SuppressFinalize(engine);
        }
    }

    /// <summary>
    /// Verifies stop and wait when already stopped waits for pending cycle.
    /// </summary>
    /// <returns>A task that represents completion of the operation.</returns>
    [Fact]
    public async Task StopAndWait_WhenAlreadyStopped_WaitsForPendingCycle()
    {
        var engine = CreateEngineInstance();
        var cycle = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        SetCycleTask(engine, cycle.Task);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var stopping = Task.Run(() =>
        {
            entered.SetResult();
            engine.StopAndWait();
        });

        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            await Assert.ThrowsAsync<TimeoutException>(() => stopping.WaitAsync(TimeSpan.FromMilliseconds(100)));
            cycle.SetResult();
            await stopping.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.False(engine.IsDisposed);
        }
        finally
        {
            cycle.TrySetResult();
            await stopping;
            GC.SuppressFinalize(engine);
        }
    }

    /// <summary>
    /// Verifies stop and wait on active engine thread rejects self wait.
    /// </summary>
    [Fact]
    public void StopAndWait_OnActiveEngineThread_RejectsSelfWait()
    {
        var engine = CreateEngineInstance();

        try
        {
            engine.EngineDispatcher.BindToCurrentThread();
            SetCycleTask(engine, new TaskCompletionSource().Task);
            Assert.Throws<InvalidOperationException>(() => engine.StopAndWait());
        }
        finally
        {
            GC.SuppressFinalize(engine);
        }
    }

    private static Engine CreateEngineInstance() =>
        (Engine)Activator.CreateInstance(typeof(Engine), nonPublic: true)!;

    private static ManualResetEventSlim GetInitDoneEvent(Engine engine)
    {
        var field = typeof(Engine).GetField(
                        "_initDone",
                        BindingFlags.Instance | BindingFlags.NonPublic)
                    ?? throw new InvalidOperationException("Could not find Engine._initDone via reflection.");

        return (ManualResetEventSlim)(field.GetValue(engine)
                                      ?? throw new InvalidOperationException("Engine._initDone is null."));
    }

    private static void SetInitializationState(Engine engine, bool isInitializing, bool isInitialized)
    {
        var initializingField = typeof(Engine).GetField(
                                    "_isInitializing",
                                    BindingFlags.Instance | BindingFlags.NonPublic)
                                ?? throw new InvalidOperationException(
                                    "Could not find Engine._isInitializing via reflection.");

        var initializedField = typeof(Engine).GetField(
                                   "_isInitialized",
                                   BindingFlags.Instance | BindingFlags.NonPublic)
                               ?? throw new InvalidOperationException(
                                   "Could not find Engine._isInitialized via reflection.");

        initializingField.SetValue(engine, isInitializing);
        initializedField.SetValue(engine, isInitialized);
    }

    private static void SetCycleTask(Engine engine, Task cycleTask)
    {
        var cycleTaskField = typeof(Engine).GetField(
                                 "_cycleTask",
                                 BindingFlags.Instance | BindingFlags.NonPublic)
                             ?? throw new InvalidOperationException("Could not find Engine._cycleTask via reflection.");

        cycleTaskField.SetValue(engine, cycleTask);
    }

    private static void SetIsRunning(Engine engine, bool isRunning)
    {
        var property = typeof(Engine).GetProperty(
                           nameof(Engine.IsRunning),
                           BindingFlags.Instance | BindingFlags.Public)
                       ?? throw new InvalidOperationException("Could not find Engine.IsRunning via reflection.");

        property.SetValue(engine, isRunning);
    }

    private sealed class TestConfigurationStore : IEngineConfigurationStore
    {
        /// <inheritdoc/>
        public EngineConfiguration Configuration { get; } = new();

        /// <inheritdoc/>
        public bool AutoSave { get; set; }

        /// <summary>
        /// Gets the save count.
        /// </summary>
        public int SaveCount { get; private set; }

        /// <summary>
        /// Gets the last saved target fps.
        /// </summary>
        public int LastSavedTargetFps { get; private set; }

        /// <summary>
        /// Gets whether the object is disposed.
        /// </summary>
        public bool IsDisposed { get; private set; }

        /// <inheritdoc/>
        public void Save()
        {
            SaveCount++;
            LastSavedTargetFps = Configuration.TargetFPS;
        }

        /// <summary>
        /// Releases the resources owned by this instance.
        /// </summary>
        public void Dispose()
        {
            if (IsDisposed)
                return;

            if (AutoSave)
                Save();

            IsDisposed = true;
        }
    }

    private static void InvokeCycle(Engine engine)
    {
        var cycleMethod = typeof(Engine).GetMethod(
                              "Cycle",
                              BindingFlags.Instance | BindingFlags.NonPublic)
                          ?? throw new InvalidOperationException("Could not find Engine.Cycle via reflection.");

        cycleMethod.Invoke(engine, null);
    }
}
