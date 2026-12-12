using System.Runtime.InteropServices;

namespace Singulink.IO;

internal static partial class Interop
{
    internal static partial class Windows
    {
        /// <summary>
        /// Deletes a file and returns a result instead of throwing where it or its directory was not found, it is in use or its deletion is pending.
        /// Nothing is allocated for those results, and a delete that succeeds makes no system call but <c>DeleteFileW</c>.
        /// </summary>
        /// <remarks>
        /// <para>
        /// <c>DeleteFileW</c> opens the file as itself, so a link is deleted and not its target. A file that is not found is the file, and a path that is not
        /// found is its parent directory, as for the source of <see cref="TryMoveFileExclusive"/>. A sharing violation means that a handle is open on the
        /// file without sharing deletion.</para>
        /// <para>
        /// Access denied is also how Windows reports a file with a pending delete (one that was deleted and stays until the handles that are open on it are
        /// closed), so the file is looked at once more (see <see cref="GetOpenStatus(string)"/>) as the move does: a pending delete is its own result,
        /// unless it is that of a directory above the file, which is not found (see <see cref="IsInDirectoryWithPendingDelete"/>), and a file
        /// that has gone since is deleted again, which says what is not found (or deletes a file that was created since). Anything else that the second
        /// look finds leaves the access denied error as it is, which is what a read-only file, a directory and a denied permission get.</para>
        /// </remarks>
        public static FileDeleteStatus TryDeleteFile(IAbsoluteFilePath.Impl file)
        {
            const int MaxAttempts = 3;

            for (int attempt = 1; ; attempt++)
            {
                int error = 0;

                using (MediaInsertionPromptGuard.Enter())
                {
                    // Read before the guard is disposed, which sets the last error again.
                    if (!WindowsNative.DeleteFile(file.PathExport))
                        error = Marshal.GetLastWin32Error();
                }

                switch (error)
                {
                    case 0:
                        return FileDeleteStatus.Deleted;
                    case WindowsNative.Errors.FILE_NOT_FOUND:
                        return FileDeleteStatus.NotFound;
                    case WindowsNative.Errors.PATH_NOT_FOUND:
                        return FileDeleteStatus.DirectoryNotFound;
                    case WindowsNative.Errors.SHARING_VIOLATION:
                        return FileDeleteStatus.InUse;
                    case WindowsNative.Errors.ACCESS_DENIED:
                        int status = GetOpenStatus(file.PathExport);

                        if (status is WindowsNative.STATUS_DELETE_PENDING)
                            return IsInDirectoryWithPendingDelete(file) ? FileDeleteStatus.DirectoryNotFound : FileDeleteStatus.DeletePending;

                        // Only a file that has gone since is worth deleting again, and not forever if files keep being deleted under this name.
                        if (status is WindowsNative.STATUS_OBJECT_NAME_NOT_FOUND or WindowsNative.STATUS_OBJECT_PATH_NOT_FOUND && attempt < MaxAttempts)
                            continue;

                        break;
                }

                throw GetException(error, file);
            }
        }

        /// <summary>
        /// Gets the exception for a file that was not deleted because a handle is open on it that does not share deletion: the one that <see
        /// cref="File.Delete(string)"/> throws for it, which is what <see cref="IAbsoluteFilePath.Delete(bool)"/> throws. It names the file by the path
        /// that the delete was called with, which is the export path.
        /// </summary>
        public static IOException GetDeleteInUseException(IAbsoluteFilePath file)
        {
            string message = $"The process cannot access the file '{file.PathExport}' because it is being used by another process.";
            return new IOException(message, unchecked((int)0x80070000) | WindowsNative.Errors.SHARING_VIOLATION);
        }
    }
}
