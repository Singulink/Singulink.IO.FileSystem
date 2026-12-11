using System.Diagnostics;
using System.Security.AccessControl;

namespace Singulink.IO.FileSystem.Tests;

/// <summary>
/// Tests the results of <see cref="IAbsoluteFilePath.TryCreateNew"/>, what it still throws, and that it allocates nothing. They run against the Windows
/// implementation on Windows and the Unix one elsewhere.
/// </summary>
[PrefixTestClass]
public class TryCreateNewTests
{
    private const string TestDirName = "_test_trycreatenew";

    // The number of times that MeasureAllocations calls what it measures.
    private const int MeasuredCalls = 60;

    // The HResult of the exception that Windows reports access denied with.
    private const int AccessDenied = unchecked((int)0x80070005);

    // The HResult of the IOException that Windows reports a sharing violation with.
    private const int SharingViolation = unchecked((int)0x80070020);

    // The HResult of DirectoryNotFoundException, which is the same on every platform.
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

    // ---- Created ----

    [TestMethod]
    public void Creates()
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        var file = dir.CombineFile("test.file");

        file.TryCreateNew().Status.ShouldBe(FileCreateStatus.Created);

        file.Exists.ShouldBeTrue();
        file.Length.ShouldBe(0);
        dir.GetChildEntries().Count().ShouldBe(1);
    }

    [TestMethod]
    public void CreatedFile_IsNotKeptOpen()
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        var file = dir.CombineFile("test.file");

        file.TryCreateNew().Status.ShouldBe(FileCreateStatus.Created);

        // Nothing is left open on it: it opens without sharing anything, is written and flushed, and is deleted.
        using (var stream = file.OpenStream(FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            stream.Write(Content);

        file.FlushToDisk();
        ReadFile(file).ShouldBe(Content);

        file.TryDelete().Status.ShouldBe(FileDeleteStatus.Deleted);
        file.TryCreateNew().Status.ShouldBe(FileCreateStatus.Created);
    }

    [TestMethod]
    public void CreatedFile_HasThePermissionsOfAFileThatOpenHandleCreatesOnUnix()
    {
        if (OperatingSystem.IsWindows())
            return;

        var dir = CreateEmptyTestDirectory(TestDirName);
        var file = dir.CombineFile("test.file");
        var opened = dir.CombineFile("opened.file");

        file.TryCreateNew().Status.ShouldBe(FileCreateStatus.Created);
        opened.OpenHandle(FileMode.CreateNew, FileAccess.Write).Dispose();

        File.GetUnixFileMode(file.PathExport).ShouldBe(File.GetUnixFileMode(opened.PathExport));
    }

    [TestMethod]
    public void NonAsciiAndLongPaths_CreateAndReport()
    {
        var testDir = CreateEmptyTestDirectory(TestDirName);
        var dir = testDir;

        // Longer than the Windows MAX_PATH (260 characters) and than the buffers that paths are converted in.
        for (int i = 0; i < 8; i++)
            dir = dir.CombineDirectory($"{i}_{new string('d', 50)}_\u00E9");

        try
        {
            dir.Create();
            var file = dir.CombineFile("donn\u00E9es \u65E5\u672C\u8A9E.file");

            file.PathExport.Length.ShouldBeGreaterThan(400);

            file.TryCreateNew().Status.ShouldBe(FileCreateStatus.Created);
            file.TryCreateNew().Status.ShouldBe(FileCreateStatus.AlreadyExists);
            file.Length.ShouldBe(0);

            dir.CombineDirectory("\u00E9t\u00E9 \u590F").CombineFile(file.Name).TryCreateNew().Status.ShouldBe(FileCreateStatus.DirectoryNotFound);
        }
        finally
        {
            // Don't leave paths behind that tools without long path support fail on.
            testDir.Delete(recursive: true);
        }
    }

    // ---- Already exists ----

    [TestMethod]
    public void ExistingFile_ReturnsAlreadyExistsAndLeavesTheFile()
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        var file = CreateFile(dir, "test.file");

        file.TryCreateNew().Status.ShouldBe(FileCreateStatus.AlreadyExists);

        // Not truncated, which is what creating a file does where it does not refuse an existing one.
        ReadFile(file).ShouldBe(Content);
    }

    [TestMethod]
    public void CreatedAlready_ReturnsAlreadyExists()
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        var file = dir.CombineFile("test.file");

        file.TryCreateNew().Status.ShouldBe(FileCreateStatus.Created);
        file.TryCreateNew().Status.ShouldBe(FileCreateStatus.AlreadyExists);
    }

    [TestMethod]
    public void ExistingReadOnlyFile_ReturnsAlreadyExists()
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        var file = CreateFile(dir, "test.file");
        file.IsReadOnly = true;

        try
        {
            file.TryCreateNew().Status.ShouldBe(FileCreateStatus.AlreadyExists);
        }
        finally
        {
            // A read-only file would keep the test directory from being deleted on Windows.
            file.IsReadOnly = false;
        }

        ReadFile(file).ShouldBe(Content);
    }

    [TestMethod]
    [DataRow(FileShare.None)]
    [DataRow(FileShare.ReadWrite | FileShare.Delete)]
    public void ExistingOpenFile_ReturnsAlreadyExists(FileShare share)
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        var file = CreateFile(dir, "test.file");

        // The file is not opened to find it there, so no handle that is open on it is in the way.
        using (file.OpenStream(FileMode.Open, FileAccess.ReadWrite, share))
            file.TryCreateNew().Status.ShouldBe(FileCreateStatus.AlreadyExists);

        ReadFile(file).ShouldBe(Content);
    }

    [TestMethod]
    public void ExistingDirectory_ReturnsAlreadyExists()
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        var subdir = dir.CombineDirectory("existing_dir");
        subdir.Create();
        CreateFile(subdir, "inner.file");

        // Windows reports a directory at the path as access denied, which is not what is wrong.
        AsFile(subdir).TryCreateNew().Status.ShouldBe(FileCreateStatus.AlreadyExists);

        subdir.Exists.ShouldBeTrue();
        subdir.GetChildEntries().Count().ShouldBe(1);
    }

    [TestMethod]
    public void SymbolicLink_ReturnsAlreadyExistsAndLeavesTheTarget()
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        var target = CreateFile(dir, "target.file");
        var link = dir.CombineFile("link.file");

        if (!TryCreateSymbolicLink(link, target.PathExport))
            return;

        link.TryCreateNew().Status.ShouldBe(FileCreateStatus.AlreadyExists);

        ReadFile(target).ShouldBe(Content);
    }

    [TestMethod]
    public void SymbolicLinkWithoutTarget_ReturnsAlreadyExistsAndDoesNotCreateTheTarget()
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        var target = dir.CombineFile("missing_target.file");
        var link = dir.CombineFile("link.file");

        if (!TryCreateSymbolicLink(link, target.PathExport))
            return;

        // The link has the name although what it points to is not there, and it is not followed.
        link.TryCreateNew().Status.ShouldBe(FileCreateStatus.AlreadyExists);

        target.Exists.ShouldBeFalse();
        dir.GetChildEntries().Count().ShouldBe(1);
    }

    [TestMethod]
    public void SymbolicLinkToDirectory_ReturnsAlreadyExists()
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        var targetDir = dir.CombineDirectory("target_dir");
        var link = dir.CombineFile("link");
        targetDir.Create();

        if (!TryCreateSymbolicLink(link, targetDir.PathExport, toDirectory: true))
            return;

        link.TryCreateNew().Status.ShouldBe(FileCreateStatus.AlreadyExists);

        targetDir.IsEmpty.ShouldBeTrue();
    }

    // ---- Directory not found ----

    [TestMethod]
    public void MissingParent_ReturnsDirectoryNotFound()
    {
        var dir = CreateEmptyTestDirectory(TestDirName);

        dir.CombineDirectory("missing_dir").CombineFile("test.file").TryCreateNew().Status.ShouldBe(FileCreateStatus.DirectoryNotFound);

        // The directory is not created.
        dir.IsEmpty.ShouldBeTrue();
    }

    [TestMethod]
    public void MissingGrandparent_ReturnsDirectoryNotFound()
    {
        var dir = CreateEmptyTestDirectory(TestDirName);

        dir.CombineDirectory("missing_dir").CombineDirectory("missing_subdir").CombineFile("test.file").TryCreateNew()
            .Status.ShouldBe(FileCreateStatus.DirectoryNotFound);

        dir.IsEmpty.ShouldBeTrue();
    }

    [TestMethod]
    public void ParentIsFile_ReturnsDirectoryNotFound()
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        var file = CreateFile(dir, "existing.file");
        var inFile = FilePath.ParseAbsolute(file.PathExport + dir.PathFormat.Separator + "test.file", PathOptions.None);

        inFile.TryCreateNew().Status.ShouldBe(FileCreateStatus.DirectoryNotFound);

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

        FilePath.ParseAbsolute($@"{letter}:\test.file").TryCreateNew().Status.ShouldBe(FileCreateStatus.DirectoryNotFound);
        FilePath.ParseAbsolute($@"{letter}:\dir\test.file").TryCreateNew().Status.ShouldBe(FileCreateStatus.DirectoryNotFound);
    }

    [TestMethod]
    public void MissingParent_CreatedThenTriedAgain_Creates()
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        var file = dir.CombineDirectory("new_dir").CombineFile("test.file");

        file.TryCreateNew().Status.ShouldBe(FileCreateStatus.DirectoryNotFound);

        file.ParentDirectory.Create();
        file.TryCreateNew().Status.ShouldBe(FileCreateStatus.Created);
    }

    // ---- Delete pending (Windows) ----

    [TestMethod]
    public void DeletePendingFile_ReturnsDeletePendingOnWindows()
    {
        if (!OperatingSystem.IsWindows())
            return;

        var dir = CreateEmptyTestDirectory(TestDirName);
        var file = CreateFile(dir, "test.file");

        using (DeleteAndKeepPending(file))
        {
            // The file was deleted and keeps its name until the handle is closed. Windows reports that as access denied, which is not what is wrong.
            file.TryCreateNew().Status.ShouldBe(FileCreateStatus.DeletePending);
            file.Exists.ShouldBeTrue();
        }

        // The deletion completes by itself once the handle is closed, so a caller that tries again creates the file.
        file.Exists.ShouldBeFalse();
        file.TryCreateNew().Status.ShouldBe(FileCreateStatus.Created);
        file.Length.ShouldBe(0);
    }

    [TestMethod]
    public void DeletePendingDirectory_ReturnsDeletePendingOnWindows()
    {
        if (!OperatingSystem.IsWindows())
            return;

        var dir = CreateEmptyTestDirectory(TestDirName);
        var subdir = dir.CombineDirectory("pending_dir");
        subdir.Create();

        var file = AsFile(subdir);

        using (DeleteDirectoryAndKeepPending(subdir))
            file.TryCreateNew().Status.ShouldBe(FileCreateStatus.DeletePending);

        file.TryCreateNew().Status.ShouldBe(FileCreateStatus.Created);
    }

    [TestMethod]
    public void ParentDeletePending_ThrowsUnauthorizedOnWindows()
    {
        if (!OperatingSystem.IsWindows())
            return;

        var dir = CreateEmptyTestDirectory(TestDirName);
        var subdir = dir.CombineDirectory("pending_dir");
        subdir.Create();

        var file = subdir.CombineFile("test.file");

        // Nothing with the name of the file is being deleted: its directory is, which is not one of the results.
        using (DeleteDirectoryAndKeepPending(subdir))
            Should.Throw<UnauthorizedIOAccessException>(() => file.TryCreateNew()).HResult.ShouldBe(AccessDenied);

        file.TryCreateNew().Status.ShouldBe(FileCreateStatus.DirectoryNotFound);
    }

    // ---- Still thrown ----

    [TestMethod]
    public void CreateDenied_ThrowsUnauthorizedOnWindows()
    {
        if (!OperatingSystem.IsWindows())
            return;

        var dir = CreateEmptyTestDirectory(TestDirName);
        var deniedDir = dir.CombineDirectory("denied_dir");
        deniedDir.Create();

        var existing = CreateFile(deniedDir, "existing.file");
        var file = deniedDir.CombineFile("test.file");

        // Access really is denied here and nothing is being deleted, so it is a failure and not one of the results.
        using (DenyDirectoryRights(deniedDir, FileSystemRights.CreateFiles))
        {
            Should.Throw<UnauthorizedIOAccessException>(() => file.TryCreateNew()).HResult.ShouldBe(AccessDenied);
            file.Exists.ShouldBeFalse();

            // A file that is there is still found there.
            existing.TryCreateNew().Status.ShouldBe(FileCreateStatus.AlreadyExists);
        }

        file.TryCreateNew().Status.ShouldBe(FileCreateStatus.Created);
    }

    [TestMethod]
    public void DirectoryNotWritable_ThrowsUnauthorizedOnUnix()
    {
        if (OperatingSystem.IsWindows() || Environment.UserName is "root")
            return;

        var dir = CreateEmptyTestDirectory(TestDirName);
        var lockedDir = dir.CombineDirectory("locked_dir");
        lockedDir.Create();

        var existing = CreateFile(lockedDir, "existing.file");
        var file = lockedDir.CombineFile("test.file");
        File.SetUnixFileMode(lockedDir.PathExport, UnixFileMode.UserRead | UnixFileMode.UserExecute);

        try
        {
            Should.Throw<UnauthorizedIOAccessException>(() => file.TryCreateNew());

            // What is there and what is missing is still told apart, since looking for it needs no permission to write.
            existing.TryCreateNew().Status.ShouldBe(FileCreateStatus.AlreadyExists);
            lockedDir.CombineDirectory("missing_dir").CombineFile("test.file").TryCreateNew().Status.ShouldBe(FileCreateStatus.DirectoryNotFound);
        }
        finally
        {
            File.SetUnixFileMode(lockedDir.PathExport, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        file.Exists.ShouldBeFalse();
        ReadFile(existing).ShouldBe(Content);
    }

    [TestMethod]
    public void OtherPlatformFormat_Throws()
    {
        var format = OperatingSystem.IsWindows() ? PathFormat.Unix : PathFormat.Windows;
        string otherDir = OperatingSystem.IsWindows() ? "/data/" : @"C:\data\";

        Should.Throw<InvalidOperationException>(() => FilePath.ParseAbsolute(otherDir + "test.file", format).TryCreateNew());
    }

    // ---- The exception for a status ----

    [TestMethod]
    public void ThrowIfFailed_AlreadyExists_IsWhatOpenHandleThrows()
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        var file = CreateFile(dir, "test.file");

        var result = file.TryCreateNew();
        result.Status.ShouldBe(FileCreateStatus.AlreadyExists);
        result.ToString().ShouldBe("AlreadyExists");

        var exception = Should.Throw<IOException>(result.ThrowIfFailed);
        var thrown = Should.Throw<IOException>(() => file.OpenHandle(FileMode.CreateNew, FileAccess.Write));

        exception.ShouldBeOfType<IOException>();
        thrown.ShouldBeOfType<IOException>();
        exception.Message.ShouldBe(thrown.Message);
        exception.HResult.ShouldBe(thrown.HResult);
    }

    [TestMethod]
    public void ThrowIfFailed_DirectoryNotFound_NamesTheDirectory()
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        var file = dir.CombineDirectory("missing_dir").CombineFile("test.file");

        var result = file.TryCreateNew();
        result.Status.ShouldBe(FileCreateStatus.DirectoryNotFound);

        Should.Throw<DirectoryNotFoundException>(result.ThrowIfFailed)
            .Message.ShouldBe($"Could not find directory '{file.ParentDirectory.PathDisplay}'.");

        // The type is the one that opening the file throws.
        Should.Throw<DirectoryNotFoundException>(() => file.OpenHandle(FileMode.CreateNew, FileAccess.Write));
    }

    [TestMethod]
    public void ThrowIfFailed_DeletePending_IsWhatOpenHandleThrowsOnWindows()
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        var file = CreateFile(dir, "test.file");

        // It does not occur on Unix, and its exception there is the one of Windows all the same.
        var exception = Should.Throw<FileDeletePendingException>(new FileCreateResult(FileCreateStatus.DeletePending, file).ThrowIfFailed);
        exception.HResult.ShouldBe(SharingViolation);
        exception.Message.ShouldBe($"The file '{file.PathDisplay}' is being deleted: it stays until the handles that are open on it are closed.");

        if (!OperatingSystem.IsWindows())
            return;

        using (DeleteAndKeepPending(file))
        {
            var result = file.TryCreateNew();
            result.Status.ShouldBe(FileCreateStatus.DeletePending);

            var thrown = Should.Throw<FileDeletePendingException>(() => file.OpenHandle(FileMode.CreateNew, FileAccess.Write));
            Should.Throw<FileDeletePendingException>(result.ThrowIfFailed).Message.ShouldBe(thrown.Message);

            thrown.Message.ShouldBe(exception.Message);
            thrown.HResult.ShouldBe(exception.HResult);
        }
    }

    [TestMethod]
    public void ThrowIfFailed_Created_DoesNotThrow()
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        var file = dir.CombineFile("test.file");

        var result = file.TryCreateNew();
        result.Status.ShouldBe(FileCreateStatus.Created);
        result.ToString().ShouldBe("Created");
        result.ThrowIfFailed();

        file.Exists.ShouldBeTrue();
    }

    [TestMethod]
    public void Default_IsCreatedAndDoesNotThrow()
    {
        FileCreateResult result = default;

        result.Status.ShouldBe(FileCreateStatus.Created);
        result.ToString().ShouldBe("Created");
        result.ThrowIfFailed();
    }

    [TestMethod]
    public void ThrowIfFailed_EveryStatus_ThrowsItsException()
    {
        var file = CreateEmptyTestDirectory(TestDirName).CombineFile("test.file");

        // Every status on every platform, the one of Windows only included: the exception is built from the status and the path alone.
        foreach (var status in Enum.GetValues<FileCreateStatus>())
        {
            var result = new FileCreateResult(status, file);
            result.Status.ShouldBe(status);
            result.ToString().ShouldBe(status.ToString());

            if (status is FileCreateStatus.Created)
            {
                result.ThrowIfFailed();
                continue;
            }

            var exception = Should.Throw<IOException>(result.ThrowIfFailed);

            (Type Type, int HResult) expected = status switch {
                FileCreateStatus.AlreadyExists => (typeof(IOException), OperatingSystem.IsWindows() ? unchecked((int)0x80070050) : 17),
                FileCreateStatus.DirectoryNotFound => (typeof(DirectoryNotFoundException), PathNotFound),
                FileCreateStatus.DeletePending => (typeof(FileDeletePendingException), SharingViolation),
                _ => throw new UnreachableException(),
            };

            exception.GetType().ShouldBe(expected.Type, status.ToString());
            exception.HResult.ShouldBe(expected.HResult, status.ToString());
        }
    }

    // ---- Concurrent creations ----

    [TestMethod]
    [DataRow(2)]
    [DataRow(4)]
    public void ConcurrentCreationsOfSameFile_ExactlyOneCreatesAndNoneThrows(int parties)
    {
        const int Iterations = 300;

        var dir = CreateEmptyTestDirectory(TestDirName);
        var file = dir.CombineFile("test.file");

        var results = new FileCreateStatus[parties];
        string? failure = null;

        for (int i = 0; i < Iterations && failure is null; i++)
        {
            using var start = new Barrier(parties);

            var threads = Enumerable.Range(0, parties).Select(party => new Thread(() => {
                start.SignalAndWait();

                try
                {
                    results[party] = file.TryCreateNew().Status;
                }
                catch (Exception ex)
                {
                    Interlocked.CompareExchange(ref failure, $"A party's creation threw: {ex}", null);
                }
            })).ToArray();

            foreach (var thread in threads)
                thread.Start();

            foreach (var thread in threads)
                thread.Join();

            if (failure is not null)
                break;

            int created = results.Count(r => r is FileCreateStatus.Created);

            if (created is not 1)
                failure = $"{created} parties created the file.";
            else if (results.Any(r => r is not (FileCreateStatus.Created or FileCreateStatus.AlreadyExists)))
                failure = $"A party that lost got {results.First(r => r is not (FileCreateStatus.Created or FileCreateStatus.AlreadyExists))}.";

            file.Delete(ignoreNotFound: false);
        }

        failure.ShouldBeNull();
    }

    [TestMethod]
    public void FileComesAndGoes_ReturnsWhatItFound()
    {
        const int Iterations = 4000;

        var dir = CreateEmptyTestDirectory(TestDirName);
        var file = dir.CombineFile("test.file");

        using var stop = new CancellationTokenSource();
        Exception? otherFailure = null;

        // Deletes the file for as long as the creations go on. On Windows a delete can fail while the file is being created.
        var other = new Thread(() => {
            try
            {
                while (!stop.IsCancellationRequested)
                {
                    try
                    {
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
        int created = 0;

        try
        {
            for (int i = 0; i < Iterations && failure is null; i++)
            {
                // The file is there or not, and its directory always is. On Windows a file that was deleted keeps its name for a moment, which is
                // told apart unless another file has the name by the time it is looked at again: then nothing says why access was denied.
                FileCreateStatus? result;

                try
                {
                    result = file.TryCreateNew().Status;
                }
                catch (UnauthorizedIOAccessException) when (OperatingSystem.IsWindows())
                {
                    result = null;
                }

                if (result is FileCreateStatus.Created)
                    created++;
                else if (result is not (FileCreateStatus.AlreadyExists or null) && !(OperatingSystem.IsWindows() && result is FileCreateStatus.DeletePending))
                    failure = $"The creation returned {result}.";
            }
        }
        finally
        {
            stop.Cancel();
            other.Join();
        }

        failure.ShouldBeNull();
        otherFailure.ShouldBeNull();
        created.ShouldBeGreaterThan(0);
    }

    // ---- Allocations ----

    [TestMethod]
    public void Created_AllocatesNothing()
    {
        var dir = CreateEmptyTestDirectory(TestDirName);

        // The paths are made first, because making one allocates, and so does the first use of one.
        var files = Enumerable.Range(0, MeasuredCalls).Select(i => Used(dir.CombineFile($"test{i}.file"))).ToArray();
        int next = 0;

        MeasureAllocations(() => files[next++].TryCreateNew().Status is FileCreateStatus.Created).ShouldBe(0);

        dir.GetChildFiles().Count().ShouldBe(MeasuredCalls);
    }

    [TestMethod]
    public void AlreadyExistsAndDirectoryNotFound_AllocateNothing()
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        var existing = CreateFile(dir, "existing.file");
        var subdir = dir.CombineDirectory("existing_dir");
        subdir.Create();

        var existingDir = Used(AsFile(subdir));
        var inMissingDir = Used(dir.CombineDirectory("missing_dir").CombineFile("test.file"));

        MeasureAllocations(() =>
            existing.TryCreateNew().Status is FileCreateStatus.AlreadyExists &&
            existingDir.TryCreateNew().Status is FileCreateStatus.AlreadyExists &&
            inMissingDir.TryCreateNew().Status is FileCreateStatus.DirectoryNotFound).ShouldBe(0);
    }

    [TestMethod]
    public void DeletePending_AllocatesNothing()
    {
        if (!OperatingSystem.IsWindows())
            return;

        var dir = CreateEmptyTestDirectory(TestDirName);
        var file = CreateFile(dir, "test.file");

        using (DeleteAndKeepPending(file))
            MeasureAllocations(() => file.TryCreateNew().Status is FileCreateStatus.DeletePending).ShouldBe(0);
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
            var files = Enumerable.Range(0, MeasuredCalls).Select(i => Used(dir.CombineFile($"donn\u00E9es \u65E5\u672C\u8A9E_{i}.file"))).ToArray();
            var existing = CreateFile(dir, "\u00E9t\u00E9 \u590F.file");
            var inMissingDir = Used(dir.CombineDirectory("\u00E9t\u00E9 \u590F").CombineFile("test.file"));
            int next = 0;

            existing.PathExport.Length.ShouldBeGreaterThan(512);

            MeasureAllocations(() =>
                files[next++].TryCreateNew().Status is FileCreateStatus.Created &&
                existing.TryCreateNew().Status is FileCreateStatus.AlreadyExists &&
                inMissingDir.TryCreateNew().Status is FileCreateStatus.DirectoryNotFound).ShouldBe(0);

            if (OperatingSystem.IsWindows())
            {
                using (DeleteAndKeepPending(existing))
                    MeasureAllocations(() => existing.TryCreateNew().Status is FileCreateStatus.DeletePending).ShouldBe(0);
            }
        }
        finally
        {
            // Don't leave paths behind that tools without long path support fail on.
            testDir.Delete(recursive: true);
        }
    }

    /// <summary>
    /// Returns the path after it was used for the first time, which is when a path makes the form of itself that is passed to the system.
    /// </summary>
    private static IAbsoluteFilePath Used(IAbsoluteFilePath file)
    {
        _ = file.PathExport;
        return file;
    }

    /// <summary>
    /// Calls the creation <see cref="MeasuredCalls"/> times, measuring the last 50 calls so that whatever the first calls set up once is not counted,
    /// and returns the number of bytes allocated by them.
    /// </summary>
    private static long MeasureAllocations(Func<bool> create)
    {
        bool expected = true;

        for (int i = 0; i < MeasuredCalls - 50; i++)
            expected &= create();

        long before = GC.GetAllocatedBytesForCurrentThread();

        for (int i = 0; i < 50; i++)
            expected &= create();

        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        expected.ShouldBeTrue();

        return allocated;
    }
}
