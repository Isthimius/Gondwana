namespace Gondwana.Tooling.Studio.Shared.WinForms.Preview;

/// <summary>A deferred local source. The returned stream transfers to the player after a successful Open.</summary>
internal sealed record VideoPreviewSource(string Identity, Func<Stream> OpenStream);
