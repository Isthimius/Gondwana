using Gondwana.Assets;
using Gondwana.Cli.Commands.Assets;
using Spectre.Console.Cli;

namespace Gondwana.Tests.Cli;

/// <summary>Regression coverage for scoped references and archive entry edits.</summary>
[Collection("Global engine state")]
public sealed class AssetManagementCommandTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "GondwanaCliEdits_" + Guid.NewGuid().ToString("N"));

    /// <summary>Creates an isolated test directory.</summary>
    public AssetManagementCommandTests() => Directory.CreateDirectory(root);

    /// <inheritdoc/>
    public void Dispose() => Directory.Delete(root, recursive: true);

    private static int Run(params string[] args)
    {
        var app = new CommandApp();

        app.Configure(config =>
        {
            config.AddBranch(
                "assets",
                branch =>
                {
                    branch.AddCommand<AssetsImportCommand>("import");
                    branch.AddCommand<AssetsReplaceCommand>("replace");
                    branch.AddCommand<AssetsReferencesCommand>("references");
                });
        });

        return app.Run(args);
    }

    private string Archive(string? password = null)
    {
        var path = Path.Combine(root, "game.gaf");
        using var archive = AssetsFile.LoadOrCreate(path, password, password is not null, register: false);
        using var stream = new MemoryStream([1]);
        archive.Add(AssetTypes.Misc, "original.bin", stream);
        archive.Save();
        return path;
    }

    private string Source()
    {
        var path = Path.Combine(root, "new.bin");
        File.WriteAllBytes(path, [2, 3]);
        return path;
    }

    /// <summary>Imports only on commit; duplicate identical inputs are no-ops.</summary>
    [Fact]
    public void ImportPreviewAndCommit()
    {
        var archive = Archive();
        var source = Source();
        var original = File.ReadAllBytes(archive);
        Assert.Equal(0, Run("assets", "import", source, archive));
        Assert.Equal(original, File.ReadAllBytes(archive));
        Assert.Equal(0, Run("assets", "import", source, archive, "--commit"));
        var committed = File.ReadAllBytes(archive);
        Assert.Equal(0, Run("assets", "import", source, archive, "--commit"));
        Assert.Equal(committed, File.ReadAllBytes(archive));

        using var loaded = AssetsFile.LoadOrCreate(archive, null, false, register: false);
        using var imported = loaded.Get(AssetTypes.Misc, "new.bin");
        Assert.NotNull(imported);
        Assert.Equal(2, imported.ReadByte());
        Assert.Equal(3, imported.ReadByte());
        Assert.Equal(2, loaded.GetAllEntries().Count());
        Assert.Equal(new byte[] { 2, 3 }, File.ReadAllBytes(source));
    }

    /// <summary>Replacement requires an exact typed entry and preserves encryption.</summary>
    [Fact]
    public void ReplacePreviewAndCommitEncrypted()
    {
        var archive = Archive("secret");
        var source = Source();
        var original = File.ReadAllBytes(archive);
        string[] args = ["assets", "replace", source, archive, "--entry", "original.bin", "--type", "Misc", "--password", "secret"];
        Assert.Equal(0, Run(args));
        Assert.Equal(original, File.ReadAllBytes(archive));
        Assert.Equal(1, Run("assets", "replace", source, archive, "--entry", "original", "--type", "Misc", "--password", "secret", "--commit"));
        Assert.Equal(original, File.ReadAllBytes(archive));
        Assert.Equal(0, Run([.. args, "--commit"]));
        AssetsFile.Validate(archive, "secret");
        using var loaded = AssetsFile.LoadOrCreate(archive, "secret", true, register: false);
        using var replaced = loaded.Get(AssetTypes.Misc, "original.bin");
        Assert.NotNull(replaced);
        Assert.Equal(2, replaced.ReadByte());
        Assert.Equal(3, replaced.ReadByte());
        Assert.Single(loaded.GetAllEntries());
        Assert.True(BundleHelper.NeedsPassword(archive));
    }

    /// <summary>Reference inspection reports incomplete scopes as failures without mutation.</summary>
    [Fact]
    public void ReferencesAreReadOnly()
    {
        var archive = Archive();
        var original = File.ReadAllBytes(archive);
        Assert.Equal(0, Run("assets", "references", "--scope", archive));
        Assert.Equal(0, Run("assets", "references", "--scope", archive, "--target", archive, "--entry", "original.bin", "--type", "Misc"));
        Assert.Equal(1, Run("assets", "references", "--scope", archive, "--entry", "original.bin"));
        Assert.Equal(1, Run("assets", "references", "--scope", Path.Combine(root, "missing")));
        Assert.Equal(original, File.ReadAllBytes(archive));
    }
}
