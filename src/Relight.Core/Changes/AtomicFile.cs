using System.IO.Abstractions;

namespace Relight.Core.Changes;

/// <summary>
/// Writes a file so that it is either the old content or the complete new content, never half of
/// one. The new bytes go to a temporary file beside the target, are pushed to the disk, read back
/// and compared, and only then swapped in with a rename. The rename itself is not forced to the disk
/// (no write-through: .NET has none without calling Windows directly); docs/safety.md, "A power cut",
/// says what follows from that (M5e/write-through).
/// </summary>
public static class AtomicFile
{
    /// <summary>The temporary name: always the same, so a leftover from a crash is found and replaced.</summary>
    public const string StagingSuffix = ".relight-new";

    private const int Attempts = 3;

    private static readonly AsyncLocal<bool> NoPauses = new();

    /// <summary>Writes the bytes and returns their fingerprint as found on disk afterwards.</summary>
    /// <exception cref="IOException">The file could not be written, or what was read back differs.</exception>
    public static string Write(IFileSystem files, string path, byte[] bytes)
    {
        var folder = files.Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(folder))
        {
            files.Directory.CreateDirectory(folder);
        }

        var staging = path + StagingSuffix;
        var wanted = GameFiles.Fingerprint(bytes);
        Retry(() =>
        {
            ClearReadOnly(files, staging);
            using (var stream = files.File.Create(staging))
            {
                stream.Write(bytes);
                stream.Flush(true);
            }

            if (GameFiles.Fingerprint(files.File.ReadAllBytes(staging)) != wanted)
            {
                throw new IOException($"{files.Path.GetFileName(path)}: what was written is not what was read back.");
            }

            ClearReadOnly(files, path);
            files.File.Move(staging, path, overwrite: true);
        });

        // Looked at again after the swap: an antivirus program may remove a file a moment after it appears.
        if (!files.File.Exists(path) || GameFiles.Fingerprint(files.File.ReadAllBytes(path)) != wanted)
        {
            throw new IOException($"{files.Path.GetFileName(path)} was removed or changed right after it was written (antivirus?).");
        }

        return wanted;
    }

    /// <summary>Moves a file over another (replacing it, read-only or not), trying again while another program holds it for a moment.</summary>
    public static void Move(IFileSystem files, string source, string destination) => Retry(() =>
    {
        ClearReadOnly(files, destination);
        files.File.Move(source, destination, overwrite: true);
    });

    /// <summary>Deletes a file, clearing a read-only flag first. Does nothing if it is not there.</summary>
    public static void Delete(IFileSystem files, string path)
    {
        if (!files.File.Exists(path))
        {
            return;
        }

        Retry(() =>
        {
            ClearReadOnly(files, path);
            files.File.Delete(path);
        });
    }

    /// <summary>
    /// Deletes a folder and everything in it, clearing read-only flags first: a copy of the saves carries
    /// the flags of the files it was copied from, and Windows will not delete a read-only file (H-C1).
    /// A junction or symbolic link inside it, or the folder itself being one, is deleted as a link: nothing it
    /// points to is looked into, changed or deleted (M5e A3). Does nothing if it is not there.
    /// </summary>
    public static void DeleteFolder(IFileSystem files, string path)
    {
        if (!files.Directory.Exists(path))
        {
            return;
        }

        Retry(() => DeleteTree(files, path));
    }

    /// <summary>True when a file or folder is a reparse point: a junction, a symbolic link (or another redirection).</summary>
    public static bool IsLink(IFileSystem files, string path) =>
        (files.Directory.Exists(path) || files.File.Exists(path)) && files.File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint);

    private static void DeleteTree(IFileSystem files, string path)
    {
        if (files.File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
        {
            files.Directory.Delete(path); // the link itself; Windows never follows it for this
            return;
        }

        foreach (var entry in files.Directory.EnumerateFileSystemEntries(path).ToList())
        {
            var attributes = files.File.GetAttributes(entry);
            if (attributes.HasFlag(FileAttributes.Directory))
            {
                DeleteTree(files, entry);
                continue;
            }

            if (!attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                ClearReadOnly(files, entry); // a link's flags may be its target's: leave them
            }

            files.File.Delete(entry);
        }

        if (files.File.GetAttributes(path).HasFlag(FileAttributes.ReadOnly))
        {
            files.File.SetAttributes(path, FileAttributes.Directory);
        }

        files.Directory.Delete(path);
    }

    /// <summary>Deletes an empty folder (one whose read-only flag may be set). Does nothing if it is not there.</summary>
    public static void DeleteEmptyFolder(IFileSystem files, string path)
    {
        if (!files.Directory.Exists(path))
        {
            return;
        }

        Retry(() =>
        {
            if (files.File.GetAttributes(path).HasFlag(FileAttributes.ReadOnly))
            {
                files.File.SetAttributes(path, FileAttributes.Directory);
            }

            files.Directory.Delete(path);
        });
    }

    private static void ClearReadOnly(IFileSystem files, string path)
    {
        if (files.File.Exists(path) && files.File.GetAttributes(path).HasFlag(FileAttributes.ReadOnly))
        {
            files.File.SetAttributes(path, FileAttributes.Normal);
        }
    }

    /// <summary>
    /// For tests only; the tool never calls it. Until the returned object is disposed, a retry on the
    /// calling flow follows at once instead of after a pause. Nothing else changes: the same attempts,
    /// the same errors. Tests that make a file fail on purpose would otherwise wait 600 ms each time.
    /// </summary>
    internal static IDisposable WithoutRetryPauses()
    {
        var before = NoPauses.Value;
        NoPauses.Value = true;
        return new PauseScope(before);
    }

    /// <summary>Another program (a scanner, an indexer) may hold a file for a moment: try a few times.</summary>
    private static void Retry(Action action)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                action();
                return;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException && attempt < Attempts)
            {
                if (!NoPauses.Value)
                {
                    Thread.Sleep(200 * attempt);
                }
            }
        }
    }

    private sealed class PauseScope(bool before) : IDisposable
    {
        public void Dispose() => NoPauses.Value = before;
    }
}
