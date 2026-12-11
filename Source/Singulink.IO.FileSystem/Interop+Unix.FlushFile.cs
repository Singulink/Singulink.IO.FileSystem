using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Singulink.IO;

internal static partial class Interop
{
    internal static partial class Unix
    {
        /// <summary>
        /// Flushes a file to disk through an open handle, throwing for every error. <see cref="RandomAccess.FlushToDisk"/> is not used: on Unix it ignores
        /// <c>EROFS</c>, <c>EINVAL</c> and <c>ENOTSUP</c> from <c>fsync</c> and returns as if the file was flushed.
        /// </summary>
        /// <param name="handle">An open handle to the file that the caller has validated.</param>
        /// <param name="file">The path of the file for the message of an exception, or <see langword="null"/> if it is not known.</param>
        public static void FlushFile(SafeFileHandle handle, IAbsoluteFilePath.Impl? file)
        {
            bool addedRef = false;

            try
            {
                handle.DangerousAddRef(ref addedRef);
                int fd = (int)handle.DangerousGetHandle();

                // See FlushDirectory for why F_FULLFSYNC is tried first on Apple platforms and fsync is used if it fails.
                if (UnixNative.HasFullFSync && FullFSync(fd))
                    return;

                // Unlike a directory, a file is flushed by every file system that can store it durably, so no error is tolerated. That includes EROFS,
                // which ext4 fails fsync with after it has aborted its journal and remounted itself read-only, leaving the data that was written unflushed.
                while (UnixNative.FSync(fd) is not 0)
                {
                    int errno = Marshal.GetLastPInvokeError();

                    if (errno is not UnixNative.Errors.EINTR)
                        throw GetFlushFileException(file, errno);
                }
            }
            finally
            {
                if (addedRef)
                    handle.DangerousRelease();
            }
        }

        private static IOException GetFlushFileException(IAbsoluteFilePath.Impl? file, int errno)
        {
            string error = Marshal.GetPInvokeErrorMessage(errno);
            string name = file is null ? "file" : $"file '{file.PathDisplay}'";
            string message = $"Failed to flush {name} to disk: fsync failed with error {errno} ({error}).";

            if (errno is UnixNative.Errors.EACCES or UnixNative.Errors.EPERM)
                return new UnauthorizedIOAccessException(message, errno);

            return new IOException(message, errno);
        }
    }
}
