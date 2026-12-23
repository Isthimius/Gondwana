using System.Drawing;
using Gondwana.Drawing.Direct;
using Gondwana.Rendering;
using Gondwana.Rendering.Views;

namespace Gondwana.Tests.Drawing.Direct;

/// <summary>
/// Contains regression tests for render state synchronization.
/// </summary>
public sealed class RenderStateSynchronizationTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    // Monitor ownership is thread-affine. Keep blocking participants off the test runner's thread pool.
    private static Task RunWorker(Action action)
        => Task.Factory.StartNew(action, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);

    private static TaskCompletionSource Signal()
        => new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>
    /// Verifies direct drawing dispose waits for active render state reader.
    /// </summary>
    [Fact]
    public async Task DirectDrawingDispose_WaitsForActiveRenderStateReader()
    {
        using var host = new TestRenderSurfaceHost();

        host.ViewManager.AddView(
            new Rectangle(
                0,
                0,
                320,
                240));

        View view = host.ViewManager.Views[0];

        var rectangle = new DirectRectangle(
            Color.White,
            host,
            view,
            new Rectangle(
                0,
                0,
                32,
                32));

        var gateEntered = Signal();
        var disposeStarted = Signal();
        using var releaseGate = new ManualResetEventSlim();

        Task holder = RunWorker(() =>
        {
            lock (RenderStateSynchronization.SyncRoot)
            {
                gateEntered.SetResult();
                Assert.True(releaseGate.Wait(Timeout + Timeout));
            }
        });

        Task disposer = Task.CompletedTask;

        try
        {
            await gateEntered.Task.WaitAsync(Timeout);

            disposer = RunWorker(() =>
            {
                disposeStarted.SetResult();
                rectangle.Dispose();
            });

            await disposeStarted.Task.WaitAsync(Timeout);
            await Assert.ThrowsAsync<TimeoutException>(() => disposer.WaitAsync(TimeSpan.FromMilliseconds(100)));
        }
        finally
        {
            releaseGate.Set();
            await Task.WhenAll(holder, disposer).WaitAsync(Timeout);
        }
    }

    /// <summary>
    /// Verifies waiting gpu renderer gets admission before next engine style acquisition.
    /// </summary>
    [Fact]
    public async Task WaitingGpuRenderer_GetsAdmissionBeforeNextEngineStyleAcquisition()
    {
        var initialHolderEntered = Signal();
        var gpuAcquired = Signal();
        var engineStarted = Signal();
        var engineAcquired = Signal();
        using var releaseInitialHolder = new ManualResetEventSlim();
        using var releaseGpu = new ManualResetEventSlim();

        Task initialHolder = RunWorker(() =>
        {
            lock (RenderStateSynchronization.SyncRoot)
            {
                initialHolderEntered.SetResult();
                Assert.True(releaseInitialHolder.Wait(Timeout + Timeout));
            }
        });

        Task gpu = Task.CompletedTask;
        Task engine = Task.CompletedTask;

        try
        {
            await initialHolderEntered.Task.WaitAsync(Timeout);

            gpu = RunWorker(() =>
            {
                RenderStateSynchronization.EnterGpuRender();

                try
                {
                    gpuAcquired.SetResult();
                    Assert.True(releaseGpu.Wait(Timeout + Timeout));
                }
                finally
                {
                    RenderStateSynchronization.ExitGpuRender();
                }
            });

            using var pendingTimeout = new CancellationTokenSource(Timeout);

            while (!RenderStateSynchronization.HasPendingGpuRenderers)
                await Task.Delay(1, pendingTimeout.Token);

            engine = RunWorker(() =>
            {
                engineStarted.SetResult();
                RenderStateSynchronization.WaitForPendingGpuRenderers();

                lock (RenderStateSynchronization.SyncRoot)
                    engineAcquired.SetResult();
            });

            await engineStarted.Task.WaitAsync(Timeout);
            releaseInitialHolder.Set();
            await gpuAcquired.Task.WaitAsync(Timeout);
            Assert.False(engineAcquired.Task.IsCompleted);

            releaseGpu.Set();
            await engineAcquired.Task.WaitAsync(Timeout);
        }
        finally
        {
            releaseInitialHolder.Set();
            releaseGpu.Set();
            await Task.WhenAll(initialHolder, gpu, engine).WaitAsync(Timeout);
        }
    }
}
