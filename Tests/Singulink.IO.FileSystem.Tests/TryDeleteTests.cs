using System.Diagnostics;

namespace Singulink.IO.FileSystem.Tests;

/// <summary>
/// Tests the results of <see cref="IAbsoluteFilePath.TryDelete"/>, what it still throws, and that it allocates nothing. They run against the Windows
/// implementation on Windows and the Unix one elsewhere.
/// </summary>
[PrefixTestClass]
public class TryDeleteTests
{
    private const string TestDirName = "_test_trydelete";

    // The number of times that MeasureAllocations calls what it measures.
    private const int MeasuredCalls = 60;

    // The HResult of the exception that Windows reports access denied with.
    private const int AccessDenied = unchecked((int)0x80070005);

    // The HResult of the IOException that Windows reports a sharing violation with.
    private const int SharingViolation = unchecked((int)0x80070020);

    // The HResults of FileNotFoundException and DirectoryNotFoundException, which are the same on every platform.
    private const int FileNotFound = unchecked((int)0x80070002);
    private const int PathNotFound = unchecked((int)0x80070003);

    private static readonly byte[] Content = [1, 2, 3, 4, 5];

    private static IAbsoluteFilePath CreateFile(IAbsoluteDirectoryPath dir, string name)
    {
        var file = dir.CombineFile(name);

        using (var stream = file.OpenStream(FileMode.CreateNew, FileAccess.Write))
            stream.Write(Content);

        return file;
    }

    private static byte[] ReadFile(IAbsoluteFilePath file)
    {
        using var stream = file.OpenStream(FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        byte[] content = new byte[stream.Length];
        stream.ReadExactly(content);

        return content;
    }

    /// <summary>
    /// Gets a file path that points to an existing directory, by trimming the trailing separator.
    /// </summary>
    private static IAbsoluteFilePath AsFile(IAbsoluteDirectoryPath dir) => FilePath.ParseAbsolute(dir.PathExport.AsSpan().TrimEnd(['\\', '/']));

    private static bool TryCreateSymbolicLink(IAbsoluteFilePath link, string target, bool toDirectory = false)
    {
        try
        {
            if (toDirectory)
                Directory.CreateSymbolicLink(link.PathExport, target);
            else
                File.CreateSymbolicLink(link.PathExport, target);

            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException && OperatingSystem.IsWindows())
        {
            // Creating a symbolic link on Windows needs a privilege or developer mode.
            return false;
        }
    }

    // ---- Deleted ----

    [TestMethod]
    public void Deletes()
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        var file = CreateFile(dir, "test.file");

        file.TryDelete().Status.ShouldBe(FileDeleteStatus.Deleted);

        file.Exists.ShouldBeFalse();
        dir.IsEmpty.ShouldBeTrue();
    }

    [TestMethod]
    public void SymbolicLink_DeletesLinkAndNotTarget()
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        var target = CreateFile(dir, "target.file");
        var link = dir.CombineFile("link.file");

        if (!TryCreateSymbolicLink(link, target.PathExport))
            return;

        link.TryDelete().Status.ShouldBe(FileDeleteStatus.Deleted);

        link.State.ShouldBe(EntryState.ParentExists);
        ReadFile(target).ShouldBe(Content);
    }

    [TestMethod]
    public void SymbolicLinkWithoutTarget_IsDeleted()
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        var link = dir.CombineFile("link.file");

        if (!TryCreateSymbolicLink(link, dir.CombineFile("missing_target.file").PathExport))
            return;

        link.TryDelete().Status.ShouldBe(FileDeleteStatus.Deleted);

        link.TryDelete().Status.ShouldBe(FileDeleteStatus.NotFound);
        dir.IsEmpty.ShouldBeTrue();
    }

    [TestMethod]
    public void SymbolicLinkToDirectory_IsADirectoryOnWindowsAndDeletedOnUnix()
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        var targetDir = dir.CombineDirectory("target_dir");
        var link = dir.CombineFile("link");
        targetDir.Create();

        if (!TryCreateSymbolicLink(link, targetDir.PathExport, toDirectory: true))
            return;

        if (OperatingSystem.IsWindows())
        {
            // A link to a directory is a directory on Windows, which DeleteFile does not delete, and Delete() throws the same.
            Should.Throw<IOException>(() => link.TryDelete())
                .ShouldBeOfType<IOException>()
                .Message.ShouldBe($"The path '{link.PathDisplay}' points to a directory, not a file.");

            Should.Throw<IOException>(() => link.Delete()).ShouldBeOfType<IOException>();
            Directory.Exists(link.PathExport).ShouldBeTrue();
        }
        else
        {
            // unlink removes the link, which is what Delete() does as well.
            link.TryDelete().Status.ShouldBe(FileDeleteStatus.Deleted);
            Directory.Exists(link.PathExport).ShouldBeFalse();
        }

        targetDir.Exists.ShouldBeTrue();
    }

    [TestMethod]
    public void OpenWithDeleteSharing_IsDeleted()
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        var file = CreateFile(dir, "test.file");

        using (var stream = file.OpenStream(FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        {
            file.TryDelete().Status.ShouldBe(FileDeleteStatus.Deleted);

            // The handle still reads the data, wherever the file system keeps it for now.
            byte[] read = new byte[Content.Length];
            stream.ReadExactly(read);
            read.ShouldBe(Content);
        }

        file.Exists.ShouldBeFalse();
    }

    [TestMethod]
    public void OpenWithoutDeleteSharing_IsDeletedOnUnix()
    {
        if (OperatingSystem.IsWindows())
            return;

        var dir = CreateEmptyTestDirectory(TestDirName);
        var file = CreateFile(dir, "test.file");

        // Open handles never keep a file from being deleted on Unix.
        using (file.OpenStream(FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            file.TryDelete().Status.ShouldBe(FileDeleteStatus.Deleted);

        file.Exists.ShouldBeFalse();
    }

    [TestMethod]
    public void ReadOnlyFile_IsDeletedOnUnix()
    {
        if (OperatingSystem.IsWindows())
            return;

        var dir = CreateEmptyTestDirectory(TestDirName);
        var file = CreateFile(dir, "test.file");
        file.IsReadOnly = true;

        // Deleting a file needs permission to write its directory, not the file.
        file.TryDelete().Status.ShouldBe(FileDeleteStatus.Deleted);
        file.Exists.ShouldBeFalse();
    }

    [TestMethod]
    public void NonAsciiAndLongPaths_DeleteAndReport()
    {
        var testDir = CreateEmptyTestDirectory(TestDirName);
        var dir = testDir;

        // Longer than the Windows MAX_PATH (260 characters) and than the buffers that the paths are converted to UTF-8 in on Unix.
        for (int i = 0; i < 8; i++)
            dir = dir.CombineDirectory($"{i}_{new string('d', 50)}_\u00E9");

        try
        {
            dir.Create();
            var file = CreateFile(dir, "donn\u00E9es \u65E5\u672C\u8A9E.file");

            file.TryDelete().Status.ShouldBe(FileDeleteStatus.Deleted);
            file.TryDelete().Status.ShouldBe(FileDeleteStatus.NotFound);
            dir.CombineDirectory("\u00E9t\u00E9 \u590F").CombineFile(file.Name).TryDelete().Status.ShouldBe(FileDeleteStatus.DirectoryNotFound);
        }
        finally
        {
            // Don't leave paths behind that tools without long path support fail on.
            testDir.Delete(recursive: true);
        }
    }

    // ---- Not found ----

    [TestMethod]
    public void MissingFile_ReturnsNotFound()
    {
        var dir = CreateEmptyTestDirectory(TestDirName);

        dir.CombineFile("missing.file").TryDelete().Status.ShouldBe(FileDeleteStatus.NotFound);
    }

    [TestMethod]
    public void DeletedAlready_ReturnsNotFound()
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        var file = CreateFile(dir, "test.file");

        file.TryDelete().Status.ShouldBe(FileDeleteStatus.Deleted);
        file.TryDelete().Status.ShouldBe(FileDeleteStatus.NotFound);
    }

    // ---- Directory not found ----

    [TestMethod]
    public void MissingParent_ReturnsDirectoryNotFound()
    {
        var dir = CreateEmptyTestDirectory(TestDirName);

        dir.CombineDirectory("missing_dir").CombineFile("missing.file").TryDelete().Status.ShouldBe(FileDeleteStatus.DirectoryNotFound);
        dir.IsEmpty.ShouldBeTrue();
    }

    [TestMethod]
    public void MissingGrandparent_ReturnsDirectoryNotFound()
    {
        var dir = CreateEmptyTestDirectory(TestDirName);

        dir.CombineDirectory("missing_dir").CombineDirectory("missing_subdir").CombineFile("missing.file").TryDelete()
            .Status.ShouldBe(FileDeleteStatus.DirectoryNotFound);
    }

    [TestMethod]
    public void ParentIsFile_ReturnsDirectoryNotFound()
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        var file = CreateFile(dir, "existing.file");
        var inFile = FilePath.ParseAbsolute(file.PathExport + dir.PathFormat.Separator + "missing.file", PathOptions.None);

        inFile.TryDelete().Status.ShouldBe(FileDeleteStatus.DirectoryNotFound);

        ReadFile(file).ShouldBe(Content);
    }

    [TestMethod]
    public void MissingVolume_ReturnsDirectoryNotFound()
    {
        if (!OperatingSystem.IsWindows())
            return;

        var drives = DriveInfo.GetDrives().Select(d => char.ToUpperInvariant(d.Name[0])).ToHashSet();
        char letter = "ZYXWVUTSRQPONMLKJIHGFED".FirstOrDefault(c => !drives.Contains(c));

        if (letter is '\0')
            return;

        FilePath.ParseAbsolute($@"{letter}:\missing.file").TryDelete().Status.ShouldBe(FileDeleteStatus.DirectoryNotFound);
        FilePath.ParseAbsolute($@"{letter}:\dir\missing.file").TryDelete().Status.ShouldBe(FileDeleteStatus.DirectoryNotFound);
    }

    // ---- In use (Windows) ----

    [TestMethod]
    [DataRow(FileShare.None)]
    [DataRow(FileShare.ReadWrite)]
    public void OpenWithoutDeleteSharing_ReturnsInUseOnWindows(FileShare share)
    {
        if (!OperatingSystem.IsWindows())
            return;

        var dir = CreateEmptyTestDirectory(TestDirName);
        var file = CreateFile(dir, "test.file");

        using (file.OpenStream(FileMode.Open, FileAccess.Read, share))
        {
            file.TryDelete().Status.ShouldBe(FileDeleteStatus.InUse);
            file.Exists.ShouldBeTrue();
        }

        // A caller that tries again once the handle is closed deletes the file.
        file.TryDelete().Status.ShouldBe(FileDeleteStatus.Deleted);
        file.Exists.ShouldBeFalse();
    }

    [TestMethod]
    public void DeletePending_ReturnsDeletePendingOnWindows()
    {
        if (!OperatingSystem.IsWindows())
            return;

        var dir = CreateEmptyTestDirectory(TestDirName);
        var file = CreateFile(dir, "test.file");

        using (DeleteAndKeepPending(file))
        {
            // The file was deleted and stays until the handle is closed. Windows reports that as access denied, which is not what is wrong.
            // That is not the file being in use: nothing is left to do, since the deletion completes when the handle is closed.
            file.Exists.ShouldBeTrue();
            file.TryDelete().Status.ShouldBe(FileDeleteStatus.DeletePending);
            file.Exists.ShouldBeTrue();
        }

        // The deletion completes by itself once the handle is closed, so a caller that tries again finds the file gone.
        file.Exists.ShouldBeFalse();
        file.TryDelete().Status.ShouldBe(FileDeleteStatus.NotFound);
    }

    // ---- Still thrown ----

    [TestMethod]
    public void PathIsDirectory_ThrowsIOException()
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        var subdir = dir.CombineDirectory("existing_dir");
        subdir.Create();

        var file = AsFile(subdir);

        Should.Throw<IOException>(() => file.TryDelete())
            .ShouldBeOfType<IOException>()
            .Message.ShouldBe($"The path '{file.PathDisplay}' points to a directory, not a file.");

        subdir.Exists.ShouldBeTrue();
    }

    [TestMethod]
    public void ReadOnlyFile_ThrowsUnauthorizedOnWindows()
    {
        if (!OperatingSystem.IsWindows())
            return;

        var dir = CreateEmptyTestDirectory(TestDirName);
        var file = CreateFile(dir, "test.file");
        file.IsReadOnly = true;

        try
        {
            // Delete() does not clear the read-only attribute either: it throws the same.
            Should.Throw<UnauthorizedIOAccessException>(() => file.TryDelete()).HResult.ShouldBe(AccessDenied);
            Should.Throw<UnauthorizedIOAccessException>(() => file.Delete());
            file.Exists.ShouldBeTrue();
        }
        finally
        {
            // A read-only file would keep the test directory from being deleted on Windows.
            file.IsReadOnly = false;
        }

        file.TryDelete().Status.ShouldBe(FileDeleteStatus.Deleted);
    }

    [TestMethod]
    public void DeleteDenied_ThrowsUnauthorizedOnWindows()
    {
        if (!OperatingSystem.IsWindows())
            return;

        var dir = CreateEmptyTestDirectory(TestDirName);
        var deniedDir = dir.CombineDirectory("denied_dir");
        deniedDir.Create();

        var file = CreateFile(deniedDir, "test.file");

        // Access really is denied here and nothing is being deleted, so it is a failure and not one of the results.
        using (DenyDelete(file))
        {
            Should.Throw<UnauthorizedIOAccessException>(() => file.TryDelete()).HResult.ShouldBe(AccessDenied);
            ReadFile(file).ShouldBe(Content);
        }

        file.TryDelete().Status.ShouldBe(FileDeleteStatus.Deleted);
    }

    [TestMethod]
    public void DirectoryNotWritable_ThrowsUnauthorizedOnUnix()
    {
        if (OperatingSystem.IsWindows() || Environment.UserName is "root")
            return;

        var dir = CreateEmptyTestDirectory(TestDirName);
        var lockedDir = dir.CombineDirectory("locked_dir");
        lockedDir.Create();

        var file = CreateFile(lockedDir, "test.file");
        File.SetUnixFileMode(lockedDir.PathExport, UnixFileMode.UserRead | UnixFileMode.UserExecute);

        try
        {
            Should.Throw<UnauthorizedIOAccessException>(() => file.TryDelete());

            // A missing file is still told apart, since looking for it needs no permission to write.
            lockedDir.CombineFile("missing.file").TryDelete().Status.ShouldBe(FileDeleteStatus.NotFound);
        }
        finally
        {
            File.SetUnixFileMode(lockedDir.PathExport, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        ReadFile(file).ShouldBe(Content);
    }

    [TestMethod]
    public void DirectoryNotReadable_StillSaysWhatIsMissingOnUnix()
    {
        if (OperatingSystem.IsWindows())
            return;

        var dir = CreateEmptyTestDirectory(TestDirName);
        var writeOnlyDir = dir.CombineDirectory("write_only_dir");
        writeOnlyDir.Create();

        var file = CreateFile(writeOnlyDir, "test.file");

        // A file can be deleted from a directory with write and search permission. Looking for a name in it needs no more, but opening it does.
        File.SetUnixFileMode(writeOnlyDir.PathExport, UnixFileMode.UserWrite | UnixFileMode.UserExecute);

        try
        {
            // The permissions do not hold the superuser back, so this then runs like every other test.
            writeOnlyDir.CombineFile("missing.file").TryDelete().Status.ShouldBe(FileDeleteStatus.NotFound);
            writeOnlyDir.CombineDirectory("missing_dir").CombineFile("missing.file").TryDelete().Status.ShouldBe(FileDeleteStatus.DirectoryNotFound);

            file.TryDelete().Status.ShouldBe(FileDeleteStatus.Deleted);
            file.TryDelete().Status.ShouldBe(FileDeleteStatus.NotFound);
        }
        finally
        {
            File.SetUnixFileMode(writeOnlyDir.PathExport, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    [TestMethod]
    public void DirectoryNotSearchable_ThrowsOnUnix()
    {
        if (OperatingSystem.IsWindows() || Environment.UserName is "root")
            return;

        var dir = CreateEmptyTestDirectory(TestDirName);
        var noAccessDir = dir.CombineDirectory("no_access_dir");
        noAccessDir.Create();

        var file = CreateFile(noAccessDir, "test.file");
        File.SetUnixFileMode(noAccessDir.PathExport, UnixFileMode.None);

        try
        {
            // Whether the file is there cannot be found out, so nothing is concluded.
            Should.Throw<UnauthorizedIOAccessException>(() => file.TryDelete());
            Should.Throw<UnauthorizedIOAccessException>(() => noAccessDir.CombineFile("missing.file").TryDelete());
        }
        finally
        {
            File.SetUnixFileMode(noAccessDir.PathExport, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        ReadFile(file).ShouldBe(Content);
    }

    [TestMethod]
    public void OtherPlatformFormat_Throws()
    {
        var format = OperatingSystem.IsWindows() ? PathFormat.Unix : PathFormat.Windows;
        string otherDir = OperatingSystem.IsWindows() ? "/data/" : @"C:\data\";

        Should.Throw<InvalidOperationException>(() => FilePath.ParseAbsolute(otherDir + "test.file", format).TryDelete());
    }

    // ---- The exception for a status ----

    [TestMethod]
    public void ThrowIfFailed_IsWhatDeleteThrows()
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        var missing = dir.CombineFile("missing.file");
        var inMissingDir = dir.CombineDirectory("missing_dir").CombineFile("test.file");
        var file = CreateFile(dir, "test.file");

        var notFound = Check(missing, FileDeleteStatus.NotFound).ShouldBeOfType<FileNotFoundException>();
        notFound.FileName.ShouldBe(missing.PathDisplay);
        notFound.Message.ShouldBe($"Could not find file '{missing.PathDisplay}'.");

        Check(inMissingDir, FileDeleteStatus.DirectoryNotFound).ShouldBeOfType<DirectoryNotFoundException>()
            .Message.ShouldBe($"Could not find directory '{inMissingDir.ParentDirectory.PathDisplay}'.");

        if (OperatingSystem.IsWindows())
        {
            using (file.OpenStream(FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                var inUse = Check(file, FileDeleteStatus.InUse).ShouldBeOfType<IOException>();
                inUse.HResult.ShouldBe(SharingViolation);

                // Delete() throws the same whether or not it ignores a file that is not found.
                Should.Throw<IOException>(() => file.Delete()).Message.ShouldBe(inUse.Message);
            }

            using (DeleteAndKeepPending(file))
            {
                var pending = Check(file, FileDeleteStatus.DeletePending).ShouldBeOfType<FileDeletePendingException>();
                pending.HResult.ShouldBe(SharingViolation);
                pending.Message.ShouldBe($"The file '{file.PathDisplay}' is being deleted: it stays until the handles that are open on it are closed.");
            }
        }

        // Gets the result of the delete and the exception that it throws, which is the one that Delete() throws for the same when it does not ignore
        // a file that is not found: type, message and HResult. Delete() is not built on this, so the two are compared for real.
        IOException Check(IAbsoluteFilePath path, FileDeleteStatus expected)
        {
            var result = path.TryDelete();
            result.Status.ShouldBe(expected);
            result.ToString().ShouldBe(expected.ToString());

            var exception = Should.Throw<IOException>(result.ThrowIfFailed);
            var thrown = Should.Throw<IOException>(() => path.Delete(ignoreNotFound: false));

            exception.GetType().ShouldBe(thrown.GetType());
            exception.Message.ShouldBe(thrown.Message);
            exception.HResult.ShouldBe(thrown.HResult);
            (exception as FileNotFoundException)?.FileName.ShouldBe(((FileNotFoundException)thrown).FileName);

            return exception;
        }
    }

    [TestMethod]
    public void ThrowIfFailed_Deleted_DoesNotThrow()
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        var file = CreateFile(dir, "test.file");

        var result = file.TryDelete();
        result.Status.ShouldBe(FileDeleteStatus.Deleted);
        result.ToString().ShouldBe("Deleted");
        result.ThrowIfFailed();

        file.Exists.ShouldBeFalse();
    }

    [TestMethod]
    public void Default_IsDeletedAndDoesNotThrow()
    {
        FileDeleteResult result = default;

        result.Status.ShouldBe(FileDeleteStatus.Deleted);
        result.ToString().ShouldBe("Deleted");
        result.ThrowIfFailed();
    }

    [TestMethod]
    public void ThrowIfFailed_EveryStatus_ThrowsItsException()
    {
        var file = CreateEmptyTestDirectory(TestDirName).CombineFile("test.file");

        // Every status on every platform, those of Windows only included: the exception is built from the status and the path alone.
        foreach (var status in Enum.GetValues<FileDeleteStatus>())
        {
            var result = new FileDeleteResult(status, file);
            result.Status.ShouldBe(status);
            result.ToString().ShouldBe(status.ToString());

            if (status is FileDeleteStatus.Deleted)
            {
                result.ThrowIfFailed();
                continue;
            }

            var exception = Should.Throw<IOException>(result.ThrowIfFailed);

            (Type Type, int HResult) expected = status switch {
                FileDeleteStatus.NotFound => (typeof(FileNotFoundException), FileNotFound),
                FileDeleteStatus.DirectoryNotFound => (typeof(DirectoryNotFoundException), PathNotFound),
                FileDeleteStatus.InUse => (typeof(IOException), SharingViolation),
                FileDeleteStatus.DeletePending => (typeof(FileDeletePendingException), SharingViolation),
                _ => throw new UnreachableException(),
            };

            exception.GetType().ShouldBe(expected.Type, status.ToString());
            exception.HResult.ShouldBe(expected.HResult, status.ToString());
        }
    }

    [TestMethod]
    public void ThrowIfFailed_StatusesOfWindowsOnly_AreSharingViolationsEverywhere()
    {
        var file = CreateEmptyTestDirectory(TestDirName).CombineFile("test.file");

        // They do not occur on Unix, and their exception there is the one of Windows all the same.
        var inUse = Should.Throw<IOException>(new FileDeleteResult(FileDeleteStatus.InUse, file).ThrowIfFailed);
        inUse.ShouldBeOfType<IOException>().HResult.ShouldBe(SharingViolation);
        inUse.Message.ShouldBe($"The process cannot access the file '{file.PathExport}' because it is being used by another process.");

        var pending = Should.Throw<FileDeletePendingException>(new FileDeleteResult(FileDeleteStatus.DeletePending, file).ThrowIfFailed);
        pending.HResult.ShouldBe(SharingViolation);
        pending.Message.ShouldBe($"The file '{file.PathDisplay}' is being deleted: it stays until the handles that are open on it are closed.");
    }

    // ---- Changes during the delete ----

    [TestMethod]
    public void FileComesAndGoes_ReturnsWhatItFound()
    {
        const int Iterations = 4000;

        var dir = CreateEmptyTestDirectory(TestDirName);
        var file = dir.CombineFile("test.file");

        using var stop = new CancellationTokenSource();
        Exception? otherFailure = null;

        // Creates and deletes the file for as long as the deletes go on. On Windows either can fail while the file is being deleted.
        var other = new Thread(() => {
            try
            {
                while (!stop.IsCancellationRequested)
                {
                    try
                    {
                        File.OpenHandle(file.PathExport, FileMode.OpenOrCreate, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete).Dispose();
                        File.Delete(file.PathExport);
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException && OperatingSystem.IsWindows()) { }
                }
            }
            catch (Exception ex)
            {
                otherFailure = ex;
            }
        });

        other.Start();

        string? failure = null;
        int deleted = 0;

        try
        {
            for (int i = 0; i < Iterations && failure is null; i++)
            {
                // The file is there or not, and its directory always is. A delete that throws fails the test.
                var result = TryDeleteWhileOthersDelete(file);

                if (result is FileDeleteStatus.Deleted)
                    deleted++;
                else if (result is not (FileDeleteStatus.NotFound or null) && !IsInUseOrDeletePendingOnWindows(result))
                    failure = $"The delete returned {result}.";
            }
        }
        finally
        {
            stop.Cancel();
            other.Join();
        }

        failure.ShouldBeNull();
        otherFailure.ShouldBeNull();
        deleted.ShouldBeGreaterThan(0);
    }

    [TestMethod]
    public void DirectoryComesAndGoes_ReturnsWhatItFound()
    {
        const int Iterations = 4000;

        var dir = CreateEmptyTestDirectory(TestDirName);
        var fileDir = dir.CombineDirectory("file_dir");
        var file = fileDir.CombineFile("test.file");

        using var stop = new CancellationTokenSource();
        Exception? otherFailure = null;

        // Creates the directory with the file in it and removes them again for as long as the deletes go on. On Windows any of it can fail while
        // something is still being deleted.
        var other = new Thread(() => {
            try
            {
                while (!stop.IsCancellationRequested)
                {
                    try
                    {
                        Directory.CreateDirectory(fileDir.PathExport);
                        File.OpenHandle(file.PathExport, FileMode.OpenOrCreate, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete).Dispose();
                        File.Delete(file.PathExport);
                        Directory.Delete(fileDir.PathExport);
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException && OperatingSystem.IsWindows()) { }
                }
            }
            catch (Exception ex)
            {
                otherFailure = ex;
            }
        });

        other.Start();

        string? failure = null;

        try
        {
            for (int i = 0; i < Iterations && failure is null; i++)
            {
                // The file is there or not, and so is its directory. A delete that throws fails the test.
                var result = TryDeleteWhileOthersDelete(file);

                if (result is not (FileDeleteStatus.Deleted or FileDeleteStatus.NotFound or FileDeleteStatus.DirectoryNotFound or null) &&
                    !IsInUseOrDeletePendingOnWindows(result))
                {
                    failure = $"The delete returned {result}.";
                }
            }
        }
        finally
        {
            stop.Cancel();
            other.Join();
        }

        failure.ShouldBeNull();
        otherFailure.ShouldBeNull();
    }

    /// <summary>
    /// Deletes a file that another thread keeps deleting and creating again, and returns <see langword="null"/> where Windows denies access. A file or
    /// directory that is being deleted at that moment is still there and can no longer be opened, which Windows reports as access denied. For the file
    /// that is told apart and returned as a result, unless another file has been created under its name by the time it is looked at again: then nothing
    /// says why access was denied, and it is thrown. For a directory it is not told apart.
    /// </summary>
    // The handle that creates or deletes a file does not always share deletion, and on Windows that keeps the file from being deleted. A file that was
    // deleted stays there for a moment, until the handles that are open on it are closed.
    private static bool IsInUseOrDeletePendingOnWindows(FileDeleteStatus? result)
    {
        return OperatingSystem.IsWindows() && result is FileDeleteStatus.InUse or FileDeleteStatus.DeletePending;
    }

    private static FileDeleteStatus? TryDeleteWhileOthersDelete(IAbsoluteFilePath file)
    {
        try
        {
            return file.TryDelete().Status;
        }
        catch (UnauthorizedIOAccessException) when (OperatingSystem.IsWindows())
        {
            return null;
        }
    }

    // ---- Allocations ----

    [TestMethod]
    public void Deleted_AllocatesNothing()
    {
        var dir = CreateEmptyTestDirectory(TestDirName);

        // The files are created first, because creating one allocates.
        var files = Enumerable.Range(0, MeasuredCalls).Select(i => CreateFile(dir, $"test{i}.file")).ToArray();
        int next = 0;

        MeasureAllocations(() => files[next++].TryDelete().Status is FileDeleteStatus.Deleted).ShouldBe(0);

        dir.IsEmpty.ShouldBeTrue();
    }

    [TestMethod]
    public void NotFoundAndDirectoryNotFound_AllocateNothing()
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        var missing = dir.CombineFile("missing.file");
        var inMissingDir = dir.CombineDirectory("missing_dir").CombineFile("missing.file");

        MeasureAllocations(() =>
            missing.TryDelete().Status is FileDeleteStatus.NotFound &&
            inMissingDir.TryDelete().Status is FileDeleteStatus.DirectoryNotFound).ShouldBe(0);
    }

    [TestMethod]
    public void InUse_AllocatesNothing()
    {
        if (!OperatingSystem.IsWindows())
            return;

        var dir = CreateEmptyTestDirectory(TestDirName);
        var file = CreateFile(dir, "test.file");

        using (file.OpenStream(FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            MeasureAllocations(() => file.TryDelete().Status is FileDeleteStatus.InUse).ShouldBe(0);

        using (DeleteAndKeepPending(file))
            MeasureAllocations(() => file.TryDelete().Status is FileDeleteStatus.DeletePending).ShouldBe(0);

        MeasureAllocations(() => file.TryDelete().Status is FileDeleteStatus.NotFound).ShouldBe(0);
    }

    [TestMethod]
    public void LongNonAsciiPaths_AllocateNothing()
    {
        var testDir = CreateEmptyTestDirectory(TestDirName);
        var dir = testDir;

        // Longer than every buffer on the stack, so the buffers come from the pool.
        for (int i = 0; i < 12; i++)
            dir = dir.CombineDirectory($"{i}_{new string('d', 50)}_\u00E9");

        try
        {
            dir.Create();
            var files = Enumerable.Range(0, MeasuredCalls).Select(i => CreateFile(dir, $"donn\u00E9es \u65E5\u672C\u8A9E_{i}.file")).ToArray();
            var missing = dir.CombineFile("\u00E9t\u00E9 \u590F.file");
            var inMissingDir = dir.CombineDirectory("\u00E9t\u00E9 \u590F").CombineFile("missing.file");
            int next = 0;

            missing.PathExport.Length.ShouldBeGreaterThan(512);

            MeasureAllocations(() =>
                files[next++].TryDelete().Status is FileDeleteStatus.Deleted &&
                missing.TryDelete().Status is FileDeleteStatus.NotFound &&
                inMissingDir.TryDelete().Status is FileDeleteStatus.DirectoryNotFound).ShouldBe(0);

            if (OperatingSystem.IsWindows())
            {
                var pending = CreateFile(dir, "pending.file");

                using (DeleteAndKeepPending(pending))
                    MeasureAllocations(() => pending.TryDelete().Status is FileDeleteStatus.DeletePending).ShouldBe(0);
            }
        }
        finally
        {
            // Don't leave paths behind that tools without long path support fail on.
            testDir.Delete(recursive: true);
        }
    }

    /// <summary>
    /// Calls the delete <see cref="MeasuredCalls"/> times, measuring the last 50 calls so that whatever the first calls set up once is not counted, and
    /// returns the number of bytes allocated by them.
    /// </summary>
    private static long MeasureAllocations(Func<bool> delete)
    {
        bool expected = true;

        for (int i = 0; i < MeasuredCalls - 50; i++)
            expected &= delete();

        long before = GC.GetAllocatedBytesForCurrentThread();

        for (int i = 0; i < 50; i++)
            expected &= delete();

        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        expected.ShouldBeTrue();

        return allocated;
    }
}
