using System.Buffers;
using System.Diagnostics;
using System.IO.Enumeration;
using System.Runtime.InteropServices;
using System.Text;

namespace Singulink.IO;

internal static partial class Interop
{
    internal static partial class Unix
    {
        // The number of times that a rename or a delete is tried where each one failed for something that was there when it was looked up afterwards.
        // For that, other parties must change the files during every one of them. Against a thread that creates and removes the file or one of the
        // directories without pause, which is the worst that was measured, up to six in ten of the attempts after the second come to nothing on macOS
        // and a fifth on Linux (see WaitBeforeRetry), so all of them do in fewer than one in 10^15 calls. They take 6 milliseconds at most in waits.
        private const int MaxAttempts = 64;

        // The longest wait before an attempt.
        private const int MaxRetryWaitMicroseconds = 100;

        // The attempt after which the listing of the directory is asked whether it has the file, on Apple platforms (see IsMissingFromListing). One
        // attempt that finds everything in place after failing is a file that was created or deleted meanwhile, and the next one nearly always settles it.
        private const int ListingAttempt = 2;

        // Set once the call that renames without replacing (renameat2 on Linux, renamex_np on Apple platforms) turns out to be missing from the C
        // library, so that it is not looked up again.
        private static volatile bool _renameNoReplaceMissing;

        /// <summary>
        /// Renames a file with a single system call, so that of several renames of the same file only one can succeed, and without ever copying it.
        /// Returns a status instead of throwing where something was not found, the destination exists or it is on another mount (<c>EXDEV</c>), and
        /// allocates nothing for those statuses. This is the one implementation of the move: the throwing form throws the exception that stands for the
        /// status (see <see cref="FileMoveResult.ThrowIfFailed"/>).
        /// </summary>
        /// <remarks>
        /// <para>
        /// <see cref="File.Move(string, string, bool)"/> gives neither guarantee: it copies the file and then deletes the source if the destination is on
        /// another file system, and without overwriting it can also end up linking the file under its new name and unlinking the source. A second mover that
        /// does the same at the same time finds nothing wrong (a source that is already gone is not an error for the delete), so both report success.</para>
        /// <para>
        /// A rename fails the same way (<c>ENOENT</c>, or <c>ENOTDIR</c> where a file is in the way of a directory) whether the source, its directory or the
        /// directory of the destination is missing, so what is missing is looked up after it failed. Each result is true of a moment during the call:</para>
        /// <list type="bullet">
        /// <item>The source is looked up through a descriptor of its directory, so "the file is not in its directory, which exists" is one observation of
        /// one directory, and never the sum of two looks at a path that a vanishing volume could change in between.</item>
        /// <item>If the source is there, the rename failed for the destination's directory, unless the source only just appeared. That directory is looked
        /// up, and if it is there too then everything changed during the call and the rename is tried again.</item>
        /// </list>
        /// <para>
        /// macOS fails the rename with <c>EINVAL</c> instead if the directory of the source or of the destination is removed while the rename is under way
        /// (presumably after the rename found the directory and before it moved the file). Its documentation of <c>rename</c> does not say so (there
        /// <c>EINVAL</c> is for a directory that is moved into itself and for <c>.</c> and <c>..</c>), but it is what macOS 27 does on APFS, with or
        /// without <c>RENAME_EXCL</c>: up to one rename in eight against a thread that creates and removes the directory. Right after it the directory
        /// was missing in all but 2 of 17,500 cases, and the file was always there. Linux reports <c>ENOENT</c> for the same, and a directory that is
        /// already gone when the rename starts is <c>ENOENT</c> on both. So <c>EINVAL</c> is looked into as <c>ENOENT</c> is, and never stands for a
        /// result by itself: a result is returned only for what is then found missing. If nothing is, the directory was created again, which a thread
        /// that creates it right after removing it does often enough to fail a rename this way several times in a row. So the rename is tried again
        /// as often as after <c>ENOENT</c>, and an <c>EINVAL</c> that still comes with everything in place on the last attempt is thrown with its error
        /// number, as any other <c>EINVAL</c> is in the end.</para>
        /// <para>
        /// Nothing found missing after a rename that found something missing means that other parties changed the files during the call. That can repeat:
        /// a file that is created and deleted in a loop is missed by one attempt in a few, and by many in a row once the attempts fall into step with the
        /// loop, which is why an attempt waits first (see <see cref="WaitBeforeRetry"/>). What is returned is always something that a look-up or the
        /// rename found, so that it was true at a moment during the call. After <see cref="MaxAttempts"/> attempts that found nothing to return, the
        /// call throws: it does not go on for as long as others keep changing the files, and it does not guess. The rename's error says that the file or
        /// a directory was missing and not which, so each of the three results could be wrong.</para>
        /// <para>
        /// On Apple platforms there is another way to get here: the look-up finds the old name of a file that another party has moved, which is not
        /// there. After the second attempt the listing of the directory is asked, which is not wrong about that (see <see
        /// cref="IsMissingFromListing"/>), and a name that it does not have is <see cref="FileMoveStatus.SourceNotFound"/>.</para>
        /// </remarks>
        public static FileMoveStatus TryMoveFileExclusive(IAbsoluteFilePath.Impl source, IAbsoluteFilePath destination, bool overwrite)
        {
            string sourcePath = source.PathExport;
            string destinationPath = destination.PathExport;

            for (int attempt = 1; ; attempt++)
            {
                // A rename moves a dir as readily as a file, so only rename what is there and is not a dir (or a link to one). Neither this check nor the
                // rename allocates, and they are all that a move that succeeds does.
                bool isFile = File.Exists(sourcePath);
                int errno = 0;

                if (isFile)
                {
                    errno = RenameExclusive(sourcePath, destinationPath, overwrite);

                    if (errno is 0)
                        return FileMoveStatus.Moved;

                    if (errno is UnixNative.Errors.EEXIST && !overwrite)
                        return FileMoveStatus.DestinationExists;

                    // Linux finds that the destination is on another mount before it looks for the file, so the file is looked up: what is wrong with
                    // it comes first. The lookup is only for this failure, and costs a move that succeeds nothing.
                    if (errno is UnixNative.Errors.EXDEV)
                    {
                        return GetSourceStatus(source, destination) switch {
                            SourceStatus.DirectoryNotFound => FileMoveStatus.SourceDirectoryNotFound,
                            SourceStatus.NotFound => FileMoveStatus.SourceNotFound,
                            _ => FileMoveStatus.RequiresCopy,
                        };
                    }

                    // EINVAL is here for a directory that was removed during the rename on macOS. Nothing is returned for it but what is found below.
                    if (errno is not (UnixNative.Errors.ENOENT or UnixNative.Errors.ENOTDIR or UnixNative.Errors.EINVAL))
                        throw GetException(source, destination, "rename", errno);
                }

                switch (GetSourceStatus(source, destination))
                {
                    case SourceStatus.DirectoryNotFound:
                        return FileMoveStatus.SourceDirectoryNotFound;
                    case SourceStatus.NotFound:
                        return FileMoveStatus.SourceNotFound;
                }

                if (!isFile)
                {
                    // Something is there that is not a file, unless a file has only just been created.
                    if (source.State is EntryState.WrongType)
                        throw Ex.FileIsDir(source);
                }
                else if (!DestinationDirectoryExists(source, destination))
                {
                    return FileMoveStatus.DestinationDirectoryNotFound;
                }

                // The rename did not find the file, twice, and each time it was looked up and found: on Apple platforms it may not be there.
                if (attempt is ListingAttempt && errno is UnixNative.Errors.ENOENT && IsMissingFromListing(source))
                    return FileMoveStatus.SourceNotFound;

                // Everything that was missing is there now, so it changed during the call: try again, but not forever.
                if (attempt >= MaxAttempts)
                    throw GetKeptChangingException(source, destination, "rename", errno);

                WaitBeforeRetry(attempt);
            }
        }

        /// <summary>
        /// Called before a rename or a delete is tried again because everything that it did not find was there when it was looked up. Returns at once
        /// before the second attempt, and before each later one waits for a time that varies from nothing to <see cref="MaxRetryWaitMicroseconds"/>.
        /// </summary>
        /// <remarks>
        /// <para>
        /// The second attempt settles nearly every call that gets here: a file that was created or deleted once during the first one. A third is needed
        /// where another party keeps creating and deleting the file, and then the attempts can fall into step with it. Measured on macOS 27 (APFS)
        /// against a thread that creates and deletes the source of a move in a loop: the rename finds the file, waits for the directory that the other
        /// thread is changing, and fails because the file was deleted meanwhile. By the time it returns the next file is there, so the look-up finds
        /// it, the next rename finds that one and waits again. Of attempts made one right after the other, about 9 in 10 ended that way once in step:
        /// one call in 22 needed more than 4 attempts, and the longest of 400,000 needed 119. With the wait an attempt meets the other party at a
        /// moment that has nothing to do with the last one. Then half of the attempts after the second came to nothing, and the longest of a million
        /// calls needed 16. On Linux (ext4) the longest of three million calls needed 6 attempts with or without the wait, and a fifth of the attempts
        /// after the second came to nothing with it. A delete needed 5 attempts at most on either system.</para>
        /// <para>
        /// A directory that is created and removed in a loop does the same to a move out of it or into it, which fails with <c>EINVAL</c> on macOS when
        /// it meets the removal. Out of a directory that is created with the file and removed again, one call got 20 of those in a row without the wait
        /// and none more than 4 with it. Into a directory that is removed and created again without pause, the wait changes little: six in ten of the
        /// attempts after the fourth came to nothing either way, and the longest of 300,000 calls needed 19.</para>
        /// <para>
        /// The wait spins, since it is far shorter than a sleep can be, and its length comes from the clock so that nothing is allocated.</para>
        /// </remarks>
        private static void WaitBeforeRetry(int attempt)
        {
            if (attempt < 2)
                return;

            long start = Stopwatch.GetTimestamp();
            long maxWait = Math.Max(Stopwatch.Frequency * MaxRetryWaitMicroseconds / 1_000_000, 1);

            // The clock's low bits change from one call to the next, and multiplying spreads them over the high bits that are used.
            long wait = (long)(((ulong)start * 0x9E3779B97F4A7C15) >> 40) % maxWait;

            while (Stopwatch.GetTimestamp() - start < wait)
                Thread.SpinWait(1);
        }

        /// <summary>
        /// Renames a file without ever copying it, refusing to replace the destination unless <paramref name="overwrite"/> is set, and returns zero or the
        /// error number.
        /// </summary>
        private static int RenameExclusive(string sourcePath, string destinationPath, bool overwrite)
        {
            if (overwrite)
                return Rename(sourcePath, destinationPath);

            if (TryRenameNoReplace(sourcePath, destinationPath, out int errno))
                return errno;

            // The platform or the file system cannot refuse to replace the destination as part of the rename, so check first, as .NET does. A destination
            // that is created between the check and the rename is replaced: two movers of different files to one name can then both succeed, and the
            // file of one of them is lost. That only one rename of the source can succeed still holds.
            return Path.Exists(destinationPath) ? UnixNative.Errors.EEXIST : Rename(sourcePath, destinationPath);
        }

        /// <summary>
        /// Renames a file, replacing the destination if it exists, and returns zero or the error number.
        /// </summary>
        private static int Rename(string sourcePath, string destinationPath)
        {
            while (UnixNative.Rename(sourcePath, destinationPath) is not 0)
            {
                int errno = Marshal.GetLastPInvokeError();

                if (errno is not UnixNative.Errors.EINTR)
                    return errno;
            }

            return 0;
        }

        /// <summary>
        /// Renames a file in a way that fails with <c>EEXIST</c> if the destination exists, as one operation: with <c>renameat2</c> and
        /// <c>RENAME_NOREPLACE</c> on Linux, and with <c>renamex_np</c> and <c>RENAME_EXCL</c> on Apple platforms.
        /// </summary>
        /// <returns><see langword="false"/> if that is not supported here and nothing was done: the platform is neither, the C library or the kernel
        /// does not have the call, or the file system does not support the flag. Otherwise <see langword="true"/>, with zero or the error number in
        /// <paramref name="errno"/>.</returns>
        /// <remarks>
        /// <para>
        /// On Linux a file system that does not support the flag (NFS, for example) fails with <c>EINVAL</c>, and a kernel without the call with
        /// <c>ENOSYS</c>.</para>
        /// <para>
        /// On Apple platforms a file system that does not support the flag fails with <c>ENOTSUP</c>, and only if the destination is not there: one
        /// that is there is <c>EEXIST</c> on every file system. Tried on macOS 27: APFS (case-sensitive or not), HFS+ and FAT32 support it, and exFAT
        /// does not. <c>EINVAL</c> is not that there: it is what a directory that is removed during the rename gets, with this call as with
        /// <c>rename</c> (see <see cref="TryMoveFileExclusive"/>), so it is returned for the caller to look into. Four threads that moved four files
        /// to one name with it, 150,000 times on APFS and 54,000 times on HFS+, got one success and three times <c>EEXIST</c> each time, and nothing
        /// else. In the races that <see cref="TryMoveFileExclusive"/> is written for, it returned what <c>rename</c> does: <c>ENOENT</c> for a source
        /// or a directory that is not there, and <c>EINVAL</c> as above.</para>
        /// </remarks>
        private static bool TryRenameNoReplace(string sourcePath, string destinationPath, out int errno)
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

            static int RenameNoReplace(string sourcePath, string destinationPath)
            {
                if (UnixNative.IsApple)
                    return UnixNative.RenameX(sourcePath, destinationPath, UnixNative.RENAME_EXCL);

                return UnixNative.RenameAt2(UnixNative.AT_FDCWD, sourcePath, UnixNative.AT_FDCWD, destinationPath, UnixNative.RENAME_NOREPLACE);
            }
        }

        /// <summary>
        /// Returns whether an error of the call that renames without replacing is one of the rename, and not the file system or the kernel saying that
        /// it does not support the call or its flag (see <see cref="TryRenameNoReplace(string, string, out int)"/>).
        /// </summary>
        private static bool IsRenameNoReplaceSupported(int errno)
        {
            if (errno == UnixNative.Errors.ENOTSUP)
                return false;

            return UnixNative.IsApple || (errno is not UnixNative.Errors.EINVAL && errno != UnixNative.Errors.ENOSYS);
        }

        /// <summary>
        /// Gets the export path of a file or directory as the path of an entry: without the separator that the path of a directory ends with, unless
        /// it is the root. A path that ends with a separator is followed if it is a link, and the entry itself is what is looked up and renamed.
        /// </summary>
        private static ReadOnlySpan<char> GetEntryPath(IAbsolutePath path)
        {
            ReadOnlySpan<char> exportPath = path.PathExport;
            return exportPath.Length > 1 && exportPath[^1] is '/' ? exportPath[..^1] : exportPath;
        }

        /// <summary>
        /// Looks the source up in its directory without following it if it is a link, and without allocating. The destination is only for the message of
        /// an exception, and is <see langword="null"/> for a delete.
        /// </summary>
        /// <remarks>
        /// The directory is opened and the name is looked up through its descriptor, so that <see cref="SourceStatus.NotFound"/> says of one directory that
        /// it was there and did not have the name. Looking up the whole path and then the directory's path would be two observations, between which the
        /// directory can come or go: the file would be reported as not found in a directory that was never looked into.
        /// </remarks>
        private static unsafe SourceStatus GetSourceStatus(IAbsolutePath.Impl source, IAbsolutePath? destination)
        {
            const int StackBufferSize = 512;

            // The path of an entry never ends with a separator, so its directory (with its separator) is everything up to the name.
            var path = GetEntryPath(source);
            int nameIndex = path.LastIndexOf('/') + 1;
            var dir = path[..nameIndex];

            // The directory's path is followed by the whole path, each with a terminating null character.
            int size = Encoding.UTF8.GetByteCount(dir) + Encoding.UTF8.GetByteCount(path) + 2;
            byte[]? rented = null;

            try
            {
                Span<byte> buffer = size <= StackBufferSize ? stackalloc byte[StackBufferSize] : (rented = ArrayPool<byte>.Shared.Rent(size));

                int dirLength = Encoding.UTF8.GetBytes(dir, buffer);
                buffer[dirLength] = 0;

                int pathLength = Encoding.UTF8.GetBytes(path, buffer[(dirLength + 1)..]);
                buffer[dirLength + 1 + pathLength] = 0;

                fixed (byte* dirPtr = buffer)
                {
                    // The directory's bytes are the start of the path's bytes, so the name starts where the directory's path ends.
                    byte* pathPtr = dirPtr + dirLength + 1;
                    byte* namePtr = pathPtr + dirLength;
                    int fd;

                    // The directory's path ends with a separator, so the open fails with ENOTDIR if it points to a file.
                    while ((fd = UnixNative.Open(dirPtr, UnixNative.OpenDirectoryFlags)) < 0)
                    {
                        int errno = Marshal.GetLastPInvokeError();

                        if (errno is UnixNative.Errors.ENOENT or UnixNative.Errors.ENOTDIR)
                            return SourceStatus.DirectoryNotFound;

                        // A directory can be moved out of without the permission to read it, which opening it needs. The descriptor is ignored for an
                        // absolute path, so this looks the whole path up, and then the directory's path if nothing is found.
                        if (errno is UnixNative.Errors.EACCES or UnixNative.Errors.EPERM)
                        {
                            if (EntryExists(-1, pathPtr, source, destination))
                                return SourceStatus.Exists;

                            return DirectoryExists(dirPtr, source, destination) ? SourceStatus.NotFound : SourceStatus.DirectoryNotFound;
                        }

                        if (errno is not UnixNative.Errors.EINTR)
                            throw GetException(source, destination, "open", errno);
                    }

                    try
                    {
                        return EntryExists(fd, namePtr, source, destination) ? SourceStatus.Exists : SourceStatus.NotFound;
                    }
                    finally
                    {
                        // Not retried on EINTR: the descriptor is released regardless on Linux, and retrying could close one reused by another thread.
                        _ = UnixNative.Close(fd);
                    }
                }
            }
            finally
            {
                if (rented is not null)
                    ArrayPool<byte>.Shared.Return(rented);
            }
        }

        /// <summary>
        /// Returns whether the directory that the file or directory was to be moved to exists, following links, without allocating.
        /// </summary>
        private static unsafe bool DestinationDirectoryExists(IAbsolutePath.Impl source, IAbsolutePath destination)
        {
            const int StackBufferSize = 512;

            var path = GetEntryPath(destination);
            var dir = path[..(path.LastIndexOf('/') + 1)];

            int size = Encoding.UTF8.GetByteCount(dir) + 1;
            byte[]? rented = null;

            try
            {
                Span<byte> buffer = size <= StackBufferSize ? stackalloc byte[StackBufferSize] : (rented = ArrayPool<byte>.Shared.Rent(size));
                buffer[Encoding.UTF8.GetBytes(dir, buffer)] = 0;

                fixed (byte* dirPtr = buffer)
                    return DirectoryExists(dirPtr, source, destination);
            }
            finally
            {
                if (rented is not null)
                    ArrayPool<byte>.Shared.Return(rented);
            }
        }

        /// <summary>
        /// Returns whether an entry exists, be it a file, a directory or a link (which is not followed), without needing the platform's layout of the
        /// information that <c>lstat</c> gives: reading the entry as a link fails with <c>EINVAL</c> if it exists and is not a link, and with
        /// <c>ENOENT</c> if it does not exist. The path is relative to the directory of the descriptor, which is ignored if the path is absolute.
        /// </summary>
        private static unsafe bool EntryExists(int dirFd, byte* path, IAbsolutePath.Impl source, IAbsolutePath? destination)
        {
            byte target;

            while (UnixNative.ReadLinkAt(dirFd, path, &target, 1) < 0)
            {
                int errno = Marshal.GetLastPInvokeError();

                if (errno is UnixNative.Errors.EINVAL)
                    return true;

                if (errno is UnixNative.Errors.ENOENT or UnixNative.Errors.ENOTDIR)
                    return false;

                if (errno is not UnixNative.Errors.EINTR)
                    throw GetException(source, destination, "readlinkat", errno);
            }

            return true;
        }

        /// <summary>
        /// Returns whether the listing of the file's directory does not have the file's name, on Apple platforms, where a name that is looked up can be
        /// found although it is no longer there. Returns <see langword="false"/> on other platforms and where the listing cannot say. Allocates.
        /// </summary>
        /// <remarks>
        /// <para>
        /// macOS answers look-ups of names from a cache, and now and then the old name of a file stays in it after another party moved the file. Seen on
        /// macOS 27 (APFS) where four threads moved the same file to different names at the same moment and looked the file up when their rename
        /// failed: 9 times in 1.1 million rounds, the old name went on being found after the one rename that succeeded, by <c>stat</c>, <c>lstat</c>,
        /// <c>access</c>, <c>open</c> and <c>readlinkat</c>, as the same file as the new name, until that file was deleted (it was watched for up to
        /// three seconds). A rename of the old name to another failed with <c>ENOENT</c>, and so did a delete of it, without making it go away. That is
        /// the state of a party that lost a move to another one: without this it finds the file after each rename that did not, until it gives up.</para>
        /// <para>
        /// The listing of the directory did not have the old name in any of those cases, so it is what is asked here. Renaming the name to itself, which
        /// does nothing to a name that exists and looks it up as a rename does, is no use: it succeeded for those names too. A name in the listing is
        /// taken for the file's if it is the same without regard to case or to how its characters are composed, since the volume may not tell those
        /// apart: a name that is taken for the file's by mistake only leaves things as they were, while one that is missed would report a file as not
        /// found that is there. Entries are not looked at beyond their names, so a listing costs one pass over the directory, which is why it is only
        /// asked once per call and only after two attempts ended the same way (see <see cref="ListingAttempt"/>).</para>
        /// </remarks>
        private static bool IsMissingFromListing(IAbsolutePath.Impl file)
        {
            if (!UnixNative.IsApple)
                return false;

            string path = GetEntryPath(file).ToString();
            int nameIndex = path.LastIndexOf('/') + 1;
            string name = path[nameIndex..];

            // Nothing is skipped: by default names that start with a dot are, as hidden files.
            var options = new EnumerationOptions { AttributesToSkip = 0, IgnoreInaccessible = false };

            try
            {
                var matches = new FileSystemEnumerable<bool>(path[..nameIndex], static (ref FileSystemEntry entry) => true, options) {
                    ShouldIncludePredicate = (ref FileSystemEntry entry) => IsSameName(entry.FileName, name),
                };

                using var enumerator = matches.GetEnumerator();
                return !enumerator.MoveNext();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // The directory has gone or may not be read, so what the look-ups found stands.
                return false;
            }

            static bool IsSameName(ReadOnlySpan<char> listed, string name)
            {
                if (listed.Equals(name, StringComparison.OrdinalIgnoreCase))
                    return true;

                if (Ascii.IsValid(listed) && Ascii.IsValid(name))
                    return false;

                try
                {
                    return string.Equals(listed.ToString().Normalize(), name.Normalize(), StringComparison.OrdinalIgnoreCase);
                }
                catch (ArgumentException)
                {
                    // Not valid Unicode, so it cannot be compared: take it for the same name.
                    return true;
                }
            }
        }

        /// <summary>
        /// Returns whether a path that ends with a separator points to a directory, following links.
        /// </summary>
        private static unsafe bool DirectoryExists(byte* path, IAbsolutePath.Impl source, IAbsolutePath? destination)
        {
            while (UnixNative.Access(path, UnixNative.F_OK) is not 0)
            {
                int errno = Marshal.GetLastPInvokeError();

                if (errno is UnixNative.Errors.ENOENT or UnixNative.Errors.ENOTDIR)
                    return false;

                if (errno is not UnixNative.Errors.EINTR)
                    throw GetException(source, destination, "access", errno);
            }

            return true;
        }

        /// <summary>
        /// Gets the exception for a move that did not replace what is at the destination, which is the error of the rename that found it there.
        /// </summary>
        public static IOException GetDestinationExistsException(IAbsolutePath source, IAbsolutePath destination)
        {
            return GetException(source, destination, "rename", UnixNative.Errors.EEXIST);
        }

        /// <summary>
        /// Gets the exception for a move that was not made because the destination is not on the mount of the source, which is the error of the rename.
        /// </summary>
        public static IOException GetCrossDeviceException(IAbsolutePath source, IAbsolutePath destination)
        {
            return GetException(source, destination, "rename", UnixNative.Errors.EXDEV);
        }

        /// <summary>
        /// Gets the exception for an error of a move of <paramref name="source"/> to <paramref name="destination"/>, or of a delete of <paramref
        /// name="source"/> if <paramref name="destination"/> is <see langword="null"/>. What is moved is a file or a directory, as its path says.
        /// </summary>
        private static IOException GetException(IAbsolutePath source, IAbsolutePath? destination, string function, int errno)
        {
            if (errno is UnixNative.Errors.EISDIR && source is IAbsoluteFilePath)
                return Ex.FileIsDir(destination ?? source);

            string error = Marshal.GetPInvokeErrorMessage(errno);
            string message = destination is null
                ? $"Failed to delete file '{source.PathDisplay}': {function} failed with error {errno} ({error})."
                : $"Failed to move {GetKind(source)} '{source.PathDisplay}' to '{destination.PathDisplay}': {function} failed with error {errno} ({error}).";

            if (errno is UnixNative.Errors.EACCES or UnixNative.Errors.EPERM)
                return new UnauthorizedIOAccessException(message, errno);

            if (errno == UnixNative.Errors.ENAMETOOLONG)
                return new PathTooLongException(message);

            return new IOException(message, errno);
        }

        /// <summary>
        /// Gets the exception for a move of <paramref name="source"/> to <paramref name="destination"/>, or a delete of <paramref name="source"/> if
        /// <paramref name="destination"/> is <see langword="null"/>, that was tried <see cref="MaxAttempts"/> times and each time failed for something
        /// that was there when it was looked up. The error number is that of the last attempt, or zero if that one did not get as far as the rename
        /// because the source was missing before it and there after it.
        /// </summary>
        private static IOException GetKeptChangingException(IAbsolutePath.Impl source, IAbsolutePath? destination, string function, int errno)
        {
            string kind = GetKind(source);
            string operation = destination is null
                ? $"Failed to delete file '{source.PathDisplay}'"
                : $"Failed to move {kind} '{source.PathDisplay}' to '{destination.PathDisplay}'";

            string what = destination is null
                ? "the file was"
                : source is IAbsoluteDirectoryPath
                    ? "the directory and both parent directories were"
                    : "the file and both directories were";

            string cause = destination is null ? "creating and deleting it" : "creating and removing one of them";

            if (errno is 0)
            {
                return new IOException($"{operation}: the {kind} was not there before the last of {MaxAttempts} attempts and was there after each of them, " +
                    "so something else keeps creating and deleting it.");
            }

            return new IOException(
                $"{operation}: {function} failed with error {errno} ({Marshal.GetPInvokeErrorMessage(errno)}) on the last of {MaxAttempts} attempts, and " +
                $"{what} there after each of them, so something else keeps {cause}.", errno);
        }

        private static string GetKind(IAbsolutePath path) => path is IAbsoluteDirectoryPath ? "directory" : "file";

        private enum SourceStatus
        {
            Exists,
            NotFound,
            DirectoryNotFound,
        }
    }
}
