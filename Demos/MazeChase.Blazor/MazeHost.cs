using Gondwana.Blazor.Hosting;
using Gondwana.Blazor.Rendering;
using Gondwana.Scenes;
using Gondwana.Blazor.Input.Keyboard;
using Microsoft.JSInterop;

namespace Gondwana.Demos.MazeChase;

internal sealed class MazeHost : BlazorGpuGameHost
{
    internal MazeRuntime Runtime { get; }

    internal MazeHost(BlazorGpuRenderSurfaceComponent surface, IJSRuntime js, byte[] archive)
        : base(surface, js)
    {
        Runtime = new MazeRuntime(surface.Host, new BrowserScores((IJSInProcessRuntime)js), archive);
    }

    protected override void OnKeyboardAdapterInitialized() =>
        Runtime.ConnectKeys((int)BlazorKey.KeyA,
            (int)BlazorKey.ArrowLeft, (int)BlazorKey.ArrowRight, (int)BlazorKey.ArrowUp, (int)BlazorKey.ArrowDown,
            (int)BlazorKey.Digit1, (int)BlazorKey.Digit2, (int)BlazorKey.Enter, (int)BlazorKey.Escape, (int)BlazorKey.Backspace);

    protected override Scene CreateInitialScene() => Runtime.Open();
    protected override void OnEngineInitialized() => Runtime.Start();
    protected override void UnhookEvents() => Runtime.Dispose();
}

internal sealed class BrowserScores(IJSInProcessRuntime js) : IScoreStore
{
    private const string Key = "gondwana.mazeChase.scores";

    public string? Read() => js.Invoke<string?>("localStorage.getItem", Key);
    public void Write(string json) => js.InvokeVoid("localStorage.setItem", Key, json);
}
