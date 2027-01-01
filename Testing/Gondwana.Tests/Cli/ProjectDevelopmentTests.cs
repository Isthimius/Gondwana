using System.Text;
using System.Xml.Linq;
using Gondwana.Cli.Commands;
using Gondwana.Cli.Commands.New;
using Spectre.Console.Cli;

namespace Gondwana.Tests.Cli;

/// <summary>
/// Contains regression tests for project development.
/// </summary>
[Collection("Global engine state")]
public sealed class ProjectDevelopmentTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "GondwanaCli_" + Guid.NewGuid().ToString("N"));

    /// <summary>
    /// Initializes a new instance of the <c>ProjectDevelopmentTests</c> class.
    /// </summary>
    public ProjectDevelopmentTests() => Directory.CreateDirectory(root);

    /// <inheritdoc/>
    public void Dispose() => Directory.Delete(root, recursive: true);

    private string Project(
        string items = "<PackageReference Include=\"Gondwana\" Version=\"2.5.2\" />",
        string properties = "")
    {
        var path = Path.Combine(root, "Game.csproj");

        File.WriteAllText(
            path,
            $"<Project Sdk=\"Microsoft.NET.Sdk\">\r\n  <!-- keep this -->\r\n  <PropertyGroup><TargetFramework>net8.0</TargetFramework>{properties}</PropertyGroup>\r\n  <ItemGroup>\r\n    {items}\r\n  </ItemGroup>\r\n</Project>\r\n",
            new UTF8Encoding(true));

        return path;
    }

    private static int Run(params string[] args)
    {
        var app = new CommandApp();

        app.Configure(c =>
        {
            c.AddCommand<UpgradeCommand>("upgrade");
            c.AddCommand<AddCommand>("add");
            c.AddCommand<CheckCommand>("check");
        });

        return app.Run(args);
    }

    [Theory]
    [InlineData("Game", "bogus", false)]
    [InlineData("Game", "gpu", true)]
    [InlineData("../Game", null, false)]
    [InlineData("sub\\Game", null, false)]
    public void NewDesktopPairRejectsInvalidOptionsBeforeGeneration(string name, string? backbuffer, bool skipWorkload)
    {
        var settings = new NewMultiPlatformCommand.Settings
        {
            Name = name,
            Output = Path.Combine(root, "game"),
            Backbuffer = backbuffer,
            SkipWorkload = skipWorkload
        };

        Assert.Throws<InvalidOperationException>(() =>
            NewMultiPlatformCommand.Create(settings, ["WinForms", "Avalonia"], CancellationToken.None));
        Assert.Empty(Directory.EnumerateFileSystemEntries(root));
    }

    [Fact]
    public void NewMultipleHostsCleansStagingWhenCancelled()
    {
        var settings = new NewMultiPlatformCommand.Settings { Name = "Game", Output = root };

        Assert.Throws<OperationCanceledException>(() =>
            NewMultiPlatformCommand.Create(settings, GameSolution.Platforms, new CancellationToken(canceled: true)));
        Assert.Empty(Directory.EnumerateFileSystemEntries(root));
    }

    [Fact]
    public void NewMultipleHostsPreservesExistingFilesAndChecksConflictsBeforeMoving()
    {
        var staging = Directory.CreateDirectory(Path.Combine(root, "staging")).FullName;
        Directory.CreateDirectory(Path.Combine(staging, "Shared"));
        File.WriteAllText(Path.Combine(staging, "Game.sln"), "solution");
        File.WriteAllText(Path.Combine(staging, "icon.png"), "starter");
        var icon = Path.Combine(root, "icon.png");
        File.WriteAllText(icon, "existing");

        Assert.Throws<IOException>(() => NewMultiPlatformCommand.InstallIntoExistingDirectory(staging, root));
        Assert.Equal("existing", File.ReadAllText(icon));
        Assert.False(Directory.Exists(Path.Combine(root, "Shared")));
        Assert.False(File.Exists(Path.Combine(root, "Game.sln")));

        File.Move(icon, Path.Combine(root, "custom.png"));
        NewMultiPlatformCommand.InstallIntoExistingDirectory(staging, root);
        Assert.Equal("existing", File.ReadAllText(Path.Combine(root, "custom.png")));
        Assert.Equal("starter", File.ReadAllText(icon));
        Assert.True(Directory.Exists(Path.Combine(root, "Shared")));
        Assert.Equal("solution", File.ReadAllText(Path.Combine(root, "Game.sln")));
    }

    /// <summary>
    /// Verifies that Doctor enforces the SDK baseline of Gondwana 2.7.
    /// </summary>
    [Theory]
    [InlineData("8.0.428", false)]
    [InlineData("9.0.308", false)]
    [InlineData("10.0.99", false)]
    [InlineData("10.0.100", true)]
    [InlineData("10.0.401", true)]
    [InlineData("11.0.100", true)]
    [InlineData("10.0.401-preview.1", false)]
    [InlineData("not a version", false)]
    [InlineData(null, false)]
    public void DoctorRequiresStableNet10OrNewerSdk(string? version, bool isSupported)
    {
        var result = DoctorCommand.EvaluateDotNetSdkVersion(version, exitCode: 0);
        Assert.Equal(isSupported ? CheckStatus.Ok : CheckStatus.Fail, result.Status);

        if (!isSupported)
            Assert.Contains(".NET 10", result.Detail);
    }

    /// <summary>
    /// Verifies SDK selection failures do not appear as successful Doctor checks.
    /// </summary>
    [Fact]
    public void DoctorReportsSdkSelectionFailure()
    {
        var result = DoctorCommand.EvaluateDotNetSdkVersion(string.Empty, exitCode: 1);
        Assert.Equal(CheckStatus.Fail, result.Status);
        Assert.Contains("global.json", result.Detail);
    }

    /// <summary>
    /// Verifies doctor explains app local video runtime without claiming system probe validates it.
    /// </summary>
    /// <param name="package">The package value for this test case.</param>
    [Theory]
    [InlineData("Gondwana.Video")]
    [InlineData("Gondwana.Video.Widgets")]
    public void DoctorExplainsAppLocalVideoRuntimeWithoutClaimingSystemProbeValidatesIt(string package)
    {
        Project(
            $"<PackageReference Include=\"{package}\" Version=\"2.6.0\" /><PackageReference Include=\"VideoLAN.LibVLC.Windows\" Version=\"3.0.23.1\" />");

        string previous = Directory.GetCurrentDirectory();

        try
        {
            Directory.SetCurrentDirectory(root);
            var result = DoctorCommand.CheckLibVlc();
            Assert.Equal(CheckStatus.Warning, result.Status);
            Assert.Contains("app-local", result.Detail);
            Assert.Contains("VideoLAN.LibVLC.Windows", result.Detail);
            Assert.Contains("cannot validate", result.Detail);
        }
        finally
        {
            Directory.SetCurrentDirectory(previous);
        }
    }

    /// <summary>
    /// Verifies video widgets feature is desktop only.
    /// </summary>
    /// <param name="host">The host value for this test case.</param>
    /// <param name="supported">The supported value for this test case.</param>
    [Theory]
    [InlineData("WinForms", true)]
    [InlineData("Avalonia", true)]
    [InlineData("Blazor", false)]
    public void VideoWidgetsFeatureIsDesktopOnly(string host, bool supported)
    {
        var path = Project($"<PackageReference Include=\"Gondwana.{host}\" Version=\"2.6.0\" />");
        var before = File.ReadAllBytes(path);

        Assert.Equal(
            supported ? 0 : 1,
            Run(
                "add",
                "video-widgets",
                "-p",
                path));

        if (supported)
            Assert.Contains(new ProjectPackages(path).Packages, p => p.Name == "Gondwana.Video.Widgets");
        else
            Assert.Equal(before, File.ReadAllBytes(path));
    }

    /// <summary>
    /// Verifies resolution accepts file or directory rejects missing and ambiguous.
    /// </summary>
    [Fact]
    public void Resolution_AcceptsFileOrDirectory_RejectsMissingAndAmbiguous()
    {
        var path = Project();
        Assert.True(ProjectHelper.TryResolveProject(root, out var resolved, out _));
        Assert.Equal(path, resolved);
        Assert.True(ProjectHelper.TryResolveProject(path, out _, out _));
        File.WriteAllText(Path.Combine(root, "Other.csproj"), "<Project />");
        Assert.False(ProjectHelper.TryResolveProject(root, out _, out var error));
        Assert.Contains("Multiple", error);
        Assert.False(ProjectHelper.TryResolveProject(Path.Combine(root, "missing"), out _, out _));
    }

    private GameSolution CreateGame(params string[] hosts)
    {
        var game = new GameSolution(root, "My.Game");
        File.WriteAllText(game.SolutionPath, "Existing solution");

        foreach (var role in hosts.Prepend("Shared"))
        {
            Directory.CreateDirectory(Path.Combine(root, role));
            var adapter = role == "Shared" ? "" : $"<PackageReference Include=\"Gondwana.{role}\" Version=\"[2.7.0]\" />";
            File.WriteAllText(game.ProjectPath(role), $"""
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup>
                  <ItemGroup>
                    <PackageReference Include="Gondwana" Version="[2.7.0]" />
                    {adapter}
                  </ItemGroup>
                </Project>
                """);
        }

        return game;
    }

    private const string PackImport = """<Import Project="../Shared/AssetPacks.targets" Condition="Exists('../Shared/AssetPacks.targets')" />""";

    private GameSolution CreatePackGame(params string[] hosts)
    {
        var game = CreateGame(hosts);

        foreach (var path in game.Hosts)
        {
            var document = XDocument.Load(path);
            document.Root!.Element("ItemGroup")!.Add(
                new XElement("ProjectReference", new XAttribute("Include", @"..\Shared\My.Game.Shared.csproj")));
            document.Root.Add(XElement.Parse(PackImport));
            document.Save(path);
        }

        using var source = typeof(ProjectPackages).Assembly.GetManifestResourceStream("Gondwana.Cli.AssetPacks.targets");
        using var reader = new StreamReader(source!);
        File.WriteAllText(PackTargetsPath, reader.ReadToEnd().ReplaceLineEndings("\r\n"), new UTF8Encoding(true));
        return game;
    }

    private string PackTargetsPath => Path.Combine(root, "Shared", "AssetPacks.targets");

    [Fact]
    public void GameRoot_UpgradeStillTrustsTheOriginalStagingOnlyTemplate()
    {
        var game = CreatePackGame("Avalonia");
        var template = File.ReadAllText(PackTargetsPath);
        int start = template.IndexOf("    <Target Name=\"ValidateGondwanaPacks\"", StringComparison.Ordinal);
        int end = template.IndexOf("    <Target Name=\"StageAssetPacks\"", StringComparison.Ordinal);
        var original = template.Remove(start, end - start);
        File.WriteAllText(PackTargetsPath, original, new UTF8Encoding(true));

        Assert.Equal(0, Run("upgrade", "-p", root, "--version", "2.8.0"));
        Assert.Equal(original, File.ReadAllText(PackTargetsPath));
        File.AppendAllText(PackTargetsPath, "<!-- user edit -->");
        Assert.False(TemplatePackImport.HasTrustedTargets(game.ProjectPath("Avalonia")));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void GameRoot_AddHostAndUpgradeAllowOnlyTheGuardedTemplateImport(bool sharedSupportsPacks)
    {
        var game = CreatePackGame("Blazor", "Avalonia", "WinForms");

        if (!sharedSupportsPacks)
            File.Delete(PackTargetsPath);

        var original = sharedSupportsPacks ? File.ReadAllBytes(PackTargetsPath) : null;
        Assert.Equal("2.7.0", AddGameHost.GetGameVersion(game));
        AddGameHost.ConfigurePackages(new ProjectPackages(game.ProjectPath("Avalonia")), "2.7.1");
        Assert.Equal(0, Run("upgrade", "-p", root, "--version", "2.8.0"));
        Assert.All(game.Projects, path => Assert.Equal("[2.8.0]", new ProjectPackages(path).AlignedVersion()));
        Assert.All(game.Hosts, path => Assert.True(XNode.DeepEquals(
            XElement.Parse(PackImport), XDocument.Load(path).Root!.Element("Import"))));
        Assert.Equal(sharedSupportsPacks, File.Exists(PackTargetsPath));

        if (sharedSupportsPacks)
            Assert.Equal(original, File.ReadAllBytes(PackTargetsPath));
    }

    [Theory]
    [InlineData("modified")]
    [InlineData("extra")]
    [InlineData("condition")]
    [InlineData("sdk")]
    [InlineData("group")]
    [InlineData("props")]
    [InlineData("duplicate")]
    public void GameRoot_CustomTargetsAndUntrustedImportsStillRequireReview(string change)
    {
        var game = CreatePackGame("Blazor");
        var path = game.ProjectPath("Blazor");
        var document = XDocument.Load(path);
        var import = document.Root!.Element("Import")!;

        switch (change)
        {
            case "modified":
                File.WriteAllText(PackTargetsPath, """
                    <Project><ItemGroup><PackageReference Include="Gondwana.Widgets" Version="1.0.0" /></ItemGroup></Project>
                    """);
                break;
            case "extra":
                document.Root.Add(new XElement("Import", new XAttribute("Project", "custom.targets")));
                break;
            case "condition":
                import.SetAttributeValue("Condition", "true");
                break;
            case "sdk":
                import.SetAttributeValue("Sdk", "Other.Sdk");
                break;
            case "group":
                import.ReplaceWith(new XElement("ImportGroup", import));
                break;
            case "props":
                import.Remove();
                File.WriteAllText(Path.Combine(root, "Directory.Build.props"), $"<Project>{PackImport}</Project>");
                break;
            case "duplicate":
                document.Root.Add(new XElement(import));
                break;
        }

        document.Save(path);
        var original = game.Projects.Append(PackTargetsPath).ToDictionary(file => file, File.ReadAllBytes);
        var error = Assert.Throws<InvalidOperationException>(() => AddGameHost.GetGameVersion(game));
        Assert.Contains("Explicit MSBuild imports", error.Message);
        Assert.Equal(1, Run("upgrade", "-p", root, "--version", "2.8.0"));
        Assert.All(original, entry => Assert.Equal(entry.Value, File.ReadAllBytes(entry.Key)));
    }

    [Fact]
    public void GameRoot_RejectsChangedPackTargetsBeforeSavingOrMovingAHost()
    {
        var game = CreatePackGame("Blazor");
        var host = new ProjectPackages(game.ProjectPath("Blazor"));
        var original = File.ReadAllBytes(host.Path);
        host.Upgrade("2.9.0");
        File.AppendAllText(PackTargetsPath, "<!-- changed -->");
        Assert.Throws<InvalidOperationException>(host.Save);
        Assert.Throws<InvalidOperationException>(() => host.CheckPackTargets(game.ProjectPath("Avalonia")));
        Assert.Equal(original, File.ReadAllBytes(host.Path));
    }

    /// <summary>Bracket syntax affects pinning, not the numeric version used by a new host.</summary>
    [Fact]
    public void GameRoot_AddHostAcceptsEquivalentVersionSpecifications()
    {
        var game = CreateGame("WinForms");
        var shared = game.SharedProject;
        File.WriteAllText(shared, File.ReadAllText(shared).Replace("[2.7.0]", "2.7.0"));

        Assert.Equal("2.7.0", AddGameHost.GetGameVersion(game));
        File.WriteAllText(shared, File.ReadAllText(shared).Replace("2.7.0", "2.8.0"));
        Assert.Throws<InvalidOperationException>(() => AddGameHost.GetGameVersion(game));
    }

    /// <summary>Adding a platform never changes a parent repository's central package catalog.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void GameRoot_AddHostHonorsCentralOverridePolicy(bool allow)
    {
        var props = Path.Combine(root, "Directory.Packages.props");
        File.WriteAllText(props, $"""
            <Project>
              <PropertyGroup>
                <ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally>
                <CentralPackageVersionOverrideEnabled>{allow}</CentralPackageVersionOverrideEnabled>
              </PropertyGroup>
              <ItemGroup><PackageVersion Include="Gondwana" Version="2.6.0" /></ItemGroup>
            </Project>
            """);
        var central = File.ReadAllBytes(props);
        var path = Project("""
            <PackageReference Include="Gondwana" Version="[2.7.0]" />
            <PackageReference Include="Avalonia.Desktop" Version="11.3.14" />
            """);
        var host = new ProjectPackages(path);

        if (allow)
        {
            AddGameHost.ConfigurePackages(host, "2.7.1");
            var references = XDocument.Load(path).Descendants("PackageReference").ToArray();
            Assert.All(references, reference => Assert.Null(reference.Attribute("Version")));
            Assert.Equal("[2.7.1]", references[0].Attribute("VersionOverride")?.Value);
            Assert.Equal("11.3.14", references[1].Attribute("VersionOverride")?.Value);
        }
        else
        {
            var original = File.ReadAllBytes(path);
            Assert.Throws<InvalidOperationException>(() => AddGameHost.ConfigurePackages(host, "2.7.1"));
            Assert.Equal(original, File.ReadAllBytes(path));
        }

        Assert.Equal(central, File.ReadAllBytes(props));
    }

    /// <summary>Root discovery ignores the shared library and excludes unrelated subprojects.</summary>
    [Fact]
    public void GameRoot_ResolvesHostsByCommandAndRequiresAnExplicitDesktopChoice()
    {
        var game = CreateGame("Avalonia", "Blazor");
        Directory.CreateDirectory(Path.Combine(root, "Tests"));
        File.WriteAllText(Path.Combine(root, "Tests", "My.Game.Tests.csproj"), "<Project />");

        Assert.True(ProjectHelper.TryResolveProject(root, out var desktop, out _, ProjectTarget.Desktop));
        Assert.Equal(game.ProjectPath("Avalonia"), desktop);
        Assert.True(ProjectHelper.TryResolveProject(root, out var browser, out _, ProjectTarget.Browser));
        Assert.Equal(game.ProjectPath("Blazor"), browser);
        Assert.False(ProjectHelper.TryResolveProject(root, out _, out _));
        Assert.Equal(3, ProjectCommand.LoadAll(root).Length);

        Directory.CreateDirectory(Path.Combine(root, "WinForms"));
        File.Copy(desktop, game.ProjectPath("WinForms"));
        Assert.False(ProjectHelper.TryResolveProject(root, out _, out var error, ProjectTarget.Desktop));
        Assert.Contains("--project", error);
        Assert.True(ProjectHelper.TryResolveProject(Path.Combine(root, "WinForms"), out var explicitHost, out _));
        Assert.Equal(game.ProjectPath("WinForms"), explicitHost);

        File.Delete(browser);
        Assert.False(ProjectHelper.TryResolveProject(root, out _, out error, ProjectTarget.Browser));
        Assert.Contains("add blazor", error);
    }

    /// <summary>Adding a platform refuses existing output and incompatible options before scaffolding.</summary>
    [Theory]
    [InlineData("winforms")]
    [InlineData("avalonia", "--backbuffer", "unknown")]
    [InlineData("avalonia", "--skip-workload")]
    [InlineData("blazor", "--backbuffer", "gpu")]
    public void GameRoot_AddHostRejectsCollisionsAndInvalidOptions(params string[] arguments)
    {
        var game = CreateGame("WinForms");
        var before = File.ReadAllBytes(game.ProjectPath("WinForms"));
        Assert.Equal(1, Run(["add", .. arguments, "-p", root]));
        Assert.Equal(before, File.ReadAllBytes(game.ProjectPath("WinForms")));
        Assert.Equal("Existing solution", File.ReadAllText(game.SolutionPath));
        Assert.Equal(2, Directory.GetDirectories(root).Length);
    }

    /// <summary>Solution operations validate and update all package pins together, preserving explicit project scope.</summary>
    [Fact]
    public void GameRoot_CheckAndUpgradeCoverSharedAndEveryHost()
    {
        var game = CreateGame("WinForms", "Avalonia");
        Assert.Equal(0, Run("upgrade", "-p", game.SharedProject, "--version", "2.8.0"));
        Assert.Equal(1, Run("check", "-p", root));
        Assert.Equal(0, Run("upgrade", "-p", root, "--version", "2.8.0", "--dry-run"));
        Assert.All(game.Hosts, path => Assert.Equal("[2.7.0]", new ProjectPackages(path).AlignedVersion()));

        Assert.Equal(0, Run("upgrade", "-p", root, "--version", "2.8.0"));
        Assert.All(game.Projects, path => Assert.Equal("[2.8.0]", new ProjectPackages(path).AlignedVersion()));
        Assert.Equal(0, Run("check", "-p", root));

        File.WriteAllText(game.ProjectPath("Avalonia"), "<Project />");
        Assert.Equal(1, Run("upgrade", "-p", root, "--version", "2.9.0"));
        Assert.Equal("[2.8.0]", new ProjectPackages(game.SharedProject).AlignedVersion());
    }

    /// <summary>Solution checks compare only versions that are known without evaluating MSBuild conditions.</summary>
    [Fact]
    public void GameRoot_CheckIgnoresInactiveConditionalVersions()
    {
        var game = CreateGame("Avalonia");
        File.WriteAllText(game.SharedProject, """
            <Project>
              <ItemGroup>
                <PackageReference Include="Gondwana" Version="[2.7.0]" />
                <PackageReference Include="Gondwana.Widgets" Version="[2.5.0]" Condition="false" />
              </ItemGroup>
              <ItemGroup Condition="false">
                <PackageReference Include="Gondwana.Video" Version="[2.6.0]" />
              </ItemGroup>
            </Project>
            """);

        Assert.Equal(0, Run("check", "-p", root));
    }

    /// <summary>The same central file can own different package subsets for Shared and its host.</summary>
    [Fact]
    public void GameRoot_CentralVersionsAreUpdatedTogetherWithoutTouchingOtherEntries()
    {
        var game = CreateGame("WinForms");
        var central = Path.Combine(root, "Directory.Packages.props");
        File.WriteAllText(central, """
            <Project>
              <PropertyGroup><ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally></PropertyGroup>
              <ItemGroup>
                <PackageVersion Include="Gondwana" Version="[2.7.0]" />
                <PackageVersion Include="Gondwana.Widgets" Version="[2.6.0]" />
                <PackageVersion Include="Gondwana.WinForms" Version="[2.6.0]" />
                <PackageVersion Include="Gondwana.Video" Version="[2.5.0]" />
              </ItemGroup>
            </Project>
            """);
        File.WriteAllText(game.SharedProject, """
            <Project><ItemGroup>
              <PackageReference Include="Gondwana" />
              <PackageReference Include="Gondwana.Widgets" />
            </ItemGroup></Project>
            """);
        File.WriteAllText(game.ProjectPath("WinForms"), """
            <Project><ItemGroup>
              <PackageReference Include="Gondwana" />
              <PackageReference Include="Gondwana.WinForms" />
            </ItemGroup></Project>
            """);
        var before = File.ReadAllBytes(central);
        var originals = game.Projects.ToDictionary(path => path, File.ReadAllBytes);

        Assert.Equal(0, Run("upgrade", "-p", root, "--version", "2.8.0", "--dry-run"));
        Assert.Equal(before, File.ReadAllBytes(central));
        Assert.Equal(0, Run("check", "-p", root, "--fix"));
        Assert.All(game.Projects, path => Assert.Equal("[2.7.0]", new ProjectPackages(path).AlignedVersion()));
        Assert.Equal(0, Run("upgrade", "-p", root, "--version", "2.8.0"));
        Assert.All(game.Projects, path => Assert.Equal("[2.8.0]", new ProjectPackages(path).AlignedVersion()));
        Assert.Contains("Include=\"Gondwana.Video\" Version=\"[2.5.0]\"", File.ReadAllText(central));
        Assert.All(originals, entry => Assert.Equal(entry.Value, File.ReadAllBytes(entry.Key)));
    }

    /// <summary>Different core versions cannot silently claim conflicting targets for one central pin.</summary>
    [Fact]
    public void GameRoot_CheckFixRejectsConflictingCentralVersionTargets()
    {
        var game = CreateGame("WinForms");
        var central = Path.Combine(root, "Directory.Packages.props");
        File.WriteAllText(central, """
            <Project>
              <PropertyGroup><ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally></PropertyGroup>
              <ItemGroup><PackageVersion Include="Gondwana.Widgets" Version="[2.6.0]" /></ItemGroup>
            </Project>
            """);

        foreach (var project in game.Projects)
        {
            var core = project == game.SharedProject ? "2.7.0" : "2.8.0";
            File.WriteAllText(project, $"""
                <Project><ItemGroup>
                  <PackageReference Include="Gondwana" VersionOverride="[{core}]" />
                  <PackageReference Include="Gondwana.Widgets" />
                </ItemGroup></Project>
                """);
        }

        var original = File.ReadAllBytes(central);
        Assert.Equal(1, Run("check", "-p", root, "--fix"));
        Assert.Equal(original, File.ReadAllBytes(central));
    }

    /// <summary>A game name can start with Gondwana without turning its Shared library into an engine dependency.</summary>
    [Fact]
    public void GameRoot_SharedReferenceDoesNotBlockHostPackageEdits()
    {
        var path = Path.Combine(root, "Gondwana.Example.Avalonia.csproj");
        File.WriteAllText(path, """
            <Project>
              <ItemGroup>
                <ProjectReference Include="..\Shared\Gondwana.Example.Shared.csproj" />
                <PackageReference Include="Gondwana" Version="[2.7.0]" />
              </ItemGroup>
            </Project>
            """);

        Assert.Equal("[2.7.0]", new ProjectPackages(path).AlignedVersion());
    }

    /// <summary>A missing build copy is normal, but a missing authoring archive must be reported.</summary>
    [Fact]
    public void GameRoot_CheckInspectsBlazorArchiveSourceBeforeAndAfterBuild()
    {
        var game = CreateGame("Blazor");
        var project = game.ProjectPath("Blazor");
        var assets = Path.Combine(root, "Shared", "assets");
        Directory.CreateDirectory(assets);
        var archive = Path.Combine(assets, "My.Game.gaf");
        File.WriteAllBytes(archive, []);
        File.WriteAllText(project, """
            <Project>
              <ItemGroup>
                <Content Include="wwwroot/assets/My.Game.gaf" />
              </ItemGroup>
              <Target Name="StageGameArchive" BeforeTargets="PrepareForBuild">
                <Copy SourceFiles="../Shared/assets/My.Game.gaf" DestinationFiles="wwwroot/assets/My.Game.gaf" />
              </Target>
            </Project>
            """);

        Assert.DoesNotContain(ProjectHealth.Inspect(new ProjectPackages(project)), result => result.Label == "Referenced file");
        var staged = Path.Combine(root, "Blazor", "wwwroot", "assets");
        Directory.CreateDirectory(staged);
        File.Move(archive, Path.Combine(staged, "My.Game.gaf"));
        var diagnostics = ProjectHealth.Inspect(new ProjectPackages(project));
        Assert.Contains(diagnostics,
            result => result.Label == "Referenced file" && result.Detail.Contains("../Shared/assets/My.Game.gaf"));
        Assert.Contains(diagnostics,
            result => result.Label == "Asset scan" && result.Detail.Contains("Inspected 0 bundle(s)"));
    }

    /// <summary>
    /// Verifies check detects version mismatch and fix rechecks.
    /// </summary>
    [Fact]
    public void Check_DetectsVersionMismatch_AndFixRechecks()
    {
        var path = Project(
            "<PackageReference Include=\"Gondwana\" Version=\"2.6.0\" /><PackageReference Include=\"Gondwana.Widgets\" Version=\"2.5.2\" />");

        Assert.Equal(1, Run("check", "-p", path));
        Assert.Contains(ProjectHealth.Inspect(new(path)), d => d.Label == "Package versions" && d.Status == "Fail");

        Assert.Equal(
            0,
            Run(
                "check",
                "--fix",
                "-p",
                path));

        Assert.All(new ProjectPackages(path).Packages, p => Assert.Equal("2.6.0", p.Version));
    }

    /// <summary>
    /// Verifies check fix refuses to downgrade or select optional hosting.
    /// </summary>
    [Fact]
    public void CheckFix_RefusesToDowngradeOrSelectOptionalHosting()
    {
        var path = Project(
            "<PackageReference Include=\"Gondwana\" Version=\"2.5.2\" /><PackageReference Include=\"Gondwana.WinForms\" Version=\"2.6.0\" />");

        var before = File.ReadAllBytes(path);

        Assert.Equal(
            1,
            Run(
                "check",
                "--fix",
                "-p",
                path));

        Assert.Equal(before, File.ReadAllBytes(path));
    }

    /// <summary>
    /// Verifies upgrade dry run leaves all bytes unchanged then updates only family.
    /// </summary>
    [Fact]
    public void Upgrade_DryRunLeavesAllBytesUnchanged_ThenUpdatesOnlyFamily()
    {
        var path = Project(
            "<PackageReference Include=\"Gondwana\" Version=\"2.5.2\" /><PackageReference Include=\"Gondwana.Widgets\"><Version>2.5.2</Version></PackageReference><PackageReference Include=\"Other\" Version=\"1.0.0\" />");

        var before = File.ReadAllBytes(path);

        Assert.Equal(
            0,
            Run(
                "upgrade",
                "--version",
                "2.6.0",
                "--dry-run",
                "-p",
                path));

        Assert.Equal(before, File.ReadAllBytes(path));

        Assert.Equal(
            0,
            Run(
                "upgrade",
                "--version",
                "2.6.0",
                "-p",
                path));

        Assert.All(new ProjectPackages(path).Packages, p => Assert.Equal("2.6.0", p.Version));
        var text = File.ReadAllText(path);
        Assert.Contains("<!-- keep this -->", text);
        Assert.Contains("Include=\"Other\" Version=\"1.0.0\"", text);
        Assert.Contains("\r\n", text);
        Assert.Equal(new byte[] { 0xef, 0xbb, 0xbf }, File.ReadAllBytes(path).Take(3));
        var updated = File.ReadAllBytes(path);

        Assert.Equal(
            0,
            Run(
                "upgrade",
                "--version",
                "2.6.0",
                "-p",
                path));

        Assert.Equal(updated, File.ReadAllBytes(path));
    }

    /// <summary>
    /// Verifies upgrade updates shared property without replacing references.
    /// </summary>
    [Fact]
    public void Upgrade_UpdatesSharedProperty_WithoutReplacingReferences()
    {
        var path = Project(
            "<PackageReference Include=\"Gondwana\" Version=\"$(GondwanaVersion)\" /><PackageReference Include=\"Gondwana.Widgets\" Version=\"$(GondwanaVersion)\" />",
            "<GondwanaVersion>2.5.2</GondwanaVersion>");

        Assert.Equal(
            0,
            Run(
                "upgrade",
                "--version",
                "2.6.0-preview.1",
                "-p",
                path));

        Assert.Contains("<GondwanaVersion>2.6.0-preview.1</GondwanaVersion>", File.ReadAllText(path));
        Assert.Contains("Version=\"$(GondwanaVersion)\"", File.ReadAllText(path));
    }

    /// <summary>
    /// Verifies upgrade respects central versions and only referenced packages.
    /// </summary>
    [Fact]
    public void Upgrade_RespectsCentralVersions_AndOnlyReferencedPackages()
    {
        var central = Path.Combine(root, "Directory.Packages.props");

        File.WriteAllText(
            central,
            "<Project><PropertyGroup><ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally></PropertyGroup><ItemGroup><PackageVersion Include=\"Gondwana\" Version=\"2.5.2\" /><PackageVersion Include=\"Gondwana.Video\" Version=\"2.5.2\" /></ItemGroup></Project>");

        var path = Project("<PackageReference Include=\"Gondwana\" />");
        var originalProject = File.ReadAllBytes(path);
        var originalCentral = File.ReadAllBytes(central);

        Assert.Equal(
            0,
            Run(
                "upgrade",
                "--version",
                "2.6.0",
                "--dry-run",
                "-p",
                path));

        Assert.Equal(originalCentral, File.ReadAllBytes(central));

        Assert.Equal(
            0,
            Run(
                "upgrade",
                "--version",
                "2.6.0",
                "-p",
                path));

        Assert.Equal(originalProject, File.ReadAllBytes(path));
        Assert.Contains("Include=\"Gondwana.Video\" Version=\"2.5.2\"", File.ReadAllText(central));
        Assert.Equal("2.6.0", new ProjectPackages(path).Packages.Single().Version);

        Assert.Equal(
            0,
            Run(
                "add",
                "widgets",
                "-p",
                path));

        Assert.Contains("Gondwana.Widgets", File.ReadAllText(central));
        Assert.All(XDocument.Load(path).Descendants("PackageReference"), p => Assert.Null(p.Attribute("Version")));
    }

    /// <summary>
    /// Project commands recognize and retain exact template package versions.
    /// </summary>
    [Fact]
    public void TemplatePins_SurviveCheckAddAndUpgrade()
    {
        var path = Project("""
            <PackageReference Include="Gondwana" Version="[2.7.0]" />
            <PackageReference Include="Gondwana.Hosting" Version="[2.6.2]" />
            <PackageReference Include="Other" Version="1.0.0" />
            """);

        Assert.Equal(0, Run("check", "--fix", "-p", path));
        Assert.Equal(0, Run("add", "widgets", "-p", path));
        var project = new ProjectPackages(path);
        Assert.Equal(3, project.Packages.Count);
        Assert.All(project.Packages, p => Assert.Equal("[2.7.0]", p.VersionSpec));
        Assert.DoesNotContain(ProjectHealth.Inspect(project),
            d => d.Label == "Package versions" && d.Status != "OK");

        Assert.Equal(0, Run("upgrade", "--version", "2.7.1-rc.1", "-p", path));
        Assert.All(new ProjectPackages(path).Packages, p => Assert.Equal("[2.7.1-rc.1]", p.VersionSpec));
        Assert.Contains("Include=\"Other\" Version=\"1.0.0\"", File.ReadAllText(path));
    }

    /// <summary>
    /// Upgrades keep the pin on the shared property that owns the version.
    /// </summary>
    [Fact]
    public void Upgrade_PreservesPinOnSharedVersionProperty()
    {
        var path = Project(
            """<PackageReference Include="Gondwana" Version="$(GondwanaVersion)" />""",
            "<GondwanaVersion>[2.7.0-rc.1]</GondwanaVersion>");

        Assert.Equal(0, Run("upgrade", "--version", "2.7.0", "-p", path));
        Assert.Contains("<GondwanaVersion>[2.7.0]</GondwanaVersion>", File.ReadAllText(path));
    }

    /// <summary>
    /// Verifies upgrade rejects ambiguity without mutation.
    /// </summary>
    /// <param name="items">The items value for this test case.</param>
    /// <param name="properties">The properties value for this test case.</param>
    [Theory]
    [InlineData("<PackageReference Include=\"Gondwana\" Version=\"2.*\" />", "")]
    [InlineData("<PackageReference Include=\"Gondwana\" Version=\"[2.6.2,2.7.0]\" />", "")]
    [InlineData("<PackageReference Include=\"Gondwana\" Version=\"[2.*]\" />", "")]
    [InlineData("<PackageReference Include=\"Gondwana\" Version=\"2.5.2\" Condition=\"'$(X)' == 'true'\" />", "")]
    [InlineData(
        "<PackageReference Include=\"Gondwana\" Version=\"$(V)\" /><PackageReference Include=\"Other\" Version=\"$(V)\" />",
        "<V>2.5.2</V>")]
    [InlineData(
        "<PackageReference Include=\"Gondwana\" Version=\"2.5.2\" /><PackageReference Include=\"Gondwana\" Version=\"2.5.2\" />",
        "")]
    public void Upgrade_RejectsAmbiguityWithoutMutation(string items, string properties)
    {
        var path = Project(items, properties);
        var before = File.ReadAllBytes(path);

        Assert.Equal(
            1,
            Run(
                "upgrade",
                "--version",
                "2.6.0",
                "-p",
                path));

        Assert.Equal(before, File.ReadAllBytes(path));
    }

    /// <summary>
    /// Adding an existing central package keeps the stricter of the matching constraints local to the game.
    /// </summary>
    [Theory]
    [InlineData("2.7.0", "[2.7.0]", null)]
    [InlineData("[2.7.0]", "2.7.0", "[2.7.0]")]
    [InlineData("[2.7.0]", "[2.7.0]", null)]
    public void Add_RespectsExistingCentralPins(string core, string widgets, string? expectedOverride)
    {
        var path = Project("""<PackageReference Include="Gondwana" />""");
        var central = Path.Combine(root, "Directory.Packages.props");
        File.WriteAllText(central, $"""
            <Project>
              <PropertyGroup>
                <ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally>
              </PropertyGroup>
              <ItemGroup>
                <PackageVersion Include="Gondwana" Version="{core}" />
                <PackageVersion Include="Gondwana.Widgets" Version="{widgets}" />
              </ItemGroup>
            </Project>
            """);
        var before = File.ReadAllBytes(central);

        Assert.Equal(0, Run("add", "widgets", "-p", path));
        var added = new ProjectPackages(path).Packages.Single(p => p.Name == "Gondwana.Widgets");
        Assert.Equal("[2.7.0]", added.VersionSpec);
        Assert.Equal(expectedOverride, added.Reference.Attribute("VersionOverride")?.Value);
        Assert.Equal(before, File.ReadAllBytes(central));
    }

    /// <summary>
    /// A project cannot silently lose its pin when central policy forbids package overrides.
    /// </summary>
    [Fact]
    public void Add_RefusesToWeakenPinWhenCentralOverridesAreDisabled()
    {
        var path = Project("""<PackageReference Include="Gondwana" />""");
        var central = Path.Combine(root, "Directory.Packages.props");
        File.WriteAllText(central, """
            <Project>
              <PropertyGroup>
                <ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally>
                <CentralPackageVersionOverrideEnabled>false</CentralPackageVersionOverrideEnabled>
              </PropertyGroup>
              <ItemGroup>
                <PackageVersion Include="Gondwana" Version="[2.7.0]" />
                <PackageVersion Include="Gondwana.Widgets" Version="2.7.0" />
              </ItemGroup>
            </Project>
            """);
        var beforeProject = File.ReadAllBytes(path);
        var beforeCentral = File.ReadAllBytes(central);

        Assert.Equal(1, Run("add", "widgets", "-p", path));
        Assert.Equal(beforeProject, File.ReadAllBytes(path));
        Assert.Equal(beforeCentral, File.ReadAllBytes(central));
    }

    /// <summary>
    /// Verifies add is idempotent and uses existing family version.
    /// </summary>
    [Fact]
    public void Add_IsIdempotent_AndUsesExistingFamilyVersion()
    {
        var path = Project();
        File.WriteAllText(path, File.ReadAllText(path).Replace("net8.0", "net8.0-windows"));

        Assert.Equal(
            0,
            Run(
                "add",
                "widgets",
                "-p",
                path));

        Assert.Equal("2.5.2", new ProjectPackages(path).Packages.Single(p => p.Name == "Gondwana.Widgets").Version);

        var afterWidgets = File.ReadAllBytes(path);

        Assert.Equal(
            0,
            Run(
                "add",
                "widgets",
                "-p",
                path));

        Assert.Equal(afterWidgets, File.ReadAllBytes(path));

        Assert.Equal(
            0,
            Run(
                "add",
                "audio",
                "-p",
                path));

        Assert.Contains(
            new ProjectPackages(path).Packages,
            p => p.Name == "Gondwana.Audio.NAudio" && p.Version == "2.5.2");

        var afterAudio = File.ReadAllBytes(path);

        Assert.Equal(
            0,
            Run(
                "add",
                "audio",
                "-p",
                path));

        Assert.Equal(afterAudio, File.ReadAllBytes(path));

        Assert.Equal(
            1,
            Run(
                "add",
                "not-a-feature",
                "-p",
                path));

        Assert.Equal(
            1,
            Run(
                "add",
                "hosting",
                "-p",
                path));

        Assert.Equal(afterAudio, File.ReadAllBytes(path));
    }

    /// <summary>
    /// Verifies add fails without gondwana.
    /// </summary>
    [Fact]
    public void Add_FailsWithoutGondwana()
    {
        var path = Project("");

        Assert.Equal(
            1,
            Run(
                "add",
                "widgets",
                "-p",
                path));
    }

    /// <summary>
    /// Verifies add hosting uses actual adapter.
    /// </summary>
    /// <param name="host">The host value for this test case.</param>
    [Theory]
    [InlineData("WinForms")]
    [InlineData("Avalonia")]
    [InlineData("Blazor")]
    public void AddHosting_UsesActualAdapter(string host)
    {
        var path = Project(
            $"<PackageReference Include=\"Gondwana\" Version=\"2.5.2\" /><PackageReference Include=\"Gondwana.{host}\" Version=\"2.5.2\" />");

        if (host == "WinForms")
            File.WriteAllText(path, File.ReadAllText(path).Replace("net8.0", "net8.0-windows"));

        Assert.Equal(
            0,
            Run(
                "add",
                "hosting",
                "-p",
                path));

        Assert.Contains(new ProjectPackages(path).Packages, p => p.Name == $"Gondwana.{host}.Hosting");

        if (host == "Avalonia")
        {
            var before = File.ReadAllBytes(path);

            Assert.Equal(
                1,
                Run(
                    "add",
                    "audio",
                    "-p",
                    path));

            Assert.Equal(
                1,
                Run(
                    "add",
                    "midi",
                    "-p",
                    path));

            Assert.Equal(before, File.ReadAllBytes(path));
        }
        else
        {
            Assert.Equal(
                0,
                Run(
                    "add",
                    "audio",
                    "-p",
                    path));

            var expectedAudioPackage = host == "Blazor" ? "Gondwana.Audio.Browser" : "Gondwana.Audio.NAudio";
            Assert.Contains(new ProjectPackages(path).Packages, p => p.Name == expectedAudioPackage);

            Assert.Equal(
                host == "Blazor" ? 1 : 0,
                Run(
                    "add",
                    "midi",
                    "-p",
                    path));
        }

        if (host == "Blazor")
            Assert.Equal(
                1,
                Run(
                    "add",
                    "video",
                    "-p",
                    path));
    }

    /// <summary>
    /// Verifies add audio and midi win forms adapter does not override incompatible targets.
    /// </summary>
    /// <param name="targets">The targets value for this test case.</param>
    [Theory]
    [InlineData("net8.0;net8.0-windows")]
    [InlineData("net8.0")]
    public void AddAudioAndMidi_WinFormsAdapterDoesNotOverrideIncompatibleTargets(string targets)
    {
        var path = Project("<PackageReference Include=\"Gondwana.WinForms\" Version=\"2.6.0\" />");

        File.WriteAllText(
            path,
            File.ReadAllText(path).Replace(
                "<TargetFramework>net8.0</TargetFramework>",
                $"<TargetFrameworks>{targets}</TargetFrameworks>"));

        var before = File.ReadAllBytes(path);

        Assert.Equal(
            1,
            Run(
                "add",
                "audio",
                "-p",
                path));

        Assert.Equal(
            1,
            Run(
                "add",
                "midi",
                "-p",
                path));

        Assert.Equal(before, File.ReadAllBytes(path));
    }

    /// <summary>
    /// Verifies add audio and midi respect desktop targets.
    /// </summary>
    /// <param name="target">The target value for this test case.</param>
    /// <param name="supported">The supported value for this test case.</param>
    [Theory]
    [InlineData("net8.0-windows", true)]
    [InlineData("net8.0-windows10.0.19041.0", true)]
    [InlineData("net8.0", false)]
    [InlineData("net8.0;net8.0-windows", false)]
    public void AddAudioAndMidi_RespectDesktopTargets(string target, bool supported)
    {
        var path = Project("<PackageReference Include=\"Gondwana.Avalonia\" Version=\"2.6.0\" />");

        File.WriteAllText(
            path,
            File.ReadAllText(path).Replace(
                "<TargetFramework>net8.0</TargetFramework>",
                $"<TargetFrameworks>{target}</TargetFrameworks>"));

        var before = File.ReadAllBytes(path);

        foreach (var feature in new[] { "audio", "midi" })
            Assert.Equal(
                supported ? 0 : 1,
                Run(
                    "add",
                    feature,
                    "-p",
                    path));

        if (supported)
        {
            Assert.Contains(new ProjectPackages(path).Packages, p => p.Name == "Gondwana.Audio.NAudio");
            Assert.Contains(new ProjectPackages(path).Packages, p => p.Name == "Gondwana.Audio.Midi");
        }
        else
            Assert.Equal(before, File.ReadAllBytes(path));

        Assert.Equal(target, XDocument.Load(path).Descendants("TargetFrameworks").Single().Value);
    }

    /// <summary>
    /// Verifies latest version uses common stable intersection.
    /// </summary>
    /// <returns>A task that represents completion of the operation.</returns>
    [Fact]
    public async Task LatestVersion_UsesCommonStableIntersection()
    {
        var version = await PackageVersions.LatestCommonStable(
            ["Gondwana", "Gondwana.Widgets"],
            name => Task.FromResult(
                name == "Gondwana"
                    ? new[] { "2.5.2", "2.6.0", "2.7.0", "3.0.0-beta" }
                    : new[] { "2.5.2", "2.6.0", "3.0.0-beta" }));

        Assert.Equal("2.6.0", version);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            PackageVersions.LatestCommonStable(["Gondwana"], _ => Task.FromResult(new[] { "3.0.0-beta" })));
    }

    /// <summary>
    /// Verifies asset scan reports unreadable directory and continues with siblings.
    /// </summary>
    /// <param name="denied">The denied value for this test case.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AssetScan_ReportsUnreadableDirectory_AndContinuesWithSiblings(bool denied)
    {
        var blocked = Directory.CreateDirectory(Path.Combine(root, "blocked")).FullName;
        var readable = Directory.CreateDirectory(Path.Combine(root, "readable")).FullName;
        var asset = Path.Combine(readable, "valid.gts");
        File.WriteAllText(asset, "fixture");
        var warnings = new List<string>();

        var files = ProjectHealth.SourceFiles(
            root,
            (path, _) => warnings.Add(path),
            path =>
            {
                if (path == blocked)
                {
                    if (denied)
                        throw new UnauthorizedAccessException("Access denied");

                    throw new IOException("Directory disappeared");
                }

                return new DirectoryInfo(path).GetFileSystemInfos();
            }).ToArray();

        Assert.Equal(new[] { blocked }, warnings);
        Assert.Equal(new[] { asset }, files);
    }
}
