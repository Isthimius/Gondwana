using Gondwana.Audio.GSND;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Scenes.GSCN;
using Gondwana.Video.GVID;

namespace Gondwana;

/// <summary>Provides access to stateless native content serializers. Managers retain runtime resource ownership.</summary>
public sealed class EngineSerializers
{
    internal EngineSerializers() { }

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
