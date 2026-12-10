namespace Gondwana.Tooling.Studio.WinForms.Tests;

public sealed partial class CompositionTests
{
    /// <summary>Progress returns native focus to its enabled owner without activating over another window.</summary>
    /// <param name="activateAnotherWindow">Whether another window becomes active before the refresh finishes.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RefreshRestoresDocumentActivationOnlyWhenProgressIsActive(bool activateAnotherWindow) => RunSta(root =>
    {
        WriteBrowserArchive(Path.Combine(root, "resources.gaf"), "entry.gts");
        using var studio = Host(root);
        WaitForArchives(studio.Browser);
        studio.Activate();
        var first = studio.NewDocument("gts");
        var second = studio.NewDocument("gani");
        first.Activate();
        Application.DoEvents();
        Assert.Same(first, studio.ActiveDocument);
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        using var otherWindow = new Form { Opacity = 0, ShowInTaskbar = false };
        studio.Browser.ArchiveOpened = _ =>
        {
            entered.Set();
            Assert.True(release.Wait(TimeSpan.FromSeconds(15)), "Refresh read was not released.");
        };

        var refresh = studio.RefreshWorkingDirectoryAsync();
        bool ownerEnabledWhenClosed = false;

        try
        {
            PumpRefreshUntil(() => entered.IsSet);
            var dialog = Assert.IsType<WorkingDirectoryRefreshDialog>(studio.RefreshProgressDialog);
            dialog.FormClosed += (_, _) => ownerEnabledWhenClosed = studio.Enabled;
            Assert.Same(dialog, Form.ActiveForm);

            if (activateAnotherWindow)
            {
                otherWindow.Show();
                otherWindow.Activate();
                Application.DoEvents();
                Assert.Same(otherWindow, Form.ActiveForm);
            }

            release.Set();
            Assert.True(AwaitUi(refresh));
            Application.DoEvents();
            Assert.True(ownerEnabledWhenClosed);
            Assert.True(studio.Enabled);
            Assert.Same(first, studio.ActiveDocument);

            if (activateAnotherWindow)
            {
                Assert.Same(otherWindow, Form.ActiveForm);
                studio.Activate();
            }
            else
                Assert.Same(studio, Form.ActiveForm);

            second.Activate();
            Application.DoEvents();
            Assert.Same(second, studio.ActiveDocument);
            first.Activate();
            Application.DoEvents();
            Assert.Same(first, studio.ActiveDocument);
        }
        finally
        {
            release.Set();
            AwaitUi(refresh);
            studio.Browser.ArchiveOpened = null;
            WaitForArchives(studio.Browser);
        }
    });
}
