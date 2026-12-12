namespace Relight.Core.Ports;

/// <summary>One file Relight carries inside itself and installs into the game folder.</summary>
/// <param name="Id">Short name used in code: "loader" or "k1dc".</param>
/// <param name="Name">What it is, for people.</param>
/// <param name="Sha256">The fingerprint it must have (upper-case hex).</param>
/// <param name="Size">Its size in bytes.</param>
/// <param name="Version">Its version.</param>
/// <param name="Licence">Its licence.</param>
/// <param name="Origin">Where it comes from: "built from this source" or a URL.</param>
public sealed record PayloadItem(string Id, string Name, string Sha256, long Size, string Version, string Licence, string Origin);

/// <summary>
/// The files bundled in the tool. Nothing is ever downloaded: if a file is not in here, Relight
/// cannot install it. Every read is checked against the item's fingerprint.
/// </summary>
public interface IPayloadStore
{
    /// <summary>False for a build made without the native loader (a developer build). Such a build refuses to install.</summary>
    bool Complete { get; }

    /// <summary>What is bundled.</summary>
    IReadOnlyList<PayloadItem> Items { get; }

    /// <summary>The bytes of one item. Throws <see cref="InvalidDataException"/> if they do not match its fingerprint.</summary>
    byte[] Read(string id);

    /// <summary>The licence texts that must travel with the bundled files, as one document.</summary>
    string Licences { get; }
}
