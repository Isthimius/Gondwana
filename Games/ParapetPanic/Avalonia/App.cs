using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;

namespace ParapetPanic.Avalonia;

internal sealed class App : Application
{
    /// <inheritdoc/>
    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.MainWindow = new GameWindow();

        base.OnFrameworkInitializationCompleted();
    }
}
