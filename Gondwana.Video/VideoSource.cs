using Gondwana.Assets;
using Gondwana.Video.GVID;

namespace Gondwana.Video;

/// <summary>A URI, borrowed/owned stream, or GAF asset to open with a video backend.</summary>
public sealed class VideoSource
{
    private readonly Action<IVideoPlayer> _open;
    private VideoSource(Action<IVideoPlayer> open) => _open = open;
    internal float? InitialRate { get; private init; }

    /// <summary>Opens the media and applies any authored defaults without starting playback.</summary>
    public void Open(IVideoPlayer player)
    {
        ArgumentNullException.ThrowIfNull(player);
        _open(player);
    }

    /// <summary>Snapshots a GVID resource. Disk and archive access are deferred until Open.</summary>
    /// <param name="resource">The selected clip and playback defaults.</param>
    /// <param name="baseDirectory">Absolute directory containing the definition file or its archive.</param>
    /// <param name="password">Optional password lookup by absolute archive path.</param>
    public static VideoSource FromResource(VideoResourceDefinition resource, string baseDirectory,
        Func<string, string?>? password = null)
    {
        ArgumentNullException.ThrowIfNull(resource);

        if (resource.Validate().FirstOrDefault() is { } error)
            throw new InvalidDataException(error);

        var location = resource.ResolveLocation(baseDirectory);
        var uri = location is null ? new Uri(resource.SourceUri!, UriKind.Absolute) : null;
        var volume = resource.Volume;
        var rate = resource.PlaybackSpeed;
        var loop = resource.IsLooping;

        return new VideoSource(player =>
        {
            if (location?.AssetEntryName is { } entry)
            {
                var secret = password?.Invoke(location.Path);
                using var input = File.OpenRead(location.Path);
                using var archive = AssetsFile.Load(input, secret, register: false, sourcePath: location.Path);
                FromAsset(archive, entry).Open(player);
            }
            else
                player.Open(uri ?? new Uri(location!.Path));

            player.Loop = loop;
            player.SetRate(rate);

            if (player.CanControlAudio)
                player.Volume = volume;
        })
        {
            InitialRate = rate
        };
    }

    /// <summary>Creates a reusable URI source.</summary>
    /// <param name="source">The source.</param>
    /// <returns>The resulting video source.</returns>
    public static VideoSource FromUri(Uri source)
    {
        ArgumentNullException.ThrowIfNull(source);
        return new(player => player.Open(source));
    }

    /// <summary>Creates a stream source. Ownership transfers to the player on successful Open
    /// unless leaveOpen is true. Do not reuse an owned source after replacement/disposal.
    /// A borrowed stream must remain open and exclusively available to the player.</summary>
    /// <param name="source">The source.</param>
    /// <param name="leaveOpen">Whether to leave the supplied stream open after use.</param>
    /// <returns>The resulting video source.</returns>
    public static VideoSource FromStream(Stream source, bool leaveOpen = false)
    {
        ArgumentNullException.ThrowIfNull(source);

        if (!source.CanRead)
            throw new ArgumentException("Video stream must be readable.", nameof(source));

        return new(player => player.Open(source, leaveOpen));
    }

    /// <summary>Creates a reusable GAF source. The archive must remain open until Open is called.
    /// Each Open obtains a fresh asset stream owned by the player; no temporary file is created.</summary>
    /// <param name="assets">The assets.</param>
    /// <param name="name">The name.</param>
    /// <returns>The resulting video source.</returns>
    public static VideoSource FromAsset(AssetsFile assets, string name)
    {
        ArgumentNullException.ThrowIfNull(assets);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        return new(player =>
        {
            var stream = assets.Get(AssetTypes.Video, name)
                         ?? throw new FileNotFoundException(
                             $"Video asset '{name}' was not found in '{assets.FilePath}'.",
                             name);

            try
            {
                player.Open(stream, leaveOpen: false);
            }
            catch
            {
                stream.Dispose();
                throw;
            }
        });
    }
}
