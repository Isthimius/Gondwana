using Gondwana.Cli.Commands.Import;
using SkiaSharp;
using Spectre.Console.Cli;

namespace Gondwana.Tests.Cli;

/// <summary>Exercises the CLI boundary over the shared external format providers.</summary>
[Collection("Global engine state")]
public sealed class ExternalImportCommandTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "GondwanaCliImport_" + Guid.NewGuid().ToString("N"));

    /// <summary>Creates an isolated source directory.</summary>
    public ExternalImportCommandTests() => Directory.CreateDirectory(root);

    /// <inheritdoc/>
    public void Dispose() => Directory.Delete(root, recursive: true);

    private static int Run(params string[] args)
    {
        var app = new CommandApp();

        app.Configure(config =>
        {
            config.AddBranch(
                "import",
                branch =>
                {
                    branch.AddCommand<ImportFormatsCommand>("formats");
                    branch.AddCommand<ImportAnalyzeCommand>("analyze");
                    branch.AddCommand<ImportConvertCommand>("convert");
                });
        });

        return app.Run(args);
    }

    /// <summary>Lists the supported providers successfully.</summary>
    [Fact]
    public void FormatsSucceeds()
    {
        Assert.Equal(0, Run("import", "formats"));
    }

    /// <summary>Analysis is read-only and conversion respects overwrite protection.</summary>
    [Fact]
    public void AnalyzeAndConvertTileset()
    {
        using var bitmap = new SKBitmap(7, 4);
        bitmap.Erase(SKColors.Red);
        using var data = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(Path.Combine(root, "atlas.png"), data.ToArray());
        var source = Path.Combine(root, "terrain.tsx");
        var output = Path.Combine(root, "out");

        File.WriteAllText(
            source,
            """
            <tileset name="terrain" tilewidth="2" tileheight="2" tilecount="2" columns="2" margin="1" spacing="1">
              <image source="atlas.png" width="7" height="4"/>
              <tile id="0"><animation><frame tileid="1" duration="100"/><frame tileid="0" duration="250"/></animation></tile>
            </tileset>
            """);

        Assert.Equal(0, Run("import", "analyze", source, "-o", output));
        Assert.False(Directory.Exists(output));
        Assert.Equal(0, Run("import", "convert", source, "-o", output, "--format", "tiled.tsx"));
        var gts = Path.Combine(output, "terrain.gts");
        var gani = Path.Combine(output, "terrain-animations.gani");
        Assert.True(File.Exists(gts));
        Assert.True(File.Exists(gani));
        var original = File.ReadAllBytes(gts);
        Assert.Equal(1, Run("import", "analyze", source, "-o", output));
        Assert.Equal(1, Run("import", "convert", source, "-o", output));
        Assert.Equal(original, File.ReadAllBytes(gts));
        Assert.Equal(0, Run("import", "analyze", source, "-o", output, "--overwrite"));
        Assert.Equal(0, Run("import", "convert", source, "-o", output, "--overwrite"));
    }

    /// <summary>Rejects unknown providers, mismatched extensions, and malformed source files.</summary>
    [Fact]
    public void InvalidInputsDoNotWrite()
    {
        var source = Path.Combine(root, "broken.tsx");
        var output = Path.Combine(root, "out");
        File.WriteAllText(source, "invalid xml");
        Assert.Equal(1, Run("import", "analyze", source));
        Assert.Equal(1, Run("import", "analyze", source, "-o", output, "--format", "unknown"));
        Assert.Equal(1, Run("import", "convert", source, "-o", output, "--format", "tiled.tmx"));
        Assert.Equal(1, Run("import", "convert", source, "-o", output));
        Assert.Equal(1, Run("import", "convert", Path.Combine(root, "unsupported.txt"), "-o", output));
        Assert.False(Directory.Exists(output));
    }
}
