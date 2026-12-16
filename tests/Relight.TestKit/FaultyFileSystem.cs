using System.IO.Abstractions;
using Relight.Core.Ports;

namespace Relight.TestKit;

/// <summary>
/// A power cut or a killed process, imitated by the test kit. It derives from <see cref="Exception"/>
/// directly, so it is none of the types the tool handles (IOException, UnauthorizedAccessException,
/// InvalidDataException, OperationCanceledException): nothing in src catches it, and a test that
/// expects it cannot mistake a refusal or a bug for the crash it planted.
/// </summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage("Naming", "CA1710:Identifiers should have correct suffix", Justification = "The name says what it imitates; the plan and the findings table name it so.")]
public sealed class SimulatedCrash : Exception
{
    public SimulatedCrash()
    {
    }

    public SimulatedCrash(string message)
        : base(message)
    {
    }

    public SimulatedCrash(string message, Exception inner)
        : base(message, inner)
    {
    }
}

/// <summary>What happens at the chosen operation.</summary>
public enum FaultMode
{
    /// <summary>A <see cref="SimulatedCrash"/> is thrown before the operation; nothing after it runs.</summary>
    Crash,

    /// <summary>
    /// The operation fails with an IOException, and so does every later write to the same path (a file
    /// another program holds open), until <see cref="Faults.Heal"/>.
    /// </summary>
    IOError,
}

/// <summary>
/// The one counter shared by <see cref="FaultyFileSystem"/> and <see cref="FaultyRegistry"/>: every
/// change to the disk or the registry is one numbered operation. Count them in a clean pass, then
/// set <see cref="At"/> to make operation N fail.
/// </summary>
public sealed class Faults
{
    private readonly HashSet<string> failing = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Operations seen so far.</summary>
    public int Count { get; private set; }

    /// <summary>Every operation seen, as "number what path", for messages.</summary>
    public List<string> Seen { get; } = [];

    /// <summary>The operation that fails (1 is the first), or null for none.</summary>
    public int? At { get; set; }

    public FaultMode Mode { get; set; }

    /// <summary>The operation that failed, once it has; null before.</summary>
    public string? Fired { get; private set; }

    /// <summary>
    /// Windows' rules, whatever the wrapped disk allows: a read-only file cannot be deleted or
    /// overwritten, a recursive folder delete stops at a read-only file, and a folder cannot be moved
    /// onto one that exists. The in-memory disk (23.1.1) keeps these rules itself; a real disk on macOS
    /// or Linux does not.
    /// </summary>
    public bool WindowsRules { get; set; } = true;

    /// <summary>
    /// Folders that are links (junctions or symbolic links) to somewhere else. What the wrapped disk holds under such
    /// a folder stands for the link's target, as seen through it: <see cref="FaultyFileSystem"/> reports the folder
    /// with <see cref="FileAttributes.ReparsePoint"/>, a non-recursive delete of it removes the link only (as Windows
    /// does), and every change made to anything under it is recorded in <see cref="ThroughLinks"/> (the in-memory
    /// disk cannot model links itself).
    /// </summary>
    public LinkSet Links { get; } = new();

    /// <summary>Folders whose list of files cannot be read (no permission, as Windows says for a folder it may not open).</summary>
    public HashSet<string> Unreadable { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Bytes read through streams opened for reading only (a report must not read a huge log whole).</summary>
    public long BytesRead { get; internal set; }

    /// <summary>Every change made to a path inside one of <see cref="Links"/>: a change to the link's target.</summary>
    public List<string> ThroughLinks { get; } = [];

    /// <summary>
    /// The path rules of the disk being wrapped (set by <see cref="FaultyFileSystem"/>): a path is matched to
    /// <see cref="Links"/> in that disk's full form, which is the form the disk itself hands back.
    /// </summary>
    internal IPath? Disk { get; set; }

    /// <summary>
    /// The path as <see cref="Links"/> holds paths: the disk's full path, one kind of separator, no separator at the
    /// end. Null for a path that names no place on a disk (not rooted, such as a registry value's name).
    /// </summary>
    internal string? Full(string path)
    {
        var disk = Disk ?? LinkSet.Host;
        if (string.IsNullOrEmpty(path) || !disk.IsPathRooted(path))
        {
            return null;
        }

        try
        {
            var full = disk.GetFullPath(path).Replace(disk.AltDirectorySeparatorChar, disk.DirectorySeparatorChar);
            return disk.TrimEndingDirectorySeparator(full);
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }

    /// <summary>True for a path strictly inside one of <see cref="Links"/>, however it is spelled.</summary>
    internal bool InsideLink(string path) =>
        Full(path) is { } full
        && Links.Any(link => full.Length > link.Length && full.StartsWith(link, LinkSet.Comparison) && full[link.Length] == (Disk ?? LinkSet.Host).DirectorySeparatorChar);

    /// <summary>Called before each operation with its number and description (the end-to-end host kills itself here).</summary>
    public Action<int, string>? Watcher { get; set; }

    /// <summary>Ends every fault: no more failing paths, no operation chosen. Counting goes on.</summary>
    public void Heal()
    {
        failing.Clear();
        At = null;
    }

    /// <summary>Counts one operation and fails it if it is the chosen one or touches a failing path.</summary>
    internal void Step(string what, params string[] paths)
    {
        var number = ++Count;
        var text = $"{number} {what} {string.Join(" -> ", paths)}";
        Seen.Add(text);
        if (paths.Any(InsideLink))
        {
            ThroughLinks.Add(text);
        }

        Watcher?.Invoke(number, text);
        if (paths.Any(failing.Contains))
        {
            throw new IOException($"Simulated: {text} fails again (the path is held).");
        }

        if (number != At)
        {
            return;
        }

        Fired = text;
        if (Mode == FaultMode.Crash)
        {
            throw new SimulatedCrash("crash at " + text);
        }

        failing.UnionWith(paths);
        throw new IOException($"Simulated: {text} fails (the path is held).");
    }
}

/// <summary>
/// The folders (or files) that <see cref="Faults.Links"/> marks as links, each by its full path: what
/// Path.GetFullPath gives for it, with no separator at the end. A path in any other form is refused when it is added,
/// so a badly written test fails at once rather than by a link check that quietly finds nothing. Paths are compared
/// as the disk compares names: without regard to case on Windows (NTFS, and the in-memory disk there, treat "Logs" and
/// "logs" as one folder), exactly elsewhere (the in-memory disk on macOS and Linux tells them apart, as Linux does).
/// </summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage("Naming", "CA1710:Identifiers should have correct suffix", Justification = "A set of links, named as the tests read it.")]
public sealed class LinkSet : IEnumerable<string>
{
    /// <summary>How link paths are compared on this machine.</summary>
    public static readonly StringComparison Comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    /// <summary>This machine's path rules, for a path checked before any disk is wrapped.</summary>
    internal static readonly IPath Host = new FileSystem().Path;

    private readonly HashSet<string> links = new(StringComparer.FromComparison(Comparison));

    public int Count => links.Count;

    /// <summary>Marks the folder (or file) at a full path as a link.</summary>
    /// <exception cref="ArgumentException">The path is not in its full form.</exception>
    public void Add(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        var full = Host.IsPathFullyQualified(path) ? Host.TrimEndingDirectorySeparator(Host.GetFullPath(path)) : null;
        if (full is null || !string.Equals(full, path, StringComparison.Ordinal))
        {
            throw new ArgumentException(
                $"A link is registered by its full path, as Path.GetFullPath gives it, with no separator at the end; '{path}' is not one"
                + (full is null ? " (it is not fully qualified on this machine: build it from the disk's own root with Path.Combine)." : $" (it would be '{full}')."),
                nameof(path));
        }

        links.Add(path);
    }

    /// <summary>True when the full path given is one of the links.</summary>
    public bool Contains(string full) => links.Contains(full);

    /// <summary>The link is gone (deleted as a link).</summary>
    internal void Forget(string full) => links.Remove(full);

    public IEnumerator<string> GetEnumerator() => links.GetEnumerator();

    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
}

/// <summary>
/// A file system that counts every change made through it and can fail any one of them: a
/// <see cref="SimulatedCrash"/> or a persistent IOException at the Nth file create, write, move,
/// copy, delete or attribute change, folder create, delete or move. Reads pass straight through.
/// It wraps any <see cref="IFileSystem"/>: the in-memory disk of <see cref="FakeGame"/> or the
/// real one (the end-to-end host). See <see cref="Faults.WindowsRules"/> for what it adds.
/// </summary>
public sealed class FaultyFileSystem : IFileSystem
{
    private readonly IFileSystem inner;

    public FaultyFileSystem(IFileSystem inner, Faults faults)
    {
        this.inner = inner;
        Faults = faults;
        faults.Disk = inner.Path;
        File = new FaultyFile(inner.File, this);
        Directory = new FaultyDirectory(inner.Directory, this);
        FileStream = new FaultyFileStreamFactory(inner.FileStream, this);
    }

    public Faults Faults { get; }

    public IFile File { get; }

    public IDirectory Directory { get; }

    public IFileStreamFactory FileStream { get; }

    // Only read through these in Relight (file sizes, drive room); writes through them would not be counted.
    public IFileInfoFactory FileInfo => inner.FileInfo;

    public IDirectoryInfoFactory DirectoryInfo => inner.DirectoryInfo;

    public IDriveInfoFactory DriveInfo => inner.DriveInfo;

    public IFileSystemWatcherFactory FileSystemWatcher => inner.FileSystemWatcher;

    public IFileVersionInfoFactory FileVersionInfo => inner.FileVersionInfo;

    public IPath Path => inner.Path;

    public IRandomAccess RandomAccess => inner.RandomAccess;

    internal void Writing(string what, string path)
    {
        Faults.Step(what, path);
        RefuseReadOnly(path);
    }

    internal void Changing(string what, string path) => Faults.Step(what, path);

    internal void Deleting(string path)
    {
        Faults.Step("delete", path);
        RefuseReadOnly(path);
    }

    internal void Moving(string what, string source, string destination, bool overwrite)
    {
        Faults.Step(what, source, destination);
        if (Faults.WindowsRules && inner.File.Exists(destination))
        {
            if (!overwrite)
            {
                throw new IOException($"The file '{destination}' already exists.");
            }

            RefuseReadOnly(destination);
        }
    }

    internal void Opening(string path, FileMode mode, FileAccess? access)
    {
        var writes = access is { } given ? given.HasFlag(FileAccess.Write) : true;
        if (writes || mode is FileMode.Append or FileMode.Create or FileMode.CreateNew or FileMode.Truncate)
        {
            Writing("open", path);
        }
    }

    internal void CreatingFolder(string path) => Faults.Step("create folder", path);

    /// <summary>A folder in <see cref="Faults.Links"/> carries the reparse-point flag, as a junction does on Windows.</summary>
    internal FileAttributes Attributes(string path, FileAttributes attributes) => Faults.Full(path) is { } full && Faults.Links.Contains(full) ? attributes | FileAttributes.ReparsePoint : attributes;

    /// <summary>
    /// A non-recursive delete of a link removes the link, not its target: the in-memory disk holds the target's view
    /// under it, which goes with the link. Returns true when it was a link (and is gone).
    /// </summary>
    internal bool DeletedLink(string path, bool recursive)
    {
        var link = Faults.Full(path);
        if (recursive || link is null || !Faults.Links.Contains(link))
        {
            return false;
        }

        Faults.Step("delete link", link);
        foreach (var seen in inner.Directory.EnumerateFiles(link, "*", SearchOption.AllDirectories).ToList())
        {
            inner.File.SetAttributes(seen, FileAttributes.Normal); // only the view through the link goes; the target keeps its flags
        }

        inner.Directory.Delete(link, recursive: true);
        Faults.Links.Forget(link);
        return true;
    }

    internal void DeletingFolder(string path, bool recursive)
    {
        Faults.Step(recursive ? "delete folder and contents" : "delete folder", path);
        if (Faults.WindowsRules && recursive && inner.Directory.Exists(path))
        {
            var held = inner.Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories).FirstOrDefault(IsReadOnly);
            if (held is not null)
            {
                throw new UnauthorizedAccessException($"Access to the path '{held}' is denied.");
            }
        }
    }

    internal void MovingFolder(string source, string destination)
    {
        Faults.Step("move folder", source, destination);
        if (Faults.WindowsRules && (inner.Directory.Exists(destination) || inner.File.Exists(destination)))
        {
            throw new IOException($"Cannot create '{destination}' because a file or directory with the same name already exists.");
        }
    }

    /// <summary>A stream that writes is watched too: each write is an operation (a crash there leaves the file cut short).</summary>
    internal FileSystemStream Watch(FileSystemStream stream, string path) => stream.CanWrite ? new FaultyStream(stream, path, Faults) : new CountingStream(stream, path, Faults);

    private bool IsReadOnly(string path) => inner.File.GetAttributes(path).HasFlag(FileAttributes.ReadOnly);

    private void RefuseReadOnly(string path)
    {
        if (Faults.WindowsRules && inner.File.Exists(path) && IsReadOnly(path))
        {
            throw new UnauthorizedAccessException($"Access to the path '{path}' is denied.");
        }
    }
}

/// <summary>The per-user registry, with each write and delete counted on the same counter as the disk.</summary>
public sealed class FaultyRegistry(IRegistryStore inner, Faults faults) : IRegistryStore
{
    public bool IsSimulated => inner.IsSimulated;

    public string? ReadString(string keyPath, string valueName) => inner.ReadString(keyPath, valueName);

    public RegistryValue ReadValue(string keyPath, string valueName) => inner.ReadValue(keyPath, valueName);

    public string? ReadMachineString(string keyPath, string valueName) => inner.ReadMachineString(keyPath, valueName);

    public void WriteString(string keyPath, string valueName, string value)
    {
        faults.Step("registry write", "registry:" + keyPath + "|" + valueName);
        inner.WriteString(keyPath, valueName, value);
    }

    public void DeleteValue(string keyPath, string valueName)
    {
        faults.Step("registry delete", "registry:" + keyPath + "|" + valueName);
        inner.DeleteValue(keyPath, valueName);
    }
}

/// <summary>A reading stream that adds what is read to <see cref="Faults.BytesRead"/>.</summary>
internal sealed class CountingStream : FileSystemStream
{
    private readonly FileSystemStream inner;
    private readonly Faults faults;

    public CountingStream(FileSystemStream inner, string path, Faults faults)
        : base(inner, path, inner.IsAsync)
    {
        this.inner = inner;
        this.faults = faults;
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        var read = inner.Read(buffer, offset, count);
        faults.BytesRead += read;
        return read;
    }

    public override int Read(Span<byte> buffer)
    {
        var read = inner.Read(buffer);
        faults.BytesRead += read;
        return read;
    }

    public override int ReadByte()
    {
        var read = inner.ReadByte();
        faults.BytesRead += read < 0 ? 0 : 1;
        return read;
    }
}

/// <summary>A writing stream whose every write, and every push to the disk, is a counted operation.</summary>
internal sealed class FaultyStream : FileSystemStream
{
    private readonly FileSystemStream inner;
    private readonly string path;
    private readonly Faults faults;

    public FaultyStream(FileSystemStream inner, string path, Faults faults)
        : base(inner, path, inner.IsAsync)
    {
        this.inner = inner;
        this.path = path;
        this.faults = faults;
    }

    public override void Write(byte[] buffer, int offset, int count)
    {
        faults.Step("write", path);
        inner.Write(buffer, offset, count);
    }

    public override void Write(ReadOnlySpan<byte> buffer)
    {
        faults.Step("write", path);
        inner.Write(buffer);
    }

    public override void WriteByte(byte value)
    {
        faults.Step("write", path);
        inner.WriteByte(value);
    }

    /// <summary>Pushing the content to the disk (FlushFileBuffers, fsync) is an operation of its own: it is asked for, and it can fail.</summary>
    public override void Flush(bool flushToDisk)
    {
        if (flushToDisk)
        {
            faults.Step("flush to disk", path);
        }

        inner.Flush(flushToDisk);
    }
}

internal sealed partial class FaultyFile(IFile inner, FaultyFileSystem owner) : IFile;

internal sealed partial class FaultyDirectory(IDirectory inner, FaultyFileSystem owner) : IDirectory;

internal sealed partial class FaultyFileStreamFactory(IFileStreamFactory inner, FaultyFileSystem owner) : IFileStreamFactory;
