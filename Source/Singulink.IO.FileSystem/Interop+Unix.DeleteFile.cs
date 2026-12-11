using System.Runtime.InteropServices;

namespace Singulink.IO;

internal static partial class Interop
{
    internal static partial class Unix
    {
        /// <summary>
        /// Deletes a file and returns a result instead of throwing where it or its directory was not found. Nothing is allocated for those results, and a
        /// delete that succeeds makes no system call but <c>unlink</c>.
        /// </summary>
        /// <remarks>
        /// <para>
        /// <c>unlink</c> removes the name and not what a link points to, so a link is deleted, whether or not its target exists and whatever it is. It does
        /// not remove a directory, and open handles never keep a file from being deleted, so nothing is in use here.</para>
        /// <para>
        /// <c>unlink</c> fails the same way (<c>ENOENT</c>, or <c>ENOTDIR</c> where a file is in the way of a directory) whether the file or its directory is
        /// missing, so that is looked up after it failed, as <see cref="TryMoveFileExclusive"/> looks up its source: through a descriptor of the
        /// directory, so that "the file is not in its directory, which exists" is one observation of one directory. If the file is there after all, it was
        /// created during the call and the delete is tried again, as often and with the same wait as a move is, and for the same reasons (see <see
        /// cref="WaitBeforeRetry"/>). A file that another party creates and deletes in a loop was deleted or found missing within 5 attempts where that
        /// was measured, on macOS and on Linux. A call that finds nothing to return in <see cref="MaxAttempts"/> attempts throws. <c>unlink</c> was not
        /// seen to fail in any other way than <c>ENOENT</c> on macOS while the file or its directory was being removed, unlike <c>rename</c>.</para>
        /// </remarks>
        public static FileDeleteStatus TryDeleteFile(IAbsoluteFilePath.Impl file)
        {
            string path = file.PathExport;

            for (int attempt = 1; ; attempt++)
            {
                int errno = Unlink(path);

                if (errno is 0)
                    return FileDeleteStatus.Deleted;

                if (errno is not (UnixNative.Errors.ENOENT or UnixNative.Errors.ENOTDIR))
                    throw GetException(file, null, "unlink", errno);

                switch (GetSourceStatus(file, null))
                {
                    case SourceStatus.DirectoryNotFound:
                        return FileDeleteStatus.DirectoryNotFound;
                    case SourceStatus.NotFound:
                        return FileDeleteStatus.NotFound;
                }

                // The delete did not find the file, twice, and each time it was looked up and found: on Apple platforms it may not be there, which the
                // listing of its directory says (see IsMissingFromListing).
                if (attempt is ListingAttempt && IsMissingFromListing(file))
                    return FileDeleteStatus.NotFound;

                // The file is there now, so it was created during the call: try again, but not forever.
                if (attempt >= MaxAttempts)
                    throw GetKeptChangingException(file, null, "unlink", errno);

                WaitBeforeRetry(attempt);
            }
        }

        /// <summary>
        /// Removes a name and returns zero or the error number.
        /// </summary>
        private static int Unlink(string path)
        {
            while (UnixNative.Unlink(path) is not 0)
            {
                int errno = Marshal.GetLastPInvokeError();

                if (errno is not UnixNative.Errors.EINTR)
                    return errno;
            }

            return 0;
        }
    }
}
