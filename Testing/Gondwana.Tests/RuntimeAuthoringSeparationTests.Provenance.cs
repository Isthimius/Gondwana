using System.Text;
using Gondwana.Assets;
using Gondwana.Audio.GSND;
using Gondwana.Drawing.Animation;
using Gondwana.Drawing.Sprites;
using Gondwana.Drawing.Tilesheets;
using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Scenes;
using Gondwana.Serialization;
using Newtonsoft.Json.Linq;
using SkiaSharp;

namespace Gondwana.Tests;

public sealed partial class RuntimeAuthoringSeparationTests
{
    [Theory]
    [InlineData("gani")]
    [InlineData("gscn")]
    [InlineData("gspr")]
    public void RuntimeEquivalenceAndSourceFidelityAnswerDifferentQuestions(string format)
    {
        var api = GetFormat(format);
        var member = Member(format);
        AddSources(member, format, "stale");
        var original = api.Parse(member.ToString());
        var provenance = DefinitionProvenance.Capture(Path.Combine(Path.GetTempPath(), "source." + format), null, null, () => original)!;
        member["TilesheetSources"]![0]!["GtsPath"] = "elsewhere.gts";
        var changed = api.Parse(member.ToString());
        Assert.True(provenance.MatchesRuntime(changed));
        Assert.False(provenance.MatchesSource(changed));
        Assert.True(provenance.MatchesSource(original));
        member[format == "gscn" ? "ID" : "Key"] = "changed-runtime-identity";
        Assert.False(provenance.MatchesRuntime(api.Parse(member.ToString())));
    }

    [Fact]
    public void RuntimeEquivalenceRetainsRequiredPhysicalMediaResolution()
    {
        string first = Path.Combine(Path.GetTempPath(), "first", "sheet.gts");
        string second = Path.Combine(Path.GetTempPath(), "second", "sheet.gts");
        var definition = new TilesheetDefinition
        {
            Name = "sheet",
            Image = new() { FilePath = "image.png" },
            Source = TilesheetDefinitionSource.LooseDefinitionFile(first)
        };

        var provenance = DefinitionProvenance.Capture(first, null, null, () => definition)!;
        definition.Source = TilesheetDefinitionSource.LooseDefinitionFile(second);
        Assert.False(provenance.MatchesRuntime(definition));
        definition.Image.FilePath = Path.Combine(Path.GetDirectoryName(first)!, "image.png");
        Assert.True(provenance.MatchesRuntime(definition));
        Assert.False(provenance.MatchesSource(definition));
        var audio = new AudioDefinition
        {
            Resources = [new() { Key = "sound", FilePath = "sound.wav" }],
            Source = AudioDefinitionSource.LooseDefinitionFile(first)
        };

        provenance = DefinitionProvenance.Capture(first, null, null, () => audio)!;
        audio.Source = AudioDefinitionSource.LooseDefinitionFile(second);
        Assert.False(provenance.MatchesRuntime(audio));
    }

    [Fact]
    public void RuntimeEquivalenceResolvesImplicitPackedImagesAgainstTheirActualArchive()
    {
        string first = Path.Combine(Path.GetTempPath(), "first.gaf");
        string second = Path.Combine(Path.GetTempPath(), "second.gaf");
        var definition = new TilesheetDefinition
        {
            Name = "sheet",
            Image = new() { AssetEntryName = "image.png" },
            Source = TilesheetDefinitionSource.PackedDefinitionFile(first, "sheets")
        };

        definition.LoadStamp = new(definition, assetsFilePath: first, entryName: "sheets");
        var provenance = DefinitionProvenance.Capture(null, first, "sheets", () => definition)!;
        definition.Source = TilesheetDefinitionSource.PackedDefinitionFile(second, "sheets");
        Assert.True(provenance.MatchesRuntime(definition));
        Assert.False(provenance.MatchesSource(definition));
        definition.LoadStamp = new(definition, assetsFilePath: second, entryName: "sheets");
        Assert.False(provenance.MatchesRuntime(definition));
        definition.Image.AssetsFilePath = first;
        Assert.True(provenance.MatchesRuntime(definition));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PackedTilesheetsRetainRequiredMediaAndMemberIdentityWithOptionalProvenance(bool trackProvenance)
    {
        string directory = Path.Combine(Path.GetTempPath(), "PackedMedia-" + Guid.NewGuid());
        Directory.CreateDirectory(directory);

        try
        {
            using var archive = AssetsFile.LoadOrCreate(Path.Combine(directory, "content.gaf"));

            using (var bitmap = new SKBitmap(16, 16))
            using (var data = bitmap.Encode(SKEncodedImageFormat.Png, 100))
            using (var image = new MemoryStream(data.ToArray()))
                archive.Add(AssetTypes.Image, "image.png", image);

            var document = new TilesheetDefinitionDocument
            {
                Definitions = new[] { "first", "second" }.Select(name => new TilesheetDefinition
                {
                    Name = name,
                    Image = new() { AssetEntryName = "image.png" },
                    Regions = [new() { Name = "default", Area = new(0, 0, 16, 16), TileSize = new(16, 16) }]
                }).ToList()
            };

            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(TilesheetDefinitionSerializer.Instance.ToDocumentJson(document)));
            archive.Add(AssetTypes.TilesheetDefinition, "sheets", stream);
            var sheets = TilesheetRegistry.Instance.LoadAllFromDefinitionAsset(archive, "sheets", trackProvenance);

            try
            {
                Assert.Equal(new[] { "first", "second" }, sheets.Select(sheet => sheet.Name));

                foreach (var sheet in sheets)
                {
                    var captured = TilesheetDefinitionSerializer.Instance.FromTilesheet(sheet);
                    Assert.Equal("image.png", captured.Image.AssetEntryName);
                    Assert.Equal(archive.SourcePath, Path.GetFullPath(captured.Image.AssetsFilePath!));
                    Assert.Equal(trackProvenance, sheet.DefinitionProvenance is not null);

                    if (trackProvenance)
                    {
                        Assert.Equal(sheet.Name, sheet.DefinitionProvenance!.DefinitionIdentity);
                        Assert.Equal(archive.SourcePath, sheet.DefinitionProvenance.AssetsFilePath);
                    }
                }
            }
            finally
            {
                foreach (var sheet in sheets)
                    sheet.Dispose();
            }
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void DisabledLoadStampRetainsResolutionContextWithoutCapturingOrComparingDefinitions()
    {
        string path = Path.Combine(Path.GetTempPath(), "content", "resource.gts");
        var definition = new ThrowsIfSerialized();
        var stamp = new DefinitionLoadStamp(definition, filePath: path, captureBaseline: false);
        Assert.Equal(Path.GetDirectoryName(path), stamp.ReferenceBaseDirectory);
        Assert.Null(stamp.Materialized(definition, () => throw new InvalidOperationException("Capture must not run.")));
        var anonymous = new DefinitionLoadStamp(definition);
        Assert.Null(anonymous.Materialized(definition, () => throw new InvalidOperationException("Anonymous capture must not run.")));
    }

    private sealed class ThrowsIfSerialized
    {
        public string Value => throw new InvalidOperationException("Provenance must not serialize this object.");
    }

    [Theory]
    [InlineData("gani")]
    [InlineData("gscn")]
    [InlineData("gspr")]
    public void RuntimeLoaderProvenanceOptOutPreservesMembersAndPhysicalIdentityDefaults(string format)
    {
        using var dependencies = new RuntimeDependencies();
        string directory = Path.Combine(Path.GetTempPath(), "ProvenanceOptOut-" + Guid.NewGuid());
        Directory.CreateDirectory(directory);

        try
        {
            var json = new JObject { ["Definitions"] = new JArray(dependencies.Member(format), dependencies.Member(format, "second")) }.ToString();
            string path = Path.Combine(directory, "document." + format);
            File.WriteAllText(path, json);
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));
            using var archive = AssetsFile.LoadOrCreate(Path.Combine(directory, "content.gaf"));
            archive.Add(format switch
            {
                "gani" => AssetTypes.AnimationDefinition,
                "gscn" => AssetTypes.SceneDefinition,
                _ => AssetTypes.SpriteDefinition
            }, "document", stream);

            foreach (string route in new[] { "loose", "packed", "stream" })
            {
                foreach (bool track in new[] { false, true })
                {
                    stream.Position = 0;
                    var runtime = LoadRuntime(format, route, path, stream, archive, all: true, track);

                    try
                    {
                        Assert.Equal(2, runtime.Length);

                        foreach (var instance in runtime)
                        {
                            var provenance = instance switch
                            {
                                Cycle cycle => cycle.DefinitionProvenance,
                                Scene scene => scene.DefinitionProvenance,
                                SpriteTemplate sprite => sprite.DefinitionProvenance,
                                _ => throw new InvalidOperationException()
                            };

                            if (!track || route == "stream")
                                Assert.Null(provenance);
                            else
                            {
                                Assert.NotNull(provenance);
                                Assert.Contains(provenance.DefinitionIdentity, new[] { "active", "second" });
                                Assert.Equal(route == "packed" ? archive.SourcePath : path, provenance.AssetsFilePath ?? provenance.FilePath);
                            }
                        }
                    }
                    finally
                    {
                        DisposeRuntime(runtime);
                    }
                }
            }
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void TilesheetProvenanceOptOutStillResolvesRelativeImagesAgainstActualLoadLocation()
    {
        string directory = Path.Combine(Path.GetTempPath(), "MediaProvenance-" + Guid.NewGuid());
        Directory.CreateDirectory(directory);

        try
        {
            string image = Path.Combine(directory, "image.png");
            using (var bitmap = new SKBitmap(16, 16))
            using (var data = bitmap.Encode(SKEncodedImageFormat.Png, 100))
            using (var output = File.Create(image))
                data.SaveTo(output);

            string path = Path.Combine(directory, "sheet.gts");
            TilesheetDefinitionSerializer.Instance.Save(path, new TilesheetDefinition
            {
                Name = "media-opt-out",
                Image = new() { FilePath = "image.png" },
                Regions = [new() { Name = "default", Area = new(0, 0, 16, 16), TileSize = new(16, 16) }]
            });

            using var sheet = TilesheetRegistry.Instance.LoadFromDefinitionFile(path, trackProvenance: false);
            Assert.Null(sheet.DefinitionProvenance);
            Assert.Equal(image, Path.GetFullPath(TilesheetDefinitionSerializer.Instance.FromTilesheet(sheet).Image.FilePath!));
            File.Delete(image);
            Assert.ThrowsAny<Exception>(() => TilesheetRegistry.Instance.LoadFromDefinitionFile(path, trackProvenance: false));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
