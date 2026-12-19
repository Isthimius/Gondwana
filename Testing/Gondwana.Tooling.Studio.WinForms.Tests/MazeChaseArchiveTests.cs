using Gondwana.Assets;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Tooling.Audio.WinForms;
using Gondwana.Tooling.Studio.Animations.WinForms;
using Gondwana.Tooling.Studio.Scenes.WinForms;
using Gondwana.Tooling.Studio.Sprites.WinForms;
using Gondwana.Tooling.Studio.Tilesheets.WinForms;

namespace Gondwana.Tooling.Studio.WinForms.Tests;

public sealed partial class CompositionTests
{
    [Fact]
    public void MazeChasePackedEditsSurviveStudioSaveAndReopen() => RunSta(root =>
    {
        const string archiveName = "mazechase.gaf";
        var path = Path.Combine(root, archiveName);
        File.Copy(Path.Combine(AppContext.BaseDirectory, "Fixtures", archiveName), path);
        var location = new AssetLocation(AssetTypes.AnimationDefinition, path, "motion.gani");

        using (var studio = Host(root))
        {
            studio.AllowInvalidSave = _ => false;
            studio.OpenDocument(path);
            var tiles = studio.OpenDocument(new AssetLocation(AssetTypes.TilesheetDefinition, path, "arcade.gts"));
            var sheets = Assert.IsType<TilesheetEditorControl>(tiles.Document.Editor).Document;
            string sheet = sheets.Definition.Name;
            bool premultiply = !sheets.Definition.PremultiplyAlpha;
            sheets.Definition.PremultiplyAlpha = premultiply;
            sheets.MarkChanged();
            Assert.True(AwaitUi(studio.SaveDocument(tiles)));

            var sprites = studio.OpenDocument(new AssetLocation(AssetTypes.SpriteDefinition, path, "cast.gspr"));
            var templates = Assert.IsType<SpriteEditorControl>(sprites.Document.Editor).Document;
            string template = templates.Definition.Key;
            int nudge = templates.Definition.NudgeX + 1;
            templates.Definition.NudgeX = nudge;
            templates.MarkChanged();
            Assert.True(AwaitUi(studio.SaveDocument(sprites)));

            var scene = studio.OpenDocument(new AssetLocation(AssetTypes.SceneDefinition, path, "maze.gscn"));
            var scenes = Assert.IsType<SceneEditorControl>(scene.Document.Editor).Document;
            var hero = scenes.Definition.Layers.Single().Sprites.Single(s => s.Nickname == "player");
            var position = new PointF(hero.Position.X - 1, hero.Position.Y);
            hero.Position = position;
            scenes.MarkChanged();
            Assert.True(AwaitUi(studio.SaveDocument(scene)));

            var sound = studio.OpenDocument(new AssetLocation(AssetTypes.AudioDefinition, path, "sound.gsnd"));
            var audio = Assert.IsType<AudioEditorControl>(sound.Document.Editor).Document;
            var clip = audio.Definition.Resources.Single(r => r.Key == "pacman_move");
            float volume = clip.Volume == 0.25f ? 0.5f : 0.25f;
            clip.Volume = volume;
            audio.MarkChanged();
            Assert.True(AwaitUi(studio.SaveDocument(sound)));


            var child = studio.OpenDocument(location);
            var editor = Assert.IsType<AnimationEditorControl>(child.Document.Editor);
            var document = editor.Document;
            document.SelectDefinition(document.Definitions.Single(x => x.Key == "player.default"));
            var frame = document.Definition.Frames[0];
            var changed = frame.DurationSeconds == 0.375 ? 0.25 : 0.375;
            document.Edit(frame, "Edit duration", () => frame.DurationSeconds = changed);
            Assert.True(AwaitUi(studio.SaveDocument(child)));
            Assert.False(child.Document.Dirty());

            using var stream = File.OpenRead(path);
            using var archive = AssetsFile.Load(stream, register: false);
            var serializers = Engine.Instance.Serializers;
            var savedSheets = serializers.Tilesheets.LoadAll(archive, "arcade.gts");
            Assert.Equal(premultiply, savedSheets.Single(s => s.Name == sheet).PremultiplyAlpha);
            var savedTemplates = serializers.Sprites.LoadAll(archive, "cast.gspr");
            Assert.Equal(nudge, savedTemplates.Single(t => t.Key == template).NudgeX);
            var savedScene = serializers.Scenes.Load(archive, "maze.gscn");
            Assert.Equal(position, savedScene.Layers.Single().Sprites.Single(s => s.Nickname == "player").Position);
            var savedAudio = serializers.Audio.Load(archive, "sound.gsnd");
            Assert.Equal(volume, savedAudio.Resources.Single(r => r.Key == "pacman_move").Volume);
            var saved = AnimationDefinitionSerializer.Instance.LoadDocument(archive, "motion.gani");
            Assert.Equal(changed, saved.Definitions.Single(x => x.Key == "player.default").Frames[0].DurationSeconds);
            Assert.Contains(saved.StateMachines, m => m.Key == "player.states");
        }
    });
}
