using System.Diagnostics;
using System.Security.AccessControl;

namespace Singulink.IO.FileSystem.Tests;

/// <summary>
/// Tests the results of <see cref="IAbsoluteDirectoryPath.TryMoveToExclusive"/>, what it still throws, and that it allocates nothing. They run against
/// the Windows implementation on Windows and the Unix one elsewhere.
/// </summary>
[PrefixTestClass]
public class DirectoryTryMoveToExclusiveTests
{
    private const string TestDirName = "_test_dir_trymovetoexclusive";

    // The HResult of the exception that Windows reports access denied with.
    private const int AccessDenied = unchecked((int)0x80070005);

    // The HResult of the IOException that Windows reports a sharing violation with.
    private const int SharingViolation = unchecked((int)0x80070020);

    // The HResult of DirectoryNotFoundException, which is the same on every platform.
    private const int PathNotFound = unchecked((int)0x80070003);

    private static readonly byte[] Content = [1, 2, 3, 4, 5];

    /// <summary>
    /// Creates a directory, with a file in it and a file in a directory in it unless it is to be empty.
    /// </summary>
    private static IAbsoluteDirectoryPath CreateDirectory(IAbsoluteDirectoryPath parent, string name, bool empty = false)
    {
        var dir = parent.CombineDirectory(name);
        dir.Create();

        if (!empty)
        {
            WriteFile(dir.CombineFile("data.file"));
            dir.CombineDirectory("sub").Create();
            WriteFile(dir.CombineDirectory("sub").CombineFile("inner.file"));
        }

        return dir;
    }

    private static void WriteFile(IAbsoluteFilePath file)
    {
        using var stream = file.OpenStream(FileMode.CreateNew, FileAccess.Write);
        stream.Write(Content);
    }

    private static byte[] ReadFile(IAbsoluteFilePath file)
    {
        using var stream = file.OpenStream(FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        byte[] content = new byte[stream.Length];
        stream.ReadExactly(content);

        return content;
    }

    /// <summary>
    /// Checks that the directory is there with what <see cref="CreateDirectory"/> put in it.
    /// </summary>
    private static void ShouldHaveItsContent(IAbsoluteDirectoryPath dir)
    {
        dir.Exists.ShouldBeTrue();
        ReadFile(dir.CombineFile("data.file")).ShouldBe(Content);
        ReadFile(dir.CombineDirectory("sub").CombineFile("inner.file")).ShouldBe(Content);
        dir.GetChildEntries().Count().ShouldBe(2);
    }

    /// <summary>
    /// Gets a directory path that points to an existing file.
    /// </summary>
    private static IAbsoluteDirectoryPath AsDirectory(IAbsoluteFilePath file)
    {
        return DirectoryPath.ParseAbsolute(file.PathDisplay + file.PathFormat.Separator, PathOptions.None);
    }

    /// <summary>
    /// Gets the path of the directory as the path of an entry, without the separator that it ends with.
    /// </summary>
    private static string AsEntry(IAbsoluteDirectoryPath dir) => dir.PathExport.TrimEnd('\\', '/');

    private static bool TryCreateSymbolicLink(IAbsoluteDirectoryPath link, string target)
    {
        try
        {
            Directory.CreateSymbolicLink(AsEntry(link), target);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException && OperatingSystem.IsWindows())
        {
            // Creating a symbolic link on Windows needs a privilege or developer mode.
            return false;
        }
    }

    // ---- Moved ----

    [TestMethod]
    public void Moves()
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        var source = CreateDirectory(dir, "source");
        var destination = CreateDirectory(dir, "parent", empty: true).CombineDirectory("destination");

        source.TryMoveToExclusive(destination).Status.ShouldBe(DirectoryMoveStatus.Moved);

        source.State.ShouldBe(EntryState.ParentExists);
        ShouldHaveItsContent(destination);
    }

    [TestMethod]
    public void Renames()
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        var source = CreateDirectory(dir, "source");
        var destination = dir.CombineDirectory("destination");

        source.TryMoveToExclusive(destination).Status.ShouldBe(DirectoryMoveStatus.Moved);

        source.Exists.ShouldBeFalse();
        ShouldHaveItsContent(destination);
        dir.GetChildEntries().Count().ShouldBe(1);
    }

    [TestMethod]
    public void EmptyDirectory_Moves()
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        var source = CreateDirectory(dir, "source", empty: true);
        var destination = dir.CombineDirectory("destination");

        source.TryMoveToExclusive(destination).Status.ShouldBe(DirectoryMoveStatus.Moved);

        source.Exists.ShouldBeFalse();
        destination.IsEmpty.ShouldBeTrue();
    }

    [TestMethod]
    public void MovedBack_Moves()
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        var source = CreateDirectory(dir, "source");
        var destination = dir.CombineDirectory("destination");

        source.TryMoveToExclusive(destination).Status.ShouldBe(DirectoryMoveStatus.Moved);
        destination.TryMoveToExclusive(source).Status.ShouldBe(DirectoryMoveStatus.Moved);

        ShouldHaveItsContent(source);
        destination.Exists.ShouldBeFalse();
    }

    [TestMethod]
    public void SymbolicLink_MovesLinkAndNotTarget()
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        var target = CreateDirectory(dir, "target");
        var link = dir.CombineDirectory("link");
        var movedLink = dir.CombineDirectory("moved_link");

        if (!TryCreateSymbolicLink(link, AsEntry(target)))
            return;

        link.TryMoveToExclusive(movedLink).Status.ShouldBe(DirectoryMoveStatus.Moved);

        link.Exists.ShouldBeFalse();
        File.GetAttributes(AsEntry(movedLink)).HasFlag(FileAttributes.ReparsePoint).ShouldBeTrue();
        File.GetAttributes(AsEntry(target)).HasFlag(FileAttributes.ReparsePoint).ShouldBeFalse();

        // The directory is where it was, and is what the link points to under its new name.
        ShouldHaveItsContent(target);
        ShouldHaveItsContent(movedLink);

        link.TryMoveToExclusive(movedLink).Status.ShouldBe(DirectoryMoveStatus.SourceNotFound);
    }

    [TestMethod]
    public void DirectoryBeingListed_Moves()
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        var source = CreateDirectory(dir, "source");
        var destination = dir.CombineDirectory("destination");

        // A handle that lists the directory shares deletion, so it does not keep the directory from being moved on Windows either.
        using (var entries = Directory.EnumerateFileSystemEntries(source.PathExport).GetEnumerator())
        {
            entries.MoveNext().ShouldBeTrue();
            source.TryMoveToExclusive(destination).Status.ShouldBe(DirectoryMoveStatus.Moved);
        }

        ShouldHaveItsContent(destination);
    }

    [TestMethod]
    public void FileInDirectoryOpen_MovesOnUnixAndHandleStaysValid()
    {
        if (OperatingSystem.IsWindows())
            return;

        var dir = CreateEmptyTestDirectory(TestDirName);
        var source = CreateDirectory(dir, "source");
        var destination = dir.CombineDirectory("destination");

        // Open handles never keep a directory from being moved on Unix.
        using (var stream = source.CombineFile("data.file").OpenStream(FileMode.Open, FileAccess.Read, FileShare.None))
        {
            source.TryMoveToExclusive(destination).Status.ShouldBe(DirectoryMoveStatus.Moved);

            byte[] read = new byte[Content.Length];
            stream.ReadExactly(read);
            read.ShouldBe(Content);
        }

        ShouldHaveItsContent(destination);
    }

    [TestMethod]
    public void NonAsciiAndLongPaths_MoveAndReport()
    {
        var testDir = CreateEmptyTestDirectory(TestDirName);
        var dir = testDir;

        // Longer than the Windows MAX_PATH (260 characters), than the buffers that the paths are converted to UTF-8 in on Unix (512 bytes) and than
        // the buffer that the new path is passed in on Windows (1024 bytes).
        for (int i = 0; i < 8; i++)
            dir = dir.CombineDirectory($"{i}_{new string('d', 50)}_\u00E9");

        try
        {
            dir.Create();
            var source = CreateDirectory(dir, "donn\u00E9es \u65E5\u672C\u8A9E");
            var destination = dir.CombineDirectory($"\u0444\u0430\u0439\u043B_{new string('f', 100)}");
            var missingDir = dir.CombineDirectory("\u00E9t\u00E9 \u590F");

            destination.PathExport.Length.ShouldBeGreaterThan(512);

            source.TryMoveToExclusive(missingDir.CombineDirectory(destination.Name)).Status.ShouldBe(DirectoryMoveStatus.DestinationParentNotFound);
            missingDir.CombineDirectory(source.Name).TryMoveToExclusive(destination).Status.ShouldBe(DirectoryMoveStatus.SourceParentNotFound);

            source.TryMoveToExclusive(destination).Status.ShouldBe(DirectoryMoveStatus.Moved);
            source.TryMoveToExclusive(destination).Status.ShouldBe(DirectoryMoveStatus.SourceNotFound);
            source.TryMoveToExclusive(missingDir.CombineDirectory(destination.Name)).Status.ShouldBe(DirectoryMoveStatus.SourceNotFound);
            ShouldHaveItsContent(destination);

            CreateDirectory(dir, source.Name, empty: true);
            destination.TryMoveToExclusive(source).Status.ShouldBe(DirectoryMoveStatus.DestinationExists);
            ShouldHaveItsContent(destination);
        }
        finally
        {
            // Don't leave paths behind that tools without long path support fail on.
            testDir.Delete(recursive: true);
        }
    }

    // ---- Source not found ----

    [TestMethod]
    public void MissingSource_ReturnsSourceNotFound()
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        var destination = dir.CombineDirectory("destination");

        dir.CombineDirectory("missing").TryMoveToExclusive(destination).Status.ShouldBe(DirectoryMoveStatus.SourceNotFound);

        destination.Exists.ShouldBeFalse();
    }

    [TestMethod]
    public void MovedAlready_ReturnsSourceNotFound()
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        var source = CreateDirectory(dir, "source");

        source.TryMoveToExclusive(dir.CombineDirectory("destination1")).Status.ShouldBe(DirectoryMoveStatus.Moved);

        // What a party gets that lost the directory to another one.
        source.TryMoveToExclusive(dir.CombineDirectory("destination2")).Status.ShouldBe(DirectoryMoveStatus.SourceNotFound);

        ShouldHaveItsContent(dir.CombineDirectory("destination1"));
        dir.CombineDirectory("destination2").Exists.ShouldBeFalse();
    }

    [TestMethod]
    public void MissingSource_IsReportedBeforeTheDestination()
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        var missing = dir.CombineDirectory("missing");
        var existing = CreateDirectory(dir, "existing");

        missing.TryMoveToExclusive(dir.CombineDirectory("missing_dir").CombineDirectory("destination")).Status.ShouldBe(DirectoryMoveStatus.SourceNotFound);
        missing.TryMoveToExclusive(existing).Status.ShouldBe(DirectoryMoveStatus.SourceNotFound);

        ShouldHaveItsContent(existing);
    }

    // ---- Source parent not found ----

    [TestMethod]
    public void MissingSourceParent_ReturnsSourceParentNotFound()
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        var source = dir.CombineDirectory("missing_dir").CombineDirectory("source");

        source.TryMoveToExclusive(dir.CombineDirectory("destination")).Status.ShouldBe(DirectoryMoveStatus.SourceParentNotFound);

        // Reported before what is wrong with the destination.
        source.TryMoveToExclusive(dir.CombineDirectory("other_missing_dir").CombineDirectory("destination"))
            .Status.ShouldBe(DirectoryMoveStatus.SourceParentNotFound);

        dir.IsEmpty.ShouldBeTrue();
    }

    [TestMethod]
    public void MissingSourceGrandparent_ReturnsSourceParentNotFound()
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        var source = dir.CombineDirectory("missing_dir").CombineDirectory("missing_subdir").CombineDirectory("source");

        source.TryMoveToExclusive(dir.CombineDirectory("destination")).Status.ShouldBe(DirectoryMoveStatus.SourceParentNotFound);
    }

    [TestMethod]
    public void SourceParentIsFile_ReturnsSourceParentNotFound()
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        var file = dir.CombineFile("existing.file");
        WriteFile(file);

        AsDirectory(file).CombineDirectory("source").TryMoveToExclusive(dir.CombineDirectory("destination"))
            .Status.ShouldBe(DirectoryMoveStatus.SourceParentNotFound);

        ReadFile(file).ShouldBe(Content);
    }

    [TestMethod]
    public void MissingVolume_ReturnsSourceParentNotFound()
    {
        if (!OperatingSystem.IsWindows())
            return;

        var drives = DriveInfo.GetDrives().Select(d => char.ToUpperInvariant(d.Name[0])).ToHashSet();
        char letter = "ZYXWVUTSRQPONMLKJIHGFED".FirstOrDefault(c => !drives.Contains(c));

        if (letter is '\0')
            return;

        var dir = CreateEmptyTestDirectory(TestDirName);

        DirectoryPath.ParseAbsolute($@"{letter}:\missing\").TryMoveToExclusive(dir.CombineDirectory("destination"))
            .Status.ShouldBe(DirectoryMoveStatus.SourceParentNotFound);
        DirectoryPath.ParseAbsolute($@"{letter}:\dir\missing\").TryMoveToExclusive(dir.CombineDirectory("destination"))
            .Status.ShouldBe(DirectoryMoveStatus.SourceParentNotFound);
    }

    // ---- Destination parent not found ----

    [TestMethod]
    public void MissingDestinationParent_ReturnsDestinationParentNotFound()
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        var source = CreateDirectory(dir, "source");
        var destination = dir.CombineDirectory("missing_dir").CombineDirectory("destination");

        source.TryMoveToExclusive(destination).Status.ShouldBe(DirectoryMoveStatus.DestinationParentNotFound);

        // The directory is still there and the destination's parent directory was not created, so the caller creates it and tries again.
        ShouldHaveItsContent(source);
        destination.ParentDirectory!.Exists.ShouldBeFalse();

        destination.ParentDirectory.Create();
        source.TryMoveToExclusive(destination).Status.ShouldBe(DirectoryMoveStatus.Moved);
        ShouldHaveItsContent(destination);
    }

    [TestMethod]
    public void MissingDestinationGrandparent_ReturnsDestinationParentNotFound()
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        var source = CreateDirectory(dir, "source");

        source.TryMoveToExclusive(dir.CombineDirectory("missing_dir").CombineDirectory("missing_subdir").CombineDirectory("destination"))
            .Status.ShouldBe(DirectoryMoveStatus.DestinationParentNotFound);

        ShouldHaveItsContent(source);
    }

    [TestMethod]
    public void DestinationParentIsFile_ReturnsDestinationParentNotFound()
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        var source = CreateDirectory(dir, "source");
        var file = dir.CombineFile("existing.file");
        WriteFile(file);

        source.TryMoveToExclusive(AsDirectory(file).CombineDirectory("destination")).Status.ShouldBe(DirectoryMoveStatus.DestinationParentNotFound);

        ShouldHaveItsContent(source);
        ReadFile(file).ShouldBe(Content);
    }

    [TestMethod]
    public void DestinationParentIsSymbolicLink_FollowsIt()
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        var source = CreateDirectory(dir, "source");
        var target = CreateDirectory(dir, "target", empty: true);
        var link = dir.CombineDirectory("link");

        if (!TryCreateSymbolicLink(link, AsEntry(target)))
            return;

        source.TryMoveToExclusive(link.CombineDirectory("destination")).Status.ShouldBe(DirectoryMoveStatus.Moved);

        ShouldHaveItsContent(target.CombineDirectory("destination"));
    }

    // ---- Destination exists ----

    [TestMethod]
    public void DestinationIsEmptyDirectory_ReturnsDestinationExistsAndReplacesNothing()
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        var source = CreateDirectory(dir, "source");
        var destination = CreateDirectory(dir, "destination", empty: true);

        // A plain rename replaces an empty directory on Unix.
        source.TryMoveToExclusive(destination).Status.ShouldBe(DirectoryMoveStatus.DestinationExists);

        ShouldHaveItsContent(source);
        destination.IsEmpty.ShouldBeTrue();
    }

    [TestMethod]
    public void DestinationIsDirectoryWithContent_ReturnsDestinationExistsAndMergesNothing()
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        var source = CreateDirectory(dir, "source", empty: true);
        var other = source.CombineFile("other.file");
        WriteFile(other);

        var destination = CreateDirectory(dir, "destination");

        source.TryMoveToExclusive(destination).Status.ShouldBe(DirectoryMoveStatus.DestinationExists);

        ReadFile(other).ShouldBe(Content);
        ShouldHaveItsContent(destination);
    }

    [TestMethod]
    public void DestinationIsFile_ReturnsDestinationExists()
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        var source = CreateDirectory(dir, "source");
        var file = dir.CombineFile("destination");
        WriteFile(file);

        source.TryMoveToExclusive(AsDirectory(file)).Status.ShouldBe(DirectoryMoveStatus.DestinationExists);

        ShouldHaveItsContent(source);
        ReadFile(file).ShouldBe(Content);
    }

    [TestMethod]
    public void DestinationIsSymbolicLinkWithoutTarget_ReturnsDestinationExists()
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        var source = CreateDirectory(dir, "source");
        var link = dir.CombineDirectory("link");

        if (!TryCreateSymbolicLink(link, AsEntry(dir.CombineDirectory("missing_target"))))
            return;

        // The link has the name although what it points to is not there.
        source.TryMoveToExclusive(link).Status.ShouldBe(DirectoryMoveStatus.DestinationExists);

        ShouldHaveItsContent(source);
        dir.CombineDirectory("missing_target").Exists.ShouldBeFalse();
    }

    [TestMethod]
    public void DestinationIsRoot_ReturnsDestinationExists()
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        var source = CreateDirectory(dir, "source");

        // Whatever the system says to a rename to a root, which depends on where the root is.
        source.TryMoveToExclusive(dir.RootDirectory).Status.ShouldBe(DirectoryMoveStatus.DestinationExists);
        ShouldHaveItsContent(source);

        // What is wrong with the directory is still returned first.
        dir.CombineDirectory("missing").TryMoveToExclusive(dir.RootDirectory).Status.ShouldBe(DirectoryMoveStatus.SourceNotFound);
    }

    [TestMethod]
    public void DestinationIsParent_ReturnsDestinationExists()
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        var source = CreateDirectory(dir, "source");

        source.TryMoveToExclusive(dir).Status.ShouldBe(DirectoryMoveStatus.DestinationExists);

        ShouldHaveItsContent(source);
    }

    [TestMethod]
    public void DestinationDeletePending_ReturnsDestinationExistsOnWindows()
    {
        if (!OperatingSystem.IsWindows())
            return;

        var dir = CreateEmptyTestDirectory(TestDirName);
        var source = CreateDirectory(dir, "source");
        var destination = CreateDirectory(dir, "destination", empty: true);

        // The destination was deleted and keeps its name until the handle is closed.
        using (DeleteDirectoryAndKeepPending(destination))
            source.TryMoveToExclusive(destination).Status.ShouldBe(DirectoryMoveStatus.DestinationExists);

        source.TryMoveToExclusive(destination).Status.ShouldBe(DirectoryMoveStatus.Moved);
        ShouldHaveItsContent(destination);
    }

    // ---- In use and delete pending (Windows) ----

    [TestMethod]
    [DataRow(FileShare.None)]
    [DataRow(FileShare.ReadWrite)]
    public void SourceOpenWithoutDeleteSharing_ReturnsSourceInUseOnWindows(FileShare share)
    {
        if (!OperatingSystem.IsWindows())
            return;

        var dir = CreateEmptyTestDirectory(TestDirName);
        var source = CreateDirectory(dir, "source");
        var destination = dir.CombineDirectory("destination");

        using (OpenDirectory(source, share))
        {
            source.TryMoveToExclusive(destination).Status.ShouldBe(DirectoryMoveStatus.SourceInUse);

            source.Exists.ShouldBeTrue();
            destination.Exists.ShouldBeFalse();
        }

        // A caller that tries again once the handle is closed moves the directory.
        source.TryMoveToExclusive(destination).Status.ShouldBe(DirectoryMoveStatus.Moved);
        ShouldHaveItsContent(destination);
    }

    [TestMethod]
    public void SourceOpenWithDeleteSharing_MovesOnWindows()
    {
        if (!OperatingSystem.IsWindows())
            return;

        var dir = CreateEmptyTestDirectory(TestDirName);
        var source = CreateDirectory(dir, "source");
        var destination = dir.CombineDirectory("destination");

        using (OpenDirectory(source, FileShare.ReadWrite | FileShare.Delete))
            source.TryMoveToExclusive(destination).Status.ShouldBe(DirectoryMoveStatus.Moved);

        ShouldHaveItsContent(destination);
    }

    [TestMethod]
    [DataRow(FileShare.None, false)]
    [DataRow(FileShare.ReadWrite | FileShare.Delete, false)]
    [DataRow(FileShare.None, true)]
    [DataRow(FileShare.ReadWrite | FileShare.Delete, true)]
    public void FileInDirectoryOpen_ReturnsSourceInUseOnWindows(FileShare share, bool nested)
    {
        if (!OperatingSystem.IsWindows())
            return;

        var dir = CreateEmptyTestDirectory(TestDirName);
        var source = CreateDirectory(dir, "source");
        var destination = CreateDirectory(dir, "parent", empty: true).CombineDirectory("destination");
        var file = nested ? source.CombineDirectory("sub").CombineFile("inner.file") : source.CombineFile("data.file");

        // Windows does not move a directory while something in it is open, whatever the handle shares, and reports that as access denied.
        using (file.OpenStream(FileMode.Open, FileAccess.Read, share))
        {
            source.TryMoveToExclusive(destination).Status.ShouldBe(DirectoryMoveStatus.SourceInUse);

            source.Exists.ShouldBeTrue();
            destination.Exists.ShouldBeFalse();
        }

        // A caller that tries again once the handle is closed moves the directory.
        source.TryMoveToExclusive(destination).Status.ShouldBe(DirectoryMoveStatus.Moved);
        ShouldHaveItsContent(destination);
    }

    [TestMethod]
    public void DirectoryInDirectoryOpen_ReturnsSourceInUseOnWindows()
    {
        if (!OperatingSystem.IsWindows())
            return;

        var dir = CreateEmptyTestDirectory(TestDirName);
        var source = CreateDirectory(dir, "source");
        var destination = dir.CombineDirectory("destination");

        using (OpenDirectory(source.CombineDirectory("sub"), FileShare.ReadWrite | FileShare.Delete))
            source.TryMoveToExclusive(destination).Status.ShouldBe(DirectoryMoveStatus.SourceInUse);

        source.TryMoveToExclusive(destination).Status.ShouldBe(DirectoryMoveStatus.Moved);
    }

    [TestMethod]
    public void FileInDirectoryOpen_IsReportedBeforeAnExistingDestinationOnWindows()
    {
        if (!OperatingSystem.IsWindows())
            return;

        var dir = CreateEmptyTestDirectory(TestDirName);
        var source = CreateDirectory(dir, "source");
        var existing = CreateDirectory(dir, "existing", empty: true);

        using (source.CombineFile("data.file").OpenStream(FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        {
            // What is wrong with the directory is returned before what is wrong with the destination, as it is for a directory that is not found.
            source.TryMoveToExclusive(existing).Status.ShouldBe(DirectoryMoveStatus.SourceInUse);

            // A parent directory that is missing is found missing whether or not something is open in the directory.
            source.TryMoveToExclusive(dir.CombineDirectory("missing_dir").CombineDirectory("destination"))
                .Status.ShouldBe(DirectoryMoveStatus.DestinationParentNotFound);
        }

        source.TryMoveToExclusive(existing).Status.ShouldBe(DirectoryMoveStatus.DestinationExists);
    }

    [TestMethod]
    public void SourceDeletePending_ReturnsSourceDeletePendingOnWindows()
    {
        if (!OperatingSystem.IsWindows())
            return;

        var dir = CreateEmptyTestDirectory(TestDirName);
        var source = CreateDirectory(dir, "source", empty: true);
        var destination = dir.CombineDirectory("destination");

        using (DeleteDirectoryAndKeepPending(source))
        {
            // The directory was deleted and stays until the handle is closed. Windows reports that as access denied, which is not what is wrong.
            source.TryMoveToExclusive(destination).Status.ShouldBe(DirectoryMoveStatus.SourceDeletePending);
            destination.Exists.ShouldBeFalse();
        }

        // The deletion completes by itself once the handle is closed, so a caller that tries again finds the directory gone.
        source.TryMoveToExclusive(destination).Status.ShouldBe(DirectoryMoveStatus.SourceNotFound);
    }

    // ---- Still thrown ----

    [TestMethod]
    public void DestinationParentDeniesAddingDirectories_ThrowsUnauthorizedOnWindows()
    {
        if (!OperatingSystem.IsWindows())
            return;

        var dir = CreateEmptyTestDirectory(TestDirName);
        var source = CreateDirectory(dir, "source");
        var deniedDir = CreateDirectory(dir, "denied_dir", empty: true);
        var destination = deniedDir.CombineDirectory("destination");

        // Access really is denied here, so it is a failure and not the directory being in use: with or without something open in it.
        using (DenyDirectoryRights(deniedDir, FileSystemRights.CreateDirectories))
        {
            Should.Throw<UnauthorizedIOAccessException>(() => source.TryMoveToExclusive(destination)).HResult.ShouldBe(AccessDenied);

            using (source.CombineFile("data.file").OpenStream(FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                Should.Throw<UnauthorizedIOAccessException>(() => source.TryMoveToExclusive(destination)).HResult.ShouldBe(AccessDenied);

            ShouldHaveItsContent(source);
        }

        source.TryMoveToExclusive(destination).Status.ShouldBe(DirectoryMoveStatus.Moved);
    }

    [TestMethod]
    public void SourceDeleteDenied_ThrowsUnauthorizedOnWindows()
    {
        if (!OperatingSystem.IsWindows())
            return;

        var dir = CreateEmptyTestDirectory(TestDirName);
        var sourceParent = CreateDirectory(dir, "denied_dir", empty: true);
        var source = CreateDirectory(sourceParent, "source");
        var destination = dir.CombineDirectory("destination");

        // The right to delete a directory, which a move needs, comes from the directory or from its parent directory, so it is denied on both.
        using (DenyDirectoryRights(sourceParent, FileSystemRights.DeleteSubdirectoriesAndFiles))
        using (DenyDirectoryRights(source, FileSystemRights.Delete))
        {
            Should.Throw<UnauthorizedIOAccessException>(() => source.TryMoveToExclusive(destination)).HResult.ShouldBe(AccessDenied);

            ShouldHaveItsContent(source);
            destination.Exists.ShouldBeFalse();
        }

        source.TryMoveToExclusive(destination).Status.ShouldBe(DirectoryMoveStatus.Moved);
    }

    [TestMethod]
    public void DestinationParentNotWritable_ThrowsUnauthorizedOnUnix()
    {
        if (OperatingSystem.IsWindows() || Environment.UserName is "root")
            return;

        var dir = CreateEmptyTestDirectory(TestDirName);
        var source = CreateDirectory(dir, "source");
        var lockedDir = CreateDirectory(dir, "locked_dir", empty: true);

        File.SetUnixFileMode(lockedDir.PathExport, UnixFileMode.UserRead | UnixFileMode.UserExecute);

        try
        {
            Should.Throw<UnauthorizedIOAccessException>(() => source.TryMoveToExclusive(lockedDir.CombineDirectory("destination")));
        }
        finally
        {
            File.SetUnixFileMode(lockedDir.PathExport, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        ShouldHaveItsContent(source);
        lockedDir.IsEmpty.ShouldBeTrue();
    }

    [TestMethod]
    public void SourceIsFile_ThrowsIOException()
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        var file = dir.CombineFile("existing.file");
        WriteFile(file);

        var source = AsDirectory(file);
        var destination = dir.CombineDirectory("destination");

        Should.Throw<IOException>(() => source.TryMoveToExclusive(destination))
            .ShouldBeOfType<IOException>()
            .Message.ShouldBe($"The path '{source.PathDisplay}' points to a file, not a directory.");

        // A file is not moved by the move of a directory.
        ReadFile(file).ShouldBe(Content);
        dir.GetChildEntries().Count().ShouldBe(1);
    }

    [TestMethod]
    public void SourceIsRoot_ThrowsIOException()
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        var root = dir.RootDirectory;

        Should.Throw<IOException>(() => root.TryMoveToExclusive(dir.CombineDirectory("destination")))
            .ShouldBeOfType<IOException>()
            .Message.ShouldBe($"The root directory '{root.PathDisplay}' cannot be moved.");

        dir.IsEmpty.ShouldBeTrue();
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void DestinationInSource_ThrowsIOException(bool nested)
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        var source = CreateDirectory(dir, "source");
        var destination = nested ? source.CombineDirectory("sub").CombineDirectory("destination") : source.CombineDirectory("destination");

        // Not the directory being in use, which is how Windows reports a move into a directory in the directory itself.
        Should.Throw<IOException>(() => source.TryMoveToExclusive(destination))
            .ShouldBeOfType<IOException>()
            .Message.ShouldBe($"The directory '{source.PathDisplay}' cannot be moved to '{destination.PathDisplay}', which is in the directory itself.");

        ShouldHaveItsContent(source);
    }

    // ---- RequiresCopy ----

    [TestMethod]
    public void OtherVolume_ReturnsRequiresCopyAndDoesNotCopy()
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        using var other = GetOtherVolume(dir, writable: false);
        var source = CreateDirectory(dir, "source");
        var destination = other.Directory.CombineDirectory("destination");

        var result = source.TryMoveToExclusive(destination);
        result.Status.ShouldBe(DirectoryMoveStatus.RequiresCopy);

        // What the result throws is what the move threw before it returned this status.
        var thrown = Should.Throw<IOException>(result.ThrowIfFailed);
        thrown.ShouldBeOfType<IOException>();

        if (OperatingSystem.IsWindows())
        {
            thrown.HResult.ShouldBe(unchecked((int)0x80070011));
            thrown.Message.ShouldBe($"The system cannot move the file to a different disk drive. Path: '{destination.PathDisplay}'.");
        }
        else
        {
            thrown.HResult.ShouldBe(18);
            thrown.Message.ShouldStartWith($"Failed to move directory '{source.PathDisplay}' to '{destination.PathDisplay}': rename failed with error 18 (");
        }

        ShouldHaveItsContent(source);
        destination.Exists.ShouldBeFalse();
    }

    [TestMethod]
    public void OtherVolume_MissingSource_ReturnsSourceNotFound()
    {
        // Linux finds that the destination is on another mount before it looks for the directory.
        var dir = CreateEmptyTestDirectory(TestDirName);
        using var other = GetOtherVolume(dir, writable: false);
        var destination = other.Directory.CombineDirectory("destination");

        dir.CombineDirectory("missing").TryMoveToExclusive(destination).Status.ShouldBe(DirectoryMoveStatus.SourceNotFound);
        dir.CombineDirectory("missing").CombineDirectory("missing").TryMoveToExclusive(destination).Status
            .ShouldBe(DirectoryMoveStatus.SourceParentNotFound);
    }

    [TestMethod]
    public void OtherVolume_MissingDestinationParent_ReturnsDestinationParentNotFound()
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        using var other = GetOtherVolume(dir, writable: false);
        var source = CreateDirectory(dir, "source");

        source.TryMoveToExclusive(other.Directory.CombineDirectory("missing").CombineDirectory("destination")).Status
            .ShouldBe(DirectoryMoveStatus.DestinationParentNotFound);

        ShouldHaveItsContent(source);
    }

    [TestMethod]
    public void OtherVolume_DestinationExists_ReplacesNothing()
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        using var other = GetOtherVolume(dir);
        var source = CreateDirectory(dir, "source");
        var destination = other.Directory.CombineDirectory("destination");
        destination.Create();

        // Whether the destination exists is not known with this result: macOS refuses an existing destination before it looks at the volumes.
        var expected = OperatingSystem.IsMacOS() ? DirectoryMoveStatus.DestinationExists : DirectoryMoveStatus.RequiresCopy;
        source.TryMoveToExclusive(destination).Status.ShouldBe(expected);

        ShouldHaveItsContent(source);
        destination.IsEmpty.ShouldBeTrue();
    }

    [TestMethod]
    public void OtherPlatformFormat_Throws()
    {
        var format = OperatingSystem.IsWindows() ? PathFormat.Unix : PathFormat.Windows;
        string otherPath = OperatingSystem.IsWindows() ? "/data/dir/" : @"C:\data\dir\";

        var dir = CreateEmptyTestDirectory(TestDirName);
        var source = CreateDirectory(dir, "source");
        var otherDir = DirectoryPath.ParseAbsolute(otherPath, format);

        Should.Throw<InvalidOperationException>(() => otherDir.TryMoveToExclusive(source));
        Should.Throw<ArgumentException>(() => source.TryMoveToExclusive(otherDir)).ParamName.ShouldBe("destinationDir");

        ShouldHaveItsContent(source);
    }

    // ---- Directories that cannot be read (Unix) ----

    [TestMethod]
    public void SourceParentNotReadable_StillSaysWhatIsMissing()
    {
        if (OperatingSystem.IsWindows())
            return;

        var dir = CreateEmptyTestDirectory(TestDirName);
        var sourceParent = CreateDirectory(dir, "write_only_dir", empty: true);
        var source = CreateDirectory(sourceParent, "source");
        var missing = sourceParent.CombineDirectory("missing");
        var destination = dir.CombineDirectory("destination");

        // A directory can be moved out of a directory with write and search permission. Looking for a name in it needs no more, but opening it does.
        File.SetUnixFileMode(sourceParent.PathExport, UnixFileMode.UserWrite | UnixFileMode.UserExecute);

        try
        {
            // The permissions do not hold the superuser back, so this then runs like every other test.
            missing.TryMoveToExclusive(destination).Status.ShouldBe(DirectoryMoveStatus.SourceNotFound);
            source.TryMoveToExclusive(dir.CombineDirectory("missing_dir").CombineDirectory("destination"))
                .Status.ShouldBe(DirectoryMoveStatus.DestinationParentNotFound);
            sourceParent.CombineDirectory("missing_dir").CombineDirectory("missing").TryMoveToExclusive(destination)
                .Status.ShouldBe(DirectoryMoveStatus.SourceParentNotFound);

            source.TryMoveToExclusive(destination).Status.ShouldBe(DirectoryMoveStatus.Moved);
            source.TryMoveToExclusive(destination).Status.ShouldBe(DirectoryMoveStatus.SourceNotFound);
            ShouldHaveItsContent(destination);
        }
        finally
        {
            File.SetUnixFileMode(sourceParent.PathExport, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    [TestMethod]
    public void SourceParentNotSearchable_Throws()
    {
        if (OperatingSystem.IsWindows() || Environment.UserName is "root")
            return;

        var dir = CreateEmptyTestDirectory(TestDirName);
        var sourceParent = CreateDirectory(dir, "no_access_dir", empty: true);
        var source = CreateDirectory(sourceParent, "source");
        var destination = dir.CombineDirectory("destination");

        File.SetUnixFileMode(sourceParent.PathExport, UnixFileMode.None);

        try
        {
            // Whether the directory is there cannot be found out, so nothing is concluded.
            Should.Throw<UnauthorizedIOAccessException>(() => source.TryMoveToExclusive(destination));
            Should.Throw<UnauthorizedIOAccessException>(() => sourceParent.CombineDirectory("missing").TryMoveToExclusive(destination));
        }
        finally
        {
            File.SetUnixFileMode(sourceParent.PathExport, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        ShouldHaveItsContent(source);
    }

    // ---- The exception for a status ----

    [TestMethod]
    public void ThrowIfFailed_SaysWhatWasFound()
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        var source = CreateDirectory(dir, "source");
        var existing = CreateDirectory(dir, "existing", empty: true);
        var missing = dir.CombineDirectory("missing");
        var inMissingDir = dir.CombineDirectory("missing_dir").CombineDirectory("destination");

        Get(missing, existing, DirectoryMoveStatus.SourceNotFound).ShouldBeOfType<DirectoryNotFoundException>()
            .Message.ShouldBe($"Could not find directory '{missing.PathDisplay}'.");

        Get(inMissingDir, existing, DirectoryMoveStatus.SourceParentNotFound).ShouldBeOfType<DirectoryNotFoundException>()
            .Message.ShouldBe($"Could not find directory '{inMissingDir.ParentDirectory!.PathDisplay}'.");

        Get(source, inMissingDir, DirectoryMoveStatus.DestinationParentNotFound).ShouldBeOfType<DirectoryNotFoundException>()
            .Message.ShouldBe($"Could not find directory '{inMissingDir.ParentDirectory.PathDisplay}'.");

        var exists = Get(source, existing, DirectoryMoveStatus.DestinationExists).ShouldBeOfType<IOException>();

        if (OperatingSystem.IsWindows())
        {
            exists.HResult.ShouldBe(unchecked((int)0x800700B7));
            exists.Message.ShouldEndWith($" Path: '{existing.PathDisplay}'.");
        }
        else
        {
            exists.HResult.ShouldBe(17);
            exists.Message.ShouldStartWith($"Failed to move directory '{source.PathDisplay}' to '{existing.PathDisplay}': rename failed with error 17 (");
        }

        // Gets the result of the move and the exception that it throws.
        static IOException Get(IAbsoluteDirectoryPath from, IAbsoluteDirectoryPath to, DirectoryMoveStatus expected)
        {
            var result = from.TryMoveToExclusive(to);
            result.Status.ShouldBe(expected);
            result.ToString().ShouldBe(expected.ToString());

            return Should.Throw<IOException>(result.ThrowIfFailed);
        }
    }

    [TestMethod]
    public void ThrowIfFailed_Moved_DoesNotThrow()
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        var source = CreateDirectory(dir, "source");
        var destination = dir.CombineDirectory("destination");

        var result = source.TryMoveToExclusive(destination);
        result.Status.ShouldBe(DirectoryMoveStatus.Moved);
        result.ToString().ShouldBe("Moved");
        result.ThrowIfFailed();

        destination.Exists.ShouldBeTrue();
    }

    [TestMethod]
    public void Default_IsMovedAndDoesNotThrow()
    {
        DirectoryMoveResult result = default;

        result.Status.ShouldBe(DirectoryMoveStatus.Moved);
        result.ToString().ShouldBe("Moved");
        result.ThrowIfFailed();
    }

    [TestMethod]
    public void ThrowIfFailed_EveryStatus_ThrowsItsException()
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        var source = dir.CombineDirectory("source");
        var destination = dir.CombineDirectory("destination");

        // Every status on every platform, those of Windows only included: the exception is built from the status and the paths alone.
        foreach (var status in Enum.GetValues<DirectoryMoveStatus>())
        {
            var result = new DirectoryMoveResult(status, source, destination);
            result.Status.ShouldBe(status);
            result.ToString().ShouldBe(status.ToString());

            if (status is DirectoryMoveStatus.Moved)
            {
                result.ThrowIfFailed();
                continue;
            }

            var exception = Should.Throw<IOException>(result.ThrowIfFailed);

            (Type Type, int HResult) expected = status switch {
                DirectoryMoveStatus.SourceNotFound => (typeof(DirectoryNotFoundException), PathNotFound),
                DirectoryMoveStatus.SourceParentNotFound => (typeof(DirectoryNotFoundException), PathNotFound),
                DirectoryMoveStatus.SourceInUse => (typeof(IOException), SharingViolation),
                DirectoryMoveStatus.SourceDeletePending => (typeof(FileDeletePendingException), SharingViolation),
                DirectoryMoveStatus.DestinationParentNotFound => (typeof(DirectoryNotFoundException), PathNotFound),
                DirectoryMoveStatus.DestinationExists => (typeof(IOException), OperatingSystem.IsWindows() ? unchecked((int)0x800700B7) : 17),
                DirectoryMoveStatus.RequiresCopy => (typeof(IOException), OperatingSystem.IsWindows() ? unchecked((int)0x80070011) : 18),
                _ => throw new UnreachableException(),
            };

            exception.GetType().ShouldBe(expected.Type, status.ToString());
            exception.HResult.ShouldBe(expected.HResult, status.ToString());
        }
    }

    [TestMethod]
    public void ThrowIfFailed_StatusesOfWindowsOnly_AreSharingViolationsEverywhere()
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        var source = dir.CombineDirectory("source");
        var destination = dir.CombineDirectory("destination");

        // They do not occur on Unix, and their exception there is the one of Windows all the same.
        var inUse = Should.Throw<IOException>(new DirectoryMoveResult(DirectoryMoveStatus.SourceInUse, source, destination).ThrowIfFailed);
        inUse.ShouldBeOfType<IOException>().HResult.ShouldBe(SharingViolation);
        inUse.Message.ShouldEndWith($" Path: '{source.PathDisplay}'.");

        var pending = Should.Throw<FileDeletePendingException>(
            new DirectoryMoveResult(DirectoryMoveStatus.SourceDeletePending, source, destination).ThrowIfFailed);
        pending.HResult.ShouldBe(SharingViolation);
        pending.Message.ShouldBe($"The directory '{source.PathDisplay}' is being deleted: it stays until the handles that are open on it are closed.");
    }

    [TestMethod]
    public void ThrowIfFailed_RootWithoutParent_NamesTheRoot()
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        var root = dir.RootDirectory;

        // A root has no parent directory, so these statuses do not occur for it, and their exception names the root.
        Should.Throw<DirectoryNotFoundException>(new DirectoryMoveResult(DirectoryMoveStatus.SourceParentNotFound, root, dir).ThrowIfFailed)
            .Message.ShouldBe($"Could not find directory '{root.PathDisplay}'.");
        Should.Throw<DirectoryNotFoundException>(new DirectoryMoveResult(DirectoryMoveStatus.DestinationParentNotFound, dir, root).ThrowIfFailed)
            .Message.ShouldBe($"Could not find directory '{root.PathDisplay}'.");
    }

    // ---- Concurrent moves ----

    [TestMethod]
    [DataRow(2)]
    [DataRow(4)]
    public void ConcurrentMovesOfSameDirectory_AtMostOneSucceedsAndNoneThrows(int parties)
    {
        const int Iterations = 200;

        var dir = CreateEmptyTestDirectory(TestDirName);
        var source = dir.CombineDirectory("source");
        var destinations = Enumerable.Range(0, parties).Select(i => dir.CombineDirectory($"destination{i}")).ToArray();

        int totalWins = 0;
        string? failure = null;

        RunRace(parties, Iterations,
            prepare: () => CreateDirectory(dir, "source"),
            move: party => source.TryMoveToExclusive(destinations[party]).Status,
            verify: results => {
                int wins = results.Count(r => r is DirectoryMoveStatus.Moved);
                totalWins += wins;

                // A party that lost was told so in one of the documented ways: the directory is not found, or on Windows it is in use.
                foreach (var result in results)
                {
                    if (result is not (DirectoryMoveStatus.Moved or DirectoryMoveStatus.SourceNotFound) && !IsInUseOnWindows(result))
                        failure ??= $"A party that lost got {result}.";
                }

                if (wins > 1)
                    failure ??= $"{wins} parties moved the directory.";

                // The directory is under the name of the party that won and nowhere else, or still under its own name if no party won.
                bool sourceExists = ExistsAfterConcurrentMove(source);

                if (sourceExists != (wins is 0))
                    failure ??= $"{wins} parties moved the directory and the source {(sourceExists ? "still exists" : "is gone")}.";

                for (int i = 0; i < parties; i++)
                {
                    bool won = results[i] is DirectoryMoveStatus.Moved;

                    if (destinations[i].Exists != won)
                        failure ??= $"The destination of a party that {(won ? "won" : "lost")} {(won ? "does not exist" : "exists")}.";
                    else if (won && destinations[i].GetChildEntries().Count() is not 2)
                        failure ??= "The directory was moved without what was in it.";

                    destinations[i].Delete(recursive: true);
                }

                source.Delete(recursive: true);
            });

        failure.ShouldBeNull();
        totalWins.ShouldBeGreaterThan(0);

        // Nothing but the parties has the directory open here, so on Unix, where only a party that moved it can make another one fail, one always wins.
        if (!OperatingSystem.IsWindows())
            totalWins.ShouldBe(Iterations);
    }

    [TestMethod]
    [DataRow(2)]
    [DataRow(4)]
    public void ConcurrentMovesToSameDestination_OneSucceedsAndOthersGetDestinationExists(int parties)
    {
        const int Iterations = 100;

        var dir = CreateEmptyTestDirectory(TestDirName);

        // An existing destination is refused as part of the rename on Windows, and on Linux and macOS on the file systems that support it. Elsewhere it
        // is checked before the rename, which two parties can both get past.
        if (!RenameRefusesExistingDestination(dir))
            return;

        var sources = Enumerable.Range(0, parties).Select(i => dir.CombineDirectory($"source{i}")).ToArray();
        var destination = dir.CombineDirectory("destination");

        int totalWins = 0;
        string? failure = null;

        RunRace(parties, Iterations,
            prepare: () => {
                // Empty directories, which are what a rename that does not refuse the destination replaces without a trace.
                for (int i = 0; i < parties; i++)
                    sources[i].Create();
            },
            move: party => sources[party].TryMoveToExclusive(destination).Status,
            verify: results => {
                int wins = results.Count(r => r is DirectoryMoveStatus.Moved);
                totalWins += wins;

                if (wins is not 1)
                    failure ??= $"{wins} parties moved their directory to the destination.";

                // The directories of the parties that lost are untouched.
                for (int i = 0; i < parties; i++)
                {
                    bool won = results[i] is DirectoryMoveStatus.Moved;

                    if (!won && results[i] is not DirectoryMoveStatus.DestinationExists)
                        failure ??= $"A party that lost got {results[i]}.";

                    bool sourceExists = ExistsAfterConcurrentMove(sources[i]);

                    if (sourceExists == won)
                        failure ??= $"The source of a party that {(won ? "won" : "lost")} {(sourceExists ? "still exists" : "is gone")}.";

                    sources[i].Delete(recursive: true);
                }

                destination.Delete(recursive: true);
            });

        failure.ShouldBeNull();
        totalWins.ShouldBe(Iterations);
    }

    [TestMethod]
    public void SourceComesAndGoes_ReturnsWhatItFound()
    {
        const int Iterations = 2000;

        var dir = CreateEmptyTestDirectory(TestDirName);
        var source = dir.CombineDirectory("source");
        var destination = dir.CombineDirectory("destination");

        using var stop = new CancellationTokenSource();
        Exception? otherFailure = null;

        // Creates and removes the directory for as long as the moves go on. On Windows either can fail while the directory is being moved or deleted.
        var other = new Thread(() => {
            try
            {
                while (!stop.IsCancellationRequested)
                {
                    try
                    {
                        Directory.CreateDirectory(source.PathExport);
                        Directory.Delete(source.PathExport);
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
                }
            }
            catch (Exception ex)
            {
                otherFailure = ex;
            }
        });

        other.Start();

        string? failure = null;
        int moves = 0;
        var time = Stopwatch.StartNew();

        try
        {
            // How often a move finds the directory there depends on how the two threads are scheduled, so the moves go on past the iterations until one
            // has, for a limited time.
            for (int i = 0; (i < Iterations || (moves is 0 && time.Elapsed < TimeSpan.FromSeconds(30))) && failure is null; i++)
            {
                // The directory is there or not, and both parent directories always are. A move that throws fails the test, except where Windows
                // denies access to a directory that is being deleted and has been created again by the time it is looked at once more.
                var result = TryMoveWhileOthersDelete(source, destination);

                if (result is DirectoryMoveStatus.Moved)
                {
                    moves++;

                    if (!destination.Exists)
                        failure = "The directory was reported as moved and is not at the destination.";

                    destination.Delete(recursive: true);
                }
                else if (result is not (DirectoryMoveStatus.SourceNotFound or null) && !IsInUseOrDeletePendingOnWindows(result))
                {
                    failure = $"The move returned {result}.";
                }
                else if (destination.Exists)
                {
                    failure = $"The move returned {result?.ToString() ?? "nothing"} and the destination exists.";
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
        moves.ShouldBeGreaterThan(0);
    }

    [TestMethod]
    public void DestinationParentComesAndGoes_ResultIsTrueOfTheDirectories()
    {
        const int Iterations = 2000;

        var dir = CreateEmptyTestDirectory(TestDirName);
        var source = dir.CombineDirectory("source");
        var destinationParent = dir.CombineDirectory("destination_parent");
        var destination = destinationParent.CombineDirectory("destination");

        using var stop = new CancellationTokenSource();
        Exception? otherFailure = null;

        // Creates and removes the directory that the directory is moved into for as long as the moves go on. Removing it fails while the directory is
        // in it. It is left there and left missing for a moment each time, so that the moves meet both and now and then the change between them.
        var other = new Thread(() => {
            try
            {
                while (!stop.IsCancellationRequested)
                {
                    try
                    {
                        Directory.CreateDirectory(destinationParent.PathExport);
                    }
                    catch (UnauthorizedAccessException) when (OperatingSystem.IsWindows()) { }

                    Thread.SpinWait(Random.Shared.Next(2000));

                    try
                    {
                        Directory.Delete(destinationParent.PathExport);
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }

                    Thread.SpinWait(Random.Shared.Next(2000));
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
                source.Create();

                var result = TryMoveWhileOthersDelete(source, destination);

                // The other thread can no longer remove the directory once the source is in it, and never touches the source.
                if (result is DirectoryMoveStatus.Moved)
                {
                    if (source.Exists || !destination.Exists)
                        failure = "The directory was reported as moved and is not at the destination.";

                    destination.Delete();
                }
                else if (result is DirectoryMoveStatus.DestinationParentNotFound or null)
                {
                    if (!source.Exists || destination.Exists)
                        failure = "The directory was reported as not moved and is not at the source.";
                }
                else
                {
                    failure = $"The move returned {result}.";
                }

                source.Delete();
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

    // The handle of the move of another party does not share deletion, and on Windows that keeps the directory from being moved.
    private static bool IsInUseOnWindows(DirectoryMoveStatus? result) => OperatingSystem.IsWindows() && result is DirectoryMoveStatus.SourceInUse;

    // The handle that deletes a directory does not always share deletion, and on Windows that keeps the directory from being moved. A directory that
    // was deleted stays there for a moment, until the handles that are open on it are closed.
    private static bool IsInUseOrDeletePendingOnWindows(DirectoryMoveStatus? result)
    {
        return OperatingSystem.IsWindows() && result is DirectoryMoveStatus.SourceInUse or DirectoryMoveStatus.SourceDeletePending;
    }

    /// <summary>
    /// Moves a directory that another thread keeps deleting and creating again, or into a directory that another thread keeps removing and creating
    /// again, and returns <see langword="null"/> where Windows denies access. A directory that is being deleted at that moment is still there and can
    /// no longer be opened, which Windows reports as access denied. For the directory that is moved, that is told apart and returned as a result,
    /// unless another directory has been created under its name by the time it is looked at again: then nothing says why access was denied, and it
    /// is thrown. For the parent directory of the destination it is not told apart.
    /// </summary>
    private static DirectoryMoveStatus? TryMoveWhileOthersDelete(IAbsoluteDirectoryPath source, IAbsoluteDirectoryPath destination)
    {
        try
        {
            return source.TryMoveToExclusive(destination).Status;
        }
        catch (UnauthorizedIOAccessException) when (OperatingSystem.IsWindows())
        {
            return null;
        }
    }

    /// <summary>
    /// Returns whether a directory is there under a name that parties have just moved it from, or tried to, at the same moment. This is <see
    /// cref="IAbsolutePath.Exists"/> except on Apple platforms, where the listing of the parent directory is asked for a directory with that name,
    /// for the reason that <see cref="TestHelpers.ExistsAfterConcurrentMove"/> gives for files.
    /// </summary>
    private static bool ExistsAfterConcurrentMove(IAbsoluteDirectoryPath dir)
    {
        if (!(OperatingSystem.IsMacOS() || OperatingSystem.IsMacCatalyst() || OperatingSystem.IsIOS() || OperatingSystem.IsTvOS()))
            return dir.Exists;

        return Directory.EnumerateDirectories(dir.ParentDirectory!.PathExport).Any(path => Path.GetFileName(path) == dir.Name);
    }

    /// <summary>
    /// Runs the move of each party at the same moment, a number of times. Each time, the directories are prepared, the parties move, and the results
    /// are verified. A move that throws fails the test.
    /// </summary>
    private static void RunRace(int parties, int iterations, Action prepare, Func<int, DirectoryMoveStatus> move, Action<DirectoryMoveStatus[]> verify)
    {
        var results = new DirectoryMoveStatus[parties];
        Exception? exception = null;
        int iteration = 0;
        int ready = 0;
        int go = 0;
        bool stop = false;

        using var start = new Barrier(parties + 1);
        using var done = new Barrier(parties + 1);

        var threads = Enumerable.Range(0, parties).Select(party => new Thread(() => {
            while (true)
            {
                start.SignalAndWait();

                if (Volatile.Read(ref stop))
                    return;

                // The barrier releases the parties one after the other, so each one says when it runs and then spins until all of them do. The spinning
                // yields but never sleeps, so that the parties still start together where there are fewer processors than parties.
                int current = Volatile.Read(ref iteration);
                Interlocked.Increment(ref ready);
                var spinner = default(SpinWait);

                while (Volatile.Read(ref go) != current)
                    spinner.SpinOnce(sleep1Threshold: -1);

                try
                {
                    results[party] = move(party);
                }
                catch (Exception ex)
                {
                    Interlocked.CompareExchange(ref exception, ex, null);
                }

                done.SignalAndWait();
            }
        })).ToArray();

        foreach (var thread in threads)
            thread.Start();

        try
        {
            for (int i = 1; i <= iterations; i++)
            {
                prepare();

                Volatile.Write(ref iteration, i);
                Volatile.Write(ref ready, 0);
                start.SignalAndWait();

                var spinner = default(SpinWait);

                while (Volatile.Read(ref ready) != parties)
                    spinner.SpinOnce(sleep1Threshold: -1);

                Volatile.Write(ref go, i);
                done.SignalAndWait();

                if (exception is not null)
                    throw new InvalidOperationException($"The move of a party threw: {exception}", exception);

                verify(results);
            }
        }
        finally
        {
            Volatile.Write(ref stop, true);
            start.SignalAndWait();

            foreach (var thread in threads)
                thread.Join();
        }
    }

    // ---- Allocations ----

    [TestMethod]
    public void Moved_AllocatesNothing()
    {
        var dir = CreateEmptyTestDirectory(TestDirName);

        // The directories are created first, because creating one allocates, and so does the first use of a path.
        var sources = Enumerable.Range(0, MeasuredCalls).Select(i => CreateDirectory(dir, $"source{i}")).ToArray();
        var destinations = Enumerable.Range(0, MeasuredCalls).Select(i => Used(dir.CombineDirectory($"destination{i}"))).ToArray();
        int next = 0;

        MeasureAllocations(() => sources[next].TryMoveToExclusive(destinations[next++]).Status is DirectoryMoveStatus.Moved).ShouldBe(0);

        ShouldHaveItsContent(destinations[^1]);
    }

    [TestMethod]
    public void NotFoundResultsAndDestinationExists_AllocateNothing()
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        var source = CreateDirectory(dir, "source");
        var existing = CreateDirectory(dir, "existing", empty: true);
        var destination = Used(dir.CombineDirectory("destination"));
        var missing = Used(dir.CombineDirectory("missing"));
        var inMissingDir = Used(dir.CombineDirectory("missing_dir").CombineDirectory("missing"));
        var root = Used(dir.RootDirectory);

        MeasureAllocations(() =>
            missing.TryMoveToExclusive(destination).Status is DirectoryMoveStatus.SourceNotFound &&
            inMissingDir.TryMoveToExclusive(destination).Status is DirectoryMoveStatus.SourceParentNotFound &&
            source.TryMoveToExclusive(inMissingDir).Status is DirectoryMoveStatus.DestinationParentNotFound &&
            source.TryMoveToExclusive(existing).Status is DirectoryMoveStatus.DestinationExists &&
            source.TryMoveToExclusive(root).Status is DirectoryMoveStatus.DestinationExists).ShouldBe(0);

        ShouldHaveItsContent(source);
    }

    [TestMethod]
    public void OtherVolume_AllocatesNothing()
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        using var other = GetOtherVolume(dir, writable: false);
        var source = CreateDirectory(dir, "source");
        var destination = Used(other.Directory.CombineDirectory("destination"));

        MeasureAllocations(() => source.TryMoveToExclusive(destination).Status is DirectoryMoveStatus.RequiresCopy).ShouldBe(0);

        ShouldHaveItsContent(source);
    }

    [TestMethod]
    public void SourceInUseAndDeletePending_AllocateNothing()
    {
        if (!OperatingSystem.IsWindows())
            return;

        var dir = CreateEmptyTestDirectory(TestDirName);
        var source = CreateDirectory(dir, "source");
        var pending = CreateDirectory(dir, "pending", empty: true);
        var destination = Used(dir.CombineDirectory("destination"));

        using (OpenDirectory(source, FileShare.ReadWrite))
            MeasureAllocations(() => source.TryMoveToExclusive(destination).Status is DirectoryMoveStatus.SourceInUse).ShouldBe(0);

        using (source.CombineFile("data.file").OpenStream(FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            MeasureAllocations(() => source.TryMoveToExclusive(destination).Status is DirectoryMoveStatus.SourceInUse).ShouldBe(0);

        using (DeleteDirectoryAndKeepPending(pending))
            MeasureAllocations(() => pending.TryMoveToExclusive(destination).Status is DirectoryMoveStatus.SourceDeletePending).ShouldBe(0);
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

            var sources = Enumerable.Range(0, MeasuredCalls).Select(i => CreateDirectory(dir, $"donn\u00E9es \u65E5\u672C\u8A9E_{i}", empty: true)).ToArray();
            var destinations = Enumerable.Range(0, MeasuredCalls).Select(i => Used(dir.CombineDirectory($"\u0444\u0430\u0439\u043B_{i}"))).ToArray();
            var existing = CreateDirectory(dir, "existing", empty: true);
            var missing = Used(dir.CombineDirectory("\u00E9t\u00E9 \u590F"));
            var inMissingDir = Used(missing.CombineDirectory("missing"));
            int next = 0;

            missing.PathExport.Length.ShouldBeGreaterThan(512);

            MeasureAllocations(() =>
                missing.TryMoveToExclusive(destinations[next]).Status is DirectoryMoveStatus.SourceNotFound &&
                inMissingDir.TryMoveToExclusive(destinations[next]).Status is DirectoryMoveStatus.SourceParentNotFound &&
                sources[next].TryMoveToExclusive(inMissingDir).Status is DirectoryMoveStatus.DestinationParentNotFound &&
                sources[next].TryMoveToExclusive(existing).Status is DirectoryMoveStatus.DestinationExists &&
                sources[next].TryMoveToExclusive(destinations[next++]).Status is DirectoryMoveStatus.Moved).ShouldBe(0);

            if (OperatingSystem.IsWindows())
            {
                var inUse = CreateDirectory(dir, "in_use");

                using (inUse.CombineFile("data.file").OpenStream(FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    MeasureAllocations(() => inUse.TryMoveToExclusive(missing).Status is DirectoryMoveStatus.SourceInUse).ShouldBe(0);

                using (DeleteDirectoryAndKeepPending(existing))
                    MeasureAllocations(() => existing.TryMoveToExclusive(missing).Status is DirectoryMoveStatus.SourceDeletePending).ShouldBe(0);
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
    private static IAbsoluteDirectoryPath Used(IAbsoluteDirectoryPath dir)
    {
        _ = dir.PathExport;
        return dir;
    }
}
