using System.Drawing;
using System.Text;
using Gondwana.Drawing.Sprites;
using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Physics.Collisions;

namespace Gondwana.Tests;

[Collection("Global engine state")]
public sealed class SpriteGsprTests
{
    private readonly SpriteDefinitionSerializer _serializer = SpriteDefinitionSerializer.Instance;
    private readonly SpriteManager _manager = SpriteManager.Instance;

    [Fact]
    public void MultipleTemplatesRoundTripWithoutCreatingScenesOrSprites()
    {
        var first = new SpriteDefinition
        {
            Key = "goblin",
            Visible = true,
            RenderSize = new Size(32, 48),
            ZOrder = 5,
            Rotation = 370,
            HorizAlign = HorizontalAlignment.Right,
            VertAlign = VerticalAlignment.Middle,
            NudgeX = 2,
            NudgeY = -1,
            EnableFog = true,
            CollisionProfileName = "destination-only",
            AdjustCollisionArea = new CollisionAdjust(1, 2, 3, 4),
            AdjustCollisionAreaByFrame = true,
            CollisionType = TileCollisionType.Trigger,
            CollisionTypeByFrame = true,
            CollisionsEnabled = false
        };
        var document = new SpriteDefinitionDocument { Definitions = [first, new() { Key = "orc" }] };
        var canonical = _serializer.ToDocumentJson(document);
        var sprites = _manager.AllSprites.ToArray();
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(canonical));
        var loaded = _serializer.LoadAllTemplates(stream);

        try
        {
            Assert.True(stream.CanRead);
            Assert.Same(loaded[0], _manager.GetTemplate("GOBLIN"));
            Assert.False(loaded[1].Visible);
            Assert.True(loaded[1].RenderSize.IsEmpty);
            Assert.Null(loaded[1].CollisionType);
            Assert.Null(loaded[1].CollisionsEnabled);
            Assert.Equal(sprites, _manager.AllSprites);
            Assert.Equal(canonical, _serializer.ToDocumentJson(_serializer.FromTemplates(loaded, false)));
            stream.Position = 0;
            Assert.Equal("orc", _serializer.Load(stream, "ORC").Key);
        }
        finally
        {
            foreach (var template in loaded)
                _manager.RemoveTemplate(template);
        }
    }

    [Fact]
    public void RegistrationRollbackPreservesExistingTemplate()
    {
        var retained = _manager.CreateTemplate("retained-template");

        try
        {
            var members = new SpriteDefinitionDocument
            {
                Definitions = [new() { Key = "incoming" }, new() { Key = retained.Key.ToUpperInvariant() }]
            };
            Assert.Throws<InvalidOperationException>(() => _serializer.ToAllTemplates(members));
            Assert.Null(_manager.GetTemplate("incoming"));
            Assert.Same(retained, _manager.GetTemplate(retained.Key));
            members.Definitions[1].Key = "INCOMING";
            Assert.Throws<InvalidDataException>(() => _serializer.ToAllTemplates(members));
            Assert.Null(_manager.GetTemplate("incoming"));
        }
        finally
        {
            _manager.RemoveTemplate(retained);
        }
    }

    [Theory]
    [InlineData("""{"Key":"old","Sprites":[]}""")]
    [InlineData("""{"Definitions":[{"Key":"old","sceneSources":[]}]}""")]
    [InlineData("""{"Key":"old","Position":"1, 2"}""")]
    [InlineData("""{"Definitions":[{"Key":"duplicate"},{"Key":"DUPLICATE"}]}""")]
    [InlineData("""{"Frame":null}""")]
    public void RejectsInvalidTemplateDocuments(string json) =>
        Assert.Throws<InvalidDataException>(() => _serializer.FromDocumentJson(json));
}
