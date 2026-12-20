using System.Diagnostics;
using Gondwana.Assets;
using Gondwana.Audio;
using Gondwana.Drawing.Sprites;
using Gondwana.Scenes;
using SkiaSharp;

namespace Gondwana.Demos.MazeChase;

/// <summary>All platforms register a buffered archive under the same virtual source path.</summary>
internal sealed class MazeContent : IDisposable
{
    internal const string Archive = "mazechase.gaf";
    private readonly AssetsFile _archive;
    private readonly Dictionary<string, AudioResource> _sounds = [];
    private bool _powerSoundActive;
    internal Scene Scene { get; }
    internal SceneLayer Layer => Scene[0]!;
    internal Dictionary<string, Sprite> Actors { get; }
    internal Maze Maze { get; }
    internal bool HasAudio => _sounds.Count != 0;

    internal MazeContent(Stream stream)
    {
        var engine = Engine.Instance;
        var serializers = engine.Serializers;
        var path = Path.GetFullPath(Archive);
        _archive = AssetsFile.Load(stream, password: null, register: true, sourcePath: path);

        try
        {
            serializers.Tilesheets.LoadAllTilesheets(_archive, "arcade.gts", false);
            serializers.Animations.LoadAllCycles(_archive, "motion.gani", false);
            serializers.Sprites.LoadAllTemplates(_archive, "cast.gspr", false);
            Scene = serializers.Scenes.LoadScene(_archive, "maze.gscn", false);
            Actors = engine.Managers.Sprites.AllSprites.Where(s => s.SceneLayer == Layer)
                .ToDictionary(s => s.Nickname!, StringComparer.OrdinalIgnoreCase);
            Maze = Maze.Read(Layer, Actors);

            // Maze has captured the authored contact masks and bounds. Playfield resolves
            // movement and contacts itself, so the visual sprites need no second physics pass.
            foreach (var actor in Actors.Values)
            {
                actor.CollisionTypeByFrame = false;
                actor.CollisionsEnabled = false;
            }

            var sounds = serializers.Audio.Load(_archive, "sound.gsnd");

            if (engine.Managers.AudioResources.IsBackendConfigured)
            {
                try
                {
                    foreach (var clip in serializers.Audio.LoadIntoManager(sounds, true, Path.GetDirectoryName(path), false))
                        _sounds.Add(clip.Key, clip);
                }
                catch (Exception error)
                {
                    Trace.TraceWarning("Audio initialization failed: {0}", error.Message);
                }
            }
        }
        catch
        {
            _archive.Dispose();
            throw;
        }
    }

    internal Stream Image(string name) => _archive.Get(AssetTypes.Image, name)
        ?? throw new InvalidDataException($"Missing image {name} in {Archive}.");

    internal SKImage Decode(string name)
    {
        using var stream = Image(name);
        return SKImage.FromEncodedData(stream) ?? throw new InvalidDataException($"Cannot decode {name}.");
    }

    internal void Play(string key)
    {
        if (!_sounds.TryGetValue(key, out var sound))
            return;

        try
        {
            if (key != "pacman_move" || !sound.IsPlaying)
                sound.Play();
        }
        catch (Exception error)
        {
            _sounds.Remove(key);
            Trace.TraceWarning("Audio disabled for {0}: {1}", key, error.Message);
        }
    }

    // The packed cue loops on the audio backend. Refreshing the timer keeps the same voice.
    internal void SetPowerSound(bool active)
    {
        const string key = "pacman_scatter";

        if (active == _powerSoundActive)
            return;

        if (active)
            Play(key);
        else if (_sounds.TryGetValue(key, out var clip))
            clip.Stop();

        _powerSoundActive = active;
    }

    internal void Silence()
    {
        foreach (var clip in _sounds.Values)
            clip.Stop();

        _powerSoundActive = false;
    }

    // Runtime scene, sprite, tilesheet and audio registrations belong to the engine.
    public void Dispose() => _archive.Dispose();
}
