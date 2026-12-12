using System.ComponentModel;
using System.Text.Json.Serialization;
using Microsoft.Win32.SafeHandles;
using Singulink.IO.Converters;
using Singulink.IO.Json;

namespace Singulink.IO;

/// <summary>
/// Represents an absolute path to a file.
/// </summary>
[TypeConverter(typeof(AbsoluteFilePathConverter))]
[JsonConverter(typeof(AbsoluteFilePathJsonConverter))]
public partial interface IAbsoluteFilePath : IAbsolutePath, IFilePath
{
    /// <summary>
    /// Gets the file's parent directory.
    /// </summary>
    new IAbsoluteDirectoryPath ParentDirectory { get; }

    /// <summary>
    /// Gets or sets a value indicating whether the file is read-only.
    /// </summary>
    bool IsReadOnly { get; set; }

    /// <summary>
    /// Gets the size of the file in bytes.
    /// </summary>
    long Length { get; }

    /// <summary>
    /// Gets information about this file.
    /// </summary>
    new CachedFileInfo GetInfo();

    /// <inheritdoc/>
    CachedEntryInfo IAbsolutePath.GetInfo() => GetInfo();

    /// <summary>
    /// Opens a file stream to a new or existing file.
    /// </summary>
    /// <param name="mode">A <see cref="FileMode"/> constant specifying the mode (for example, Open or Append) in which to open the file.</param>
    /// <param name="access">A <see cref="FileAccess"/> constant specifying whether to open the file with <c>Read</c>, <c>Write</c>, or <c>ReadWrite</c>
    /// file access.</param>
    /// <param name="share">A <see cref="FileShare"/> constant specifying the type of access other <c>FileStream</c> objects have to this file.</param>
    /// <param name="bufferSize">A positive value indicating the buffer size.</param>
    /// <param name="options">Additional file options.</param>
    /// <returns>A new <see cref="FileStream"/> to the opened file.</returns>
    FileStream OpenStream(FileMode mode = FileMode.Open, FileAccess access = FileAccess.ReadWrite, FileShare share = FileShare.None, int bufferSize = 4096, FileOptions options = FileOptions.None);

    /// <summary>
    /// Opens an asynchronous file stream to a new or existing file (the <see cref="FileOptions.Asynchronous"/> option is always appended).
    /// </summary>
    /// <param name="mode">A <see cref="FileMode"/> constant specifying the mode (for example, Open or Append) in which to open the file.</param>
    /// <param name="access">A <see cref="FileAccess"/> constant specifying whether to open the file with <c>Read</c>, <c>Write</c>, or <c>ReadWrite</c>
    /// file access.</param>
    /// <param name="share">A <see cref="FileShare"/> constant specifying the type of access other <c>FileStream</c> objects have to this file.</param>
    /// <param name="bufferSize">A positive value indicating the buffer size.</param>
    /// <param name="options">Additional file options.</param>
    /// <returns>A new <see cref="FileStream"/> to the opened file.</returns>
    /// <remarks>
    /// <para>Note that the underlying operating system might not support asynchronous I/O, so the handle might be opened synchronously depending on the
    /// platform.</para>
    /// </remarks>
    sealed FileStream OpenAsyncStream(FileMode mode = FileMode.Open, FileAccess access = FileAccess.ReadWrite, FileShare share = FileShare.None, int bufferSize = 4096, FileOptions options = FileOptions.None)
    {
        return OpenStream(mode, access, share, bufferSize, options | FileOptions.Asynchronous);
    }

    /// <summary>
    /// Opens a handle to a new or existing file, for use with the methods of <see cref="RandomAccess"/>.
    /// </summary>
    /// <param name="mode">A <see cref="FileMode"/> constant specifying the mode (for example, Open or Append) in which to open the file.</param>
    /// <param name="access">A <see cref="FileAccess"/> constant specifying whether to open the file with <c>Read</c>, <c>Write</c>, or <c>ReadWrite</c>
    /// file access.</param>
    /// <param name="share">A <see cref="FileShare"/> constant specifying the type of access other handles have to this file.</param>
    /// <param name="options">Additional file options.</param>
    /// <param name="preallocationSize">The initial allocation size in bytes for the file. Must be at least zero.</param>
    /// <returns>A new <see cref="SafeFileHandle"/> to the opened file.</returns>
    /// <remarks>
    /// <para>
    /// A handle has no position and no buffer: each read and write through <see cref="RandomAccess"/> names its own offset in the file and goes straight
    /// to the operating system. That makes it lighter than the <see cref="FileStream"/> that <see cref="OpenStream"/> returns where the file is read or
    /// written in a few large pieces, and heavier where it is read or written in many small ones.</para>
    /// <para>
    /// <paramref name="preallocationSize"/> is a hint that only has an effect when a file is created or overwritten with write access. The file's length
    /// stays zero until it is written to.</para>
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="preallocationSize"/> is negative, or <paramref name="mode"/>, <paramref
    /// name="access"/>, <paramref name="share"/> or <paramref name="options"/> is not a valid value.</exception>
    /// <exception cref="ArgumentException">The combination of <paramref name="mode"/>, <paramref name="access"/> and <paramref
    /// name="preallocationSize"/> is not valid, such as a mode that creates a file together with read-only access.</exception>
    SafeFileHandle OpenHandle(FileMode mode = FileMode.Open, FileAccess access = FileAccess.ReadWrite, FileShare share = FileShare.None, FileOptions options = FileOptions.None, long preallocationSize = 0);

    /// <summary>
    /// Opens an asynchronous handle to a new or existing file, for use with the methods of <see cref="RandomAccess"/> (the <see
    /// cref="FileOptions.Asynchronous"/> option is always appended).
    /// </summary>
    /// <param name="mode">A <see cref="FileMode"/> constant specifying the mode (for example, Open or Append) in which to open the file.</param>
    /// <param name="access">A <see cref="FileAccess"/> constant specifying whether to open the file with <c>Read</c>, <c>Write</c>, or <c>ReadWrite</c>
    /// file access.</param>
    /// <param name="share">A <see cref="FileShare"/> constant specifying the type of access other handles have to this file.</param>
    /// <param name="options">Additional file options.</param>
    /// <param name="preallocationSize">The initial allocation size in bytes for the file. Must be at least zero.</param>
    /// <returns>A new <see cref="SafeFileHandle"/> to the opened file.</returns>
    /// <remarks>
    /// <para>Note that the underlying operating system might not support asynchronous I/O, so the handle might be opened synchronously depending on the
    /// platform.</para>
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="preallocationSize"/> is negative, or <paramref name="mode"/>, <paramref
    /// name="access"/>, <paramref name="share"/> or <paramref name="options"/> is not a valid value.</exception>
    /// <exception cref="ArgumentException">The combination of <paramref name="mode"/>, <paramref name="access"/> and <paramref
    /// name="preallocationSize"/> is not valid, such as a mode that creates a file together with read-only access.</exception>
    sealed SafeFileHandle OpenAsyncHandle(FileMode mode = FileMode.Open, FileAccess access = FileAccess.ReadWrite, FileShare share = FileShare.None, FileOptions options = FileOptions.None, long preallocationSize = 0)
    {
        return OpenHandle(mode, access, share, options | FileOptions.Asynchronous, preallocationSize);
    }

    /// <summary>
    /// Creates the file as a new, empty file, and returns the outcome instead of throwing if the file was not created because something exists at its
    /// path, its directory was not found or the deletion of what had its name is pending.
    /// </summary>
    /// <returns>The outcome, whose <see cref="FileCreateResult.Status"/> is <see cref="FileCreateStatus.Created"/> if the file was created; otherwise the
    /// reason that it was not.</returns>
    /// <remarks>
    /// <para>
    /// This is for a file whose existence is all that it says, such as a marker or a placeholder: what a caller otherwise does by calling <see
    /// cref="OpenHandle"/> with <see cref="FileMode.CreateNew"/> and disposing the handle. The file is created only if nothing has its name, as one
    /// operation, so of several parties that create the same file at the same time one gets <see cref="FileCreateStatus.Created"/> and every other
    /// one <see cref="FileCreateStatus.AlreadyExists"/>, which makes creating a file a way to claim a name. No handle is returned and nothing is
    /// allocated, so a party that loses does not pay for an exception, and neither does one that wins. Every failure that is not one of the statuses
    /// throws as it does from <see cref="OpenHandle"/>. A caller that gives up on a status gets the exception for it from <see
    /// cref="FileCreateResult.ThrowIfFailed"/>.</para>
    /// <para>
    /// <see cref="FileCreateStatus.AlreadyExists"/> means that a file, a directory or a symbolic link has the name. A link is not followed: it has
    /// the name whether or not its target exists. What is there is not opened, truncated or changed in any way. <see
    /// cref="FileCreateStatus.DirectoryNotFound"/> means that the parent directory was not found, which includes a volume that is not there and a
    /// file in the way of a directory. The directory is not created: a caller that wants it calls <see cref="IAbsoluteDirectoryPath.Create"/> on
    /// <see cref="ParentDirectory"/> and tries again.</para>
    /// <para>
    /// On Windows a file or directory that was deleted stays, and keeps its name, until the handles that are open on it are closed. That is <see
    /// cref="FileCreateStatus.DeletePending"/>: nothing can be created under the name until the deletion completes, which it does by itself, and a
    /// caller that tries again after that creates the file. Windows reports this as access denied, and a directory at the path as well. They are
    /// told apart from each other, and from access that really is denied, by opening the path once more: an entry that opens is there (<see
    /// cref="FileCreateStatus.AlreadyExists"/>), and one whose deletion is pending fails with a status of its own. If nothing is there any more, the
    /// creation is tried again, three times at most. A caller that may not create files in the directory gets an <see
    /// cref="UnauthorizedIOAccessException"/>. <see cref="FileCreateStatus.DeletePending"/> does not occur on Unix, where a deleted file loses its
    /// name at once.</para>
    /// <para>
    /// The file is not flushed to disk: after a power loss or an operating system crash it may not be there. A caller that needs it to be durable
    /// flushes it as any other new file, after it was created: <see cref="FlushToDisk"/> on the file, which on Windows is what forces its creation to
    /// disk, and <see cref="IAbsoluteDirectoryPath.FlushToDisk(bool)"/> on <see cref="ParentDirectory"/>, which is what does so on Unix. A caller
    /// that does not need that pays for neither.</para>
    /// <para>
    /// The file gets the attributes and permissions that <see cref="OpenHandle"/> gives a new file: on Unix, read and write for everyone, less what
    /// the file mode creation mask of the process takes away.</para>
    /// </remarks>
    /// <exception cref="UnauthorizedIOAccessException">Access is denied, such as to a directory that the caller may not create files in, or the
    /// directory that the file was to be created in is being deleted (Windows).</exception>
    /// <exception cref="IOException">The creation failed in another way.</exception>
    FileCreateResult TryCreateNew();

    /// <summary>
    /// Copies the file to a new file, optionally allowing the overwriting of an existing file.
    /// </summary>
    /// <param name="destinationFile">The new file to copy to.</param>
    /// <param name="overwrite"><see langword="true"/> to allow an existing file to be overwritten; otherwise, <see langword="false"/>.</param>
    void CopyTo(IAbsoluteFilePath destinationFile, bool overwrite = false);

    /// <summary>
    /// Moves the file to a new location, optionally allowing the overwriting of an existing file.
    /// </summary>
    /// <param name="destinationFile">The new location for the file.</param>
    /// <param name="overwrite"><see langword="true"/> to allow an existing file to be overwritten; otherwise, <see langword="false"/>.</param>
    void MoveTo(IAbsoluteFilePath destinationFile, bool overwrite = false);

    /// <summary>
    /// Moves the file to a new location without copying it, in such a way that, of several attempts to move the same file at the same time, at most one
    /// succeeds.
    /// </summary>
    /// <param name="destinationFile">The new location for the file.</param>
    /// <param name="overwrite"><see langword="true"/> to allow an existing file to be overwritten; otherwise, <see langword="false"/>.</param>
    /// <remarks>
    /// <para>
    /// <see cref="MoveTo"/> does not decide between parties that move the same file to different names at the same time: on Windows each of them reports
    /// success and the file ends up under the name that was applied last. With this method one party's move succeeds and every other party's move throws,
    /// which makes a move a way to claim a file or to settle which of two changes to it happens. The guarantee is between callers of this method and of
    /// <see cref="TryMoveToExclusive"/>.</para>
    /// <para>
    /// A party that loses gets a <see cref="FileNotFoundException"/> once the file has been moved. On Windows a party whose attempt overlaps the winner's
    /// gets an <see cref="IOException"/> for a sharing violation instead. Any other handle that is open on the file without sharing deletion causes the
    /// same sharing violation there, so that exception alone does not say that the file was moved: a caller that tries again has lost when the attempt
    /// throws <see cref="FileNotFoundException"/>.</para>
    /// <para>
    /// On Windows a file that was deleted stays, and cannot be opened, until the handles that were open on it are closed. Windows reports such a file as
    /// access denied. Here it throws a <see cref="FileDeletePendingException"/>, an <see cref="IOException"/> with the same <see
    /// cref="Exception.HResult"/> as a sharing violation, because it is the same situation for a caller that does not tell the two apart: handles of other
    /// parties keep the file from being moved for now, and an attempt that is made later throws <see cref="FileNotFoundException"/>. The type tells them
    /// apart, and so does <see cref="TryMoveToExclusive"/>.</para>
    /// <para>
    /// The file is never copied, so unlike <see cref="MoveTo"/> this method throws an <see cref="IOException"/> if the move could only be made by
    /// copying, such as to another volume. A symbolic link is moved itself, not its target.</para>
    /// <para>
    /// On Windows the file is opened with delete access and without sharing deletion, and is renamed through that handle. Handles that are open on the
    /// file and share deletion (<see cref="FileShare.Delete"/>), such as those of readers and of a writer appending to it, do not block the move and stay
    /// valid.</para>
    /// <para>
    /// On Unix the file is renamed with a single system call, and open handles never block the move.</para>
    /// <para>
    /// If <paramref name="overwrite"/> is <see langword="false"/>, an existing destination is refused as part of the rename, so that of several parties
    /// that move different files to the same destination at the same time one succeeds and the file of no other is lost: on Windows, on Linux
    /// (<c>renameat2</c> with <c>RENAME_NOREPLACE</c>) and on Apple platforms (<c>renamex_np</c> with <c>RENAME_EXCL</c>). The guarantee is weaker on
    /// other Unix platforms and on file systems that do not support that (NFS on Linux and exFAT on macOS, for example): there the destination is
    /// checked before the rename instead, so a file that is created there between the two is replaced.</para>
    /// <para>
    /// This method is <see cref="TryMoveToExclusive"/> followed by <see cref="FileMoveResult.ThrowIfFailed"/>, so everything in the remarks of <see
    /// cref="TryMoveToExclusive"/> about how the outcome is found applies.</para>
    /// </remarks>
    /// <exception cref="FileNotFoundException">The file does not exist, which includes that another party has moved it.</exception>
    /// <exception cref="DirectoryNotFoundException">The file's parent directory or the parent directory of <paramref name="destinationFile"/> does not
    /// exist.</exception>
    /// <exception cref="UnauthorizedIOAccessException">Access to the file or to <paramref name="destinationFile"/> is denied.</exception>
    /// <exception cref="FileDeletePendingException">The file is being deleted, or <paramref name="destinationFile"/> is being deleted and <paramref
    /// name="overwrite"/> is <see langword="true"/> (Windows).</exception>
    /// <exception cref="IOException">The file is being moved by another party or is open without sharing deletion (Windows), <paramref
    /// name="destinationFile"/> exists and <paramref name="overwrite"/> is <see langword="false"/>, the move could only be made by copying, or
    /// either path points to a directory.</exception>
    void MoveToExclusive(IAbsoluteFilePath destinationFile, bool overwrite = false);

    /// <summary>
    /// Moves the file to a new location without copying it, as <see cref="MoveToExclusive"/> does, and returns the expected reasons that it was not moved
    /// instead of throwing.
    /// </summary>
    /// <param name="destinationFile">The new location for the file.</param>
    /// <param name="overwrite"><see langword="true"/> to allow an existing file to be overwritten; otherwise, <see langword="false"/>.</param>
    /// <returns>The outcome, whose <see cref="FileMoveResult.Status"/> is <see cref="FileMoveStatus.Moved"/> if the file was moved; otherwise the reason
    /// that it was not.</returns>
    /// <remarks>
    /// <para>
    /// The move is the one that <see cref="MoveToExclusive"/> makes, with the same guarantee that at most one of several attempts to move the same file at
    /// the same time succeeds, and everything in the remarks there about links and open handles applies. The difference is how an attempt that does not
    /// move the file is reported. Where <see cref="MoveToExclusive"/> throws a <see cref="FileNotFoundException"/>, a <see
    /// cref="DirectoryNotFoundException"/>, or an <see cref="IOException"/> for an existing destination, for a move that could only be made by copying, for a
    /// sharing violation on the file or for a file that is being deleted, this method returns a <see cref="FileMoveResult"/> and allocates nothing, so a
    /// party that loses does not pay for an exception. Every other failure throws as it does there. A caller that gives up on a status gets the exception
    /// for it from <see cref="FileMoveResult.ThrowIfFailed"/>.</para>
    /// <para>
    /// The result says what was not found, which the exceptions of a move do not do reliably. <see cref="FileMoveStatus.SourceNotFound"/> means that the
    /// file's parent directory exists and the file is not in it, which is what a party that loses gets once the file has been moved. <see
    /// cref="FileMoveStatus.SourceDirectoryNotFound"/> means that the parent directory itself was not found, such as when its volume is not there, and
    /// says nothing about the file. <see cref="FileMoveStatus.DestinationDirectoryNotFound"/> means that the file exists and the directory it was to be
    /// moved into does not, so the caller can create that directory and try again. If more than one of them is the case, what is wrong with the file is
    /// returned before what is wrong with the destination.</para>
    /// <para>
    /// The file is never copied. If the move could only be made by copying it, the result is <see cref="FileMoveStatus.RequiresCopy"/>: the file is
    /// still where it was, nothing was created at the destination, and the parent directory of the destination exists. Whether something exists
    /// at the destination is not known, except on macOS with <paramref name="overwrite"/> set to <see langword="false"/>, where an existing destination
    /// gives <see cref="FileMoveStatus.DestinationExists"/> instead. Trying again gives the same result until the paths or the mounts change.</para>
    /// <para>
    /// A destination on another volume is the usual reason. These are the other reasons, some of them on the same volume:</para>
    /// <list type="bullet">
    /// <item>Windows: a volume mounted in a folder, a junction or a symbolic link in the path that leads to another volume, and a move between a local
    /// path and a network (UNC) path or between different shares, even when both lead to the same volume, such as from <c>C:\a</c> to
    /// <c>\\localhost\C$\b</c>.</item>
    /// <item>Linux: another mount of the same file system, such as a bind mount.</item>
    /// <item>macOS: another APFS volume in the same container.</item>
    /// </list>
    /// <para>
    /// It is not the result for a drive that is substituted for a folder (<c>subst</c>) on Windows, which is on the volume of that folder, or for paths
    /// through the firmlinks that join the system and data volumes on macOS, such as <c>/Users</c>.</para>
    /// <para>
    /// On Windows a party whose attempt overlaps the winner's gets <see cref="FileMoveStatus.SourceInUse"/>. Any other handle that is open on the file
    /// without sharing deletion causes the same result, so it says that a handle of another party keeps the file from being moved for now, and not that
    /// it was moved: a caller that tries again moves the file or has lost when the result is <see cref="FileMoveStatus.SourceNotFound"/>.</para>
    /// <para>
    /// A file that was deleted stays on Windows, and cannot be opened, until the handles that are open on it are closed (which Windows itself reports as
    /// access denied). That is <see cref="FileMoveStatus.SourceDeletePending"/>: the file cannot be moved any more, its deletion completes by itself, and
    /// a caller that tries again after that gets <see cref="FileMoveStatus.SourceNotFound"/>. If it is the file at the destination that was deleted and
    /// stays, and <paramref name="overwrite"/> is <see langword="true"/>, the result is <see cref="FileMoveStatus.DestinationDeletePending"/>: the
    /// destination cannot be replaced until its deletion completes, and a caller that tries again after that moves the file. Without overwriting it is
    /// <see cref="FileMoveStatus.DestinationExists"/>, as for any destination that is there. None of these results occurs on Unix, where open handles
    /// never keep a file from being moved or replaced and a deleted file loses its name at once.</para>
    /// <para>
    /// A destination that another party has open is not replaced on Windows either, whether or not that handle shares deletion. That is not a result:
    /// it throws an <see cref="UnauthorizedIOAccessException"/>, because Windows reports it as access denied and nothing tells it apart from a
    /// destination that is read-only or that the caller may not delete. A pending deletion is told apart by opening the destination once more, which
    /// fails with a status of its own; a destination that is only open, or to which access really is denied, opens without an error.</para>
    /// <para>
    /// On Unix a rename that fails does not say whether the file, its parent directory or the parent directory of the destination was not found, so that
    /// is looked up after it failed: the file by opening its parent directory and looking for its name in it, and then the parent directory of the
    /// destination. The result is therefore true of a moment during the call and not necessarily of the moment of the rename, which matters only if
    /// something else creates or removes the file or one of the directories during the call. If everything is found after all, the rename is tried
    /// again, after a wait of at most a tenth of a millisecond from the third attempt on. On Apple platforms the listing of the file's directory is read
    /// if the file is found after the second attempt as well, because the system can go on finding a file under its old name after another party moved
    /// it, which the listing does not: that is <see cref="FileMoveStatus.SourceNotFound"/>, and the one case in which a result is not free of
    /// allocations.</para>
    /// <para>
    /// A result is always something that was found, never a guess. A rename that failed because something was missing, followed by look-ups that find
    /// everything, says that the file or a directory was created or removed during the call and not which, so none of the results is known to be true
    /// then. That takes another party that keeps creating and removing the file or a directory, and it can happen many times in a row. The call does
    /// not go on for as long as that lasts: after 64 attempts, which take a few milliseconds, it throws an <see cref="IOException"/> that says so. Against
    /// a thread that creates and removes the file or one of the directories without pause, the most attempts that a call was seen to need is 19.</para>
    /// </remarks>
    /// <exception cref="ArgumentException"><paramref name="destinationFile"/> is not a path in the format of the current platform.</exception>
    /// <exception cref="UnauthorizedIOAccessException">Access to the file or to <paramref name="destinationFile"/> is denied, which on Windows includes
    /// a <paramref name="destinationFile"/> that is open or read-only when <paramref name="overwrite"/> is <see langword="true"/>.</exception>
    /// <exception cref="IOException">The file's path points to a directory, <paramref name="destinationFile"/> points to a directory and <paramref
    /// name="overwrite"/> is <see langword="true"/>, other parties kept creating and removing the file or one of the directories for as long as the move
    /// was tried (Unix), or the move failed in another way.</exception>
    FileMoveResult TryMoveToExclusive(IAbsoluteFilePath destinationFile, bool overwrite = false);

    /// <summary>
    /// Replaces the contents of a file with the current file, deleting the original file and optionally creating a backup of the replaced file.
    /// </summary>
    /// <param name="destinationFile">The file to replace.</param>
    /// <param name="backupFile">The location to backup the file described by the <paramref name="destinationFile"/> parameter.</param>
    /// <param name="ignoreMetadataErrors"><see langword="true"/> to ignore merge errors (such as attributes and ACLs) from the replaced file to the replacement file;
    /// otherwise <see langword="false"/>.</param>
    void Replace(IAbsoluteFilePath destinationFile, IAbsoluteFilePath? backupFile, bool ignoreMetadataErrors = false);

    /// <summary>
    /// Deletes the file.
    /// </summary>
    /// <param name="ignoreNotFound"><see langword="true"/> to ignore file not found errors; otherwise, <see langword="false"/> to throw <see
    /// cref="FileNotFoundException"/> if the file was not found.</param>
    void Delete(bool ignoreNotFound = true);

    /// <summary>
    /// Deletes the file, and returns the outcome instead of throwing if the file was not deleted because it or its directory was not found, it is in use
    /// or its deletion is already pending.
    /// </summary>
    /// <returns>The outcome, whose <see cref="FileDeleteResult.Status"/> is <see cref="FileDeleteStatus.Deleted"/> if the file was deleted; otherwise the
    /// reason that it was not.</returns>
    /// <remarks>
    /// <para>
    /// The delete is the one that <see cref="Delete(bool)"/> makes. The difference is how a file that is not deleted is reported. <see
    /// cref="Delete(bool)"/> either ignores a file that is not found or throws, and throws a <see cref="DirectoryNotFoundException"/> or, for a file in
    /// use, an <see cref="IOException"/>, so telling these apart costs an exception. This method returns a <see cref="FileDeleteResult"/> for them and
    /// allocates nothing, and a delete that succeeds costs nothing more than the delete itself. Every other failure throws as it does there. A caller that
    /// gives up on a status gets the exception for it from <see cref="FileDeleteResult.ThrowIfFailed"/>.</para>
    /// <para>
    /// The result says what was not found. <see cref="FileDeleteStatus.NotFound"/> means that the file's parent directory exists and the file is not in
    /// it, which is what a caller gets once another party has deleted or moved the file. <see cref="FileDeleteStatus.DirectoryNotFound"/> means that the
    /// parent directory itself was not found, such as when its volume is not there, and says nothing about the file. These are the same distinctions as
    /// those that <see cref="TryMoveToExclusive"/> makes for the file it moves, made the same way.</para>
    /// <para>
    /// On Windows handles of other parties can keep the file there in two ways, which call for different handling. <see cref="FileDeleteStatus.InUse"/>
    /// means that a handle is open on the file without sharing deletion (<see cref="FileShare.Delete"/>): the file was not deleted and stays when that
    /// handle is closed, so the delete has to be tried again. <see cref="FileDeleteStatus.DeletePending"/> means that the file was already deleted and
    /// stays until the handles that are open on it are closed (which Windows itself reports as access denied): its deletion completes by itself then, so a
    /// caller that only wants the file gone is done, and a later attempt finds it gone (<see cref="FileDeleteStatus.NotFound"/>). Until then the name
    /// cannot be used for a new file.</para>
    /// <para>
    /// On Unix open handles never keep a file from being deleted: its name is removed at once and its data stays for as long as handles are open on it.
    /// Neither <see cref="FileDeleteStatus.InUse"/> nor <see cref="FileDeleteStatus.DeletePending"/> occurs there. A delete that fails does not say
    /// whether the file or its parent directory was not found, so that is looked up after it failed, by opening the parent directory and looking for the
    /// file's name in it. The result is therefore true of a moment during the call, which matters only if something else creates or removes the file or
    /// its directory during the call. If the file is found after all, the delete is tried again, as often and in the same way as <see
    /// cref="TryMoveToExclusive"/> tries its rename again: a result is always something that was found, and a call that another party keeps from finding
    /// anything, by creating the file again after each attempt, throws an <see cref="IOException"/> after 64 attempts. As there, the listing of the
    /// directory is read on Apple platforms if the file is found after the second attempt as well, which is the one case in which a result is not free of
    /// allocations.</para>
    /// <para>
    /// A symbolic link is deleted itself, not its target, whether or not the target exists. A symbolic link to a directory is a directory on Windows, which
    /// throws as a directory does; on Unix the link is deleted, as <see cref="Delete(bool)"/> deletes it there. A read-only file is not deleted on Windows:
    /// access is denied, as it is for <see cref="Delete(bool)"/>. On Unix the read-only attribute does not keep a file from being deleted.</para>
    /// </remarks>
    /// <exception cref="UnauthorizedIOAccessException">Access to the file is denied, which includes a read-only file on Windows.</exception>
    /// <exception cref="IOException">The path points to a directory, another party kept creating the file again for as long as the delete was tried
    /// (Unix), or the delete failed in another way.</exception>
    FileDeleteResult TryDelete();

    /// <summary>
    /// Flushes the file's data and metadata to disk, so that they survive a power loss or an operating system crash.
    /// </summary>
    /// <param name="ignoreNotFound"><see langword="true"/> to ignore file not found errors; otherwise, <see langword="false"/> to throw <see
    /// cref="FileNotFoundException"/> if the file was not found.</param>
    /// <remarks>
    /// <para>
    /// The file is opened for writing while it is flushed, because Windows only flushes a file through a handle with write access, so a file
    /// that cannot be opened for writing (such as a read-only file) cannot be flushed. Other handles to the file may be open as long as they share writing:
    /// the flush itself shares reading, writing and deletion. On Unix, where sharing is advisory, only a handle that shares nothing blocks the flush.</para>
    /// <para>
    /// Only data that the operating system has already been given is flushed. Data that is still in the buffer of an open <see cref="FileStream"/> is not,
    /// so flush or dispose the stream first, or call <see cref="FileStream.Flush(bool)"/> on it with <see langword="true"/> instead, which writes its buffer
    /// and then flushes the file to disk.</para>
    /// <para>
    /// The name of a file is an entry of its directory and is not part of the file. To make a file that was created, renamed or moved durable under its
    /// name, also call <see cref="IAbsoluteDirectoryPath.FlushToDisk(bool)"/> on its <see cref="ParentDirectory"/>.</para>
    /// <para>
    /// The file is flushed as <see cref="FilePath.FlushToDisk(SafeFileHandle)"/> flushes it, so every failure of the flush throws, including those that
    /// <see cref="RandomAccess.FlushToDisk(SafeFileHandle)"/> ignores on Unix.</para>
    /// <para>
    /// Unlike <see cref="Delete(bool)"/>, a file that is not found is not ignored by default: nothing was made durable, which is usually a mistake. If
    /// <paramref name="ignoreNotFound"/> is <see langword="true"/> then what <see cref="Delete(bool)"/> ignores is ignored: a file that does not exist in
    /// a parent directory that does. A parent directory that does not exist and a path that points to a directory still throw.</para>
    /// </remarks>
    /// <exception cref="FileNotFoundException">The file does not exist and <paramref name="ignoreNotFound"/> is <see langword="false"/>.</exception>
    /// <exception cref="DirectoryNotFoundException">The file's parent directory does not exist.</exception>
    /// <exception cref="UnauthorizedIOAccessException">The file cannot be opened for writing, for example because it is read-only.</exception>
    /// <exception cref="FileDeletePendingException">The file is being deleted (Windows).</exception>
    /// <exception cref="IOException">The path points to a directory, another handle to the file does not share writing, or the flush failed.</exception>
    void FlushToDisk(bool ignoreNotFound = false);

    /// <inheritdoc cref="IFilePath.WithExtension(string?, PathOptions)"/>
    new IAbsoluteFilePath WithExtension(string? extension, PathOptions options = PathOptions.NoUnfriendlyNames);

    /// <inheritdoc/>
    IFilePath IFilePath.WithExtension(string? extension, PathOptions options) => WithExtension(extension, options);

    /// <inheritdoc cref="IFilePath.AddExtension(string?, PathOptions)"/>
    new IAbsoluteFilePath AddExtension(string? extension, PathOptions options = PathOptions.NoUnfriendlyNames);

    /// <inheritdoc/>
    IFilePath IFilePath.AddExtension(string? extension, PathOptions options) => AddExtension(extension, options);

    /// <inheritdoc cref="IFilePath.AddMultiExtension(string?, PathOptions)"/>
    new IAbsoluteFilePath AddMultiExtension(string? extension, PathOptions options = PathOptions.NoUnfriendlyNames);

    /// <inheritdoc/>
    IFilePath IFilePath.AddMultiExtension(string? extension, PathOptions options) => AddMultiExtension(extension, options);

    /// <inheritdoc cref="IFilePath.RemoveExtension(string, PathOptions)"/>
    new IAbsoluteFilePath RemoveExtension(string extension, PathOptions options = PathOptions.NoUnfriendlyNames);

    /// <inheritdoc/>
    IFilePath IFilePath.RemoveExtension(string extension, PathOptions options) => RemoveExtension(extension, options);

    /// <inheritdoc cref="IFilePath.RemoveMultiExtension(string, PathOptions)"/>
    new IAbsoluteFilePath RemoveMultiExtension(string extension, PathOptions options = PathOptions.NoUnfriendlyNames);

    /// <inheritdoc/>
    IFilePath IFilePath.RemoveMultiExtension(string extension, PathOptions options) => RemoveMultiExtension(extension, options);
}
