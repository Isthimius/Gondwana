using Avalonia;

namespace MyGame.Avalonia;

internal static class Program
{
    /// <summary>
    /// Starts the application.
    /// </summary>
    /// <param name="args">The args.</param>
    [STAThread]
    public static void Main(string[] args) =>
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);

    /// <summary>
    /// Configures the Avalonia application builder.
    /// </summary>
    /// <returns>The resulting app builder.</returns>
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
//#if (UseGpuBackbuffer)
            // Prefer native OpenGL on Windows so SkiaSharp can share the compositor's context.
            .With(
                new Win32PlatformOptions
                {
                    RenderingMode = [Win32RenderingMode.Wgl, Win32RenderingMode.AngleEgl],
                    CompositionMode = [Win32CompositionMode.RedirectionSurface]
                })
//#endif
            .LogToTrace();
}
