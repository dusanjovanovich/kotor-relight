using System.IO.Abstractions;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Relight.TestKit;

// The members of the three wrapped interfaces of System.IO.Abstractions (23.1.1), one by one: each
// passes straight through to the wrapped object, and each one that changes the disk first tells
// FaultyFileSystem (which counts it, may fail it, and applies Windows' rules). Written out from the
// interfaces; a package update that adds a member shows up as a build error here.

internal sealed partial class FaultyFile
{
    public IFileSystem FileSystem => owner;

    public void AppendAllBytes(string path, byte[] bytes)
    {
        owner.Writing("appendallbytes", path);
        inner.AppendAllBytes(path, bytes);
    }

    public void AppendAllBytes(string path, ReadOnlySpan<byte> bytes)
    {
        owner.Writing("appendallbytes", path);
        inner.AppendAllBytes(path, bytes);
    }

    public Task AppendAllBytesAsync(string path, byte[] bytes, CancellationToken cancellationToken)
    {
        owner.Writing("appendallbytes", path);
        return inner.AppendAllBytesAsync(path, bytes, cancellationToken);
    }

    public Task AppendAllBytesAsync(string path, ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken)
    {
        owner.Writing("appendallbytes", path);
        return inner.AppendAllBytesAsync(path, bytes, cancellationToken);
    }

    public void AppendAllLines(string path, IEnumerable<string> contents)
    {
        owner.Writing("appendalllines", path);
        inner.AppendAllLines(path, contents);
    }

    public void AppendAllLines(string path, IEnumerable<string> contents, Encoding encoding)
    {
        owner.Writing("appendalllines", path);
        inner.AppendAllLines(path, contents, encoding);
    }

    public Task AppendAllLinesAsync(string path, IEnumerable<string> contents, CancellationToken cancellationToken)
    {
        owner.Writing("appendalllines", path);
        return inner.AppendAllLinesAsync(path, contents, cancellationToken);
    }

    public Task AppendAllLinesAsync(string path, IEnumerable<string> contents, Encoding encoding, CancellationToken cancellationToken)
    {
        owner.Writing("appendalllines", path);
        return inner.AppendAllLinesAsync(path, contents, encoding, cancellationToken);
    }

    public void AppendAllText(string path, string? contents)
    {
        owner.Writing("appendalltext", path);
        inner.AppendAllText(path, contents);
    }

    public void AppendAllText(string path, string? contents, Encoding encoding)
    {
        owner.Writing("appendalltext", path);
        inner.AppendAllText(path, contents, encoding);
    }

    public void AppendAllText(string path, ReadOnlySpan<char> contents)
    {
        owner.Writing("appendalltext", path);
        inner.AppendAllText(path, contents);
    }

    public void AppendAllText(string path, ReadOnlySpan<char> contents, Encoding encoding)
    {
        owner.Writing("appendalltext", path);
        inner.AppendAllText(path, contents, encoding);
    }

    public Task AppendAllTextAsync(string path, string? contents, CancellationToken cancellationToken)
    {
        owner.Writing("appendalltext", path);
        return inner.AppendAllTextAsync(path, contents, cancellationToken);
    }

    public Task AppendAllTextAsync(string path, string? contents, Encoding encoding, CancellationToken cancellationToken)
    {
        owner.Writing("appendalltext", path);
        return inner.AppendAllTextAsync(path, contents, encoding, cancellationToken);
    }

    public Task AppendAllTextAsync(string path, ReadOnlyMemory<char> contents, CancellationToken cancellationToken)
    {
        owner.Writing("appendalltext", path);
        return inner.AppendAllTextAsync(path, contents, cancellationToken);
    }

    public Task AppendAllTextAsync(string path, ReadOnlyMemory<char> contents, Encoding encoding, CancellationToken cancellationToken)
    {
        owner.Writing("appendalltext", path);
        return inner.AppendAllTextAsync(path, contents, encoding, cancellationToken);
    }

    public StreamWriter AppendText(string path)
    {
        owner.Writing("appendtext", path);
        return inner.AppendText(path);
    }

    public void Copy(string sourceFileName, string destFileName)
    {
        owner.Moving("copy", sourceFileName, destFileName, false);
        inner.Copy(sourceFileName, destFileName);
    }

    public void Copy(string sourceFileName, string destFileName, bool overwrite)
    {
        owner.Moving("copy", sourceFileName, destFileName, overwrite);
        inner.Copy(sourceFileName, destFileName, overwrite);
    }

    public FileSystemStream Create(string path)
    {
        owner.Writing("create", path);
        return owner.Watch(inner.Create(path), path);
    }

    public FileSystemStream Create(string path, int bufferSize)
    {
        owner.Writing("create", path);
        return owner.Watch(inner.Create(path, bufferSize), path);
    }

    public FileSystemStream Create(string path, int bufferSize, FileOptions options)
    {
        owner.Writing("create", path);
        return owner.Watch(inner.Create(path, bufferSize, options), path);
    }

    public IFileSystemInfo CreateSymbolicLink(string path, string pathToTarget)
    {
        owner.Changing("createsymboliclink", path);
        return inner.CreateSymbolicLink(path, pathToTarget);
    }

    public StreamWriter CreateText(string path)
    {
        owner.Writing("createtext", path);
        return inner.CreateText(path);
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    public void Decrypt(string path)
    {
        owner.Changing("decrypt", path);
        inner.Decrypt(path);
    }

    public void Delete(string path)
    {
        owner.Deleting(path);
        inner.Delete(path);
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    public void Encrypt(string path)
    {
        owner.Changing("encrypt", path);
        inner.Encrypt(path);
    }

    public bool Exists(string? path) => inner.Exists(path);

    public FileAttributes GetAttributes(string path) => owner.Attributes(path, inner.GetAttributes(path));

    public FileAttributes GetAttributes(SafeFileHandle fileHandle) => inner.GetAttributes(fileHandle);

    public DateTime GetCreationTime(string path) => inner.GetCreationTime(path);

    public DateTime GetCreationTime(SafeFileHandle fileHandle) => inner.GetCreationTime(fileHandle);

    public DateTime GetCreationTimeUtc(string path) => inner.GetCreationTimeUtc(path);

    public DateTime GetCreationTimeUtc(SafeFileHandle fileHandle) => inner.GetCreationTimeUtc(fileHandle);

    public DateTime GetLastAccessTime(string path) => inner.GetLastAccessTime(path);

    public DateTime GetLastAccessTime(SafeFileHandle fileHandle) => inner.GetLastAccessTime(fileHandle);

    public DateTime GetLastAccessTimeUtc(string path) => inner.GetLastAccessTimeUtc(path);

    public DateTime GetLastAccessTimeUtc(SafeFileHandle fileHandle) => inner.GetLastAccessTimeUtc(fileHandle);

    public DateTime GetLastWriteTime(string path) => inner.GetLastWriteTime(path);

    public DateTime GetLastWriteTime(SafeFileHandle fileHandle) => inner.GetLastWriteTime(fileHandle);

    public DateTime GetLastWriteTimeUtc(string path) => inner.GetLastWriteTimeUtc(path);

    public DateTime GetLastWriteTimeUtc(SafeFileHandle fileHandle) => inner.GetLastWriteTimeUtc(fileHandle);

    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public UnixFileMode GetUnixFileMode(string path) => inner.GetUnixFileMode(path);

    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public UnixFileMode GetUnixFileMode(SafeFileHandle fileHandle) => inner.GetUnixFileMode(fileHandle);

    public void Move(string sourceFileName, string destFileName)
    {
        owner.Moving("move", sourceFileName, destFileName, false);
        inner.Move(sourceFileName, destFileName);
    }

    public void Move(string sourceFileName, string destFileName, bool overwrite)
    {
        owner.Moving("move", sourceFileName, destFileName, overwrite);
        inner.Move(sourceFileName, destFileName, overwrite);
    }

    public FileSystemStream Open(string path, FileMode mode)
    {
        owner.Opening(path, mode, null);
        return owner.Watch(inner.Open(path, mode), path);
    }

    public FileSystemStream Open(string path, FileMode mode, FileAccess access)
    {
        owner.Opening(path, mode, access);
        return owner.Watch(inner.Open(path, mode, access), path);
    }

    public FileSystemStream Open(string path, FileMode mode, FileAccess access, FileShare share)
    {
        owner.Opening(path, mode, access);
        return owner.Watch(inner.Open(path, mode, access, share), path);
    }

    public FileSystemStream Open(string path, FileStreamOptions options)
    {
        owner.Opening(path, options.Mode, options.Access);
        return owner.Watch(inner.Open(path, options), path);
    }

    public SafeFileHandle OpenHandle(string path, FileMode mode, FileAccess access, FileShare share, FileOptions options, long preallocationSize)
    {
        owner.Opening(path, mode, access);
        return inner.OpenHandle(path, mode, access, share, options, preallocationSize);
    }

    public FileSystemStream OpenRead(string path) => inner.OpenRead(path);

    public StreamReader OpenText(string path) => inner.OpenText(path);

    public FileSystemStream OpenWrite(string path)
    {
        owner.Writing("openwrite", path);
        return owner.Watch(inner.OpenWrite(path), path);
    }

    public byte[] ReadAllBytes(string path) => inner.ReadAllBytes(path);

    public Task<byte[]> ReadAllBytesAsync(string path, CancellationToken cancellationToken) => inner.ReadAllBytesAsync(path, cancellationToken);

    public string[] ReadAllLines(string path) => inner.ReadAllLines(path);

    public string[] ReadAllLines(string path, Encoding encoding) => inner.ReadAllLines(path, encoding);

    public Task<string[]> ReadAllLinesAsync(string path, CancellationToken cancellationToken) => inner.ReadAllLinesAsync(path, cancellationToken);

    public Task<string[]> ReadAllLinesAsync(string path, Encoding encoding, CancellationToken cancellationToken) => inner.ReadAllLinesAsync(path, encoding, cancellationToken);

    public string ReadAllText(string path) => inner.ReadAllText(path);

    public string ReadAllText(string path, Encoding encoding) => inner.ReadAllText(path, encoding);

    public Task<string> ReadAllTextAsync(string path, CancellationToken cancellationToken) => inner.ReadAllTextAsync(path, cancellationToken);

    public Task<string> ReadAllTextAsync(string path, Encoding encoding, CancellationToken cancellationToken) => inner.ReadAllTextAsync(path, encoding, cancellationToken);

    public IEnumerable<string> ReadLines(string path) => inner.ReadLines(path);

    public IEnumerable<string> ReadLines(string path, Encoding encoding) => inner.ReadLines(path, encoding);

    public IAsyncEnumerable<string> ReadLinesAsync(string path, CancellationToken cancellationToken) => inner.ReadLinesAsync(path, cancellationToken);

    public IAsyncEnumerable<string> ReadLinesAsync(string path, Encoding encoding, CancellationToken cancellationToken) => inner.ReadLinesAsync(path, encoding, cancellationToken);

    public void Replace(string sourceFileName, string destinationFileName, string? destinationBackupFileName)
    {
        owner.Moving("replace", sourceFileName, destinationFileName, true);
        inner.Replace(sourceFileName, destinationFileName, destinationBackupFileName);
    }

    public void Replace(string sourceFileName, string destinationFileName, string? destinationBackupFileName, bool ignoreMetadataErrors)
    {
        owner.Moving("replace", sourceFileName, destinationFileName, true);
        inner.Replace(sourceFileName, destinationFileName, destinationBackupFileName, ignoreMetadataErrors);
    }

    public IFileSystemInfo? ResolveLinkTarget(string linkPath, bool returnFinalTarget) => inner.ResolveLinkTarget(linkPath, returnFinalTarget);

    public void SetAttributes(string path, FileAttributes fileAttributes)
    {
        owner.Changing("setattributes", path);
        inner.SetAttributes(path, fileAttributes);
    }

    public void SetAttributes(SafeFileHandle fileHandle, FileAttributes fileAttributes) => inner.SetAttributes(fileHandle, fileAttributes);

    public void SetCreationTime(string path, DateTime creationTime)
    {
        owner.Changing("setcreationtime", path);
        inner.SetCreationTime(path, creationTime);
    }

    public void SetCreationTime(SafeFileHandle fileHandle, DateTime creationTime) => inner.SetCreationTime(fileHandle, creationTime);

    public void SetCreationTimeUtc(string path, DateTime creationTimeUtc)
    {
        owner.Changing("setcreationtimeutc", path);
        inner.SetCreationTimeUtc(path, creationTimeUtc);
    }

    public void SetCreationTimeUtc(SafeFileHandle fileHandle, DateTime creationTimeUtc) => inner.SetCreationTimeUtc(fileHandle, creationTimeUtc);

    public void SetLastAccessTime(string path, DateTime lastAccessTime)
    {
        owner.Changing("setlastaccesstime", path);
        inner.SetLastAccessTime(path, lastAccessTime);
    }

    public void SetLastAccessTime(SafeFileHandle fileHandle, DateTime lastAccessTime) => inner.SetLastAccessTime(fileHandle, lastAccessTime);

    public void SetLastAccessTimeUtc(string path, DateTime lastAccessTimeUtc)
    {
        owner.Changing("setlastaccesstimeutc", path);
        inner.SetLastAccessTimeUtc(path, lastAccessTimeUtc);
    }

    public void SetLastAccessTimeUtc(SafeFileHandle fileHandle, DateTime lastAccessTimeUtc) => inner.SetLastAccessTimeUtc(fileHandle, lastAccessTimeUtc);

    public void SetLastWriteTime(string path, DateTime lastWriteTime)
    {
        owner.Changing("setlastwritetime", path);
        inner.SetLastWriteTime(path, lastWriteTime);
    }

    public void SetLastWriteTime(SafeFileHandle fileHandle, DateTime lastWriteTime) => inner.SetLastWriteTime(fileHandle, lastWriteTime);

    public void SetLastWriteTimeUtc(string path, DateTime lastWriteTimeUtc)
    {
        owner.Changing("setlastwritetimeutc", path);
        inner.SetLastWriteTimeUtc(path, lastWriteTimeUtc);
    }

    public void SetLastWriteTimeUtc(SafeFileHandle fileHandle, DateTime lastWriteTimeUtc) => inner.SetLastWriteTimeUtc(fileHandle, lastWriteTimeUtc);

    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public void SetUnixFileMode(string path, UnixFileMode mode)
    {
        owner.Changing("setunixfilemode", path);
        inner.SetUnixFileMode(path, mode);
    }

    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public void SetUnixFileMode(SafeFileHandle fileHandle, UnixFileMode mode) => inner.SetUnixFileMode(fileHandle, mode);

    public void WriteAllBytes(string path, byte[] bytes)
    {
        owner.Writing("writeallbytes", path);
        inner.WriteAllBytes(path, bytes);
    }

    public void WriteAllBytes(string path, ReadOnlySpan<byte> bytes)
    {
        owner.Writing("writeallbytes", path);
        inner.WriteAllBytes(path, bytes);
    }

    public Task WriteAllBytesAsync(string path, byte[] bytes, CancellationToken cancellationToken)
    {
        owner.Writing("writeallbytes", path);
        return inner.WriteAllBytesAsync(path, bytes, cancellationToken);
    }

    public Task WriteAllBytesAsync(string path, ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken)
    {
        owner.Writing("writeallbytes", path);
        return inner.WriteAllBytesAsync(path, bytes, cancellationToken);
    }

    public void WriteAllLines(string path, string[] contents)
    {
        owner.Writing("writealllines", path);
        inner.WriteAllLines(path, contents);
    }

    public void WriteAllLines(string path, IEnumerable<string> contents)
    {
        owner.Writing("writealllines", path);
        inner.WriteAllLines(path, contents);
    }

    public void WriteAllLines(string path, string[] contents, Encoding encoding)
    {
        owner.Writing("writealllines", path);
        inner.WriteAllLines(path, contents, encoding);
    }

    public void WriteAllLines(string path, IEnumerable<string> contents, Encoding encoding)
    {
        owner.Writing("writealllines", path);
        inner.WriteAllLines(path, contents, encoding);
    }

    public Task WriteAllLinesAsync(string path, IEnumerable<string> contents, CancellationToken cancellationToken)
    {
        owner.Writing("writealllines", path);
        return inner.WriteAllLinesAsync(path, contents, cancellationToken);
    }

    public Task WriteAllLinesAsync(string path, IEnumerable<string> contents, Encoding encoding, CancellationToken cancellationToken)
    {
        owner.Writing("writealllines", path);
        return inner.WriteAllLinesAsync(path, contents, encoding, cancellationToken);
    }

    public void WriteAllText(string path, string? contents)
    {
        owner.Writing("writealltext", path);
        inner.WriteAllText(path, contents);
    }

    public void WriteAllText(string path, string? contents, Encoding encoding)
    {
        owner.Writing("writealltext", path);
        inner.WriteAllText(path, contents, encoding);
    }

    public void WriteAllText(string path, ReadOnlySpan<char> contents)
    {
        owner.Writing("writealltext", path);
        inner.WriteAllText(path, contents);
    }

    public void WriteAllText(string path, ReadOnlySpan<char> contents, Encoding encoding)
    {
        owner.Writing("writealltext", path);
        inner.WriteAllText(path, contents, encoding);
    }

    public Task WriteAllTextAsync(string path, string? contents, CancellationToken cancellationToken)
    {
        owner.Writing("writealltext", path);
        return inner.WriteAllTextAsync(path, contents, cancellationToken);
    }

    public Task WriteAllTextAsync(string path, string? contents, Encoding encoding, CancellationToken cancellationToken)
    {
        owner.Writing("writealltext", path);
        return inner.WriteAllTextAsync(path, contents, encoding, cancellationToken);
    }

    public Task WriteAllTextAsync(string path, ReadOnlyMemory<char> contents, CancellationToken cancellationToken)
    {
        owner.Writing("writealltext", path);
        return inner.WriteAllTextAsync(path, contents, cancellationToken);
    }

    public Task WriteAllTextAsync(string path, ReadOnlyMemory<char> contents, Encoding encoding, CancellationToken cancellationToken)
    {
        owner.Writing("writealltext", path);
        return inner.WriteAllTextAsync(path, contents, encoding, cancellationToken);
    }
}

internal sealed partial class FaultyDirectory
{
    public IFileSystem FileSystem => owner;

    public IDirectoryInfo CreateDirectory(string path)
    {
        owner.CreatingFolder(path);
        return inner.CreateDirectory(path);
    }

    public IDirectoryInfo CreateDirectory(string path, UnixFileMode unixCreateMode)
    {
        owner.CreatingFolder(path);
        return inner.CreateDirectory(path, unixCreateMode);
    }

    public IFileSystemInfo CreateSymbolicLink(string path, string pathToTarget)
    {
        owner.Changing("createsymboliclink", path);
        return inner.CreateSymbolicLink(path, pathToTarget);
    }

    public IDirectoryInfo CreateTempSubdirectory(string? prefix) => inner.CreateTempSubdirectory(prefix);

    public void Delete(string path)
    {
        if (owner.DeletedLink(path, recursive: false))
        {
            return;
        }

        owner.DeletingFolder(path, false);
        inner.Delete(path);
    }

    public void Delete(string path, bool recursive)
    {
        if (owner.DeletedLink(path, recursive))
        {
            return;
        }

        owner.DeletingFolder(path, recursive);
        inner.Delete(path, recursive);
    }

    public IEnumerable<string> EnumerateDirectories(string path) => inner.EnumerateDirectories(path);

    public IEnumerable<string> EnumerateDirectories(string path, string searchPattern) => inner.EnumerateDirectories(path, searchPattern);

    public IEnumerable<string> EnumerateDirectories(string path, string searchPattern, SearchOption searchOption) => inner.EnumerateDirectories(path, searchPattern, searchOption);

    public IEnumerable<string> EnumerateDirectories(string path, string searchPattern, EnumerationOptions enumerationOptions) => inner.EnumerateDirectories(path, searchPattern, enumerationOptions);

    public IEnumerable<string> EnumerateFiles(string path) =>
        owner.Faults.Unreadable.Contains(path) ? throw new UnauthorizedAccessException($"Simulated: access to the path '{path}' is denied.") : inner.EnumerateFiles(path);

    public IEnumerable<string> EnumerateFiles(string path, string searchPattern) =>
        owner.Faults.Unreadable.Contains(path) ? throw new UnauthorizedAccessException($"Simulated: access to the path '{path}' is denied.") : inner.EnumerateFiles(path, searchPattern);

    public IEnumerable<string> EnumerateFiles(string path, string searchPattern, SearchOption searchOption) => inner.EnumerateFiles(path, searchPattern, searchOption);

    public IEnumerable<string> EnumerateFiles(string path, string searchPattern, EnumerationOptions enumerationOptions) => inner.EnumerateFiles(path, searchPattern, enumerationOptions);

    public IEnumerable<string> EnumerateFileSystemEntries(string path) => inner.EnumerateFileSystemEntries(path);

    public IEnumerable<string> EnumerateFileSystemEntries(string path, string searchPattern) => inner.EnumerateFileSystemEntries(path, searchPattern);

    public IEnumerable<string> EnumerateFileSystemEntries(string path, string searchPattern, SearchOption searchOption) => inner.EnumerateFileSystemEntries(path, searchPattern, searchOption);

    public IEnumerable<string> EnumerateFileSystemEntries(string path, string searchPattern, EnumerationOptions enumerationOptions) => inner.EnumerateFileSystemEntries(path, searchPattern, enumerationOptions);

    public bool Exists(string? path) => inner.Exists(path);

    public DateTime GetCreationTime(string path) => inner.GetCreationTime(path);

    public DateTime GetCreationTimeUtc(string path) => inner.GetCreationTimeUtc(path);

    public string GetCurrentDirectory() => inner.GetCurrentDirectory();

    public string[] GetDirectories(string path) => inner.GetDirectories(path);

    public string[] GetDirectories(string path, string searchPattern) => inner.GetDirectories(path, searchPattern);

    public string[] GetDirectories(string path, string searchPattern, SearchOption searchOption) => inner.GetDirectories(path, searchPattern, searchOption);

    public string[] GetDirectories(string path, string searchPattern, EnumerationOptions enumerationOptions) => inner.GetDirectories(path, searchPattern, enumerationOptions);

    public string GetDirectoryRoot(string path) => inner.GetDirectoryRoot(path);

    public string[] GetFiles(string path) => inner.GetFiles(path);

    public string[] GetFiles(string path, string searchPattern) => inner.GetFiles(path, searchPattern);

    public string[] GetFiles(string path, string searchPattern, SearchOption searchOption) => inner.GetFiles(path, searchPattern, searchOption);

    public string[] GetFiles(string path, string searchPattern, EnumerationOptions enumerationOptions) => inner.GetFiles(path, searchPattern, enumerationOptions);

    public string[] GetFileSystemEntries(string path) => inner.GetFileSystemEntries(path);

    public string[] GetFileSystemEntries(string path, string searchPattern) => inner.GetFileSystemEntries(path, searchPattern);

    public string[] GetFileSystemEntries(string path, string searchPattern, SearchOption searchOption) => inner.GetFileSystemEntries(path, searchPattern, searchOption);

    public string[] GetFileSystemEntries(string path, string searchPattern, EnumerationOptions enumerationOptions) => inner.GetFileSystemEntries(path, searchPattern, enumerationOptions);

    public DateTime GetLastAccessTime(string path) => inner.GetLastAccessTime(path);

    public DateTime GetLastAccessTimeUtc(string path) => inner.GetLastAccessTimeUtc(path);

    public DateTime GetLastWriteTime(string path) => inner.GetLastWriteTime(path);

    public DateTime GetLastWriteTimeUtc(string path) => inner.GetLastWriteTimeUtc(path);

    public string[] GetLogicalDrives() => inner.GetLogicalDrives();

    public IDirectoryInfo? GetParent(string path) => inner.GetParent(path);

    public void Move(string sourceDirName, string destDirName)
    {
        owner.MovingFolder(sourceDirName, destDirName);
        inner.Move(sourceDirName, destDirName);
    }

    public IFileSystemInfo? ResolveLinkTarget(string linkPath, bool returnFinalTarget) => inner.ResolveLinkTarget(linkPath, returnFinalTarget);

    public void SetCreationTime(string path, DateTime creationTime)
    {
        owner.Changing("setcreationtime", path);
        inner.SetCreationTime(path, creationTime);
    }

    public void SetCreationTimeUtc(string path, DateTime creationTimeUtc)
    {
        owner.Changing("setcreationtimeutc", path);
        inner.SetCreationTimeUtc(path, creationTimeUtc);
    }

    public void SetCurrentDirectory(string path) => inner.SetCurrentDirectory(path);

    public void SetLastAccessTime(string path, DateTime lastAccessTime)
    {
        owner.Changing("setlastaccesstime", path);
        inner.SetLastAccessTime(path, lastAccessTime);
    }

    public void SetLastAccessTimeUtc(string path, DateTime lastAccessTimeUtc)
    {
        owner.Changing("setlastaccesstimeutc", path);
        inner.SetLastAccessTimeUtc(path, lastAccessTimeUtc);
    }

    public void SetLastWriteTime(string path, DateTime lastWriteTime)
    {
        owner.Changing("setlastwritetime", path);
        inner.SetLastWriteTime(path, lastWriteTime);
    }

    public void SetLastWriteTimeUtc(string path, DateTime lastWriteTimeUtc)
    {
        owner.Changing("setlastwritetimeutc", path);
        inner.SetLastWriteTimeUtc(path, lastWriteTimeUtc);
    }
}

internal sealed partial class FaultyFileStreamFactory
{
    public IFileSystem FileSystem => owner;

    public FileSystemStream New(SafeFileHandle handle, FileAccess access) => inner.New(handle, access);

    public FileSystemStream New(SafeFileHandle handle, FileAccess access, int bufferSize) => inner.New(handle, access, bufferSize);

    public FileSystemStream New(SafeFileHandle handle, FileAccess access, int bufferSize, bool isAsync) => inner.New(handle, access, bufferSize, isAsync);

    public FileSystemStream New(string path, FileMode mode)
    {
        owner.Opening(path, mode, null);
        return owner.Watch(inner.New(path, mode), path);
    }

    public FileSystemStream New(string path, FileMode mode, FileAccess access)
    {
        owner.Opening(path, mode, access);
        return owner.Watch(inner.New(path, mode, access), path);
    }

    public FileSystemStream New(string path, FileMode mode, FileAccess access, FileShare share)
    {
        owner.Opening(path, mode, access);
        return owner.Watch(inner.New(path, mode, access, share), path);
    }

    public FileSystemStream New(string path, FileMode mode, FileAccess access, FileShare share, int bufferSize)
    {
        owner.Opening(path, mode, access);
        return owner.Watch(inner.New(path, mode, access, share, bufferSize), path);
    }

    public FileSystemStream New(string path, FileMode mode, FileAccess access, FileShare share, int bufferSize, bool useAsync)
    {
        owner.Opening(path, mode, access);
        return owner.Watch(inner.New(path, mode, access, share, bufferSize, useAsync), path);
    }

    public FileSystemStream New(string path, FileMode mode, FileAccess access, FileShare share, int bufferSize, FileOptions options)
    {
        owner.Opening(path, mode, access);
        return owner.Watch(inner.New(path, mode, access, share, bufferSize, options), path);
    }

    public FileSystemStream New(string path, FileStreamOptions options)
    {
        owner.Opening(path, options.Mode, options.Access);
        return owner.Watch(inner.New(path, options), path);
    }

    public FileSystemStream Wrap(FileStream fileStream) => inner.Wrap(fileStream);
}

