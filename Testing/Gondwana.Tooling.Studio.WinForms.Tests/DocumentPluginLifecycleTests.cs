using Gondwana.Tooling.Studio.Core.Extensibility;
using Gondwana.Tooling.Studio.WinForms.Extensibility;

namespace Gondwana.Tooling.Studio.WinForms.Tests;

public sealed partial class PluginPackageTests
{
    [Fact]
    public void ServicesPrecedeEditorContributionsAndFailuresCannotReserveExtensions() => OnSta(() =>
    {
        Package("editors", "sample.editors", dependency: typeof(IStudioDocumentPlugin).Assembly.Location, source: """
            using System;
            using System.Collections.Generic;
            using Gondwana.Tooling.Studio.Core.Extensibility;
            using Gondwana.Tooling.Studio.WinForms.Extensibility;

            public abstract class EditorPlugin : IStudioDocumentPlugin, IStudioPluginHostServicesAware
            {
                public string Name => GetType().Name;
                protected bool Attached { get; private set; }
                public virtual void AttachHostServices(IStudioPluginHostServices services) => Attached = true;
                public virtual void OnProjectOpened(string path) { }
                public void OnProjectClosed() { }
                public abstract IEnumerable<StudioEditorRegistration> GetEditors();

                protected StudioEditorRegistration Entry(string extension) =>
                    new(extension, Name, (_, _) => throw new NotSupportedException());
            }

            public sealed class ARejected : EditorPlugin
            {
                public override void AttachHostServices(IStudioPluginHostServices services) =>
                    throw new InvalidOperationException("Cannot attach");

                public override IEnumerable<StudioEditorRegistration> GetEditors()
                {
                    yield return Entry("failedservices");
                    yield return Entry("claimed");
                }
            }

            public sealed class BPartial : EditorPlugin
            {
                public override IEnumerable<StudioEditorRegistration> GetEditors()
                {
                    yield return Entry("partial");
                    yield return Entry("claimed");
                    throw new InvalidOperationException("Incomplete enumeration");
                }
            }

            public sealed class CRequiresServices : EditorPlugin
            {
                public override IEnumerable<StudioEditorRegistration> GetEditors()
                {
                    if (!Attached)
                        throw new InvalidOperationException("Requires services");

                    yield return Entry("claimed");
                }

                public override void OnProjectOpened(string path)
                {
                    if (path == "disable")
                        throw new InvalidOperationException("Project failure");
                }
            }

            public sealed class DDuplicate : EditorPlugin
            {
                public override IEnumerable<StudioEditorRegistration> GetEditors()
                {
                    yield return Entry("CLAIMED");
                    yield return Entry("unrelated");
                }
            }
            """);

        using var studio = new MainForm(loadPlugins: true, pluginDirectory: _root);
        var file = (ToolStripMenuItem)studio.MainMenuStrip!.Items[0];
        ToolStripDropDownItem[] menus =
        [
            (ToolStripDropDownItem)file.DropDownItems[0],
            (ToolStripDropDownItem)studio.StudioToolbar.Items["New"]!
        ];

        Assert.Contains(studio.PluginHost.Discovery, row =>
            row.Implementation == "ARejected" && row.Status == PluginLoadStatus.Disabled);
        Assert.Null(studio.Browser.ResolveFormat("sample.failedservices"));
        Assert.Null(studio.Browser.ResolveFormat("sample.partial"));
        Assert.Equal("claimed", studio.Browser.ResolveFormat("sample.claimed"));
        Assert.Equal("unrelated", studio.Browser.ResolveFormat("sample.unrelated"));
        Assert.Throws<NotSupportedException>(() => studio.NewDocument("failedservices"));

        foreach (var menu in menus)
        {
            var labels = menu.DropDownItems.Cast<ToolStripItem>().Select(item => item.Text);
            Assert.DoesNotContain("ARejected", labels);
            Assert.DoesNotContain("BPartial", labels);
            Assert.Single(labels, label => label == "CRequiresServices");
            Assert.Single(labels, label => label == "DDuplicate");
        }

        studio.PluginHost.NotifyProjectOpened("disable");
        Assert.Null(studio.Browser.ResolveFormat("sample.claimed"));
        Assert.Equal("unrelated", studio.Browser.ResolveFormat("sample.unrelated"));
        Assert.Throws<NotSupportedException>(() => studio.NewDocument("claimed"));

        foreach (var menu in menus)
            Assert.DoesNotContain(menu.DropDownItems.Cast<ToolStripItem>(), item => item.Text == "CRequiresServices");
    });
}
