using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;

namespace Gondwana.Tooling.Studio.WinForms;

static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        ToolingAppearance.Initialize();
        ResourceAddress? source;

        try
        {
            source = StudioSourceLauncher.ParseArguments(args);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException)
        {
            ThemedMessageBox.Show(ex.Message, "Open source", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        Application.Run(new MainForm { StartupSource = source });
    }
}
