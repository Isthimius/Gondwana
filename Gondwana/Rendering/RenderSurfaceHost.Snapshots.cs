using Gondwana.Rendering.Backbuffers;
using Gondwana.Timers;

namespace Gondwana.Rendering;

public sealed partial class RenderSurfaceHost<TBackbuffer>
    where TBackbuffer : BackbufferBase
{
    private RecordingBackbuffer? _recordingBackbuffer;
    private long _snapshotSequence;
    private GpuRenderFrameDiagnostics? _recordingDiagnostics;

    /// <summary>Records and publishes desktop GPU commands on the Engine thread, with optional shared CPU measurements.</summary>
    /// <param name="tick">Foreground simulation tick; CPU durations use the real monotonic clock.</param>
    internal override void ProduceRenderFrameSnapshot(long tick)
    {
        if (!UsesRenderFrameSnapshots || _disposed)
            return;

        var slot = FrameMailbox.TryBeginBuild();

        if (slot is null)
            return;

        var recorder = _recordingBackbuffer ??= new RecordingBackbuffer();
        bool transferred = false;
        long telemetryGeneration = Telemetry?.BeginSample() ?? 0;

        long started = GpuRenderFrameDiagnosticsCalculated is null && telemetryGeneration == 0
            ? 0
            : HighResTimer.GetCurrentTick();

        _recordingDiagnostics = null;

        try
        {
            recorder.Start(Backbuffer);
            RenderBackbufferBegin?.Invoke();
            RenderToBackbufferGpuFull(tick, recorder);
            RenderBackbufferEnd?.Invoke();

            var frame = new RenderFrameSnapshot(
                recorder.Complete(),
                ++_snapshotSequence,
                HighResTimer.GetCurrentTick(),
                recorder.Width,
                recorder.Height);

            transferred = true;
            FrameMailbox.Publish(slot, frame);

            PublishSnapshotDiagnostics(recorder, telemetryGeneration, started);
        }
        catch
        {
            recorder.Cancel();

            if (!transferred)
                FrameMailbox.AbortBuild(slot);

            throw;
        }
    }

    private void PublishSnapshotDiagnostics(RecordingBackbuffer recorder, long telemetryGeneration, long started)
    {
        if (telemetryGeneration != 0)
        {
            Telemetry!.Record(
                telemetryGeneration,
                "build.cpu.ms",
                HighResTimer.GetDuration(started, HighResTimer.GetCurrentTick()) * 1000d);

            Telemetry.Record(telemetryGeneration, "atlas.batches", recorder.AtlasBatchCount);
            Telemetry.Record(telemetryGeneration, "atlas.tiles", recorder.AtlasBatchedTileCount);
        }

        if (_recordingDiagnostics is { } diagnostics)
            GpuRenderFrameDiagnosticsCalculated?.Invoke(
                diagnostics with
                {
                    TotalRenderMilliseconds =
                    HighResTimer.GetDuration(started, HighResTimer.GetCurrentTick()) * 1000d,
                    AtlasBatchCount = recorder.AtlasBatchCount,
                    AtlasBatchedTileCount = recorder.AtlasBatchedTileCount
                });
    }
}
