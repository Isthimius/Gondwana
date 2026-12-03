namespace Gondwana.Serialization;

/// <summary>Structural location checks for the native formats' optional definition references.</summary>
internal static class AuthoringSourceValidation
{
    // The format-specific public enums retain their serialized values: loose = 0, packed = 1.
    internal static IEnumerable<string> LocationErrors(
        int kind,
        string? path,
        string? archive,
        string? entry,
        string label,
        string format)
    {
        if (kind is not (0 or 1))
        {
            yield return $"{label}: unknown source kind '{kind}'.";
            yield break;
        }

        if (kind == 0)
        {
            if (string.IsNullOrWhiteSpace(path))
                yield return $"{label}: loose {format} source path is empty.";
        }
        else
        {
            if (string.IsNullOrWhiteSpace(archive))
                yield return $"{label}: assets file path is empty.";

            if (string.IsNullOrWhiteSpace(entry))
                yield return $"{label}: packed {format} entry name is empty.";
        }
    }
}
