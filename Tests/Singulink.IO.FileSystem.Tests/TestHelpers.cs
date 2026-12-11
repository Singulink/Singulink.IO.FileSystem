using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.Json;
using Microsoft.Win32.SafeHandles;

namespace Singulink.IO.FileSystem.Tests;

/// <summary>
/// Helpers shared by the test classes, imported into every test file with <c>global using static</c>.
/// </summary>
internal static class TestHelpers
{
    /// <summary>
    /// Gets the Windows, Unix and universal path formats.
    /// </summary>
    public static IReadOnlyList<PathFormat> Formats { get; } = [PathFormat.Windows, PathFormat.Unix, PathFormat.Universal];

    /// <summary>
    /// Gets the path format with the given name: <c>"Windows"</c>, <c>"Unix"</c> or <c>"Universal"</c>. Any other name throws, so a misspelled data row
    /// fails instead of running in another format.
    /// </summary>
    public static PathFormat GetFormat(string formatName) => formatName switch {
        "Windows" => PathFormat.Windows,
        "Unix" => PathFormat.Unix,
        "Universal" => PathFormat.Universal,
        _ => throw new ArgumentException($"Unknown format '{formatName}'.", nameof(formatName)),
    };

    /// <summary>
    /// Creates an empty directory with the given name in the current directory, deleting it and its contents first if it exists.
    /// </summary>
    public static IAbsoluteDirectoryPath CreateEmptyTestDirectory(string name)
    {
        var testDir = DirectoryPath.GetCurrent() + DirectoryPath.ParseRelative(name);

        if (testDir.Exists)
            testDir.Delete(true);

        testDir.Create();

        return testDir;
    }

    /// <summary>
    /// Deletes the file in such a way that its deletion is pending on Windows: the file stays, and can no longer be opened, until the returned handle
    /// is disposed.
    /// </summary>
    /// <remarks>
    /// Deleting the file while a handle is open on it would not do. Where the file system supports it, Windows then takes the name away at once and
    /// only keeps the data for the handles that are open. A handle that deletes the file when it is closed still deletes it the old way.
    /// </remarks>
    public static SafeFileHandle DeleteAndKeepPending(IAbsoluteFilePath file)
    {
        const FileShare Share = FileShare.ReadWrite | FileShare.Delete;

        var keep = File.OpenHandle(file.PathExport, FileMode.Open, FileAccess.Read, Share);
        File.OpenHandle(file.PathExport, FileMode.Open, FileAccess.Read, Share, FileOptions.DeleteOnClose).Dispose();

        return keep;
    }

    /// <summary>
    /// Deletes the directory, which must be empty, in such a way that its deletion is pending on Windows: it stays, and can no longer be opened, until
    /// the returned handle is disposed.
    /// </summary>
    [SupportedOSPlatform("windows")]
    public static SafeFileHandle DeleteDirectoryAndKeepPending(IAbsoluteDirectoryPath dir)
    {
        const uint Delete = 0x10000;
        const uint ReadAttributes = 0x80;
        const uint OpenExisting = 3;
        const uint BackupSemantics = 0x02000000;
        const uint DeleteOnClose = 0x04000000;
        const FileShare Share = FileShare.ReadWrite | FileShare.Delete;

        // A directory is opened with backup semantics, which File.OpenHandle does not ask for.
        var keep = CreateFile(dir.PathExport, ReadAttributes, Share, 0, OpenExisting, BackupSemantics, 0);
        keep.IsInvalid.ShouldBeFalse();

        var delete = CreateFile(dir.PathExport, Delete, Share, 0, OpenExisting, BackupSemantics | DeleteOnClose, 0);
        delete.IsInvalid.ShouldBeFalse();
        delete.Dispose();

        return keep;
    }

    /// <summary>
    /// Opens a handle on the directory that reads its entries and shares what is given, until the returned handle is disposed.
    /// </summary>
    [SupportedOSPlatform("windows")]
    public static SafeFileHandle OpenDirectory(IAbsoluteDirectoryPath dir, FileShare share)
    {
        const uint ListDirectory = 0x1;
        const uint OpenExisting = 3;
        const uint BackupSemantics = 0x02000000;

        var handle = CreateFile(dir.PathExport, ListDirectory, share, 0, OpenExisting, BackupSemantics, 0);
        handle.IsInvalid.ShouldBeFalse();

        return handle;
    }

    /// <summary>
    /// Denies the current user the given rights to the directory until the returned object is disposed.
    /// </summary>
    [SupportedOSPlatform("windows")]
    public static IDisposable DenyDirectoryRights(IAbsoluteDirectoryPath dir, FileSystemRights rights)
    {
        var user = WindowsIdentity.GetCurrent().User!;
        var dirInfo = new DirectoryInfo(dir.PathDisplay);
        var rule = new FileSystemAccessRule(user, rights, AccessControlType.Deny);

        var security = dirInfo.GetAccessControl();
        security.AddAccessRule(rule);
        dirInfo.SetAccessControl(security);

        return new Restorer(() => {
            var security = dirInfo.GetAccessControl();
            security.RemoveAccessRule(rule);
            dirInfo.SetAccessControl(security);
        });
    }

    [DllImport("kernel32.dll", EntryPoint = "CreateFileW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFile(string name, uint access, FileShare share, nint security, uint disposition, uint flags, nint template);

    /// <summary>
    /// Denies the current user the right to delete the file, which a move needs, until the returned object is disposed. The right to delete a file
    /// comes from the file or from its directory, so it is denied on both, which keeps anything in the directory from being deleted or moved.
    /// </summary>
    [SupportedOSPlatform("windows")]
    public static IDisposable DenyDelete(IAbsoluteFilePath file)
    {
        var user = WindowsIdentity.GetCurrent().User!;
        var fileInfo = new FileInfo(file.PathDisplay);
        var dirInfo = new DirectoryInfo(file.ParentDirectory.PathDisplay);

        var fileRule = new FileSystemAccessRule(user, FileSystemRights.Delete, AccessControlType.Deny);
        var dirRule = new FileSystemAccessRule(user, FileSystemRights.DeleteSubdirectoriesAndFiles, AccessControlType.Deny);

        var dirSecurity = dirInfo.GetAccessControl();
        dirSecurity.AddAccessRule(dirRule);
        dirInfo.SetAccessControl(dirSecurity);

        try
        {
            var fileSecurity = fileInfo.GetAccessControl();
            fileSecurity.AddAccessRule(fileRule);
            fileInfo.SetAccessControl(fileSecurity);
        }
        catch
        {
            Allow();
            throw;
        }

        return new Restorer(() => {
            var fileSecurity = fileInfo.GetAccessControl();
            fileSecurity.RemoveAccessRule(fileRule);
            fileInfo.SetAccessControl(fileSecurity);

            Allow();
        });

        void Allow()
        {
            var security = dirInfo.GetAccessControl();
            security.RemoveAccessRule(dirRule);
            dirInfo.SetAccessControl(security);
        }
    }

    /// <summary>
    /// Returns whether a file is there under a name that parties have just moved it from, or tried to, at the same moment. This is <see
    /// cref="IAbsolutePath.Exists"/> except on Apple platforms, where the listing of the directory is asked for a file with that name.
    /// </summary>
    /// <remarks>
    /// The macOS kernel can go on answering look-ups of the old name of a file that was renamed while other threads looked it up. Measured on macOS 27
    /// (APFS) with four threads that moved one file to four names at the same moment and looked the file up when their rename failed: 9 times in
    /// 1.15 million rounds, <c>lstat</c>, <c>access</c>, <c>open</c> and <c>readlinkat</c> went on finding the old name after the one rename that
    /// succeeded, as the same file as the new name, for the three seconds that it was watched and until that file was deleted, while a rename or a
    /// delete of the old name failed with <c>ENOENT</c>. <see cref="IAbsolutePath.Exists"/> is such a look-up, so it would say now and then that a
    /// file is still there that was moved. The listing of the directory did not have the old name in any of those cases. It says no less than the
    /// look-up does where the look-up is right: the name is there as a file, or it is not.
    /// </remarks>
    public static bool ExistsAfterConcurrentMove(IAbsoluteFilePath file)
    {
        if (!(OperatingSystem.IsMacOS() || OperatingSystem.IsMacCatalyst() || OperatingSystem.IsIOS() || OperatingSystem.IsTvOS()))
            return file.Exists;

        return Directory.EnumerateFiles(file.ParentDirectory.PathExport).Any(path => Path.GetFileName(path) == file.Name);
    }

    /// <summary>
    /// Returns whether a move that may not overwrite refuses an existing destination as part of the rename in the directory, so that of several
    /// parties that move different files to one name exactly one succeeds. Elsewhere the destination is checked before the rename, which two parties
    /// can both get past.
    /// </summary>
    /// <remarks>
    /// That is the case on Windows, on Linux except on file systems that do not support <c>RENAME_NOREPLACE</c>, and on macOS on the file systems
    /// that were found to support <c>RENAME_EXCL</c> (exFAT does not).
    /// </remarks>
    public static bool RenameRefusesExistingDestination(IAbsoluteDirectoryPath dir)
    {
        if (OperatingSystem.IsWindows())
            return true;

        if (OperatingSystem.IsLinux())
            return dir.FileSystem is not ("9p" or "v9fs" or "nfs" or "nfs4" or "fuse" or "fuseblk");

        return OperatingSystem.IsMacOS() && dir.FileSystem is "apfs" or "hfs" or "msdos";
    }

    /// <summary>
    /// Runs the function and gives its result, or returns <see langword="false"/> if it throws <see cref="ArgumentException"/>.
    /// </summary>
    public static bool TryGet<T>(Func<T> func, [MaybeNullWhen(false)] out T result)
    {
        try
        {
            result = func();
            return true;
        }
        catch (ArgumentException)
        {
            result = default;
            return false;
        }
    }

    /// <summary>
    /// Runs the action, or returns <see langword="false"/> and gives the exception if it throws <see cref="ArgumentException"/>.
    /// </summary>
    public static bool TryRun(Action action, out ArgumentException? exception)
    {
        try
        {
            action();
            exception = null;
            return true;
        }
        catch (ArgumentException ex)
        {
            exception = ex;
            return false;
        }
    }

    /// <summary>
    /// Gets the string as a JSON string literal. Not named <c>Json</c>, which would resolve to the <c>Singulink.IO.Json</c> namespace in the tests.
    /// </summary>
    public static string JsonString(string value) => JsonSerializer.Serialize(value);

    private sealed class Restorer(Action restore) : IDisposable
    {
        public void Dispose() => restore();
    }
}
