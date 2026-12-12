using System.ComponentModel;
using System.Text.Json.Serialization;
using Singulink.IO.Converters;
using Singulink.IO.Json;

namespace Singulink.IO;

/// <summary>
/// Represents an absolute path to a directory.
/// </summary>
[TypeConverter(typeof(AbsoluteDirectoryPathConverter))]
[JsonConverter(typeof(AbsoluteDirectoryPathJsonConverter))]
public partial interface IAbsoluteDirectoryPath : IAbsolutePath, IDirectoryPath
{
    /// <summary>
    /// Combines an absolute directory with a relative directory.
    /// </summary>
    public static IAbsoluteDirectoryPath operator +(IAbsoluteDirectoryPath x, IRelativeDirectoryPath y) => x.Combine(y);

    /// <summary>
    /// Combines an absolute directory with a relative file.
    /// </summary>
    public static IAbsoluteFilePath operator +(IAbsoluteDirectoryPath x, IRelativeFilePath y) => x.Combine(y);

    /// <summary>
    /// Combines an absolute directory with a relative entry.
    /// </summary>
    public static IAbsolutePath operator +(IAbsoluteDirectoryPath x, IRelativePath y) => x.Combine(y);

    /// <summary>
    /// Gets a value indicating whether this is a root directory.
    /// </summary>
    bool IsRoot { get; }

    /// <summary>
    /// Gets a value indicating whether this directory is empty, i.e. it contains no files and no subdirectories.
    /// </summary>
    bool IsEmpty { get; }

    /// <summary>
    /// Gets the drive type that the directory points to, e.g. CD-ROM, removable, network or fixed.
    /// </summary>
    DriveType DriveType { get; }

    /// <summary>
    /// Gets the name of the file system, such as NTFS or FAT32.
    /// </summary>
    string FileSystem { get; }

    /// <summary>
    /// Gets the available free space in the directory, in bytes, taking user quotas into account.
    /// </summary>
    long AvailableFreeSpace { get; }

    /// <summary>
    /// Gets the total free space in the directory, in bytes, not taking any user quotas into account.
    /// </summary>
    long TotalFreeSpace { get; }

    /// <summary>
    /// Gets the total size of storage space in the directory, in bytes.
    /// </summary>
    long TotalSize { get; }

    #region File System Operations

    /// <summary>
    /// Gets cached info for an existing file or directory located by combining this directory with the specified relative path parsed using the specified
    /// options and this directory's path format. The returned instance is either a <see cref="CachedFileInfo"/> or <see cref="CachedDirectoryInfo"/>
    /// depending on the entry's type.
    /// </summary>
    /// <param name="path">A relative path to an existing file or directory under (or navigated from) this directory.</param>
    /// <param name="options">The options to use for parsing the appended relative path.</param>
    /// <exception cref="FileNotFoundException">No file or directory exists at the combined path.</exception>
    /// <exception cref="DirectoryNotFoundException">A parent directory in the combined path does not exist.</exception>
    sealed CachedEntryInfo GetInfo(ReadOnlySpan<char> path, PathOptions options = PathOptions.NoUnfriendlyNames)
    {
        return GetInfo(path, PathFormat, options);
    }

    /// <summary>
    /// Gets cached info for an existing file or directory located by combining this directory with the specified relative path parsed using the specified
    /// format and options. The returned instance is either a <see cref="CachedFileInfo"/> or <see cref="CachedDirectoryInfo"/> depending on the entry's
    /// type.
    /// </summary>
    /// <param name="path">A relative path to an existing file or directory under (or navigated from) this directory.</param>
    /// <param name="format">The path format to use for parsing the appended relative path. Must be either this directory's path format or the universal format.</param>
    /// <param name="options">The options to use for parsing the appended relative path.</param>
    /// <exception cref="FileNotFoundException">No file or directory exists at the combined path.</exception>
    /// <exception cref="DirectoryNotFoundException">A parent directory in the combined path does not exist.</exception>
    CachedEntryInfo GetInfo(ReadOnlySpan<char> path, PathFormat format, PathOptions options = PathOptions.NoUnfriendlyNames);

    /// <summary>
    /// Gets information about this directory.
    /// </summary>
    new CachedDirectoryInfo GetInfo();

    /// <inheritdoc/>
    CachedEntryInfo IAbsolutePath.GetInfo() => GetInfo();

    /// <summary>
    /// Creates all directories and subdirectories in the specified path unless they already exist.
    /// </summary>
    void Create();

    /// <summary>
    /// Deletes the specified directory and, if indicated, any subdirectories and files in the directory.
    /// </summary>
    /// <param name="recursive"><see langword="true"/> to remove directories, subdirectories and files in path; otherwise, <see langword="false"/>.</param>
    /// <param name="ignoreNotFound"><see langword="true"/> to ignore directory not found errors; otherwise, <see langword="false"/> to throw <see
    /// cref="DirectoryNotFoundException"/> if the file was not found.</param>
    void Delete(bool recursive = false, bool ignoreNotFound = true);

    /// <summary>
    /// Moves the directory to a new location. Destination must be on the same volume and cannot be an existing directory.
    /// </summary>
    void MoveTo(IAbsoluteDirectoryPath destinationDir);

    /// <summary>
    /// Moves the directory to a new location that nothing exists at, without copying it, in such a way that, of several attempts to move the same
    /// directory at the same time, at most one succeeds, and returns the expected reasons that it was not moved instead of throwing.
    /// </summary>
    /// <param name="destinationDir">The new location for the directory. It is the path that the directory itself gets, not the directory that it is moved
    /// into.</param>
    /// <returns>The outcome, whose <see cref="DirectoryMoveResult.Status"/> is <see cref="DirectoryMoveStatus.Moved"/> if the directory was moved;
    /// otherwise the reason that it was not.</returns>
    /// <remarks>
    /// <para>
    /// This is for directories what <see cref="IAbsoluteFilePath.TryMoveToExclusive"/> is for files, without the option to overwrite: a directory is
    /// never moved onto anything. Where <see cref="MoveTo"/> throws a <see cref="DirectoryNotFoundException"/> that does not say what was not found,
    /// or an <see cref="IOException"/> for an existing destination, for a move that could only be made by copying or for a directory in use, this
    /// method returns a <see cref="DirectoryMoveResult"/> and allocates nothing, and a move that succeeds allocates nothing either. Every other failure
    /// throws. A caller that gives up on a status gets the exception for it from <see cref="DirectoryMoveResult.ThrowIfFailed"/>.</para>
    /// <para>
    /// The result says what was not found. <see cref="DirectoryMoveStatus.SourceNotFound"/> means that the parent directory of the directory exists
    /// and the directory is not in it, which is what a party that loses gets once another party has moved it. <see
    /// cref="DirectoryMoveStatus.SourceParentNotFound"/> means that the parent directory itself was not found, such as when its volume is not there,
    /// and says nothing about the directory. <see cref="DirectoryMoveStatus.DestinationParentNotFound"/> means that the directory exists and the
    /// directory it was to be moved into does not, so the caller can create that one and try again. If more than one of them is the case, what is
    /// wrong with the directory is returned before what is wrong with the destination.</para>
    /// <para>
    /// The directory is renamed with everything in it and is never copied. If the move could only be made by copying it, the result is <see
    /// cref="DirectoryMoveStatus.RequiresCopy"/>, for the same reasons as for a file (see <see cref="IAbsoluteFilePath.TryMoveToExclusive"/>).
    /// The directory is then still where it was, and the parent directory of the destination exists. Whether something exists at the destination is not
    /// known, except on macOS, where an existing destination gives <see cref="DirectoryMoveStatus.DestinationExists"/> instead. Trying again gives the
    /// same result until the paths or the mounts change.</para>
    /// <para>
    /// On Linux there is one more reason: a directory that comes from a lower layer of an overlay file system, which for a container is its image, even
    /// when the directory is renamed within its own parent directory, unless <c>redirect_dir</c> is turned on for the overlay.</para>
    /// <para>
    /// The destination is never replaced and nothing is merged into it. <see cref="DirectoryMoveStatus.DestinationExists"/> is returned for a file, a
    /// symbolic link and a directory alike, including an empty directory, which a plain rename replaces on Unix. An existing destination is refused as
    /// part of the rename, so that of several parties that move different directories to the same destination at the same time one succeeds and the
    /// others get that result: on Windows, on Linux (<c>renameat2</c> with <c>RENAME_NOREPLACE</c>) and on Apple platforms (<c>renamex_np</c> with
    /// <c>RENAME_EXCL</c>). The guarantee is weaker on other Unix platforms and on file systems that do not support that (NFS on Linux and exFAT on
    /// macOS, for example): there the destination is checked before the rename instead, so an empty directory that another party creates there
    /// between the two is replaced. A file and a directory that is not empty still fail such a rename, so nothing but that empty directory is
    /// lost.</para>
    /// <para>
    /// On Windows the directory is opened with delete access and without sharing deletion, and is renamed through that handle, as a file is by <see
    /// cref="IAbsoluteFilePath.TryMoveToExclusive"/>. A party whose attempt overlaps that of another gets <see
    /// cref="DirectoryMoveStatus.SourceInUse"/>, and so does a caller while any other handle is open on the directory without sharing deletion, which
    /// includes the handle that a process holds on its current directory. Handles that share deletion, such as those that list the directory, do not
    /// block the move.</para>
    /// <para>
    /// Windows also does not move a directory while a file or a directory in it is open, at any depth and whatever that handle shares, which includes
    /// a process whose current directory is in it. That is <see cref="DirectoryMoveStatus.SourceInUse"/> as well, and it is the one result that is
    /// concluded and not observed. Windows reports it as access denied, and nothing says that a handle is open in a directory. What tells it from a
    /// permission that is denied is that both rights that the move needs are found to be granted: the directory was opened with the right to delete
    /// it, and the parent directory of the destination is then opened with the right to add a directory to it. If that fails, the access denied error
    /// is thrown as an <see cref="UnauthorizedIOAccessException"/>. Anything else that denies a rename although both rights are granted, such as a
    /// file system filter, is therefore reported as <see cref="DirectoryMoveStatus.SourceInUse"/> too. A caller that tries again once the handles are
    /// closed moves the directory.</para>
    /// <para>
    /// A directory that was deleted stays on Windows, and cannot be opened, until the handles that are open on it are closed (which Windows itself
    /// reports as access denied). That is <see cref="DirectoryMoveStatus.SourceDeletePending"/>: the directory cannot be moved any more, its
    /// deletion completes by itself, and a caller that tries again after that gets <see cref="DirectoryMoveStatus.SourceNotFound"/>. A destination
    /// that was deleted and stays still has its name, so it is <see cref="DirectoryMoveStatus.DestinationExists"/>. Neither <see
    /// cref="DirectoryMoveStatus.SourceInUse"/> nor <see cref="DirectoryMoveStatus.SourceDeletePending"/> occurs on Unix, where open handles never
    /// keep a directory from being moved and a deleted directory loses its name at once.</para>
    /// <para>
    /// On Unix a rename that fails does not say whether the directory, its parent directory or the parent directory of the destination was not found,
    /// so that is looked up after it failed, in the way and with the limits that the remarks of <see
    /// cref="IAbsoluteFilePath.TryMoveToExclusive"/> describe: a result is always something that was found, the rename is tried again if everything
    /// is found after all, and a call that other parties keep from finding anything, by creating and removing the directory or one of the parent
    /// directories for as long as it tries, throws an <see cref="IOException"/> after 64 attempts. On Apple platforms the listing of the parent
    /// directory is read if the directory is found after the second attempt as well, which is the one case in which a result is not free of
    /// allocations.</para>
    /// <para>
    /// A symbolic link to a directory is moved itself, not the directory that it points to. A directory cannot be moved into itself or into a
    /// directory in it, and a root directory cannot be moved: both throw an <see cref="IOException"/>. The entry of the directory moves from one
    /// parent directory to another, so a caller that needs the move to be durable flushes both of them afterwards (see <see
    /// cref="FlushToDisk"/>).</para>
    /// </remarks>
    /// <exception cref="ArgumentException"><paramref name="destinationDir"/> is not a path in the format of the current platform.</exception>
    /// <exception cref="UnauthorizedIOAccessException">Access to the directory or to the parent directory of <paramref name="destinationDir"/> is
    /// denied.</exception>
    /// <exception cref="IOException"><paramref name="destinationDir"/> is in the directory itself, the directory is a root
    /// directory, the path of the directory points to a file, other parties kept creating and removing the directory or one of the parent directories
    /// for as long as the move was tried (Unix), or the move failed in another way.</exception>
    DirectoryMoveResult TryMoveToExclusive(IAbsoluteDirectoryPath destinationDir);

    /// <summary>
    /// Flushes the directory's entries to disk, so that files and directories created in, renamed into or removed from it survive a power loss or an
    /// operating system crash.
    /// </summary>
    /// <param name="ignoreNotFound"><see langword="true"/> to ignore directory not found errors; otherwise, <see langword="false"/> to throw <see
    /// cref="DirectoryNotFoundException"/> if the directory was not found.</param>
    /// <remarks>
    /// <para>
    /// Only the directory's own entries are flushed: not the contents of the files in it (see <see cref="IAbsoluteFilePath.FlushToDisk(bool)"/>), and not
    /// the entries of its subdirectories or of its parent directory. A directory's own name is an entry of its parent directory.</para>
    /// <para>
    /// On Unix the directory is opened and flushed with <c>fsync</c>. On Apple platforms <c>F_FULLFSYNC</c> is tried first, as it also flushes the drive's
    /// write cache, and <c>fsync</c> is used if it fails. A file system that refuses to flush a directory, by failing <c>fsync</c> with <c>EINVAL</c>,
    /// <c>EBADF</c> or <c>ENOTSUP</c> (as some network and virtual file systems do), is tolerated: the call returns normally without anything having been
    /// flushed, and the entries are then only as durable as that file system makes them by itself. Any other failure is thrown.</para>
    /// <para>
    /// On Windows nothing is flushed, and the call only checks that the directory exists. NTFS records changes to directories in its log, and flushing any
    /// file on the volume forces that log to disk. A change to a directory is therefore durable on Windows once a file on the same volume has been flushed
    /// after the change was made, such as by calling <see cref="IAbsoluteFilePath.FlushToDisk(bool)"/> on a file after creating it in or moving it into the
    /// directory. Windows file systems that keep no such log, such as FAT32 and exFAT, give no equivalent guarantee.</para>
    /// <para>
    /// Unlike <see cref="Delete(bool, bool)"/>, a directory that is not found is not ignored by default: nothing was made durable, which is usually a
    /// mistake. If <paramref name="ignoreNotFound"/> is <see langword="true"/> then on Unix what <see cref="Delete(bool, bool)"/> ignores is ignored: a
    /// directory that does not exist in a parent directory that does. A parent directory that does not exist and a path that points to a file still throw
    /// there. On Windows, where the existence of the directory is all there is to check, nothing is checked and no system call is made, so a parent
    /// directory that does not exist and a path that points to a file pass as well.</para>
    /// </remarks>
    /// <exception cref="DirectoryNotFoundException">The directory does not exist and <paramref name="ignoreNotFound"/> is <see langword="false"/>, or on Unix
    /// its parent directory does not exist.</exception>
    /// <exception cref="UnauthorizedIOAccessException">Access to the directory is denied.</exception>
    /// <exception cref="IOException">The path points to a file, or the directory could not be opened or flushed.</exception>
    void FlushToDisk(bool ignoreNotFound = false);

    #endregion

    #region Combining

    // Directory

    /// <inheritdoc cref="IDirectoryPath.Combine(IRelativeDirectoryPath)"/>
    new IAbsoluteDirectoryPath Combine(IRelativeDirectoryPath path);

    /// <inheritdoc cref="IDirectoryPath.CombineDirectory(ReadOnlySpan{char}, PathOptions)"/>
    sealed new IAbsoluteDirectoryPath CombineDirectory(ReadOnlySpan<char> path, PathOptions options = PathOptions.NoUnfriendlyNames)
    {
        return CombineDirectory(path, PathFormat, options);
    }

    /// <inheritdoc cref="IDirectoryPath.CombineDirectory(ReadOnlySpan{char}, PathFormat, PathOptions)"/>
    new IAbsoluteDirectoryPath CombineDirectory(ReadOnlySpan<char> path, PathFormat format, PathOptions options = PathOptions.NoUnfriendlyNames);

    // File

    /// <inheritdoc cref="IDirectoryPath.Combine(IRelativeFilePath)"/>
    new IAbsoluteFilePath Combine(IRelativeFilePath path);

    /// <inheritdoc cref="IDirectoryPath.CombineFile(ReadOnlySpan{char}, PathOptions)"/>
    sealed new IAbsoluteFilePath CombineFile(ReadOnlySpan<char> path, PathOptions options = PathOptions.NoUnfriendlyNames)
    {
        return CombineFile(path, PathFormat, options);
    }

    /// <inheritdoc cref="IDirectoryPath.CombineFile(ReadOnlySpan{char}, PathFormat, PathOptions)"/>
    new IAbsoluteFilePath CombineFile(ReadOnlySpan<char> path, PathFormat format, PathOptions options = PathOptions.NoUnfriendlyNames);

    // Entry

    /// <inheritdoc cref="IDirectoryPath.Combine(IRelativePath)"/>
    new IAbsolutePath Combine(IRelativePath path);

    // Explicit base implementations

    /// <inheritdoc/>
    IDirectoryPath IDirectoryPath.Combine(IRelativeDirectoryPath path) => Combine(path);

    /// <inheritdoc/>
    IDirectoryPath IDirectoryPath.CombineDirectory(ReadOnlySpan<char> path, PathFormat format, PathOptions options)
    {
        return CombineDirectory(path, format, options);
    }

    /// <inheritdoc/>
    IFilePath IDirectoryPath.Combine(IRelativeFilePath path) => Combine(path);

    /// <inheritdoc/>
    IFilePath IDirectoryPath.CombineFile(ReadOnlySpan<char> path, PathFormat format, PathOptions options)
    {
        return CombineFile(path, format, options);
    }

    /// <inheritdoc/>
    IPath IDirectoryPath.Combine(IRelativePath path) => Combine(path);

    #endregion

    #region Info Enumeration

    // Directories

    /// <summary>
    /// Gets info for the child directories that reside in this directory and match the specified search options.
    /// </summary>
    /// <remarks>
    /// An entry that is deleted during the enumeration may or may not be included.
    /// </remarks>
    sealed IEnumerable<CachedDirectoryInfo> GetChildDirectoriesInfo(SearchOptions? options = null) => GetChildDirectoriesInfo("*", options);

    /// <summary>
    /// Gets info for the child directories that reside in this directory and match the specified search pattern and search options.
    /// </summary>
    /// <remarks>
    /// An entry that is deleted during the enumeration may or may not be included.
    /// </remarks>
    IEnumerable<CachedDirectoryInfo> GetChildDirectoriesInfo(string searchPattern, SearchOptions? options = null);

    // Files

    /// <summary>
    /// Gets info for the child files that reside in this directory and match the specified search options.
    /// </summary>
    /// <remarks>
    /// An entry that is deleted during the enumeration may or may not be included.
    /// </remarks>
    sealed IEnumerable<CachedFileInfo> GetChildFilesInfo(SearchOptions? options = null) => GetChildFilesInfo("*", options);

    /// <summary>
    /// Gets info for the child files that reside in this directory and match the specified search pattern and search options.
    /// </summary>
    /// <remarks>
    /// An entry that is deleted during the enumeration may or may not be included.
    /// </remarks>
    IEnumerable<CachedFileInfo> GetChildFilesInfo(string searchPattern, SearchOptions? options = null);

    // Entries

    /// <summary>
    /// Gets info for the child files/directories that reside in this directory and match the specified search options.
    /// </summary>
    /// <remarks>
    /// An entry that is deleted during the enumeration may or may not be included.
    /// </remarks>
    sealed IEnumerable<CachedEntryInfo> GetChildEntriesInfo(SearchOptions? options = null) => GetChildEntriesInfo("*", options);

    /// <summary>
    /// Gets info for the child files/directories that reside in this directory and match the specified search pattern and search options.
    /// </summary>
    /// <remarks>
    /// An entry that is deleted during the enumeration may or may not be included.
    /// </remarks>
    IEnumerable<CachedEntryInfo> GetChildEntriesInfo(string searchPattern, SearchOptions? options = null);

    #endregion

    #region Absolute Enumeration

    // Directories

    /// <summary>
    /// Gets the child directories that reside in this directory and match the specified search options.
    /// </summary>
    sealed IEnumerable<IAbsoluteDirectoryPath> GetChildDirectories(SearchOptions? options = null) => GetChildDirectories("*", options);

    /// <summary>
    /// Gets the child directories that reside in this directory and match the specified search pattern and search options.
    /// </summary>
    IEnumerable<IAbsoluteDirectoryPath> GetChildDirectories(string searchPattern, SearchOptions? options = null);

    // Files

    /// <summary>
    /// Gets the child files that reside in this directory and match the specified search options.
    /// </summary>
    sealed IEnumerable<IAbsoluteFilePath> GetChildFiles(SearchOptions? options = null) => GetChildFiles("*", options);

    /// <summary>
    /// Gets the child files that reside in this directory and match the specified search pattern and search options.
    /// </summary>
    IEnumerable<IAbsoluteFilePath> GetChildFiles(string searchPattern, SearchOptions? options = null);

    // Entries

    /// <summary>
    /// Gets the child files/directories that reside in this directory and match the specified search options.
    /// </summary>
    sealed IEnumerable<IAbsolutePath> GetChildEntries(SearchOptions? options = null) => GetChildEntries("*", options);

    /// <summary>
    /// Gets the child files/directories that reside in this directory and match the specified search pattern and search options.
    /// </summary>
    IEnumerable<IAbsolutePath> GetChildEntries(string searchPattern, SearchOptions? options = null);

    #endregion

    #region Relative Child Enumeration

    // Directories

    /// <summary>
    /// Gets the child directories that reside in this directory, relative to this directory, which match the specified search options.
    /// </summary>
    /// <param name="options">The options to use when searching the directory.</param>
    sealed IEnumerable<IRelativeDirectoryPath> GetRelativeChildDirectories(SearchOptions? options = null) => GetRelativeChildDirectories("*", options);

    /// <summary>
    /// Gets the child directories that reside in this directory, relative to this directory, which match the specified search pattern and search options.
    /// </summary>
    /// <param name="searchPattern">The pattern that describes the names to search, which can contain wildcards <c>*</c> and <c>?</c>.</param>
    /// <param name="options">The options to use when searching the directory.</param>
    IEnumerable<IRelativeDirectoryPath> GetRelativeChildDirectories(string searchPattern, SearchOptions? options = null);

    // Files

    /// <summary>
    /// Gets the child files that reside in this directory, relative to this directory, which match the specified search options.
    /// </summary>
    /// <param name="options">The options to use when searching the directory.</param>
    sealed IEnumerable<IRelativeFilePath> GetRelativeChildFiles(SearchOptions? options = null) => GetRelativeChildFiles("*", options);

    /// <summary>
    /// Gets the child files that reside in this directory, relative to this directory, which match the specified search pattern and search options.
    /// </summary>
    /// <param name="searchPattern">The pattern that describes the names to search, which can contain wildcards <c>*</c> and <c>?</c>.</param>
    /// <param name="options">The options to use when searching the directory.</param>
    IEnumerable<IRelativeFilePath> GetRelativeChildFiles(string searchPattern, SearchOptions? options = null);

    // Entries

    /// <summary>
    /// Gets the child files/directories that reside in this directory, relative to this directory, which match the specified search options.
    /// </summary>
    /// <param name="options">The options to use when searching the directory.</param>
    sealed IEnumerable<IRelativePath> GetRelativeChildEntries(SearchOptions? options = null) => GetRelativeChildEntries("*", options);

    /// <summary>
    /// Gets the child files/directories that reside in this directory, relative to this directory, which match the specified search pattern and search
    /// options.
    /// </summary>
    /// <param name="searchPattern">The pattern that describes the names to search, which can contain wildcards <c>*</c> and <c>?</c>.</param>
    /// <param name="options">The options to use when searching the directory.</param>
    IEnumerable<IRelativePath> GetRelativeChildEntries(string searchPattern, SearchOptions? options = null);

    #endregion

    #region Relative Enumeration

    /// <summary>
    /// Gets the files that reside in the combination of this directory and the search location, relative to this directory, which match
    /// the specified search options.
    /// </summary>
    /// <param name="searchLocation">The relative location from this directory to search.</param>
    /// <param name="options">The options to use when searching the directory.</param>
    sealed IEnumerable<IRelativeFilePath> GetRelativeFiles(IRelativeDirectoryPath searchLocation, SearchOptions? options = null)
    {
        return GetRelativeFiles(searchLocation, "*", options);
    }

    /// <summary>
    /// Gets the child files that reside in the combination of this directory and the search location, relative to this directory, which match
    /// the specified search pattern and search options.
    /// </summary>
    /// <param name="searchLocation">The relative location from this directory to search.</param>
    /// <param name="searchPattern">The pattern that describes the names to search, which can contain wildcards <c>*</c> and <c>?</c>.</param>
    /// <param name="options">The options to use when searching the directory.</param>
    IEnumerable<IRelativeFilePath> GetRelativeFiles(IRelativeDirectoryPath searchLocation, string searchPattern, SearchOptions? options = null);

    /// <summary>
    /// Gets the directories that reside in the combination of this directory and the search location, relative to this directory, which match
    /// the specified search options.
    /// </summary>
    /// <param name="searchLocation">The relative location from this directory to search.</param>
    /// <param name="options">The options to use when searching the directory.</param>
    sealed IEnumerable<IRelativeDirectoryPath> GetRelativeDirectories(IRelativeDirectoryPath searchLocation, SearchOptions? options = null)
    {
        return GetRelativeDirectories(searchLocation, "*", options);
    }

    /// <summary>
    /// Gets the child directories that reside in the combination of this directory and the search location, relative to this directory, which match
    /// the specified search pattern and search options.
    /// </summary>
    /// <param name="searchLocation">The relative location from this directory to search.</param>
    /// <param name="searchPattern">The pattern that describes the names to search, which can contain wildcards <c>*</c> and <c>?</c>.</param>
    /// <param name="options">The options to use when searching the directory.</param>
    IEnumerable<IRelativeDirectoryPath> GetRelativeDirectories(IRelativeDirectoryPath searchLocation, string searchPattern, SearchOptions? options = null);

    /// <summary>
    /// Gets the files/directories that reside in the combination of this directory and the search location, relative to this directory, which match
    /// the specified search options.
    /// </summary>
    /// <param name="searchLocation">The relative location from this directory to search.</param>
    /// <param name="options">The options to use when searching the directory.</param>
    sealed IEnumerable<IRelativePath> GetRelativeEntries(IRelativeDirectoryPath searchLocation, SearchOptions? options = null)
    {
        return GetRelativeEntries(searchLocation, "*", options);
    }

    /// <summary>
    /// Gets the files/directories that reside in the combination of this directory and the search location, relative to this directory, which match
    /// the specified search pattern and search options.
    /// </summary>
    /// <param name="searchLocation">The relative location from this directory to search.</param>
    /// <param name="searchPattern">The pattern that describes the names to search, which can contain wildcards <c>*</c> and <c>?</c>.</param>
    /// <param name="options">The options to use when searching the directory.</param>
    IEnumerable<IRelativePath> GetRelativeEntries(IRelativeDirectoryPath searchLocation, string searchPattern, SearchOptions? options = null);

    #endregion
}
