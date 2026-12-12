using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Serialization;
using Microsoft.Win32.SafeHandles;
using Singulink.IO.Json;

namespace Singulink.IO;

/// <content>
/// Contains the implementation of IAbsoluteFilePath.
/// </content>
public partial interface IAbsoluteFilePath
{
    [JsonConverter(typeof(AbsoluteFilePathJsonConverter))]
    internal new sealed class Impl(string path, int rootLength, PathFormat pathFormat, int validity)
        : IAbsolutePath.Impl(path, rootLength, pathFormat, validity), IAbsoluteFilePath
    {
        public override bool HasParentDirectory => true;

        public override IAbsoluteDirectoryPath ParentDirectory => KnownParentDirectory ??= CreateParentDirectory();

        private IAbsoluteDirectoryPath.Impl CreateParentDirectory()
        {
            var parentPath = PathFormat.GetParentDirectoryPath(PathDisplay, RootLength);
            return new IAbsoluteDirectoryPath.Impl(parentPath.ToString(), RootLength, PathFormat, InheritedValidity);
        }

        /// <summary>
        /// Creates a file path in the same directory as this one, which therefore has the same parent directory.
        /// </summary>
        private Impl CreateSibling(string newPath, PathOptions options)
        {
            return new Impl(newPath, RootLength, PathFormat, InheritedValidity & PathValidity.FromNewFileName(PathFormat, options)) {
                KnownParentDirectory = KnownParentDirectory,
            };
        }

        public bool IsReadOnly
        {
            get => Attributes.HasAllFlags(FileAttributes.ReadOnly);
            set {
                var attributes = Attributes;
                bool isReadOnly = attributes.HasAllFlags(FileAttributes.ReadOnly);

                if (value == isReadOnly)
                    return;

                if (value)
                    attributes = attributes.SetFlags(FileAttributes.ReadOnly);
                else
                    attributes = attributes.ClearFlags(FileAttributes.ReadOnly);

                SetAttributes(attributes);
            }
        }

        public long Length
        {
            get {
                PathFormat.EnsureCurrent();
                return new FileInfo(PathExport).Length;
            }
        }

        public override bool Exists
        {
            get {
                PathFormat.EnsureCurrent();
                return File.Exists(PathExport); // Only returns true for actual files, not dirs
            }
        }

        public override EntryState State
        {
            get {
                PathFormat.EnsureCurrent();

                try
                {
                    return File.GetAttributes(PathExport).HasAllFlags(FileAttributes.Directory) ? EntryState.WrongType : EntryState.Exists;
                }
                catch (FileNotFoundException)
                {
                    return EntryState.ParentExists;
                }
                catch (DirectoryNotFoundException)
                {
                    return EntryState.ParentDoesNotExist;
                }
                catch (UnauthorizedAccessException) when (PathFormat == PathFormat.Windows && Interop.Windows.IsDeniedInDirectoryWithPendingDelete(this))
                {
                    return EntryState.ParentDoesNotExist;
                }
                catch (UnauthorizedAccessException ex)
                {
                    throw Ex.Convert(ex);
                }
            }
        }

        public override FileAttributes Attributes
        {
            get {
                PathFormat.EnsureCurrent();
                FileAttributes attributes;

                try
                {
                    attributes = File.GetAttributes(PathExport); // Works for both files and dirs
                }
                catch (UnauthorizedAccessException) when (PathFormat == PathFormat.Windows && Interop.Windows.IsDeniedInDirectoryWithPendingDelete(this))
                {
                    throw Ex.NotFound(ParentDirectory);
                }
                catch (UnauthorizedAccessException ex)
                {
                    throw Ex.Convert(ex);
                }

                if (attributes.HasAllFlags(FileAttributes.Directory))
                    throw Ex.NotFound(this);

                return attributes;
            }
            set {
                var current = Attributes; // Ensures that this is a file

                if (current != value)
                    SetAttributes(value);
            }
        }

        #region Path Manipulation

        public IAbsoluteFilePath WithExtension(string? extension, PathOptions options)
        {
            string newPath = PathFormat.ChangeFileNameExtension(PathDisplay, extension, RootLength, options);

            if (newPath is null)
                return this;

            return CreateSibling(newPath, options);
        }

        public IAbsoluteFilePath AddExtension(string? extension, PathOptions options) => AddExtensionCore(extension, options, allowMulti: false);

        public IAbsoluteFilePath AddMultiExtension(string? extension, PathOptions options) => AddExtensionCore(extension, options, allowMulti: true);

        public IAbsoluteFilePath RemoveExtension(string extension, PathOptions options) => RemoveExtensionCore(extension, options, allowMulti: false);

        public IAbsoluteFilePath RemoveMultiExtension(string extension, PathOptions options) => RemoveExtensionCore(extension, options, allowMulti: true);

        private Impl AddExtensionCore(string? extension, PathOptions options, bool allowMulti)
        {
            string newPath = PathFormat.AddFileNameExtension(PathDisplay, extension, RootLength, options, allowMulti);

            if (newPath is null)
                return this;

            return CreateSibling(newPath, options);
        }

        private Impl RemoveExtensionCore(string extension, PathOptions options, bool allowMulti)
        {
            string newPath = PathFormat.RemoveFileNameExtension(PathDisplay, extension, RootLength, options, allowMulti);

            if (newPath is null)
                return this;

            return CreateSibling(newPath, options);
        }

        private protected override bool TryParseAgain(PathOptions options, [NotNullWhen(false)] out string? error)
        {
            return FilePath.TryParseAbsolute(PathDisplay, PathFormat, options, out _, out error);
        }

        #endregion

        #region File System Operations

        public override CachedFileInfo GetInfo()
        {
            PathFormat.EnsureCurrent();
            return new CachedFileInfo(new FileInfo(PathExport), this);
        }

        public FileStream OpenStream(FileMode mode = FileMode.Open, FileAccess access = FileAccess.ReadWrite, FileShare share = FileShare.None, int bufferSize = 4096, FileOptions options = FileOptions.None)
        {
            PathFormat.EnsureCurrent();

            for (int attempt = 1; ; attempt++)
            {
                try
                {
                    // Throws UnauthorizedAccessException with a nonsense message if file is a dir, convert to IOEx.
                    return new FileStream(PathExport, mode, access, share, bufferSize, options);
                }
                catch (UnauthorizedAccessException ex)
                {
                    ThrowIfFileIsDir(this);

                    if (!CanRetryAfterAccessDenied(this, attempt))
                        throw Ex.Convert(ex);
                }
            }
        }

        public SafeFileHandle OpenHandle(FileMode mode = FileMode.Open, FileAccess access = FileAccess.ReadWrite, FileShare share = FileShare.None, FileOptions options = FileOptions.None, long preallocationSize = 0)
        {
            PathFormat.EnsureCurrent();

            for (int attempt = 1; ; attempt++)
            {
                try
                {
                    // Throws UnauthorizedAccessException with a nonsense message if file is a dir, convert to IOEx.
                    return File.OpenHandle(PathExport, mode, access, share, options, preallocationSize);
                }
                catch (UnauthorizedAccessException ex)
                {
                    ThrowIfFileIsDir(this);

                    if (!CanRetryAfterAccessDenied(this, attempt))
                        throw Ex.Convert(ex);
                }
            }
        }

        public FileCreateResult TryCreateNew()
        {
            PathFormat.EnsureCurrent();

            var status = PathFormat == PathFormat.Windows ? Interop.Windows.TryCreateNewFile(this) : Interop.Unix.TryCreateNewFile(this);
            return new FileCreateResult(status, this);
        }

        public void CopyTo(IAbsoluteFilePath destinationFile, bool overwrite = false)
        {
            PathFormat.EnsureCurrent();
            destinationFile.PathFormat.EnsureCurrent(nameof(destinationFile));

            for (int attempt = 1; ; attempt++)
            {
                try
                {
                    // If this path is dir then UnauthorizedAccessEx is thrown with nonsense message. Convert to IOEx.
                    // If destination is dir then IOEx is thrown with message "The target file is a directory, not a file".
                    // Windows denies access if this file or the destination is being deleted, whether or not the destination may be overwritten.
                    File.Copy(PathExport, destinationFile.PathExport, overwrite);
                    return;
                }
                catch (UnauthorizedAccessException ex)
                {
                    ThrowIfFileIsDir(this);

                    if (!CanRetryAfterAccessDenied(this, attempt) && !CanRetryAfterAccessDenied(destinationFile, attempt))
                        throw Ex.Convert(ex);
                }
            }
        }

        public void MoveTo(IAbsoluteFilePath destinationFile, bool overwrite = false)
        {
            PathFormat.EnsureCurrent();
            destinationFile.PathFormat.EnsureCurrent(nameof(destinationFile));

            for (int attempt = 1; ; attempt++)
            {
                try
                {
                    // If this path is dir FileNotFoundEx is thrown. Convert to IOEx.
                    // If destination is dir then IOEx is thrown with "file already exists" message, except on Windows when overwrite is true, in which
                    // case UnauthorizedAccessEx is thrown. Change that to IOEx for consistency.
                    // Windows denies access if this file is being deleted, and if the destination is and may be overwritten.

                    File.Move(PathExport, destinationFile.PathExport, overwrite);
                    return;
                }
                catch (FileNotFoundException)
                {
                    ThrowIfFileIsDir(this);
                    throw;
                }
                catch (UnauthorizedAccessException ex)
                {
                    if (PathFormat == PathFormat.Windows && overwrite)
                        ThrowIfFileIsDir(destinationFile);

                    if (!CanRetryAfterAccessDenied(this, attempt) && !(overwrite && CanRetryAfterAccessDenied(destinationFile, attempt)))
                    {
                        // A destination in a directory whose deletion is pending is denied too, with or without overwrite, and that directory is not found.
                        if (!overwrite && PathFormat == PathFormat.Windows && Interop.Windows.IsDeniedInDirectoryWithPendingDelete(destinationFile))
                            throw Ex.NotFound(destinationFile.ParentDirectory);

                        throw Ex.Convert(ex);
                    }
                }
            }
        }

        public void MoveToExclusive(IAbsoluteFilePath destinationFile, bool overwrite = false)
        {
            // There is one implementation of the move. What it returns instead of throwing is thrown here, so the two forms cannot differ.
            TryMoveToExclusive(destinationFile, overwrite).ThrowIfFailed();
        }

        public FileMoveResult TryMoveToExclusive(IAbsoluteFilePath destinationFile, bool overwrite = false)
        {
            return new FileMoveResult(TryMoveToExclusiveCore(destinationFile, overwrite), this, destinationFile);
        }

        private FileMoveStatus TryMoveToExclusiveCore(IAbsoluteFilePath destinationFile, bool overwrite)
        {
            PathFormat.EnsureCurrent();
            destinationFile.PathFormat.EnsureCurrent(nameof(destinationFile));

            if (PathFormat != PathFormat.Windows)
                return Interop.Unix.TryMoveFileExclusive(this, destinationFile, overwrite);

            for (int attempt = 1; ; attempt++)
            {
                try
                {
                    return Interop.Windows.TryMoveFileExclusive(this, destinationFile, overwrite);
                }
                catch (UnauthorizedIOAccessException)
                {
                    // Windows denies access if this path is a dir, and if the destination is one or is being deleted and may be overwritten. Always throw
                    // IOEx for a dir. The move itself tells apart this file being deleted, and a destination that is: that one only gets here if its
                    // deletion became pending after the move looked, and is a result all the same.
                    ThrowIfFileIsDir(this);

                    if (overwrite)
                    {
                        ThrowIfFileIsDir(destinationFile);

                        if (Interop.Windows.IsDeletePending(destinationFile, out bool isGone))
                            return FileMoveStatus.DestinationDeletePending;

                        // A destination that has gone since is worth trying again, as it is for the other operations (see CanRetryAfterAccessDenied).
                        if (isGone && attempt < MaxAccessDeniedAttempts)
                            continue;
                    }

                    throw;
                }
            }
        }

        public void Replace(IAbsoluteFilePath destinationFile, IAbsoluteFilePath? backupFile, bool ignoreMetadataErrors = false)
        {
            PathFormat.EnsureCurrent();
            destinationFile.PathFormat.EnsureCurrent(nameof(destinationFile));
            backupFile?.PathFormat.EnsureCurrent(nameof(backupFile));

            for (int attempt = 1; ; attempt++)
            {
                try
                {
                    // If this path is a dir then UnauthorizedAccessEx is thrown. Convert to IOEx.
                    // If destinationFile path is a dir UnauthorizedAccessEx is thrown. Convert to IOEx.
                    // If backupFile is a dir Unix throws IOEx, Windows throws UnauthorizedAccessEx. Convert windows to IOEx for consistency.
                    // Windows denies access if destinationFile is being deleted.
                    File.Replace(PathExport, destinationFile.PathExport, backupFile?.PathExport, ignoreMetadataErrors);
                    return;
                }
                catch (UnauthorizedAccessException ex)
                {
                    ThrowIfFileIsDir(this);
                    ThrowIfFileIsDir(destinationFile);

                    if (PathFormat == PathFormat.Windows && backupFile is not null)
                        ThrowIfFileIsDir(backupFile);

                    if (!CanRetryAfterAccessDenied(destinationFile, attempt))
                        throw Ex.Convert(ex);
                }
            }
        }

        public void Delete(bool ignoreNotFound = true)
        {
            PathFormat.EnsureCurrent();

            for (int attempt = 1; ; attempt++)
            {
                // File.Delete() does not throw if the file does not exist, which is why the extra IO call below is needed.
                // TODO: avoid the extra call if/when this available: https://github.com/dotnet/runtime/issues/117853

                if (!ignoreNotFound)
                {
                    var state = State;

                    if (state is EntryState.WrongType)
                        throw Ex.FileIsDir(this);
                    else if (state is EntryState.ParentExists)
                        throw Ex.NotFound(this);
                    else if (state is EntryState.ParentDoesNotExist)
                        throw Ex.NotFound(ParentDirectory);
                }

                try
                {
                    // If file is a dir then UnauthorizedAccessEx is thrown with a nonsense message. Convert to IOEx.
                    File.Delete(PathExport);
                    return;
                }
                catch (UnauthorizedAccessException ex)
                {
                    ThrowIfFileIsDir(this);

                    if (!CanRetryAfterAccessDenied(this, attempt))
                        throw Ex.Convert(ex);
                }
            }
        }

        public FileDeleteResult TryDelete()
        {
            PathFormat.EnsureCurrent();

            try
            {
                var status = PathFormat == PathFormat.Windows ? Interop.Windows.TryDeleteFile(this) : Interop.Unix.TryDeleteFile(this);
                return new FileDeleteResult(status, this);
            }
            catch (UnauthorizedIOAccessException)
            {
                // Windows denies access if this path is a dir, and so does macOS (Linux reports it as such). Always throw IOEx for a dir.
                ThrowIfFileIsDir(this);
                throw;
            }
        }

        public void FlushToDisk(bool ignoreNotFound = false)
        {
            PathFormat.EnsureCurrent();

            for (int attempt = 1; ; attempt++)
            {
                try
                {
                    // Write access is required because FlushFileBuffers needs it on Windows. Read access is not requested, so handles that do not share
                    // reading do not block the flush, and everything is shared so that the flush gets in the way of other handles as little as possible.
                    // If file is a dir then UnauthorizedAccessEx is thrown with a nonsense message. Convert to IOEx.
                    using var handle = File.OpenHandle(PathExport, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
                    FilePath.FlushToDisk(handle, this);
                    return;
                }
                catch (FileNotFoundException) when (ignoreNotFound)
                {
                    // Thrown only if the parent dir exists and the file does not, which is what Delete() ignores as well. A missing parent dir throws
                    // DirectoryNotFoundEx, from both.
                    return;
                }
                catch (UnauthorizedAccessException ex)
                {
                    ThrowIfFileIsDir(this);

                    if (!CanRetryAfterAccessDenied(this, attempt))
                        throw Ex.Convert(ex);
                }
            }
        }

        public override IAbsoluteDirectoryPath GetLastExistingDirectory() => ParentDirectory.GetLastExistingDirectory();

        internal override void EnsureExists()
        {
            if (!File.Exists(PathExport))
                throw Ex.NotFound(this);
        }

        private void SetAttributes(FileAttributes attributes)
        {
            for (int attempt = 1; ; attempt++)
            {
                try
                {
                    File.SetAttributes(PathExport, attributes); // Works for both files and dirs
                    return;
                }
                catch (UnauthorizedAccessException ex)
                {
                    if (!CanRetryAfterAccessDenied(this, attempt))
                        throw Ex.Convert(ex);
                }
            }
        }

        // The number of times that an operation is tried where access was denied to a file that has gone since.
        private const int MaxAccessDeniedAttempts = 2;

        /// <summary>
        /// Called after the operating system denied access to the file. On Windows, that is also how a file whose deletion is pending is reported (one
        /// that was deleted and stays until the handles that are open on it are closed): this throws the <see cref="IOException"/> for a file in use if
        /// that is the case, and returns <see langword="true"/> if the file has gone since, so that the operation is tried again and reports what it
        /// finds. Anything else leaves the access denied error as it is, as does reaching the limit of attempts, and so does every other platform.
        /// </summary>
        private static bool CanRetryAfterAccessDenied(IAbsoluteFilePath file, int attempt)
        {
            // Only a file that has gone since is worth trying again, and once is enough: the second attempt reports what is there by then. A name that
            // was never there looks the same as one that has gone, so a real access denied error for such a name is also tried once more.
            return file.PathFormat == PathFormat.Windows && Interop.Windows.IsGoneOrThrowIfDeletePending(file) && attempt < MaxAccessDeniedAttempts;
        }

        private static void ThrowIfFileIsDir(IAbsoluteFilePath file)
        {
            if (IsKnownToBeDir(file))
                throw Ex.FileIsDir(file);
        }

        private static bool IsKnownToBeDir(IAbsoluteFilePath file)
        {
            try
            {
                return file.State == EntryState.WrongType;
            }
            catch
            {
                return false;
            }
        }

        #endregion
    }
}
