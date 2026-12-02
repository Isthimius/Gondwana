using Gondwana.Assets;
using Gondwana.Audio;
using Gondwana.Audio.GSND;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Tilesheets.Sources;

namespace Gondwana.Tooling.Studio.Shared.WinForms.Preview;

/// <summary>A deferred audition source. Creating one never opens a device or fetches a URI.</summary>
internal sealed record AudioPreviewSource(
    string Key,
    string Identity,
    string Format,
    Func<byte[]>? ReadBytes,
    string? Uri,
    float Volume = 1,
    float Pan = 0,
    float Speed = 1)
{
    internal static AudioPreviewSource FromDefinition(
        AudioResourceDefinition definition,
        string baseDirectory,
        string? archive,
        AssetPackageCatalog packages)
    {
        if (definition.SourceKind == AudioResourceSourceKind.Uri)
            return new(
                definition.Key,
                definition.SourceUri ?? "Missing URI",
                definition.SourceExtension ?? "",
                null,
                definition.SourceUri ?? "",
                definition.Volume,
                definition.Pan,
                definition.PlaybackSpeed);

        var resource = AuthoringResourceResolver.AudioSource(definition, baseDirectory, archive);
        return FromResource(resource, packages) with
        {
            Key = definition.Key,
            Format = string.IsNullOrWhiteSpace(definition.SourceExtension)
                ? resource.EntryName ?? resource.Path
                : definition.SourceExtension,
            Volume = definition.Volume,
            Pan = definition.Pan,
            Speed = definition.PlaybackSpeed
        };
    }

    internal static AudioPreviewSource FromResource(AuthoringResource resource, AssetPackageCatalog packages) =>
        new(
            resource.EntryName ?? resource.Path,
            resource.EntryName is null ? resource.Path : $"{resource.Path} :: {resource.EntryName}",
            resource.EntryName ?? resource.Path,
            () =>
            {
                using var stream = new AuthoringResourceResolver(packages).Open(resource, AssetTypes.Audio);

                if (stream.Length > 256L * 1024 * 1024)
                    throw new InvalidDataException("Audio preview exceeds 256 MiB.");

                using var buffer = new MemoryStream();
                stream.CopyTo(buffer);
                return buffer.ToArray();
            },
            null);

    internal IAudioPlaybackHandle Open(IAudioBackend backend) => Uri is not null
        ? backend.CreateFromUri(
            Key,
            Uri,
            Volume,
            Pan,
            Speed)
        : backend.CreateFromBytes(
            Key,
            ReadBytes!(),
            Format,
            Volume,
            Pan,
            Speed);
}
