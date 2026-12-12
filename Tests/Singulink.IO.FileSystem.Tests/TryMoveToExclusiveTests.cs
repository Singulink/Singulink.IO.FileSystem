using System.Diagnostics;

namespace Singulink.IO.FileSystem.Tests;

/// <summary>
/// Tests the results of <see cref="IAbsoluteFilePath.TryMoveToExclusive"/>, what it still throws, and that it allocates nothing. They run against the
/// Windows implementation on Windows and the Unix one elsewhere. The move itself is the one that <see cref="MoveToExclusiveTests"/> covers.
/// </summary>
[PrefixTestClass]
public class TryMoveToExclusiveTests
{
    private const string TestDirName = "_test_trymovetoexclusive";

    // The HResult of the IOException that Windows reports a sharing violation with.
    private const int SharingViolation = unchecked((int)0x80070020);

    // The HResults of FileNotFoundException and DirectoryNotFoundException, which are the same on every platform.
    private const int FileNotFound = unchecked((int)0x80070002);
    private const int PathNotFound = unchecked((int)0x80070003);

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

    /// <summary>
    /// Gets a file path that points to an existing directory, by trimming the trailing separator.
    /// </summary>
    private static IAbsoluteFilePath AsFile(IAbsoluteDirectoryPath dir) => FilePath.ParseAbsolute(dir.PathExport.AsSpan().TrimEnd(['\\', '/']));

    // ---- Moved ----

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Moves(bool overwrite)
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        var source = CreateFile(dir, "source.file");
        var destination = dir.CombineDirectory("subdir").CombineFile("destination.file");
        destination.ParentDirectory.Create();

        source.TryMoveToExclusive(destination, overwrite).Status.ShouldBe(FileMoveStatus.Moved);

        source.Exists.ShouldBeFalse();
        ReadFile(destination).ShouldBe(Content);
    }

    [TestMethod]
    public void DestinationExists_Overwrite_Replaces()
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        var source = CreateFile(dir, "source.file");
        var destination = CreateFile(dir, "destination.file", OtherContent);

        source.TryMoveToExclusive(destination, overwrite: true).Status.ShouldBe(FileMoveStatus.Moved);

        source.Exists.ShouldBeFalse();
        ReadFile(destination).ShouldBe(Content);
    }

    [TestMethod]
    public void SymbolicLink_MovesLinkAndNotTarget()
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        var target = CreateFile(dir, "target.file");
        var link = dir.CombineFile("link.file");
        var movedLink = dir.CombineFile("moved_link.file");

        if (!TryCreateSymbolicLink(link, target.PathExport))
            return;

        link.TryMoveToExclusive(movedLink).Status.ShouldBe(FileMoveStatus.Moved);

        link.Exists.ShouldBeFalse();
        movedLink.Attributes.HasFlag(FileAttributes.ReparsePoint).ShouldBeTrue();
        ReadFile(movedLink).ShouldBe(Content);
        ReadFile(target).ShouldBe(Content);
    }

    [TestMethod]
    public void SymbolicLinkWithoutTarget_IsAFile()
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        var link = dir.CombineFile("link.file");
        var movedLink = dir.CombineFile("moved_link.file");

        if (!TryCreateSymbolicLink(link, dir.CombineFile("missing_target.file").PathExport))
            return;

        // The link is there although what it points to is not, so what is missing is the directory.
        link.TryMoveToExclusive(dir.CombineDirectory("missing_dir").CombineFile("moved_link.file")).Status.ShouldBe(FileMoveStatus.DestinationDirectoryNotFound);
        link.TryMoveToExclusive(movedLink).Status.ShouldBe(FileMoveStatus.Moved);

        movedLink.Attributes.HasFlag(FileAttributes.ReparsePoint).ShouldBeTrue();
        link.TryMoveToExclusive(movedLink).Status.ShouldBe(FileMoveStatus.SourceNotFound);
    }

    [TestMethod]
    public void NonAsciiAndLongPaths_MoveAndReport()
    {
        var testDir = CreateEmptyTestDirectory(TestDirName);
        var dir = testDir;

        // Longer than the Windows MAX_PATH (260 characters), than the buffers that the paths are converted to UTF-8 in on Unix (256 and 512 bytes) and than
        // the buffer that the new path is passed in on Windows (1024 bytes).
        for (int i = 0; i < 8; i++)
            dir = dir.CombineDirectory($"{i}_{new string('d', 50)}_\u00E9");

        try
        {
            dir.Create();
            var source = CreateFile(dir, "donn\u00E9es \u65E5\u672C\u8A9E.file");
            var destination = dir.CombineFile($"\u0444\u0430\u0439\u043B_{new string('f', 100)}.file");
            var missingDir = dir.CombineDirectory("\u00E9t\u00E9 \u590F");

            destination.PathExport.Length.ShouldBeGreaterThan(512);

            source.TryMoveToExclusive(missingDir.CombineFile(destination.Name)).Status.ShouldBe(FileMoveStatus.DestinationDirectoryNotFound);
            missingDir.CombineFile(source.Name).TryMoveToExclusive(destination).Status.ShouldBe(FileMoveStatus.SourceDirectoryNotFound);

            source.TryMoveToExclusive(destination).Status.ShouldBe(FileMoveStatus.Moved);
            source.TryMoveToExclusive(destination).Status.ShouldBe(FileMoveStatus.SourceNotFound);
            source.TryMoveToExclusive(missingDir.CombineFile(destination.Name)).Status.ShouldBe(FileMoveStatus.SourceNotFound);
            ReadFile(destination).ShouldBe(Content);

            CreateFile(dir, source.Name, OtherContent);
            destination.TryMoveToExclusive(source).Status.ShouldBe(FileMoveStatus.DestinationExists);
            destination.TryMoveToExclusive(source, overwrite: true).Status.ShouldBe(FileMoveStatus.Moved);
            ReadFile(source).ShouldBe(Content);
        }
        finally
        {
            // Don't leave paths behind that tools without long path support fail on.
            testDir.Delete(recursive: true);
        }
    }

    // ---- Source not found ----

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void MissingSource_ReturnsSourceNotFound(bool overwrite)
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        var source = dir.CombineFile("missing.file");
        var destination = dir.CombineFile("destination.file");

        source.TryMoveToExclusive(destination, overwrite).Status.ShouldBe(FileMoveStatus.SourceNotFound);

        destination.Exists.ShouldBeFalse();
    }

    [TestMethod]
    public void MovedAlready_ReturnsSourceNotFound()
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        var source = CreateFile(dir, "source.file");
        var winner = dir.CombineFile("winner.file");
        var loser = dir.CombineFile("loser.file");

        source.TryMoveToExclusive(winner).Status.ShouldBe(FileMoveStatus.Moved);

        source.TryMoveToExclusive(loser).Status.ShouldBe(FileMoveStatus.SourceNotFound);
        source.TryMoveToExclusive(loser, overwrite: true).Status.ShouldBe(FileMoveStatus.SourceNotFound);

        loser.Exists.ShouldBeFalse();
        ReadFile(winner).ShouldBe(Content);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void MissingSource_IsReportedBeforeTheDestination(bool overwrite)
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        var source = dir.CombineFile("missing.file");
        var existing = CreateFile(dir, "destination.file", OtherContent);

        source.TryMoveToExclusive(existing, overwrite).Status.ShouldBe(FileMoveStatus.SourceNotFound);
        source.TryMoveToExclusive(dir.CombineDirectory("missing_dir").CombineFile("destination.file"), overwrite).Status.ShouldBe(FileMoveStatus.SourceNotFound);
        source.TryMoveToExclusive(AsFile(dir), overwrite).Status.ShouldBe(FileMoveStatus.SourceNotFound);

        ReadFile(existing).ShouldBe(OtherContent);
    }

    // ---- Source directory not found ----

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void MissingSourceParent_ReturnsSourceDirectoryNotFound(bool overwrite)
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        var source = dir.CombineDirectory("missing_dir").CombineFile("missing.file");

        source.TryMoveToExclusive(dir.CombineFile("destination.file"), overwrite).Status.ShouldBe(FileMoveStatus.SourceDirectoryNotFound);

        // Also where the destination's directory is missing too, be it the same one or another.
        source.TryMoveToExclusive(source.ParentDirectory.CombineFile("destination.file"), overwrite).Status.ShouldBe(FileMoveStatus.SourceDirectoryNotFound);
        source.TryMoveToExclusive(dir.CombineDirectory("other_dir").CombineFile("destination.file"), overwrite)
            .Status.ShouldBe(FileMoveStatus.SourceDirectoryNotFound);

        dir.IsEmpty.ShouldBeTrue();
    }

    [TestMethod]
    public void MissingSourceGrandparent_ReturnsSourceDirectoryNotFound()
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        var source = dir.CombineDirectory("missing_dir").CombineDirectory("missing_subdir").CombineFile("missing.file");

        source.TryMoveToExclusive(dir.CombineFile("destination.file")).Status.ShouldBe(FileMoveStatus.SourceDirectoryNotFound);
    }

    [TestMethod]
    public void SourceParentIsFile_ReturnsSourceDirectoryNotFound()
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        var file = CreateFile(dir, "existing.file");
        var source = FilePath.ParseAbsolute(file.PathExport + dir.PathFormat.Separator + "missing.file", PathOptions.None);

        source.TryMoveToExclusive(dir.CombineFile("destination.file")).Status.ShouldBe(FileMoveStatus.SourceDirectoryNotFound);

        ReadFile(file).ShouldBe(Content);
    }

    [TestMethod]
    public void MissingVolume_ReturnsSourceDirectoryNotFound()
    {
        if (!OperatingSystem.IsWindows())
            return;

        var drives = DriveInfo.GetDrives().Select(d => char.ToUpperInvariant(d.Name[0])).ToHashSet();
        char letter = "ZYXWVUTSRQPONMLKJIHGFED".FirstOrDefault(c => !drives.Contains(c));

        if (letter is '\0')
            return;

        var dir = CreateEmptyTestDirectory(TestDirName);
        var source = FilePath.ParseAbsolute($@"{letter}:\missing.file");
        var sourceInDir = FilePath.ParseAbsolute($@"{letter}:\dir\missing.file");

        source.TryMoveToExclusive(dir.CombineFile("destination.file")).Status.ShouldBe(FileMoveStatus.SourceDirectoryNotFound);
        sourceInDir.TryMoveToExclusive(dir.CombineFile("destination.file")).Status.ShouldBe(FileMoveStatus.SourceDirectoryNotFound);
        source.TryMoveToExclusive(sourceInDir).Status.ShouldBe(FileMoveStatus.SourceDirectoryNotFound);

        // The file exists here, so it is the destination's directory that is missing, on a volume that is not there.
        var existing = CreateFile(dir, "source.file");
        existing.TryMoveToExclusive(source).Status.ShouldBe(FileMoveStatus.DestinationDirectoryNotFound);
        ReadFile(existing).ShouldBe(Content);
    }

    // ---- Destination directory not found ----

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void MissingDestinationDirectory_ReturnsDestinationDirectoryNotFound(bool overwrite)
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        var source = CreateFile(dir, "source.file");
        var destination = dir.CombineDirectory("missing_dir").CombineFile("destination.file");

        source.TryMoveToExclusive(destination, overwrite).Status.ShouldBe(FileMoveStatus.DestinationDirectoryNotFound);

        ReadFile(source).ShouldBe(Content);
        destination.ParentDirectory.Exists.ShouldBeFalse();

        // What the result is for: create the directory and try again.
        destination.ParentDirectory.Create();
        source.TryMoveToExclusive(destination, overwrite).Status.ShouldBe(FileMoveStatus.Moved);
        ReadFile(destination).ShouldBe(Content);
    }

    [TestMethod]
    public void MissingDestinationGrandparent_ReturnsDestinationDirectoryNotFound()
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        var source = CreateFile(dir, "source.file");
        var destination = dir.CombineDirectory("missing_dir").CombineDirectory("missing_subdir").CombineFile("destination.file");

        source.TryMoveToExclusive(destination).Status.ShouldBe(FileMoveStatus.DestinationDirectoryNotFound);

        ReadFile(source).ShouldBe(Content);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void DestinationParentIsFile_ReturnsDestinationDirectoryNotFound(bool overwrite)
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        var source = CreateFile(dir, "source.file");
        var file = CreateFile(dir, "existing.file", OtherContent);
        var destination = FilePath.ParseAbsolute(file.PathExport + dir.PathFormat.Separator + "destination.file", PathOptions.None);

        source.TryMoveToExclusive(destination, overwrite).Status.ShouldBe(FileMoveStatus.DestinationDirectoryNotFound);

        ReadFile(source).ShouldBe(Content);
        ReadFile(file).ShouldBe(OtherContent);
    }

    [TestMethod]
    public void DestinationDirectoryIsSymbolicLink_FollowsIt()
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        var source = CreateFile(dir, "source.file");
        var targetDir = dir.CombineDirectory("target_dir");
        var linkDir = dir.CombineDirectory("link_dir");
        var danglingLinkDir = dir.CombineDirectory("dangling_link_dir");
        targetDir.Create();

        try
        {
            Directory.CreateSymbolicLink(linkDir.PathExport.TrimEnd('\\', '/'), targetDir.PathExport);
            Directory.CreateSymbolicLink(danglingLinkDir.PathExport.TrimEnd('\\', '/'), dir.CombineDirectory("missing_dir").PathExport);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException && OperatingSystem.IsWindows())
        {
            // Creating a symbolic link on Windows needs a privilege or developer mode.
            return;
        }

        source.TryMoveToExclusive(danglingLinkDir.CombineFile("destination.file")).Status.ShouldBe(FileMoveStatus.DestinationDirectoryNotFound);
        ReadFile(source).ShouldBe(Content);

        source.TryMoveToExclusive(linkDir.CombineFile("destination.file")).Status.ShouldBe(FileMoveStatus.Moved);
        ReadFile(targetDir.CombineFile("destination.file")).ShouldBe(Content);

        // And a file is found through a link to its directory.
        linkDir.CombineFile("destination.file").TryMoveToExclusive(source).Status.ShouldBe(FileMoveStatus.Moved);
        linkDir.CombineFile("destination.file").TryMoveToExclusive(source).Status.ShouldBe(FileMoveStatus.SourceNotFound);
        danglingLinkDir.CombineFile("destination.file").TryMoveToExclusive(source).Status.ShouldBe(FileMoveStatus.SourceDirectoryNotFound);
    }

    // ---- Destination exists ----

    [TestMethod]
    public void DestinationExists_NoOverwrite_ReturnsDestinationExists()
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        var source = CreateFile(dir, "source.file");
        var destination = CreateFile(dir, "destination.file", OtherContent);

        source.TryMoveToExclusive(destination).Status.ShouldBe(FileMoveStatus.DestinationExists);

        ReadFile(source).ShouldBe(Content);
        ReadFile(destination).ShouldBe(OtherContent);
    }

    [TestMethod]
    public void DestinationIsDirectory_NoOverwrite_ReturnsDestinationExists()
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        var source = CreateFile(dir, "source.file");
        var destinationDir = dir.CombineDirectory("existing_dir");
        destinationDir.Create();

        source.TryMoveToExclusive(AsFile(destinationDir)).Status.ShouldBe(FileMoveStatus.DestinationExists);

        ReadFile(source).ShouldBe(Content);
        destinationDir.IsEmpty.ShouldBeTrue();
    }

    // ---- Source in use ----

    [TestMethod]
    [DataRow(FileShare.Read)]
    [DataRow(FileShare.ReadWrite)]
    [DataRow(FileShare.None)]
    public void SourceOpenNotSharingDeletion_ReturnsSourceInUseOnWindows(FileShare share)
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        var source = CreateFile(dir, "source.file");
        var destination = dir.CombineFile("destination.file");

        using (var stream = source.OpenStream(FileMode.Open, FileAccess.Read, share))
        {
            // Open handles never keep a file from being renamed on Unix.
            if (!OperatingSystem.IsWindows())
            {
                source.TryMoveToExclusive(destination).Status.ShouldBe(FileMoveStatus.Moved);
                source.Exists.ShouldBeFalse();
                destination.Exists.ShouldBeTrue();
                return;
            }

            source.TryMoveToExclusive(destination).Status.ShouldBe(FileMoveStatus.SourceInUse);
            source.TryMoveToExclusive(destination, overwrite: true).Status.ShouldBe(FileMoveStatus.SourceInUse);

            // What is wrong with the file is reported before what is wrong with the destination.
            source.TryMoveToExclusive(dir.CombineDirectory("missing_dir").CombineFile("destination.file")).Status.ShouldBe(FileMoveStatus.SourceInUse);

            // The file was not moved, which is what tells this apart from having lost to another party.
            source.Exists.ShouldBeTrue();
            destination.Exists.ShouldBeFalse();
        }

        source.TryMoveToExclusive(destination).Status.ShouldBe(FileMoveStatus.Moved);
        ReadFile(destination).ShouldBe(Content);
    }

    [TestMethod]
    public void SourceOpenSharingDeletion_MovesAndHandlesStayValid()
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        var source = CreateFile(dir, "source.file");
        var destination = dir.CombineFile("destination.file");

        const FileShare Share = FileShare.ReadWrite | FileShare.Delete;

        using var reader = source.OpenStream(FileMode.Open, FileAccess.Read, Share);
        using var writer = source.OpenStream(FileMode.Append, FileAccess.Write, Share);

        source.TryMoveToExclusive(destination).Status.ShouldBe(FileMoveStatus.Moved);

        source.Exists.ShouldBeFalse();

        writer.Write(OtherContent);
        writer.Flush();

        byte[] read = new byte[Content.Length + OtherContent.Length];
        reader.ReadExactly(read);
        read.ShouldBe([.. Content, .. OtherContent]);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void SourceDeletePending_ReturnsSourceDeletePendingOnWindows(bool overwrite)
    {
        if (!OperatingSystem.IsWindows())
            return;

        var dir = CreateEmptyTestDirectory(TestDirName);
        var source = CreateFile(dir, "source.file");
        var destination = dir.CombineFile("destination.file");

        using (DeleteAndKeepPending(source))
        {
            // The file was deleted and stays until the handle is closed. Windows reports that as access denied, which is not what is wrong.
            source.Exists.ShouldBeTrue();

            // That is not the file being in use: no handle has to be waited for before it can be moved, since it cannot be moved any more.
            source.TryMoveToExclusive(destination, overwrite).Status.ShouldBe(FileMoveStatus.SourceDeletePending);

            // What is wrong with the file is reported before what is wrong with the destination.
            source.TryMoveToExclusive(dir.CombineDirectory("missing_dir").CombineFile("destination.file"), overwrite)
                .Status.ShouldBe(FileMoveStatus.SourceDeletePending);
            source.TryMoveToExclusive(CreateFile(dir, "existing.file"), overwrite).Status.ShouldBe(FileMoveStatus.SourceDeletePending);

            destination.Exists.ShouldBeFalse();
        }

        // A caller that tries again finds that the file is gone.
        source.TryMoveToExclusive(destination, overwrite).Status.ShouldBe(FileMoveStatus.SourceNotFound);

        source.Exists.ShouldBeFalse();
        destination.Exists.ShouldBeFalse();
    }

    // ---- Destination being deleted ----

    [TestMethod]
    public void DestinationDeletePending_ReturnsDestinationDeletePendingOnWindows()
    {
        if (!OperatingSystem.IsWindows())
            return;

        var dir = CreateEmptyTestDirectory(TestDirName);
        var source = CreateFile(dir, "source.file");
        var destination = CreateFile(dir, "destination.file", OtherContent);

        using (DeleteAndKeepPending(destination))
        {
            // The destination was deleted and stays until the handle is closed. It cannot be replaced, which Windows reports as access denied.
            destination.Exists.ShouldBeTrue();

            source.TryMoveToExclusive(destination, overwrite: true).Status.ShouldBe(FileMoveStatus.DestinationDeletePending);

            // A destination that may not be overwritten is there, whatever is happening to it.
            source.TryMoveToExclusive(destination).Status.ShouldBe(FileMoveStatus.DestinationExists);

            // What is wrong with the file is reported before what is wrong with the destination.
            dir.CombineFile("missing.file").TryMoveToExclusive(destination, overwrite: true).Status.ShouldBe(FileMoveStatus.SourceNotFound);

            ReadFile(source).ShouldBe(Content);
        }

        // The deletion completes by itself once the handle is closed, so a caller that tries again moves the file.
        destination.Exists.ShouldBeFalse();
        source.TryMoveToExclusive(destination, overwrite: true).Status.ShouldBe(FileMoveStatus.Moved);

        source.Exists.ShouldBeFalse();
        ReadFile(destination).ShouldBe(Content);
    }

    [TestMethod]
    public void DestinationIsDirectoryBeingDeleted_Overwrite_ThrowsIOExceptionOnWindows()
    {
        if (!OperatingSystem.IsWindows())
            return;

        var dir = CreateEmptyTestDirectory(TestDirName);
        var source = CreateFile(dir, "source.file");
        var destinationDir = dir.CombineDirectory("destination_dir");
        destinationDir.Create();

        using (DeleteDirectoryAndKeepPending(destinationDir))
        {
            // A directory whose deletion is pending is still a directory, which is what is wrong with it as a destination: it is not a result.
            Should.Throw<IOException>(() => source.TryMoveToExclusive(AsFile(destinationDir), overwrite: true))
                .Message.ShouldBe($"The path '{AsFile(destinationDir).PathDisplay}' points to a directory, not a file.");

            source.TryMoveToExclusive(AsFile(destinationDir)).Status.ShouldBe(FileMoveStatus.DestinationExists);
        }

        ReadFile(source).ShouldBe(Content);
    }

    // ---- Still thrown ----

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void SourceDeleteDenied_ThrowsUnauthorizedOnWindows(bool overwrite)
    {
        if (!OperatingSystem.IsWindows())
            return;

        var dir = CreateEmptyTestDirectory(TestDirName);
        var deniedDir = dir.CombineDirectory("denied_dir");
        deniedDir.Create();

        var source = CreateFile(deniedDir, "source.file");
        var destination = dir.CombineFile("destination.file");

        // Access really is denied here and nothing is being deleted, so it is a failure and not one of the results.
        using (DenyDelete(source))
        {
            Should.Throw<UnauthorizedIOAccessException>(() => source.TryMoveToExclusive(destination, overwrite))
                .HResult.ShouldBe(unchecked((int)0x80070005));

            ReadFile(source).ShouldBe(Content);
            destination.Exists.ShouldBeFalse();
        }

        source.TryMoveToExclusive(destination, overwrite).Status.ShouldBe(FileMoveStatus.Moved);
        ReadFile(destination).ShouldBe(Content);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void SourceIsDirectory_ThrowsIOException(bool overwrite)
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        var sourceDir = dir.CombineDirectory("existing_dir");
        sourceDir.Create();

        var source = AsFile(sourceDir);
        var destination = dir.CombineFile("destination.file");

        Should.Throw<IOException>(() => source.TryMoveToExclusive(destination, overwrite))
            .ShouldBeOfType<IOException>()
            .Message.ShouldBe($"The path '{source.PathDisplay}' points to a directory, not a file.");

        // Not a missing directory either, although nothing can be moved there.
        Should.Throw<IOException>(() => source.TryMoveToExclusive(dir.CombineDirectory("missing_dir").CombineFile("destination.file"), overwrite))
            .ShouldBeOfType<IOException>()
            .Message.ShouldBe($"The path '{source.PathDisplay}' points to a directory, not a file.");

        sourceDir.Exists.ShouldBeTrue();
        dir.GetChildEntries().ShouldBe([sourceDir]);
    }

    [TestMethod]
    public void SourceIsSymbolicLinkToDirectory_ThrowsIOException()
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        var targetDir = dir.CombineDirectory("target_dir");
        var link = dir.CombineFile("link");
        targetDir.Create();

        try
        {
            Directory.CreateSymbolicLink(link.PathExport, targetDir.PathExport);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException && OperatingSystem.IsWindows())
        {
            // Creating a symbolic link on Windows needs a privilege or developer mode.
            return;
        }

        Should.Throw<IOException>(() => link.TryMoveToExclusive(dir.CombineFile("destination.file")))
            .ShouldBeOfType<IOException>()
            .Message.ShouldBe($"The path '{link.PathDisplay}' points to a directory, not a file.");

        Directory.Exists(link.PathExport).ShouldBeTrue();
    }

    [TestMethod]
    public void DestinationIsDirectory_Overwrite_ThrowsIOException()
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        var source = CreateFile(dir, "source.file");
        var destinationDir = dir.CombineDirectory("existing_dir");
        destinationDir.Create();

        var destination = AsFile(destinationDir);

        Should.Throw<IOException>(() => source.TryMoveToExclusive(destination, overwrite: true))
            .ShouldBeOfType<IOException>()
            .Message.ShouldBe($"The path '{destination.PathDisplay}' points to a directory, not a file.");

        ReadFile(source).ShouldBe(Content);
        destinationDir.IsEmpty.ShouldBeTrue();
    }

    // ---- RequiresCopy ----

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void OtherVolume_ReturnsRequiresCopyAndDoesNotCopy(bool overwrite)
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        using var other = GetOtherVolume(dir, writable: false);
        var source = CreateFile(dir, "source.file");
        var destination = other.Directory.CombineFile("destination.file");

        var result = source.TryMoveToExclusive(destination, overwrite);
        result.Status.ShouldBe(FileMoveStatus.RequiresCopy);

        // What the result throws is what the move throws.
        var thrown = Should.Throw<IOException>(result.ThrowIfFailed);
        var moveThrown = Should.Throw<IOException>(() => source.MoveToExclusive(destination, overwrite));

        thrown.ShouldBeOfType<IOException>();
        moveThrown.ShouldBeOfType<IOException>();
        thrown.Message.ShouldBe(moveThrown.Message);
        thrown.HResult.ShouldBe(moveThrown.HResult);
        thrown.HResult.ShouldBe(OperatingSystem.IsWindows() ? unchecked((int)0x80070011) : 18);

        ReadFile(source).ShouldBe(Content);
        destination.Exists.ShouldBeFalse();
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void OtherVolume_MissingSource_ReturnsSourceNotFound(bool overwrite)
    {
        // Linux finds that the destination is on another mount before it looks for the file.
        var dir = CreateEmptyTestDirectory(TestDirName);
        using var other = GetOtherVolume(dir, writable: false);
        var destination = other.Directory.CombineFile("destination.file");

        dir.CombineFile("missing.file").TryMoveToExclusive(destination, overwrite).Status.ShouldBe(FileMoveStatus.SourceNotFound);
        dir.CombineDirectory("missing").CombineFile("missing.file").TryMoveToExclusive(destination, overwrite).Status
            .ShouldBe(FileMoveStatus.SourceDirectoryNotFound);
    }

    [TestMethod]
    public void OtherVolume_MissingDestinationDirectory_ReturnsDestinationDirectoryNotFound()
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        using var other = GetOtherVolume(dir, writable: false);
        var source = CreateFile(dir, "source.file");

        source.TryMoveToExclusive(other.Directory.CombineDirectory("missing").CombineFile("destination.file")).Status
            .ShouldBe(FileMoveStatus.DestinationDirectoryNotFound);

        ReadFile(source).ShouldBe(Content);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void OtherVolume_DestinationExists_ReplacesNothing(bool overwrite)
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        using var other = GetOtherVolume(dir);
        var source = CreateFile(dir, "source.file");
        var destination = CreateFile(other.Directory, "destination.file", OtherContent);

        // Whether the destination exists is not known with this result: macOS refuses an existing destination before it looks at the volumes.
        var expected = OperatingSystem.IsMacOS() && !overwrite ? FileMoveStatus.DestinationExists : FileMoveStatus.RequiresCopy;
        source.TryMoveToExclusive(destination, overwrite).Status.ShouldBe(expected);

        ReadFile(source).ShouldBe(Content);
        ReadFile(destination).ShouldBe(OtherContent);
    }

    [TestMethod]
    [DataRow(FileShare.ReadWrite | FileShare.Delete)]
    [DataRow(FileShare.ReadWrite)]
    public void DestinationOpen_Overwrite_ThrowsOnWindows(FileShare share)
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        var source = CreateFile(dir, "source.file");
        var destination = CreateFile(dir, "destination.file", OtherContent);

        using (var stream = destination.OpenStream(FileMode.Open, FileAccess.Read, share))
        {
            // Windows does not replace a file that is open, which is a failure and not one of the results. On Unix the open handle keeps the replaced file.
            if (OperatingSystem.IsWindows())
            {
                Should.Throw<UnauthorizedIOAccessException>(() => source.TryMoveToExclusive(destination, overwrite: true));

                ReadFile(source).ShouldBe(Content);
                ReadFile(destination).ShouldBe(OtherContent);
                return;
            }

            source.TryMoveToExclusive(destination, overwrite: true).Status.ShouldBe(FileMoveStatus.Moved);
        }

        source.Exists.ShouldBeFalse();
        ReadFile(destination).ShouldBe(Content);
    }

    [TestMethod]
    public void OtherPlatformFormat_Throws()
    {
        var format = OperatingSystem.IsWindows() ? PathFormat.Unix : PathFormat.Windows;
        string otherDir = OperatingSystem.IsWindows() ? "/data/" : @"C:\data\";

        var dir = CreateEmptyTestDirectory(TestDirName);
        var file = CreateFile(dir, "source.file");
        var otherFile = FilePath.ParseAbsolute(otherDir + "test.file", format);

        Should.Throw<InvalidOperationException>(() => otherFile.TryMoveToExclusive(file));
        Should.Throw<ArgumentException>(() => file.TryMoveToExclusive(otherFile)).ParamName.ShouldBe("destinationFile");

        ReadFile(file).ShouldBe(Content);
    }

    // ---- Directories that cannot be read (Unix) ----

    [TestMethod]
    public void SourceDirectoryNotReadable_StillSaysWhatIsMissing()
    {
        if (OperatingSystem.IsWindows())
            return;

        var dir = CreateEmptyTestDirectory(TestDirName);
        var sourceDir = dir.CombineDirectory("write_only_dir");
        sourceDir.Create();

        var source = CreateFile(sourceDir, "source.file");
        var missing = sourceDir.CombineFile("missing.file");
        var destination = dir.CombineFile("destination.file");

        // A file can be moved out of a directory with write and search permission. Looking for a name in it needs no more, but opening it does.
        File.SetUnixFileMode(sourceDir.PathExport, UnixFileMode.UserWrite | UnixFileMode.UserExecute);

        try
        {
            // The permissions do not hold the superuser back, so this then runs like every other test.
            missing.TryMoveToExclusive(destination).Status.ShouldBe(FileMoveStatus.SourceNotFound);
            source.TryMoveToExclusive(dir.CombineDirectory("missing_dir").CombineFile("destination.file"))
                .Status.ShouldBe(FileMoveStatus.DestinationDirectoryNotFound);
            sourceDir.CombineDirectory("missing_dir").CombineFile("missing.file").TryMoveToExclusive(destination)
                .Status.ShouldBe(FileMoveStatus.SourceDirectoryNotFound);

            source.TryMoveToExclusive(destination).Status.ShouldBe(FileMoveStatus.Moved);
            source.TryMoveToExclusive(destination).Status.ShouldBe(FileMoveStatus.SourceNotFound);
            ReadFile(destination).ShouldBe(Content);
        }
        finally
        {
            File.SetUnixFileMode(sourceDir.PathExport, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    [TestMethod]
    public void SourceDirectoryNotSearchable_Throws()
    {
        if (OperatingSystem.IsWindows() || Environment.UserName is "root")
            return;

        var dir = CreateEmptyTestDirectory(TestDirName);
        var sourceDir = dir.CombineDirectory("no_access_dir");
        sourceDir.Create();

        var source = CreateFile(sourceDir, "source.file");
        var destination = dir.CombineFile("destination.file");

        File.SetUnixFileMode(sourceDir.PathExport, UnixFileMode.None);

        try
        {
            // Whether the file is there cannot be found out, so nothing is concluded.
            Should.Throw<UnauthorizedIOAccessException>(() => source.TryMoveToExclusive(destination));
            Should.Throw<UnauthorizedIOAccessException>(() => sourceDir.CombineFile("missing.file").TryMoveToExclusive(destination));
        }
        finally
        {
            File.SetUnixFileMode(sourceDir.PathExport, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        ReadFile(source).ShouldBe(Content);
    }

    // ---- Allocations ----

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Moved_AllocatesNothing(bool overwrite)
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        var first = CreateFile(dir, "first.file");
        var second = dir.CombineFile("second.file");

        MeasureAllocations(() =>
            first.TryMoveToExclusive(second, overwrite).Status is FileMoveStatus.Moved &&
            second.TryMoveToExclusive(first, overwrite).Status is FileMoveStatus.Moved).ShouldBe(0);

        ReadFile(first).ShouldBe(Content);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void OtherVolume_AllocatesNothing(bool overwrite)
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        using var other = GetOtherVolume(dir, writable: false);
        var source = CreateFile(dir, "source.file");
        var destination = other.Directory.CombineFile("destination.file");

        MeasureAllocations(() => source.TryMoveToExclusive(destination, overwrite).Status is FileMoveStatus.RequiresCopy).ShouldBe(0);
    }

    [TestMethod]
    public void Moved_Overwriting_AllocatesNothing()
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        var destination = dir.CombineFile("destination.file");

        // The files to replace the destination with are created first, because creating one allocates.
        var sources = Enumerable.Range(0, MeasuredCalls).Select(i => CreateFile(dir, $"source{i}.file")).ToArray();
        int next = 0;

        MeasureAllocations(() => sources[next++].TryMoveToExclusive(destination, overwrite: true).Status is FileMoveStatus.Moved).ShouldBe(0);

        next.ShouldBe(sources.Length);
        ReadFile(destination).ShouldBe(Content);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void NotFoundResults_AllocateNothing(bool overwrite)
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        var source = CreateFile(dir, "source.file");
        var missing = dir.CombineFile("missing.file");
        var inMissingDir = dir.CombineDirectory("missing_dir").CombineFile("missing.file");
        var destination = dir.CombineFile("destination.file");

        MeasureAllocations(() => missing.TryMoveToExclusive(destination, overwrite).Status is FileMoveStatus.SourceNotFound).ShouldBe(0);
        MeasureAllocations(() => inMissingDir.TryMoveToExclusive(destination, overwrite).Status is FileMoveStatus.SourceDirectoryNotFound).ShouldBe(0);
        MeasureAllocations(() => source.TryMoveToExclusive(inMissingDir, overwrite).Status is FileMoveStatus.DestinationDirectoryNotFound).ShouldBe(0);

        ReadFile(source).ShouldBe(Content);
    }

    [TestMethod]
    public void DestinationExists_AllocatesNothing()
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        var source = CreateFile(dir, "source.file");
        var destination = CreateFile(dir, "destination.file", OtherContent);

        MeasureAllocations(() => source.TryMoveToExclusive(destination).Status is FileMoveStatus.DestinationExists).ShouldBe(0);

        ReadFile(source).ShouldBe(Content);
        ReadFile(destination).ShouldBe(OtherContent);
    }

    [TestMethod]
    public void SourceInUse_AllocatesNothing()
    {
        if (!OperatingSystem.IsWindows())
            return;

        var dir = CreateEmptyTestDirectory(TestDirName);
        var source = CreateFile(dir, "source.file");
        var destination = dir.CombineFile("destination.file");

        using var stream = source.OpenStream(FileMode.Open, FileAccess.Read, FileShare.ReadWrite);

        MeasureAllocations(() => source.TryMoveToExclusive(destination).Status is FileMoveStatus.SourceInUse).ShouldBe(0);
    }

    [TestMethod]
    public void SourceDeletePending_AllocatesNothing()
    {
        if (!OperatingSystem.IsWindows())
            return;

        var dir = CreateEmptyTestDirectory(TestDirName);
        var source = CreateFile(dir, "source.file");
        var destination = dir.CombineFile("destination.file");

        using (DeleteAndKeepPending(source))
            MeasureAllocations(() => source.TryMoveToExclusive(destination).Status is FileMoveStatus.SourceDeletePending).ShouldBe(0);

        MeasureAllocations(() => source.TryMoveToExclusive(destination).Status is FileMoveStatus.SourceNotFound).ShouldBe(0);
    }

    [TestMethod]
    public void DestinationDeletePending_AllocatesNothing()
    {
        if (!OperatingSystem.IsWindows())
            return;

        var dir = CreateEmptyTestDirectory(TestDirName);
        var source = CreateFile(dir, "source.file");
        var destination = CreateFile(dir, "destination.file");

        using (DeleteAndKeepPending(destination))
            MeasureAllocations(() => source.TryMoveToExclusive(destination, overwrite: true).Status is FileMoveStatus.DestinationDeletePending).ShouldBe(0);

        source.TryMoveToExclusive(destination, overwrite: true).Status.ShouldBe(FileMoveStatus.Moved);
    }

    [TestMethod]
    public void LongPathDeletePending_AllocatesNothing()
    {
        if (!OperatingSystem.IsWindows())
            return;

        var testDir = CreateEmptyTestDirectory(TestDirName);
        var dir = testDir;

        // Longer than the buffer on the stack that the path is looked at again in, so that buffer comes from the pool.
        for (int i = 0; i < 12; i++)
            dir = dir.CombineDirectory($"{i}_{new string('d', 50)}_\u00E9");

        try
        {
            dir.Create();
            var source = CreateFile(dir, "donn\u00E9es \u65E5\u672C\u8A9E.file");
            var destination = dir.CombineFile("destination.file");

            source.PathExport.Length.ShouldBeGreaterThan(512);

            using (DeleteAndKeepPending(source))
                MeasureAllocations(() => source.TryMoveToExclusive(destination).Status is FileMoveStatus.SourceDeletePending).ShouldBe(0);

            source.TryMoveToExclusive(destination).Status.ShouldBe(FileMoveStatus.SourceNotFound);
        }
        finally
        {
            // Don't leave paths behind that tools without long path support fail on.
            testDir.Delete(recursive: true);
        }
    }

    [TestMethod]
    public void LongNonAsciiPaths_AllocateNothing()
    {
        var testDir = CreateEmptyTestDirectory(TestDirName);
        var dir = testDir;

        // Longer than every buffer on the stack, so the buffers come from the pool.
        for (int i = 0; i < 8; i++)
            dir = dir.CombineDirectory($"{i}_{new string('d', 50)}_\u00E9");

        try
        {
            dir.Create();
            var first = CreateFile(dir, $"donn\u00E9es \u65E5\u672C\u8A9E_{new string('f', 100)}.file");
            var second = dir.CombineFile($"\u0444\u0430\u0439\u043B_{new string('f', 100)}.file");
            var missing = dir.CombineFile($"\u00E9t\u00E9 \u590F_{new string('f', 100)}.file");
            var inMissingDir = dir.CombineDirectory("\u00E9t\u00E9 \u590F").CombineFile(second.Name);

            MeasureAllocations(() =>
                first.TryMoveToExclusive(second).Status is FileMoveStatus.Moved &&
                second.TryMoveToExclusive(first).Status is FileMoveStatus.Moved).ShouldBe(0);

            MeasureAllocations(() => missing.TryMoveToExclusive(second).Status is FileMoveStatus.SourceNotFound).ShouldBe(0);
            MeasureAllocations(() => inMissingDir.TryMoveToExclusive(second).Status is FileMoveStatus.SourceDirectoryNotFound).ShouldBe(0);
            MeasureAllocations(() => first.TryMoveToExclusive(inMissingDir).Status is FileMoveStatus.DestinationDirectoryNotFound).ShouldBe(0);
        }
        finally
        {
            // Don't leave paths behind that tools without long path support fail on.
            testDir.Delete(recursive: true);
        }
    }

    // ---- The exception for a status ----

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ThrowIfFailed_IsWhatMoveToExclusiveThrows(bool overwrite)
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        var missing = dir.CombineFile("missing.file");
        var inMissingDir = dir.CombineDirectory("missing_dir").CombineFile("source.file");
        var source = CreateFile(dir, "source.file");
        var destination = dir.CombineFile("destination.file");
        var existing = CreateFile(dir, "existing.file", OtherContent);

        var notFound = Check(missing, destination, FileMoveStatus.SourceNotFound).ShouldBeOfType<FileNotFoundException>();
        notFound.FileName.ShouldBe(missing.PathDisplay);
        notFound.Message.ShouldBe($"Could not find file '{missing.PathDisplay}'.");

        Check(inMissingDir, destination, FileMoveStatus.SourceDirectoryNotFound).ShouldBeOfType<DirectoryNotFoundException>()
            .Message.ShouldBe($"Could not find directory '{inMissingDir.ParentDirectory.PathDisplay}'.");

        Check(source, inMissingDir, FileMoveStatus.DestinationDirectoryNotFound).ShouldBeOfType<DirectoryNotFoundException>()
            .Message.ShouldBe($"Could not find directory '{inMissingDir.ParentDirectory.PathDisplay}'.");

        if (!overwrite)
        {
            // The error of the rename that found the destination there: that a file already exists on Windows, and EEXIST on Unix.
            Check(source, existing, FileMoveStatus.DestinationExists).ShouldBeOfType<IOException>()
                .HResult.ShouldBe(OperatingSystem.IsWindows() ? unchecked((int)0x800700B7) : 17);
        }

        if (OperatingSystem.IsWindows())
        {
            using (source.OpenStream(FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                Check(source, destination, FileMoveStatus.SourceInUse).ShouldBeOfType<IOException>().HResult.ShouldBe(SharingViolation);

            using (DeleteAndKeepPending(source))
            {
                var pending = Check(source, destination, FileMoveStatus.SourceDeletePending).ShouldBeOfType<FileDeletePendingException>();
                pending.HResult.ShouldBe(SharingViolation);
                pending.Message.ShouldBe($"The file '{source.PathDisplay}' is being deleted: it stays until the handles that are open on it are closed.");
            }

            source = CreateFile(dir, "source.file");

            if (overwrite)
            {
                using (DeleteAndKeepPending(existing))
                {
                    var pending = Check(source, existing, FileMoveStatus.DestinationDeletePending).ShouldBeOfType<FileDeletePendingException>();
                    pending.HResult.ShouldBe(SharingViolation);
                    pending.Message.ShouldBe(
                        $"The file '{existing.PathDisplay}' is being deleted: it stays until the handles that are open on it are closed.");
                }
            }
        }

        // Gets the result of the move and the exception that it throws, which is the one that the same move throws: type, message and HResult.
        IOException Check(IAbsoluteFilePath from, IAbsoluteFilePath to, FileMoveStatus expected)
        {
            var result = from.TryMoveToExclusive(to, overwrite);
            result.Status.ShouldBe(expected);
            result.ToString().ShouldBe(expected.ToString());

            var exception = Should.Throw<IOException>(result.ThrowIfFailed);
            var thrown = Should.Throw<IOException>(() => from.MoveToExclusive(to, overwrite));

            exception.GetType().ShouldBe(thrown.GetType());
            exception.Message.ShouldBe(thrown.Message);
            exception.HResult.ShouldBe(thrown.HResult);
            (exception as FileNotFoundException)?.FileName.ShouldBe(((FileNotFoundException)thrown).FileName);

            return exception;
        }
    }

    [TestMethod]
    public void ThrowIfFailed_Moved_DoesNotThrow()
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        var source = CreateFile(dir, "source.file");
        var destination = dir.CombineFile("destination.file");

        var result = source.TryMoveToExclusive(destination);
        result.Status.ShouldBe(FileMoveStatus.Moved);
        result.ToString().ShouldBe("Moved");
        result.ThrowIfFailed();

        ReadFile(destination).ShouldBe(Content);
    }

    [TestMethod]
    public void Default_IsMovedAndDoesNotThrow()
    {
        FileMoveResult result = default;

        result.Status.ShouldBe(FileMoveStatus.Moved);
        result.ToString().ShouldBe("Moved");
        result.ThrowIfFailed();
    }

    [TestMethod]
    public void ThrowIfFailed_EveryStatus_ThrowsItsException()
    {
        var dir = CreateEmptyTestDirectory(TestDirName);
        var source = dir.CombineFile("source.file");
        var destination = dir.CombineFile("destination.file");

        // Every status on every platform, those of Windows only included: the exception is built from the status and the paths alone.
        foreach (var status in Enum.GetValues<FileMoveStatus>())
        {
            var result = new FileMoveResult(status, source, destination);
            result.Status.ShouldBe(status);
            result.ToString().ShouldBe(status.ToString());

            if (status is FileMoveStatus.Moved)
            {
                result.ThrowIfFailed();
                continue;
            }

            var exception = Should.Throw<IOException>(result.ThrowIfFailed);

            (Type Type, int HResult) expected = status switch {
                FileMoveStatus.SourceNotFound => (typeof(FileNotFoundException), FileNotFound),
                FileMoveStatus.SourceDirectoryNotFound => (typeof(DirectoryNotFoundException), PathNotFound),
                FileMoveStatus.SourceInUse => (typeof(IOException), SharingViolation),
                FileMoveStatus.SourceDeletePending => (typeof(FileDeletePendingException), SharingViolation),
                FileMoveStatus.DestinationDirectoryNotFound => (typeof(DirectoryNotFoundException), PathNotFound),
                FileMoveStatus.DestinationExists => (typeof(IOException), OperatingSystem.IsWindows() ? unchecked((int)0x800700B7) : 17),
                FileMoveStatus.DestinationDeletePending => (typeof(FileDeletePendingException), SharingViolation),
                FileMoveStatus.RequiresCopy => (typeof(IOException), OperatingSystem.IsWindows() ? unchecked((int)0x80070011) : 18),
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
        var source = dir.CombineFile("source.file");
        var destination = dir.CombineFile("destination.file");

        // They do not occur on Unix, and their exception there is the one of Windows all the same.
        var inUse = Should.Throw<IOException>(new FileMoveResult(FileMoveStatus.SourceInUse, source, destination).ThrowIfFailed);
        inUse.ShouldBeOfType<IOException>().HResult.ShouldBe(SharingViolation);
        inUse.Message.ShouldEndWith($" Path: '{source.PathDisplay}'.");

        var pending = Should.Throw<FileDeletePendingException>(new FileMoveResult(FileMoveStatus.SourceDeletePending, source, destination).ThrowIfFailed);
        pending.HResult.ShouldBe(SharingViolation);
        pending.Message.ShouldBe($"The file '{source.PathDisplay}' is being deleted: it stays until the handles that are open on it are closed.");

        pending = Should.Throw<FileDeletePendingException>(new FileMoveResult(FileMoveStatus.DestinationDeletePending, source, destination).ThrowIfFailed);
        pending.HResult.ShouldBe(SharingViolation);
        pending.Message.ShouldBe($"The file '{destination.PathDisplay}' is being deleted: it stays until the handles that are open on it are closed.");
    }

    // ---- Concurrent moves ----

    [TestMethod]
    [DataRow(2, false)]
    [DataRow(2, true)]
    [DataRow(4, false)]
    [DataRow(4, true)]
    public void ConcurrentMovesOfSameFile_AtMostOneSucceedsAndNoneThrows(int parties, bool overwrite)
    {
        const int Iterations = 200;

        var dir = CreateEmptyTestDirectory(TestDirName);
        var source = dir.CombineFile("source.file");
        var destinations = Enumerable.Range(0, parties).Select(i => dir.CombineFile($"destination{i}.file")).ToArray();

        int totalWins = 0;
        string? failure = null;

        RunRace(parties, Iterations,
            prepare: () => {
                source.OpenStream(FileMode.CreateNew, FileAccess.Write).Dispose();

                // Something to replace, which a party that loses must leave alone.
                if (overwrite)
                {
                    foreach (var destination in destinations)
                        CreateFile(destination.ParentDirectory, destination.Name);
                }
            },
            move: party => source.TryMoveToExclusive(destinations[party], overwrite).Status,
            verify: results => {
                int wins = results.Count(r => r is FileMoveStatus.Moved);
                totalWins += wins;

                // A party that lost was told so in one of the documented ways: the file is not found, or on Windows it is in use.
                foreach (var result in results)
                {
                    if (result is not (FileMoveStatus.Moved or FileMoveStatus.SourceNotFound) && !IsInUseOnWindows(result))
                        failure ??= $"A party that lost got {result}.";
                }

                if (wins > 1)
                    failure ??= $"{wins} parties moved the file.";

                // The file is under the winner's name and nowhere else, or still under its own name if no party won. The old name is looked for in the
                // listing of the directory on Apple platforms, where a look-up can go on finding it (see ExistsAfterConcurrentMove).
                bool sourceExists = ExistsAfterConcurrentMove(source);

                if (sourceExists != (wins is 0))
                    failure ??= $"{wins} parties moved the file and the source {(sourceExists ? "still exists" : "is gone")}.";

                for (int i = 0; i < parties; i++)
                {
                    bool won = results[i] is FileMoveStatus.Moved;
                    long? length = destinations[i].Exists ? destinations[i].Length : null;
                    long? expectedLength = won ? 0 : overwrite ? Content.Length : null;

                    if (length != expectedLength)
                        failure ??= $"The destination of a party that {(won ? "won" : "lost")} has length {length?.ToString() ?? "(none)"}.";

                    destinations[i].Delete();
                }

                source.Delete();
            });

        failure.ShouldBeNull();
        totalWins.ShouldBeGreaterThan(0);

        // Nothing but the parties has the file open here, so on Unix, where only a party that moved the file can make another one fail, one always wins.
        if (!OperatingSystem.IsWindows())
            totalWins.ShouldBe(Iterations);
    }

    [TestMethod]
    [DataRow(2)]
    [DataRow(4)]
    public void ConcurrentMovesToSameDestination_NoOverwrite_OneSucceedsAndOthersGetDestinationExists(int parties)
    {
        const int Iterations = 100;

        var dir = CreateEmptyTestDirectory(TestDirName);

        // An existing destination is refused as part of the rename on Windows, and on Linux and macOS on the file systems that support it. Elsewhere it
        // is checked before the rename, which two parties can both get past.
        if (!RenameRefusesExistingDestination(dir))
            return;

        var sources = Enumerable.Range(0, parties).Select(i => dir.CombineFile($"source{i}.file")).ToArray();
        var destination = dir.CombineFile("destination.file");

        int totalWins = 0;
        string? failure = null;

        RunRace(parties, Iterations,
            prepare: () => {
                for (int i = 0; i < parties; i++)
                    CreateFile(dir, sources[i].Name, [(byte)i]);
            },
            move: party => sources[party].TryMoveToExclusive(destination).Status,
            verify: results => {
                int wins = results.Count(r => r is FileMoveStatus.Moved);
                totalWins += wins;

                if (wins is not 1)
                    failure ??= $"{wins} parties moved their file to the destination.";

                // The files of the parties that lost are untouched, and the destination is the winner's file.
                for (int i = 0; i < parties; i++)
                {
                    bool won = results[i] is FileMoveStatus.Moved;

                    if (!won && results[i] is not FileMoveStatus.DestinationExists)
                        failure ??= $"A party that lost got {results[i]}.";

                    // The old name is looked for in the listing of the directory on Apple platforms (see ExistsAfterConcurrentMove).
                    bool sourceExists = ExistsAfterConcurrentMove(sources[i]);

                    if (sourceExists == won)
                        failure ??= $"The source of a party that {(won ? "won" : "lost")} {(sourceExists ? "still exists" : "is gone")}.";

                    sources[i].Delete();
                }

                if (wins is 1 && ReadFile(destination)[0] != Array.IndexOf(results, FileMoveStatus.Moved))
                    failure ??= "The destination is not the file of the party that won.";

                destination.Delete();
            });

        failure.ShouldBeNull();
        totalWins.ShouldBe(Iterations);
    }

    [TestMethod]
    public void ConcurrentMoveAndDelete_MoveNeverThrows()
    {
        const int Iterations = 3000;

        var dir = CreateEmptyTestDirectory(TestDirName);
        var source = dir.CombineFile("source.file");
        var destination = dir.CombineFile("destination.file");

        int moves = 0;
        string? failure = null;

        // One party moves the file while the other deletes it. On Windows the file is there and cannot be opened for a moment while it is deleted,
        // which Windows reports as access denied: the move must come back with a result all the same. RunRace fails the test if it throws.
        RunRace(2, Iterations,
            prepare: () => source.OpenStream(FileMode.CreateNew, FileAccess.Write).Dispose(),
            move: party => {
                if (party is 0)
                    return source.TryMoveToExclusive(destination).Status;

                try
                {
                    File.Delete(source.PathExport);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException && OperatingSystem.IsWindows())
                {
                    // The move has the file open.
                }

                return default;
            },
            verify: results => {
                var result = results[0];

                if (result is FileMoveStatus.Moved)
                    moves++;
                else if (result is not FileMoveStatus.SourceNotFound && !IsInUseOrDeletePendingOnWindows(result))
                    failure ??= $"The move returned {result}.";

                if (destination.Exists != result is FileMoveStatus.Moved)
                    failure ??= $"The move returned {result} and the destination {(destination.Exists ? "exists" : "does not exist")}.";

                // The file was moved, or deleted, or neither if the two kept each other from it on Windows. The old name is looked for in the listing
                // of the directory on Apple platforms (see ExistsAfterConcurrentMove).
                if (!OperatingSystem.IsWindows() && ExistsAfterConcurrentMove(source))
                    failure ??= $"The move returned {result} and the file is still there.";

                destination.Delete();
                source.Delete();
            });

        failure.ShouldBeNull();
        moves.ShouldBeGreaterThan(0);
    }

    [TestMethod]
    public void DestinationDirectoryComesAndGoes_ResultIsTrueOfTheFiles()
    {
        const int Iterations = 2000;

        var dir = CreateEmptyTestDirectory(TestDirName);
        var source = dir.CombineFile("source.file");
        var destinationDir = dir.CombineDirectory("destination_dir");
        var destination = destinationDir.CombineFile("destination.file");

        using var stop = new CancellationTokenSource();
        Exception? otherFailure = null;

        // Creates and removes the directory that the file is moved into for as long as the moves go on. Removing it fails while the file is in it. It
        // is left there and left missing for a moment each time, so that the moves meet both and now and then the change from one to the other.
        var other = new Thread(() => {
            try
            {
                while (!stop.IsCancellationRequested)
                {
                    Directory.CreateDirectory(destinationDir.PathExport);
                    Thread.SpinWait(Random.Shared.Next(2000));

                    try
                    {
                        Directory.Delete(destinationDir.PathExport);
                    }
                    catch (IOException) { }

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
                source.OpenStream(FileMode.CreateNew, FileAccess.Write).Dispose();

                var result = TryMoveWhileOthersDelete(source, destination, overwrite: i % 2 is 0);

                // The other thread can no longer remove the directory once the file is in it, and never touches the files.
                if (result is FileMoveStatus.Moved)
                {
                    if (source.Exists || !destination.Exists)
                        failure = "The file was reported as moved and is not at the destination.";

                    destination.Delete();
                }
                else if (result is FileMoveStatus.DestinationDirectoryNotFound or null)
                {
                    if (!source.Exists || destination.Exists)
                        failure = "The file was reported as not moved and is not at the source.";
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

    [TestMethod]
    public void SourceComesAndGoes_ResultIsTrueOfTheFiles()
    {
        const int Iterations = 2000;

        var dir = CreateEmptyTestDirectory(TestDirName);
        var source = dir.CombineFile("source.file");
        var destination = dir.CombineFile("destination.file");
        var inMissingDir = dir.CombineDirectory("missing_dir").CombineFile("destination.file");

        using var stop = new CancellationTokenSource();
        Exception? otherFailure = null;

        // Creates and deletes the file for as long as the moves go on. On Windows either can fail while a move has the file open.
        var other = new Thread(() => {
            try
            {
                while (!stop.IsCancellationRequested)
                {
                    try
                    {
                        File.OpenHandle(source.PathExport, FileMode.OpenOrCreate, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete).Dispose();
                        File.Delete(source.PathExport);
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
                // The file is there or not, and the directory it is to be moved into never is.
                var result = TryMoveWhileOthersDelete(source, inMissingDir, overwrite: i % 2 is 0);

                if (result is not (FileMoveStatus.SourceNotFound or FileMoveStatus.DestinationDirectoryNotFound or null) &&
                    !IsInUseOrDeletePendingOnWindows(result))
                {
                    failure = $"The move into a missing directory returned {result}.";
                }

                // The file is there or not, and so is the directory. If the move is reported then the file went where it was moved to.
                result = TryMoveWhileOthersDelete(source, destination, overwrite: true);

                if (result is FileMoveStatus.Moved)
                {
                    if (!destination.Exists)
                        failure = "The file was reported as moved and is not at the destination.";

                    destination.Delete();
                }
                else if (result is not (FileMoveStatus.SourceNotFound or null) && !IsInUseOrDeletePendingOnWindows(result))
                {
                    failure = $"The move returned {result}.";
                }
                else if (destination.Exists)
                {
                    failure = "The file was reported as not moved and is at the destination.";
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

    [TestMethod]
    public void SourceDirectoryComesAndGoes_ResultIsTrueOfTheFiles()
    {
        const int Iterations = 2000;

        var dir = CreateEmptyTestDirectory(TestDirName);
        var sourceDir = dir.CombineDirectory("source_dir");
        var source = sourceDir.CombineFile("source.file");
        var destination = dir.CombineFile("destination.file");

        using var stop = new CancellationTokenSource();
        Exception? otherFailure = null;

        // Creates the directory with the file in it and removes them again for as long as the moves go on. The file is gone when the directory is
        // removed, be it deleted or moved. On Windows any of it can fail while a move has the file open or something is still being deleted.
        var other = new Thread(() => {
            try
            {
                while (!stop.IsCancellationRequested)
                {
                    try
                    {
                        Directory.CreateDirectory(sourceDir.PathExport);
                        File.OpenHandle(source.PathExport, FileMode.OpenOrCreate, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete).Dispose();
                        File.Delete(source.PathExport);
                        Directory.Delete(sourceDir.PathExport);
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
                // The file is there or not, and so is its directory. The directory it is moved into is always there and the destination never is.
                var result = TryMoveWhileOthersDelete(source, destination, overwrite: i % 2 is 0);

                if (result is FileMoveStatus.Moved)
                {
                    if (!destination.Exists)
                        failure = "The file was reported as moved and is not at the destination.";

                    destination.Delete();
                }
                else if (result is not (FileMoveStatus.SourceNotFound or FileMoveStatus.SourceDirectoryNotFound or null) &&
                    !IsInUseOrDeletePendingOnWindows(result))
                {
                    failure = $"The move returned {result}.";
                }
                else if (destination.Exists)
                {
                    failure = "The file was reported as not moved and is at the destination.";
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
    /// Has each party call <paramref name="move"/> at the same moment, once per iteration, and gives the result that each one got to <paramref
    /// name="verify"/>. A move that throws fails the test.
    /// </summary>
    private static void RunRace(int parties, int iterations, Action prepare, Func<int, FileMoveStatus> move, Action<FileMoveStatus[]> verify)
    {
        var results = new FileMoveStatus[parties];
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
                    throw new InvalidOperationException($"A party's move threw: {exception}", exception);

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

    // The handle of another party's move does not share deletion, and on Windows that keeps the file from being moved.
    private static bool IsInUseOnWindows(FileMoveStatus? result) => OperatingSystem.IsWindows() && result is FileMoveStatus.SourceInUse;

    // The handle that creates or deletes a file does not always share deletion, and on Windows that keeps the file from being moved. A file that was
    // deleted stays there for a moment, until the handles that are open on it are closed.
    private static bool IsInUseOrDeletePendingOnWindows(FileMoveStatus? result)
    {
        return OperatingSystem.IsWindows() && result is FileMoveStatus.SourceInUse or FileMoveStatus.SourceDeletePending;
    }

    /// <summary>
    /// Moves a file that another thread keeps deleting and creating again, or into a directory that another thread keeps removing and creating again,
    /// and returns <see langword="null"/> where Windows denies access. A file or directory that is being deleted at that moment is still there and can
    /// no longer be opened, which Windows reports as access denied. For the file that is moved, that is told apart and returned as a result, unless
    /// another file has been created under its name by the time it is looked at again: then nothing says why access was denied, and it is thrown. For
    /// a destination file that may be overwritten it is told apart too, and returned as a result of its own, which is also returned as <see
    /// langword="null"/> here: the file that the last move put there was deleted and stays for a moment. For a directory it is not told apart.
    /// </summary>
    private static FileMoveStatus? TryMoveWhileOthersDelete(IAbsoluteFilePath source, IAbsoluteFilePath destination, bool overwrite)
    {
        try
        {
            var result = source.TryMoveToExclusive(destination, overwrite).Status;

            if (result is FileMoveStatus.DestinationDeletePending)
            {
                // Never without overwriting, and never where a deleted file loses its name at once.
                (overwrite && OperatingSystem.IsWindows()).ShouldBeTrue();
                return null;
            }

            return result;
        }
        catch (UnauthorizedIOAccessException) when (OperatingSystem.IsWindows())
        {
            return null;
        }
    }

    private static bool TryCreateSymbolicLink(IAbsoluteFilePath link, string target)
    {
        try
        {
            File.CreateSymbolicLink(link.PathExport, target);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException && OperatingSystem.IsWindows())
        {
            // Creating a symbolic link on Windows needs a privilege or developer mode.
            return false;
        }
    }
}
