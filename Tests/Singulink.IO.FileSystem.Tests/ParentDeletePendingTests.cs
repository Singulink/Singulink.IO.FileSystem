using System.Runtime.Versioning;

namespace Singulink.IO.FileSystem.Tests;

/// <summary>
/// Tests that on Windows a path in a directory whose deletion is pending (one that was deleted and stays until the handles that are open on it are
/// closed), directly or through a missing directory in it, is reported as a path in a directory that is not found, and that the pending directory
/// itself is still reported as being deleted.
/// </summary>
[PrefixTestClass]
public class ParentDeletePendingTests
{
    private const string TestDirName = "_test_parentdeletepending";

    private static readonly byte[] Content = [1, 2, 3, 4, 5];

    private static IAbsoluteFilePath CreateFile(IAbsoluteDirectoryPath dir, string name)
    {
        var file = dir.CombineFile(name);

        using (var stream = file.OpenStream(FileMode.CreateNew, FileAccess.Write))
            stream.Write(Content);

        return file;
    }

    /// <summary>
    /// Runs the test with a directory whose deletion is pending and the directory that the paths of the test are in: the pending directory itself, or
    /// a missing directory in it.
    /// </summary>
    [SupportedOSPlatform("windows")]
    private static void WithPendingDirectory(bool throughMissingDirectory, Action<IAbsoluteDirectoryPath, IAbsoluteDirectoryPath, IAbsoluteDirectoryPath> test)
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        var pending = dir.CombineDirectory("pending_dir");
        pending.Create();

        var parent = throughMissingDirectory ? pending.CombineDirectory("missing") : pending;

        using (DeleteDirectoryAndKeepPending(pending))
            test(dir, pending, parent);

        pending.Exists.ShouldBeFalse();
    }

    private static void ShouldThrowNotFound(IAbsoluteDirectoryPath dir, Action action)
    {
        Should.Throw<DirectoryNotFoundException>(action).Message.ShouldBe($"Could not find directory '{dir.PathDisplay}'.");
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void TryCalls_ReturnDirectoryNotFoundOnWindows(bool throughMissingDirectory)
    {
        if (!OperatingSystem.IsWindows())
            return;

        WithPendingDirectory(throughMissingDirectory, (dir, pending, parent) => {
            var source = CreateFile(dir, "source.file");
            var sourceDir = dir.CombineDirectory("source_dir");
            sourceDir.Create();

            var file = parent.CombineFile("file");
            var subdir = parent.CombineDirectory("subdir");

            file.TryCreateNew().Status.ShouldBe(FileCreateStatus.DirectoryNotFound);
            file.TryDelete().Status.ShouldBe(FileDeleteStatus.DirectoryNotFound);

            file.TryMoveToExclusive(dir.CombineFile("moved.file")).Status.ShouldBe(FileMoveStatus.SourceDirectoryNotFound);
            source.TryMoveToExclusive(file).Status.ShouldBe(FileMoveStatus.DestinationDirectoryNotFound);
            source.TryMoveToExclusive(file, overwrite: true).Status.ShouldBe(FileMoveStatus.DestinationDirectoryNotFound);

            subdir.TryMoveToExclusive(dir.CombineDirectory("moved_dir")).Status.ShouldBe(DirectoryMoveStatus.SourceParentNotFound);
            sourceDir.TryMoveToExclusive(subdir).Status.ShouldBe(DirectoryMoveStatus.DestinationParentNotFound);

            source.Exists.ShouldBeTrue();
            sourceDir.Exists.ShouldBeTrue();
        });
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ThrowingCalls_ThrowDirectoryNotFoundOnWindows(bool throughMissingDirectory)
    {
        if (!OperatingSystem.IsWindows())
            return;

        WithPendingDirectory(throughMissingDirectory, (dir, pending, parent) => {
            var source = CreateFile(dir, "source.file");
            var sourceDir = dir.CombineDirectory("source_dir");
            sourceDir.Create();

            var file = parent.CombineFile("file");
            var subdir = parent.CombineDirectory("subdir");

            ShouldThrowNotFound(parent, () => file.OpenStream().Dispose());
            ShouldThrowNotFound(parent, () => file.OpenStream(FileMode.CreateNew).Dispose());
            ShouldThrowNotFound(parent, () => file.OpenHandle(FileMode.OpenOrCreate).Dispose());
            ShouldThrowNotFound(parent, () => file.Delete());
            ShouldThrowNotFound(parent, () => file.Delete(ignoreNotFound: false));
            ShouldThrowNotFound(parent, () => file.FlushToDisk());
            ShouldThrowNotFound(parent, () => _ = file.Attributes);
            ShouldThrowNotFound(subdir, () => _ = subdir.Attributes);

            ShouldThrowNotFound(parent, () => file.TryCreateNew().ThrowIfFailed());
            ShouldThrowNotFound(parent, () => file.TryDelete().ThrowIfFailed());

            ShouldThrowNotFound(parent, () => source.CopyTo(file));
            ShouldThrowNotFound(parent, () => source.MoveTo(file));
            ShouldThrowNotFound(parent, () => source.MoveTo(file, overwrite: true));
            ShouldThrowNotFound(parent, () => source.Replace(file, null));

            ShouldThrowNotFound(parent, () => file.MoveToExclusive(dir.CombineFile("moved.file")));
            ShouldThrowNotFound(parent, () => source.MoveToExclusive(file));
            ShouldThrowNotFound(parent, () => source.MoveToExclusive(file, overwrite: true));
            ShouldThrowNotFound(parent, () => subdir.TryMoveToExclusive(dir.CombineDirectory("moved_dir")).ThrowIfFailed());
            ShouldThrowNotFound(parent, () => sourceDir.TryMoveToExclusive(subdir).ThrowIfFailed());

            source.Exists.ShouldBeTrue();
            sourceDir.Exists.ShouldBeTrue();
        });
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ExistsAndState_AnswerParentDoesNotExistOnWindows(bool throughMissingDirectory)
    {
        if (!OperatingSystem.IsWindows())
            return;

        WithPendingDirectory(throughMissingDirectory, (dir, pending, parent) => {
            var file = parent.CombineFile("file");
            var subdir = parent.CombineDirectory("subdir");

            file.Exists.ShouldBeFalse();
            file.State.ShouldBe(EntryState.ParentDoesNotExist);
            subdir.Exists.ShouldBeFalse();
            subdir.State.ShouldBe(EntryState.ParentDoesNotExist);
        });
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void InfoEnumerationAndDirectoryDelete_ThrowNotFoundOnWindows(bool throughMissingDirectory)
    {
        if (!OperatingSystem.IsWindows())
            return;

        WithPendingDirectory(throughMissingDirectory, (dir, pending, parent) => {
            var file = parent.CombineFile("file");
            var subdir = parent.CombineDirectory("subdir");

            // As for a path in a directory that is not there: the info of a file throws that the file is not found, and the rest name the directory.
            Should.Throw<FileNotFoundException>(() => file.GetInfo()).Message.ShouldBe($"Could not find file '{file.PathDisplay}'.");
            Should.Throw<DirectoryNotFoundException>(() => parent.GetInfo("file")).Message
                .ShouldBe($"A parent directory in the path '{file.PathDisplay}' does not exist.");

            ShouldThrowNotFound(subdir, () => subdir.GetInfo());
            ShouldThrowNotFound(subdir, () => _ = subdir.IsEmpty);
            ShouldThrowNotFound(subdir, () => subdir.GetChildEntries().ToList());
            ShouldThrowNotFound(subdir, () => subdir.GetChildFilesInfo().ToList());
            ShouldThrowNotFound(subdir, () => subdir.GetRelativeChildEntries().ToList());
            ShouldThrowNotFound(subdir, () => subdir.Delete());
            ShouldThrowNotFound(subdir, () => subdir.Delete(recursive: true, ignoreNotFound: false));
        });
    }

    [TestMethod]
    public void PendingDirectoryItself_IsStillDeletePendingOnWindows()
    {
        if (!OperatingSystem.IsWindows())
            return;

        WithPendingDirectory(throughMissingDirectory: false, (dir, pending, parent) => {
            pending.Exists.ShouldBeTrue();
            pending.State.ShouldBe(EntryState.Exists);

            var result = pending.TryMoveToExclusive(dir.CombineDirectory("moved_dir"));
            result.Status.ShouldBe(DirectoryMoveStatus.SourceDeletePending);
            Should.Throw<IOException>(result.ThrowIfFailed).ShouldBeOfType<FileDeletePendingException>();

            dir.CombineFile("pending_dir").TryCreateNew().Status.ShouldBe(FileCreateStatus.DeletePending);

            // Its info, contents and deletion are not those of a path in it, so access to it is still denied.
            Should.Throw<UnauthorizedIOAccessException>(() => _ = pending.IsEmpty);
            Should.Throw<UnauthorizedIOAccessException>(() => pending.GetChildEntries().ToList());
        });
    }

    [TestMethod]
    public void Statuses_AllocateNothingOnWindows()
    {
        if (!OperatingSystem.IsWindows())
            return;

        WithPendingDirectory(throughMissingDirectory: false, (dir, pending, parent) => {
            var source = CreateFile(dir, "source.file");
            var sourceDir = dir.CombineDirectory("source_dir");
            sourceDir.Create();

            var file = parent.CombineFile("file");
            var subdir = parent.CombineDirectory("subdir");
            var movedFile = dir.CombineFile("moved.file");
            var movedDir = dir.CombineDirectory("moved_dir");

            MeasureAllocations(() => file.TryCreateNew().Status is FileCreateStatus.DirectoryNotFound).ShouldBe(0);
            MeasureAllocations(() => file.TryDelete().Status is FileDeleteStatus.DirectoryNotFound).ShouldBe(0);
            MeasureAllocations(() => file.TryMoveToExclusive(movedFile).Status is FileMoveStatus.SourceDirectoryNotFound).ShouldBe(0);
            MeasureAllocations(() => source.TryMoveToExclusive(file).Status is FileMoveStatus.DestinationDirectoryNotFound).ShouldBe(0);
            MeasureAllocations(() => source.TryMoveToExclusive(file, overwrite: true).Status is FileMoveStatus.DestinationDirectoryNotFound).ShouldBe(0);
            MeasureAllocations(() => subdir.TryMoveToExclusive(movedDir).Status is DirectoryMoveStatus.SourceParentNotFound).ShouldBe(0);
            MeasureAllocations(() => sourceDir.TryMoveToExclusive(subdir).Status is DirectoryMoveStatus.DestinationParentNotFound).ShouldBe(0);
        });
    }
}
