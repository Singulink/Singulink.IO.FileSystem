using System.Buffers;
using System.Runtime.InteropServices;
using System.Text;

namespace Singulink.IO;

internal static partial class Interop
{
    internal static partial class Unix
    {
        /// <summary>
        /// Renames a directory as <see cref="TryMoveFileExclusive"/> renames a file: with a single system call, so that of several renames of the same
        /// directory only one can succeed, without ever copying it, and without replacing what is at the destination. Returns a result instead of
        /// throwing where something was not found, the destination exists or it is on another mount (<c>EXDEV</c>), and allocates nothing for those
        /// results.
        /// </summary>
        /// <remarks>
        /// <para>
        /// A plain <c>rename</c> of a directory replaces an empty directory at the destination. So the rename is the one that refuses an existing
        /// destination as part of the operation (see <see cref="TryRenameNoReplace(byte*, byte*, out int)"/>), which fails with <c>EEXIST</c> for a
        /// file, a link and a directory alike, empty or not. Where that is not supported, the destination is looked up first and the directory is
        /// renamed with <c>rename</c> if nothing is there: an empty directory that is created at the destination between the two is then replaced,
        /// and a file or a directory that is not empty still fails the rename (<c>ENOTDIR</c>, and <c>ENOTEMPTY</c> or <c>EEXIST</c>).</para>
        /// <para>
        /// The paths are passed without the separator that they end with. With it, a path that points to a link to a directory names the directory
        /// that the link points to, and what is renamed with it differs between platforms. Without it, the link itself is renamed, as a link to a
        /// directory is on Windows.</para>
        /// <para>
        /// What is missing after a rename that did not find something is looked up as it is for a file, and for the same reasons: the directory in
        /// its parent directory, then the parent directory of the destination. If everything is there the rename is tried again, as often and with
        /// the same wait as for a file, and on Apple platforms the listing of the parent directory is asked after the second attempt.</para>
        /// <para>
        /// <c>EINVAL</c> is also what a directory gets that is moved into itself or into a directory in it, on every platform, with everything in
        /// place. On Linux nothing else gets it from <c>rename</c>, so it is thrown at once there. On Apple platforms it is also what a rename gets
        /// that meets the removal of a directory, so it is thrown at once only if the paths say that the destination is in the directory, and is
        /// otherwise tried again as it is for a file.</para>
        /// </remarks>
        public static unsafe DirectoryMoveStatus TryMoveDirectoryExclusive(IAbsoluteDirectoryPath.Impl source, IAbsoluteDirectoryPath destination)
        {
            const int StackBufferSize = 512;

            var sourcePath = GetEntryPath(source);
            var destinationPath = GetEntryPath(destination);

            // The path of the source is followed by the path of the destination, each with a terminating null character.
            int size = Encoding.UTF8.GetByteCount(sourcePath) + Encoding.UTF8.GetByteCount(destinationPath) + 2;
            byte[]? rented = null;

            try
            {
                Span<byte> buffer = size <= StackBufferSize ? stackalloc byte[StackBufferSize] : (rented = ArrayPool<byte>.Shared.Rent(size));

                int sourceLength = Encoding.UTF8.GetBytes(sourcePath, buffer);
                buffer[sourceLength] = 0;

                int destinationLength = Encoding.UTF8.GetBytes(destinationPath, buffer[(sourceLength + 1)..]);
                buffer[sourceLength + 1 + destinationLength] = 0;

                fixed (byte* sourcePtr = buffer)
                    return TryMoveDirectoryExclusive(source, destination, sourcePtr, sourcePtr + sourceLength + 1);
            }
            finally
            {
                if (rented is not null)
                    ArrayPool<byte>.Shared.Return(rented);
            }
        }

        private static unsafe DirectoryMoveStatus TryMoveDirectoryExclusive(
            IAbsoluteDirectoryPath.Impl source, IAbsoluteDirectoryPath destination, byte* sourcePath, byte* destinationPath)
        {
            for (int attempt = 1; ; attempt++)
            {
                // A rename moves a file as readily as a dir, so only rename what is there and is a dir (or a link to one). Neither this check nor the
                // rename allocates, and they are all that a move that succeeds does.
                bool isDir = Directory.Exists(source.PathExport);
                int errno = 0;

                if (isDir)
                {
                    // The root always exists, and what a rename says to it depends on where it is (it exists, it is busy, it is on another device).
                    if (destination.IsRoot)
                        return DirectoryMoveStatus.DestinationExists;

                    errno = RenameExclusive(source, destination, sourcePath, destinationPath);

                    if (errno is 0)
                        return DirectoryMoveStatus.Moved;

                    // A dir that is not empty fails a plain rename this way, which is only used where the rename that refuses every destination is not
                    // supported. It is also what a dir gets that is moved to a dir that it is in, which exists as well.
                    if (errno is UnixNative.Errors.EEXIST || errno == UnixNative.Errors.ENOTEMPTY)
                        return DirectoryMoveStatus.DestinationExists;

                    // Linux finds that the destination is on another mount before it looks for the dir, so the dir is looked up (see TryMoveFileExclusive).
                    if (errno is UnixNative.Errors.EXDEV)
                    {
                        return GetSourceStatus(source, destination) switch {
                            SourceStatus.DirectoryNotFound => DirectoryMoveStatus.SourceParentNotFound,
                            SourceStatus.NotFound => DirectoryMoveStatus.SourceNotFound,
                            _ => DirectoryMoveStatus.RequiresCopy,
                        };
                    }

                    // EINVAL is here for a directory that was removed during the rename on macOS. Nothing is returned for it but what is found below.
                    if (errno is not (UnixNative.Errors.ENOENT or UnixNative.Errors.ENOTDIR or UnixNative.Errors.EINVAL))
                        throw GetException(source, destination, "rename", errno);
                }

                switch (GetSourceStatus(source, destination))
                {
                    case SourceStatus.DirectoryNotFound:
                        return DirectoryMoveStatus.SourceParentNotFound;
                    case SourceStatus.NotFound:
                        return DirectoryMoveStatus.SourceNotFound;
                }

                if (!isDir)
                {
                    // Something is there that is not a dir, unless a dir has only just been created.
                    if (source.State is EntryState.WrongType)
                        throw Ex.DirIsFile(source);
                }
                else if (!DestinationDirectoryExists(source, destination))
                {
                    return DirectoryMoveStatus.DestinationParentNotFound;
                }
                else if (errno is UnixNative.Errors.EINVAL)
                {
                    // Both paths end with a separator, so a destination that starts with the path of the source is in it, going by the paths alone.
                    // A path that goes through a link can be in a directory without saying so, which is why this only explains a rename that failed.
                    if (destination.PathExport.Length > source.PathExport.Length && destination.PathExport.StartsWith(source.PathExport, StringComparison.Ordinal))
                        throw Ex.DirMovedIntoItself(source, destination);

                    if (!UnixNative.IsApple)
                        throw GetException(source, destination, "rename", errno);
                }

                // The rename did not find the dir, twice, and each time it was looked up and found: on Apple platforms it may not be there.
                if (attempt is ListingAttempt && errno is UnixNative.Errors.ENOENT && IsMissingFromListing(source))
                    return DirectoryMoveStatus.SourceNotFound;

                // Everything that was missing is there now, so it changed during the call: try again, but not forever.
                if (attempt >= MaxAttempts)
                    throw GetKeptChangingException(source, destination, "rename", errno);

                WaitBeforeRetry(attempt);
            }
        }

        /// <summary>
        /// Renames a directory without ever copying it and without replacing the destination, and returns zero or the error number.
        /// </summary>
        private static unsafe int RenameExclusive(IAbsoluteDirectoryPath.Impl source, IAbsoluteDirectoryPath destination, byte* sourcePath, byte* destinationPath)
        {
            if (TryRenameNoReplace(sourcePath, destinationPath, out int errno))
                return errno;

            // The platform or the file system cannot refuse to replace the destination as part of the rename, so check first. The entry itself is
            // looked up, so a link whose target is missing is something that exists. An empty dir that is created between the check and the rename is
            // replaced, which loses nothing but that dir. That only one rename of the source can succeed still holds.
            if (EntryExists(-1, destinationPath, source, destination))
                return UnixNative.Errors.EEXIST;

            while (UnixNative.Rename(sourcePath, destinationPath) is not 0)
            {
                errno = Marshal.GetLastPInvokeError();

                if (errno is not UnixNative.Errors.EINTR)
                    return errno;
            }

            return 0;
        }

        /// <summary>
        /// Renames in a way that fails with <c>EEXIST</c> if the destination exists, as <see cref="TryRenameNoReplace(string, string, out int)"/>
        /// does and with all that is said there, for paths that the caller has converted to UTF-8.
        /// </summary>
        private static unsafe bool TryRenameNoReplace(byte* sourcePath, byte* destinationPath, out int errno)
        {
            errno = 0;

            if (_renameNoReplaceMissing || !(UnixNative.IsLinux || UnixNative.IsApple))
                return false;

            try
            {
                while (RenameNoReplace(sourcePath, destinationPath) is not 0)
                {
                    errno = Marshal.GetLastPInvokeError();

                    if (errno is UnixNative.Errors.EINTR)
                        continue;

                    return IsRenameNoReplaceSupported(errno);
                }

                errno = 0;
                return true;
            }
            catch (EntryPointNotFoundException)
            {
                _renameNoReplaceMissing = true;
                return false;
            }

            static int RenameNoReplace(byte* sourcePath, byte* destinationPath)
            {
                if (UnixNative.IsApple)
                    return UnixNative.RenameX(sourcePath, destinationPath, UnixNative.RENAME_EXCL);

                return UnixNative.RenameAt2(UnixNative.AT_FDCWD, sourcePath, UnixNative.AT_FDCWD, destinationPath, UnixNative.RENAME_NOREPLACE);
            }
        }
    }
}
