using System;
using System.Windows.Forms;

namespace Gondwana.Demos.MazeChase;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        Application.Run(new GameWindow());
    }
}
