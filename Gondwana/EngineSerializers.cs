using Gondwana.Assets;
using Gondwana.Audio.GSND;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Scenes.GSCN;
using Gondwana.Serialization;
using Gondwana.Video.GVID;

namespace Gondwana;

/// <summary>Provides access to stateless native content serializers. Managers retain runtime resource ownership.</summary>
public sealed class EngineSerializers
{
    private long _loadAttempts;

    internal EngineSerializers() { }

    internal long LoadAttempts => Interlocked.Read(ref _loadAttempts);

    /// <summary>Creates an opt-in pack session before the first archive load.</summary>
    /// <remarks>Keep a single session. A direct <see cref="LoadAll"/> call disables guarded removal.</remarks>
    public AssetPackSession CreatePackSession() => new(this);

    /// <summary>Loads every packed native definition in dependency order on the engine thread.</summary>
    /// <param name="archive">The caller-owned archive. Keep it open while its assets are in use.</param>
    /// <param name="trackProvenance">Retain source information for round trips through the authoring tools.</param>
    /// <returns>The newly loaded content, including live scenes indexed by their logical IDs.</returns>
    /// <remarks>
    /// Existing registrations can supply external dependencies. Duplicate keys are rejected.
    /// Raw media stays in the archive. Video and backend-free audio remain available as definitions.
    /// Packed images and audio use this archive for references to its own source path.
    /// The caller selects the initial scene and binds it to a host.
    /// </remarks>
    /// <exception cref="InvalidDataException">A definition is invalid, unresolved or conflicts with another registration.</exception>
    public LoadedContent LoadAll(AssetsFile archive, bool trackProvenance = true)
    {
        ArgumentNullException.ThrowIfNull(archive);
        // Count attempts before materialization. Even an in-progress load can invoke game callbacks.
        Interlocked.Increment(ref _loadAttempts);
        return new ArchiveContentLoader(this, archive, trackProvenance).Load();
    }

    /// <summary>Gets the tilesheets serializer shared with independent authoring workflows.</summary>
    public TilesheetDefinitionSerializer Tilesheets { get; } = TilesheetDefinitionSerializer.Instance;

    /// <summary>Gets the animations serializer shared with independent authoring workflows.</summary>
    public AnimationDefinitionSerializer Animations { get; } = AnimationDefinitionSerializer.Instance;

    /// <summary>Gets the scenes serializer shared with independent authoring workflows.</summary>
    public SceneDefinitionSerializer Scenes { get; } = SceneDefinitionSerializer.Instance;

    /// <summary>Gets the sprites serializer shared with independent authoring workflows.</summary>
    public SpriteDefinitionSerializer Sprites { get; } = SpriteDefinitionSerializer.Instance;

    /// <summary>Gets the audio serializer shared with independent authoring workflows.</summary>
    public AudioDefinitionSerializer Audio { get; } = AudioDefinitionSerializer.Instance;

    /// <summary>Gets the video definition serializer. Reading metadata requires no video backend.</summary>
    public VideoDefinitionSerializer Video { get; } = VideoDefinitionSerializer.Instance;
}
