namespace Singulink.IO.FileSystem.Tests;

/// <summary>
/// Tests that a file whose deletion is pending on Windows (one that was deleted and stays until the handles that are open on it are closed), which
/// Windows reports as access denied, is reported as a <see cref="FileDeletePendingException"/>, which has the <see cref="Exception.HResult"/> of a
/// file in use, that a file that is merely in use is not, and that access that really is denied is still reported as such.
/// </summary>
[PrefixTestClass]
public class DeletePendingTests
{
    private const string TestDirName = "_test_deletepending";

    // The HResult of the IOException that Windows reports a sharing violation with.
    private const int SharingViolation = unchecked((int)0x80070020);

    private static readonly byte[] Content = [1, 2, 3, 4, 5];
    private static readonly byte[] OtherContent = [6, 7, 8];

    private static IAbsoluteFilePath CreateFile(IAbsoluteDirectoryPath dir, string name, byte[]? content = null)
    {
        var file = dir.CombineFile(name);

        using (var stream = file.OpenStream(FileMode.CreateNew, FileAccess.Write))
            stream.Write(content ?? Content);

        return file;
    }

    private static byte[] ReadFile(IAbsoluteFilePath file)
    {
        using var stream = file.OpenStream(FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        byte[] content = new byte[stream.Length];
        stream.ReadExactly(content);

        return content;
    }

    private static void ShouldThrowDeletePending(IAbsoluteFilePath pendingFile, Action action)
    {
        // Thrown as an IOException with the HResult and message that it had before it got its own type.
        var exception = Should.Throw<IOException>(action).ShouldBeOfType<FileDeletePendingException>();
        exception.HResult.ShouldBe(SharingViolation);
        exception.Message.ShouldBe($"The file '{pendingFile.PathDisplay}' is being deleted: it stays until the handles that are open on it are closed.");
    }

    /// <summary>
    /// Runs the test with a file whose deletion is pending, checks that the file is gone once it is no longer kept, and clears the read-only attribute of
    /// any file left in the test directory, which would keep it from being deleted by the next test.
    /// </summary>
    private static void WithPendingFile(Action<IAbsoluteDirectoryPath, IAbsoluteFilePath> test)
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        var pending = CreateFile(dir, "pending.file");

        using (DeleteAndKeepPending(pending))
        {
            pending.Exists.ShouldBeTrue();
            test(dir, pending);
        }

        pending.Exists.ShouldBeFalse();
    }

    private static void WithReadOnlyFile(IAbsoluteFilePath file, Action test)
    {
        file.IsReadOnly = true;

        try
        {
            test();
        }
        finally
        {
            file.IsReadOnly = false;
        }
    }

    // ---- OpenHandle and OpenStream ----

    [TestMethod]
    [DataRow(FileMode.Open)]
    [DataRow(FileMode.OpenOrCreate)]
    [DataRow(FileMode.Create)]
    [DataRow(FileMode.CreateNew)]
    [DataRow(FileMode.Truncate)]
    public void OpenHandle_ThrowsDeletePendingOnWindows(FileMode mode)
    {
        if (!OperatingSystem.IsWindows())
            return;

        WithPendingFile((dir, pending) => {
            ShouldThrowDeletePending(pending, () => pending.OpenHandle(mode).Dispose());
            ShouldThrowDeletePending(pending, () => pending.OpenHandle(mode, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete).Dispose());
            ShouldThrowDeletePending(pending, () => pending.OpenAsyncHandle(mode).Dispose());
        });
    }

    [TestMethod]
    [DataRow(FileMode.Open)]
    [DataRow(FileMode.OpenOrCreate)]
    [DataRow(FileMode.Create)]
    [DataRow(FileMode.CreateNew)]
    [DataRow(FileMode.Truncate)]
    public void OpenStream_ThrowsDeletePendingOnWindows(FileMode mode)
    {
        if (!OperatingSystem.IsWindows())
            return;

        WithPendingFile((dir, pending) => {
            ShouldThrowDeletePending(pending, () => pending.OpenStream(mode).Dispose());
            ShouldThrowDeletePending(pending, () => pending.OpenStream(mode, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete).Dispose());
            ShouldThrowDeletePending(pending, () => pending.OpenAsyncStream(mode).Dispose());
        });
    }

    [TestMethod]
    public void OpenHandleAndOpenStream_AfterDeletion_ThrowFileNotFoundOrCreate()
    {
        if (!OperatingSystem.IsWindows())
            return;

        IAbsoluteFilePath? file = null;
        WithPendingFile((dir, pending) => file = pending);

        // A caller that tries again finds that the file is gone.
        Should.Throw<FileNotFoundException>(() => file!.OpenHandle().Dispose());
        Should.Throw<FileNotFoundException>(() => file!.OpenStream().Dispose());

        file!.OpenHandle(FileMode.CreateNew).Dispose();
        file.Exists.ShouldBeTrue();
    }

    [TestMethod]
    public void OpenHandleAndOpenStream_ReadOnlyFileWithWriteAccess_ThrowUnauthorized()
    {
        // A privileged process on Unix can open any file for writing.
        if (!OperatingSystem.IsWindows() && Environment.IsPrivilegedProcess)
            return;

        var file = CreateFile(CreateEmptyTestDirectory(TestDirName), "readonly.file");

        WithReadOnlyFile(file, () => {
            Should.Throw<UnauthorizedIOAccessException>(() => file.OpenHandle(FileMode.Open, FileAccess.Write).Dispose());
            Should.Throw<UnauthorizedIOAccessException>(() => file.OpenStream(FileMode.Open, FileAccess.Write).Dispose());
        });
    }

    // ---- FlushToDisk ----

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void FlushToDisk_ThrowsDeletePendingOnWindows(bool ignoreNotFound)
    {
        if (!OperatingSystem.IsWindows())
            return;

        WithPendingFile((dir, pending) => ShouldThrowDeletePending(pending, () => pending.FlushToDisk(ignoreNotFound)));
    }

    // Access that really is denied to FlushToDisk is tested by FlushToDiskTests.File_ReadOnly_ThrowsUnauthorizedIOAccess.

    // ---- Delete ----

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Delete_ThrowsDeletePendingOnWindows(bool ignoreNotFound)
    {
        if (!OperatingSystem.IsWindows())
            return;

        WithPendingFile((dir, pending) => ShouldThrowDeletePending(pending, () => pending.Delete(ignoreNotFound)));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Delete_ReadOnlyFile_ThrowsUnauthorizedOnWindows(bool ignoreNotFound)
    {
        // A read-only file can be deleted elsewhere.
        if (!OperatingSystem.IsWindows())
            return;

        var file = CreateFile(CreateEmptyTestDirectory(TestDirName), "readonly.file");

        WithReadOnlyFile(file, () => Should.Throw<UnauthorizedIOAccessException>(() => file.Delete(ignoreNotFound)));
        file.Delete(ignoreNotFound);
        file.Exists.ShouldBeFalse();
    }

    // ---- MoveTo ----

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void MoveTo_Source_ThrowsDeletePendingOnWindows(bool overwrite)
    {
        if (!OperatingSystem.IsWindows())
            return;

        WithPendingFile((dir, pending) => {
            var destination = dir.CombineFile("destination.file");

            ShouldThrowDeletePending(pending, () => pending.MoveTo(destination, overwrite));
            destination.Exists.ShouldBeFalse();
        });
    }

    [TestMethod]
    public void MoveTo_DestinationWithOverwrite_ThrowsDeletePendingOnWindows()
    {
        if (!OperatingSystem.IsWindows())
            return;

        WithPendingFile((dir, pending) => {
            var source = CreateFile(dir, "source.file", OtherContent);

            ShouldThrowDeletePending(pending, () => source.MoveTo(pending, overwrite: true));
            ReadFile(source).ShouldBe(OtherContent);
        });
    }

    [TestMethod]
    public void MoveTo_DestinationWithoutOverwrite_ThrowsExists()
    {
        if (!OperatingSystem.IsWindows())
            return;

        // The name is taken, which Windows reports as it does for any file that exists.
        WithPendingFile((dir, pending) => {
            var source = CreateFile(dir, "source.file", OtherContent);

            Should.Throw<IOException>(() => source.MoveTo(pending)).ShouldBeOfType<IOException>().HResult.ShouldBe(unchecked((int)0x800700B7));
            ReadFile(source).ShouldBe(OtherContent);
        });
    }

    [TestMethod]
    public void MoveTo_SourceDeleteDenied_ThrowsUnauthorizedOnWindows()
    {
        if (!OperatingSystem.IsWindows())
            return;

        var dir = CreateEmptyTestDirectory(TestDirName);
        var deniedDir = dir.CombineDirectory("denied_dir");
        deniedDir.Create();

        var source = CreateFile(deniedDir, "source.file");
        var destination = dir.CombineFile("destination.file");

        using (DenyDelete(source))
            Should.Throw<UnauthorizedIOAccessException>(() => source.MoveTo(destination));

        source.MoveTo(destination);
        ReadFile(destination).ShouldBe(Content);
    }

    [TestMethod]
    public void MoveTo_ReadOnlyDestinationWithOverwrite_ThrowsUnauthorizedOnWindows()
    {
        // A read-only file can be overwritten elsewhere.
        if (!OperatingSystem.IsWindows())
            return;

        var dir = CreateEmptyTestDirectory(TestDirName);
        var source = CreateFile(dir, "source.file", OtherContent);
        var destination = CreateFile(dir, "destination.file");

        WithReadOnlyFile(destination, () => Should.Throw<UnauthorizedIOAccessException>(() => source.MoveTo(destination, overwrite: true)));

        ReadFile(source).ShouldBe(OtherContent);
        ReadFile(destination).ShouldBe(Content);
    }

    // ---- CopyTo ----

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void CopyTo_Source_ThrowsDeletePendingOnWindows(bool overwrite)
    {
        if (!OperatingSystem.IsWindows())
            return;

        WithPendingFile((dir, pending) => {
            var destination = dir.CombineFile("destination.file");

            ShouldThrowDeletePending(pending, () => pending.CopyTo(destination, overwrite));
            destination.Exists.ShouldBeFalse();
        });
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void CopyTo_Destination_ThrowsDeletePendingOnWindows(bool overwrite)
    {
        if (!OperatingSystem.IsWindows())
            return;

        WithPendingFile((dir, pending) => {
            var source = CreateFile(dir, "source.file", OtherContent);

            ShouldThrowDeletePending(pending, () => source.CopyTo(pending, overwrite));
            ReadFile(source).ShouldBe(OtherContent);
        });
    }

    [TestMethod]
    public void CopyTo_ReadOnlyDestinationWithOverwrite_ThrowsUnauthorizedOnWindows()
    {
        // A read-only file can be overwritten elsewhere.
        if (!OperatingSystem.IsWindows())
            return;

        var dir = CreateEmptyTestDirectory(TestDirName);
        var source = CreateFile(dir, "source.file", OtherContent);
        var destination = CreateFile(dir, "destination.file");

        WithReadOnlyFile(destination, () => Should.Throw<UnauthorizedIOAccessException>(() => source.CopyTo(destination, overwrite: true)));
        ReadFile(destination).ShouldBe(Content);
    }

    // ---- Other members ----

    [TestMethod]
    public void Replace_Destination_ThrowsDeletePendingOnWindows()
    {
        if (!OperatingSystem.IsWindows())
            return;

        WithPendingFile((dir, pending) => {
            var source = CreateFile(dir, "source.file", OtherContent);

            ShouldThrowDeletePending(pending, () => source.Replace(pending, null));
            ReadFile(source).ShouldBe(OtherContent);
        });
    }

    [TestMethod]
    public void Replace_ReadOnlyDestination_ThrowsUnauthorizedOnWindows()
    {
        if (!OperatingSystem.IsWindows())
            return;

        var dir = CreateEmptyTestDirectory(TestDirName);
        var source = CreateFile(dir, "source.file", OtherContent);
        var destination = CreateFile(dir, "destination.file");

        WithReadOnlyFile(destination, () => Should.Throw<UnauthorizedIOAccessException>(() => source.Replace(destination, null)));

        ReadFile(source).ShouldBe(OtherContent);
        ReadFile(destination).ShouldBe(Content);
    }

    [TestMethod]
    public void SetAttributes_ThrowsDeletePendingOnWindows()
    {
        if (!OperatingSystem.IsWindows())
            return;

        WithPendingFile((dir, pending) => {
            ShouldThrowDeletePending(pending, () => pending.Attributes = FileAttributes.Hidden);
            ShouldThrowDeletePending(pending, () => pending.IsReadOnly = true);
        });
    }

    [TestMethod]
    public void MoveToExclusive_DestinationWithOverwrite_ThrowsDeletePendingOnWindows()
    {
        if (!OperatingSystem.IsWindows())
            return;

        WithPendingFile((dir, pending) => {
            var source = CreateFile(dir, "source.file", OtherContent);

            ShouldThrowDeletePending(pending, () => source.MoveToExclusive(pending, overwrite: true));

            // The form that returns its outcome has a status for it, and the exception for that status is the one that is thrown above.
            var result = source.TryMoveToExclusive(pending, overwrite: true);
            result.Status.ShouldBe(FileMoveStatus.DestinationDeletePending);
            ShouldThrowDeletePending(pending, result.ThrowIfFailed);
            ReadFile(source).ShouldBe(OtherContent);

            // The name is taken, which is reported as it is for any file that exists.
            Should.Throw<IOException>(() => source.MoveToExclusive(pending)).ShouldBeOfType<IOException>();
            source.TryMoveToExclusive(pending).Status.ShouldBe(FileMoveStatus.DestinationExists);
        });
    }

    [TestMethod]
    public void MovesWithOverwrite_DestinationDeleteDenied_ThrowUnauthorizedOnWindows()
    {
        if (!OperatingSystem.IsWindows())
            return;

        var dir = CreateEmptyTestDirectory(TestDirName);
        var deniedDir = dir.CombineDirectory("denied_dir");
        deniedDir.Create();

        var source = CreateFile(dir, "source.file", OtherContent);
        var destination = CreateFile(deniedDir, "destination.file");

        // Overwriting the destination deletes it, which really is denied here.
        using (DenyDelete(destination))
        {
            Should.Throw<UnauthorizedIOAccessException>(() => source.MoveTo(destination, overwrite: true));
            Should.Throw<UnauthorizedIOAccessException>(() => source.MoveToExclusive(destination, overwrite: true));
            Should.Throw<UnauthorizedIOAccessException>(() => source.TryMoveToExclusive(destination, overwrite: true));
        }

        ReadFile(source).ShouldBe(OtherContent);
        ReadFile(destination).ShouldBe(Content);
    }

    // ---- Files that are merely in use ----

    [TestMethod]
    public void SourceSharingViolation_ThrowsPlainIOExceptionOnWindows()
    {
        if (!OperatingSystem.IsWindows())
            return;

        var dir = CreateEmptyTestDirectory(TestDirName);
        var file = CreateFile(dir, "test.file");
        var destination = dir.CombineFile("destination.file");

        // Held open without sharing anything: every member fails with a sharing violation, which is not a pending deletion.
        using (file.OpenStream(FileMode.Open, FileAccess.Read, FileShare.None))
        {
            ShouldThrowInUse(() => file.OpenHandle().Dispose());
            ShouldThrowInUse(() => file.OpenAsyncHandle().Dispose());
            ShouldThrowInUse(() => file.OpenStream().Dispose());
            ShouldThrowInUse(() => file.OpenAsyncStream().Dispose());
            ShouldThrowInUse(() => file.FlushToDisk());
            ShouldThrowInUse(() => file.Delete());
            ShouldThrowInUse(() => file.Delete(ignoreNotFound: false));
            ShouldThrowInUse(() => file.MoveTo(destination));
            ShouldThrowInUse(() => file.CopyTo(destination));
            ShouldThrowInUse(() => file.MoveToExclusive(destination));

            var deleteResult = file.TryDelete();
            deleteResult.Status.ShouldBe(FileDeleteStatus.InUse);
            ShouldThrowInUse(deleteResult.ThrowIfFailed);

            var moveResult = file.TryMoveToExclusive(destination);
            moveResult.Status.ShouldBe(FileMoveStatus.SourceInUse);
            ShouldThrowInUse(moveResult.ThrowIfFailed);
        }

        destination.Exists.ShouldBeFalse();
        ReadFile(file).ShouldBe(Content);

        static void ShouldThrowInUse(Action action)
        {
            var exception = Should.Throw<IOException>(action);

            exception.ShouldNotBeOfType<FileDeletePendingException>();
            exception.ShouldBeOfType<IOException>().HResult.ShouldBe(SharingViolation);
        }
    }
}
