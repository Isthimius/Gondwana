using System.Text.Json;
using Gondwana.Tooling.Studio.Core.Extensibility;
using Host = Gondwana.Tooling.Studio.Core.Extensibility.StudioPluginHost;

namespace Gondwana.Tooling.Studio.WinForms.Tests;

public sealed partial class PluginPackageTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DisposalDuringDiscoveryAndThrowingDiagnosticsCannotStrandInstances(bool disposeDuringLoad)
    {
        string marker = Path.Combine(_root, "lifetime.txt");
        Package("a", "sample.one", source: Source("First") + Source("Second"));
        Package("b", "sample.two", source: Source("Third"));
        Host? host = null;
        bool sinkFailed = false;
        host = new Host(message =>
        {
            if (disposeDuringLoad && message.Contains("Loaded 'First'"))
                host!.Dispose();

            if (message.Contains("Dispose threw"))
            {
                sinkFailed = true;
                throw new InvalidOperationException("Logger unavailable");
            }
        });
        host.DiscoverAndLoad(_root);
        Assert.Equal(disposeDuringLoad ? 0 : 3, host.Plugins.Count);
        host.Dispose();
        host.Dispose();
        Assert.Empty(host.Plugins);
        Assert.Equal(!disposeDuringLoad, sinkFailed);
        Assert.Equal(disposeDuringLoad ? "+First-First" : "+First+Second+Third-Third-Second-First",
            File.ReadAllText(marker));

        string Source(string type) => $$"""
            public sealed class {{type}} : Gondwana.Tooling.Studio.Core.Extensibility.IStudioPlugin, System.IDisposable
            {
                public string Name => "{{type}}";
                public {{type}}() => System.IO.File.AppendAllText({{JsonSerializer.Serialize(marker)}}, "+{{type}}");
                public void OnProjectOpened(string path) { }
                public void OnProjectClosed() { }

                public void Dispose()
                {
                    System.IO.File.AppendAllText({{JsonSerializer.Serialize(marker)}}, "-{{type}}");
                    {{(type == "Second" ? "throw new System.InvalidOperationException();" : "")}}
                }
            }
            """;
    }

    [Fact]
    public void ConstructedPluginsRetireOnceEvenAfterNameActivationAndDisposalFailures()
    {
        string marker = Path.Combine(_root, "released.txt");
        string file = JsonSerializer.Serialize(marker);
        var messages = new List<string>();
        Package("one", "sample.one", source: Source("First"));
        Package("two", "sample.two", source: Source("BrokenName"));
        Package("three", "sample.three", source: Source("Last"));
        var host = new Host(messages.Add);
        host.DiscoverAndLoad(_root);
        Assert.Equal(2, host.Plugins.Count);
        Assert.Equal("BrokenName;", File.ReadAllText(marker));
        host.NotifyProjectOpened("throw");
        Assert.Empty(host.Plugins);
        host.Dispose();
        host.Dispose();
        Assert.Equal("BrokenName;Last;First;", File.ReadAllText(marker));
        Assert.Contains(messages, line => line.Contains("dispose failure"));
        Assert.Throws<ObjectDisposedException>(() => host.DiscoverAndLoad(_root));

        string Source(string type) => $$"""
            public sealed class {{type}} : Gondwana.Tooling.Studio.Core.Extensibility.IStudioPlugin, System.IDisposable
            {
                public string Name => {{(type == "BrokenName" ? "throw new System.InvalidOperationException()" : JsonSerializer.Serialize(type))}};

                public void OnProjectOpened(string path)
                {
                    throw new System.InvalidOperationException();
                }

                public void OnProjectClosed() { }

                public void Dispose()
                {
                    System.IO.File.AppendAllText({{file}}, "{{type}};");
                    {{(type == "Last" ? "throw new System.InvalidOperationException(\"dispose failure\");" : "")}}
                }
            }
            """;
    }

    [Fact]
    public void DisabledPackageHasMetadataButNoConstructorsOrLifecycle()
    {
        var marker = Path.Combine(_root, "constructed.txt");

        var entry = Package(
            "one",
            "sample.one",
            source: PluginSource(
                "One",
                constructor: $"System.IO.File.WriteAllText({JsonSerializer.Serialize(marker)}, \"constructed\");"));

        var manifestPath = Path.Combine(Path.GetDirectoryName(entry)!, "plugin.json");
        var manifest = JsonSerializer.Deserialize<Dictionary<string, object>>(File.ReadAllText(manifestPath))!;
        manifest["description"] = "Fixture description";
        manifest["author"] = "Fixture author";
        File.WriteAllText(manifestPath, JsonSerializer.Serialize(manifest));
        var preferences = new PluginPreferences(Path.Combine(_root, "preferences.json"), _ => { });
        Assert.True(preferences.TrySetEnabled("sample.one", false, out _));
        preferences = new PluginPreferences(preferences.FilePath, _ => { });
        var host = new Host(_ => { }, preferences.WasEnabledAtStartup);
        host.DiscoverAndLoad(_root);
        host.NotifyProjectOpened("throw");
        host.NotifyProjectClosed();
        Assert.Empty(host.Plugins);
        Assert.False(File.Exists(marker));
        var row = Assert.Single(host.Discovery);
        Assert.Equal(PluginLoadStatus.UserDisabled, row.Status);
        Assert.False(row.EnabledAtStartup);
        Assert.Equal("Fixture description", row.Description);
        Assert.Equal("Fixture author", row.Author);
        Assert.Equal("sample.one", row.PreferenceId);
    }

    [Fact]
    public void ChangingPreferencesDoesNotChangeRuntimeUntilNewHost()
    {
        Package("one", "sample.one");
        var path = Path.Combine(_root, "preferences.json");
        var preferences = new PluginPreferences(path, _ => { });
        var host = new Host(_ => { }, preferences.WasEnabledAtStartup);
        host.DiscoverAndLoad(_root);
        var instance = Assert.Single(host.Plugins);
        preferences.TrySetEnabled("sample.one", false, out _);
        host.DiscoverAndLoad(_root);
        Assert.Same(instance, Assert.Single(host.Plugins));
        Assert.Equal(PluginLoadStatus.Loaded, Assert.Single(host.Discovery).Status);
        var nextPreferences = new PluginPreferences(path, _ => { });
        var next = new Host(_ => { }, nextPreferences.WasEnabledAtStartup);
        next.DiscoverAndLoad(_root);
        Assert.Empty(next.Plugins);
        nextPreferences.TrySetEnabled("sample.one", true, out _);
        Assert.Empty(next.Plugins);
        var finalPreferences = new PluginPreferences(path, _ => { });
        var final = new Host(_ => { }, finalPreferences.WasEnabledAtStartup);
        final.DiscoverAndLoad(_root);
        Assert.Single(final.Plugins);
    }

    [Fact]
    public void DisabledPackageReservesImplementationsAgainstDuplicatePackages()
    {
        var entry = Package(
            "one",
            "sample.one",
            source: PluginSource("One", constructor: "throw new System.Exception(\"must not construct\");"));

        var second = Directory.CreateDirectory(Path.Combine(_root, "two")).FullName;
        File.Copy(entry, Path.Combine(second, Path.GetFileName(entry)));
        Manifest(second, "sample.two", Path.GetFileName(entry));
        var host = new Host(_ => { }, id => id != "sample.one");
        host.DiscoverAndLoad(_root);
        Assert.Empty(host.Plugins);
        Assert.Equal(2, host.Discovery.Count);
        Assert.Equal(["sample.one", "sample.two"], host.Discovery.Select(row => row.PreferenceId).Order());
        Assert.Contains(host.Discovery, row => row.Status == PluginLoadStatus.UserDisabled);
        Assert.Contains(host.Discovery, row => row.Status == PluginLoadStatus.Conflict);
        Assert.DoesNotContain(host.Discovery, row => row.Status == PluginLoadStatus.FailedToLoad);
    }

    [Fact]
    public void PackageWithMultipleImplementationsHasOnePreference()
    {
        Package("many", "sample.many", source: PluginSource("First") + PluginSource("Second"));
        var host = new Host(_ => { }, _ => false);
        host.DiscoverAndLoad(_root);
        Assert.Equal(2, host.Discovery.Count);

        Assert.All(
            host.Discovery,
            row =>
            {
                Assert.Equal("sample.many", row.PreferenceId);
                Assert.Equal(PluginLoadStatus.UserDisabled, row.Status);
            });

        Assert.Empty(host.Plugins);
    }

    [Fact]
    public void PackagePreferenceSurvivesMovingInstallation()
    {
        var first = Path.Combine(_root, "first");
        var second = Path.Combine(_root, "second");
        var entry = Package("original", "sample.moving");
        Directory.CreateDirectory(first);
        Directory.Move(Path.GetDirectoryName(entry)!, Path.Combine(first, "original"));
        var host = new Host(_ => { });
        host.DiscoverAndLoad(first);
        var id = Assert.Single(host.Discovery).PreferenceId!;
        var preferences = new PluginPreferences(Path.Combine(_root, "preferences.json"), _ => { });
        preferences.TrySetEnabled(id, false, out _);
        var moved = Directory.CreateDirectory(Path.Combine(second, "renamed")).FullName;
        File.Copy(Path.Combine(first, "original", Path.GetFileName(entry)), Path.Combine(moved, "Renamed.dll"));
        Manifest(moved, "sample.moving", "Renamed.dll");
        var reloaded = new PluginPreferences(preferences.FilePath, _ => { });
        var next = new Host(_ => { }, reloaded.WasEnabledAtStartup);
        next.DiscoverAndLoad(second);
        var row = Assert.Single(next.Discovery);
        Assert.Equal(id, row.PreferenceId);
        Assert.Equal(PluginLoadStatus.UserDisabled, row.Status);
        Assert.Equal("Fixture package", row.DisplayName);
        Assert.Empty(next.Plugins);
    }

    [Fact]
    public void PreferencesNeverOverrideCompatibilityOrConflicts()
    {
        var entry = Package("incompatible", "sample.incompatible");
        var manifestPath = Path.Combine(Path.GetDirectoryName(entry)!, "plugin.json");

        File.WriteAllText(
            manifestPath,
            File.ReadAllText(manifestPath).Replace(
                "\"contractVersion\":2",
                "\"contractVersion\":1",
                StringComparison.Ordinal));

        Package("a", "sample.duplicate");
        Package("b", "sample.duplicate");
        var host = new Host(_ => { }, _ => true);
        host.DiscoverAndLoad(_root);
        Assert.Empty(host.Plugins);
        Assert.Contains(host.Discovery, row => row.Status == PluginLoadStatus.Incompatible);
        Assert.Equal(2, host.Discovery.Count(row => row.Status == PluginLoadStatus.Conflict));
    }
}
