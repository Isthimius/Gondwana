using System.Globalization;
using Gondwana.Drawing.Animation;
using Gondwana.Drawing.Animation.GANI;
using static Gondwana.Tooling.Importers.GodotActorResourceFile;
using static Gondwana.Tooling.Importers.GodotTilesetImporter;

namespace Gondwana.Tooling.Importers;

internal static class GodotActorClip
{
    internal static (string Track, string Node)? FrameTrack(GodotResourceSection clip, string playerRoot, ImportPlan plan, string key)
    {
        var tracks = new List<(string, string)>();

        foreach (var (prefix, type, path) in EnabledTracks(clip))
        {
            if (type == "value" && path.EndsWith(":frame", StringComparison.Ordinal))
                tracks.Add((prefix, JoinNode(playerRoot, path[..^6])));
            else
                plan.Report(ExternalImportSeverity.Warning, "godot.actor.track", $"Animation '{key}' omits {type} track '{path}'.");
        }

        if (tracks.Count == 0)
            return null;

        if (tracks.Count > 1)
            throw new InvalidDataException($"Animation '{key}' needs one enabled Sprite frame track, found {tracks.Count}.");

        return tracks[0];
    }

    internal static IEnumerable<(string Prefix, string Type, string Path)> EnabledTracks(GodotResourceSection clip)
    {
        foreach (var (property, value) in clip.Properties.Where(p => p.Key.StartsWith("tracks/", StringComparison.Ordinal) && p.Key.EndsWith("/type", StringComparison.Ordinal)))
        {
            string prefix = property[..^4];

            if (Get(clip.Properties, prefix + "enabled", "true") == "false")
                continue;

            string path = NodePath(Get(clip.Properties, prefix + "path"));
            yield return (prefix, Name(value), path);
        }
    }

    internal static AnimationDefinition Convert(GodotResourceSection clip, string track, string key, string sheet,
        int columns, int frameCount, CancellationToken token)
    {
        var props = clip.Properties;
        double length = Number(Get(props, "length", "1"));
        string loop = Get(props, "loop_mode", Get(props, "loop", "false") == "true" ? "1" : "0");

        if (length <= 0 || loop is not ("0" or "1"))
            throw new InvalidDataException($"Animation '{key}' requires a positive duration and a forward loop or one-shot.");

        var keys = Fields(Get(props, track + "keys"));
        var values = Items(Get(keys, "values"), '[', ']').Select(v => int.Parse(v, CultureInfo.InvariantCulture)).ToArray();
        var times = Numbers(Get(keys, "times"));
        var easing = Numbers(Get(keys, "transitions"));
        string update = Get(keys, "update", "0");
        string interpolation = Get(props, track + "interp", "1");

        if (values.Length == 0 || values.Length != times.Length || values.Length != easing.Length || times[0] != 0 ||
            values.Any(v => v < 0 || v >= frameCount) || times[^1] > length + 0.000001 ||
            times.Zip(times.Skip(1)).Any(pair => pair.First >= pair.Second))
            throw new InvalidDataException($"Animation '{key}' has invalid frame indices or key times. The first frame key must be at zero.");

        if (update is not ("0" or "1") || update == "0" && (interpolation is not ("0" or "1") || easing.Any(t => t != 1)))
            throw new InvalidDataException($"Animation '{key}' uses unsupported capture, easing, or cubic frame interpolation.");

        // Godot stores some key times as floats and animation lengths as doubles.
        times[^1] = Math.Min(times[^1], length);
        if (times.Length > 1 && times[^2] >= times[^1])
            throw new InvalidDataException($"Animation '{key}' contains overlapping end keys.");

        var animation = new AnimationDefinition
        {
            Key = key,
            CycleType = loop == "1" ? CycleType.Repeating : CycleType.Simple,
            TilesheetSources = [AnimationTilesheetSourceDefinition.Loose(sheet, sheet + ".gts")]
        };
        int last = -1;

        void Append(int frame, double seconds)
        {
            if (seconds <= 0)
                return;

            if (last == frame)
                animation.Frames[^1].DurationSeconds += seconds;
            else
            {
                if (animation.Frames.Count >= 100000)
                    throw new InvalidDataException($"Animation '{key}' exceeds 100000 baked frames.");

                last = frame;
                animation.Frames.Add(new() { Tilesheet = sheet, RegionName = "default", XTile = frame % columns, YTile = frame / columns, DurationSeconds = seconds });
            }
        }

        for (int i = 0; i < values.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            bool next = i + 1 < values.Length;
            double duration = (next ? times[i + 1] : length) - times[i];
            int from = values[i];
            int to = next ? values[i + 1] : loop == "1" && Get(props, track + "loop_wrap", "true") == "true" ? values[0] : from;
            int steps = Math.Abs(to - from);

            if (duration <= 0)
                continue;

            if (update == "1" || interpolation == "0" || steps == 0)
                Append(from, duration);
            else
            {
                // Godot truncates interpolated integer values. A descending segment enters the lower cell immediately.
                int direction = Math.Sign(to - from);
                int first = direction > 0 ? from : from - 1;

                for (int n = 0; n < steps; n++)
                    Append(first + direction * n, duration / steps);
            }
        }

        if (loop == "0" && last != values[^1] && times[^1] == length)
        {
            // Keep the endpoint pose after a one-shot while preserving its total duration.
            var previous = animation.Frames[^1];
            double hold = Math.Min(0.000001, previous.DurationSeconds!.Value / 2);
            previous.DurationSeconds -= hold;
            Append(values[^1], hold);
        }

        if (animation.Frames.Any(f => !AnimationTransitionDefinition.IsPlayableDuration(f.DurationSeconds!.Value)))
            throw new InvalidDataException($"Animation '{key}' contains a frame too short or long for playback.");

        return animation;
    }

    private static double[] Numbers(string raw)
    {
        int paren = raw.IndexOf('(');

        if (paren <= 0 || raw[..paren] is not ("PoolRealArray" or "PackedFloat32Array" or "PackedFloat64Array"))
            throw new InvalidDataException("Expected Godot numeric animation keys.");

        return Items(raw[paren..], '(', ')').Select(Number).ToArray();
    }

    internal static double Number(string raw)
    {
        double value = double.Parse(raw, CultureInfo.InvariantCulture);
        return double.IsFinite(value) ? value : throw new InvalidDataException("Expected a finite animation value.");
    }
}
