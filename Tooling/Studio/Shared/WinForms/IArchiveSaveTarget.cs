using Gondwana.Assets;
using Gondwana.Tooling.Editing;

namespace Gondwana.Tooling.Studio.Shared.WinForms;

/// <summary>The host supplies a verified hash. The editor publishes it together with its adopted buffer.</summary>
internal interface IArchiveSaveTarget
{
    AssetsFile AssetsFile { get; }
    string FilePath { get; }
    EditHistory History { get; }
    byte[]? AcceptedHash { get; set; }
    void AcceptSavedArchive(AssetsFile replacement, byte[] verifiedHash, bool externalRefresh = false);
}
