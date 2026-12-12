using System.Runtime.InteropServices;

namespace Singulink.IO;

internal static partial class Interop
{
    internal static partial class Windows
    {
        /// <summary>
        /// Creates a new, empty file and returns a result instead of throwing where something exists at its path, its directory was not found or the
        /// deletion of what had its name is pending. Nothing is allocated, and a creation that succeeds makes no system call but <c>CreateFileW</c>
        /// and the close of its handle.
        /// </summary>
        /// <remarks>
        /// <para>
        /// The file is created with <c>CREATE_NEW</c>, which fails if the name is taken, as one operation: of several parties that create the same
        /// file at the same time, one creates it and the others are told that it exists. A reparse point is not followed, so a link at the path is
        /// something that exists, whether or not its target does, as it is on Unix. The handle shares everything and is closed at once.</para>
        /// <para>
        /// A path that is not found is the parent directory. A file at the path is reported as existing. A directory at the path is reported as
        /// access denied, as is an entry whose deletion is pending (one that was deleted and stays until the handles that are open on it are
        /// closed), so the path is looked at once more (see <see cref="GetOpenStatus(string)"/>): if it opens, something exists there, and a pending
        /// delete is a result of its own. If nothing is there, what was in the way has gone since and the creation is tried again, which also happens
        /// for a name that was never there in a directory that the caller may not create files in: then the access denied error is thrown after the
        /// last attempt. Anything else that the second look finds leaves the access denied error as it is.</para>
        /// <para>
        /// An entry in a directory whose deletion is pending has the status of a pending delete too, although nothing has that name. The two are told
        /// apart by looking for the name in its directory: the listing has an entry whose deletion is pending, and a directory whose own deletion is
        /// pending cannot be listed. If the name is not listed, the directory is looked at (see <see cref="IsInDirectoryWithPendingDelete"/>), and
        /// a directory that is being deleted is reported as one that is not found.</para>
        /// </remarks>
        public static FileCreateStatus TryCreateNewFile(IAbsoluteFilePath.Impl file)
        {
            const int MaxAttempts = 3;

            const FileShare Share = FileShare.ReadWrite | FileShare.Delete;
            const uint Flags = WindowsNative.FILE_ATTRIBUTE_NORMAL | WindowsNative.FILE_FLAG_OPEN_REPARSE_POINT;

            for (int attempt = 1; ; attempt++)
            {
                nint handle;
                int error = 0;

                using (MediaInsertionPromptGuard.Enter())
                {
                    handle = WindowsNative.CreateFile(file.PathExport, WindowsNative.GENERIC_WRITE, Share, 0, WindowsNative.CREATE_NEW, Flags, 0);

                    // Read before the guard is disposed, which sets the last error again.
                    if (handle is WindowsNative.INVALID_HANDLE_VALUE)
                        error = Marshal.GetLastWin32Error();
                }

                if (handle is not WindowsNative.INVALID_HANDLE_VALUE)
                {
                    WindowsNative.CloseHandle(handle);
                    return FileCreateStatus.Created;
                }

                switch (error)
                {
                    case WindowsNative.Errors.FILE_EXISTS or WindowsNative.Errors.ALREADY_EXISTS:
                        return FileCreateStatus.AlreadyExists;
                    case WindowsNative.Errors.PATH_NOT_FOUND:
                        return FileCreateStatus.DirectoryNotFound;
                    case WindowsNative.Errors.ACCESS_DENIED:
                        int status = GetOpenStatus(file.PathExport);

                        // A file that is there fails the creation as existing, so this is a directory, or a file that was created since.
                        if (status >= 0)
                            return FileCreateStatus.AlreadyExists;

                        bool isGone = status is WindowsNative.STATUS_OBJECT_NAME_NOT_FOUND or WindowsNative.STATUS_OBJECT_PATH_NOT_FOUND;

                        if (status is WindowsNative.STATUS_DELETE_PENDING)
                        {
                            if (IsListed(file, out int listError))
                                return FileCreateStatus.DeletePending;

                            if (IsInDirectoryWithPendingDelete(file))
                                return FileCreateStatus.DirectoryNotFound;

                            // Not listed any more: its deletion has completed since. Anything else is the directory, which cannot be read.
                            isGone = listError is WindowsNative.Errors.FILE_NOT_FOUND or WindowsNative.Errors.PATH_NOT_FOUND;
                        }

                        // Only a name that has become free since is worth creating again, and not forever if files keep being deleted under it.
                        if (isGone && attempt < MaxAttempts)
                            continue;

                        break;
                }

                throw GetException(error, file);
            }
        }

        /// <summary>
        /// Returns whether the directory of the file lists an entry with the name of the file, which it also does for one that can no longer be opened
        /// because its deletion is pending. If not, the error says why: nothing has the name, or the directory could not be read. Nothing is
        /// allocated.
        /// </summary>
        private static unsafe bool IsListed(IAbsoluteFilePath.Impl file, out int error)
        {
            byte* data = stackalloc byte[WindowsNative.WIN32_FIND_DATA_SIZE];
            nint handle;
            error = 0;

            using (MediaInsertionPromptGuard.Enter())
            {
                handle = WindowsNative.FindFirstFile(file.PathExport, data);

                // Read before the guard is disposed, which sets the last error again.
                if (handle is WindowsNative.INVALID_HANDLE_VALUE)
                    error = Marshal.GetLastWin32Error();
            }

            if (handle is WindowsNative.INVALID_HANDLE_VALUE)
                return false;

            WindowsNative.FindClose(handle);
            return true;
        }

        /// <summary>
        /// Gets the exception for a file that was not created because something exists at its path: the one that <see cref="File.OpenHandle"/> throws
        /// for a file that exists when it is to create a new one, which is what <see cref="IAbsoluteFilePath.OpenHandle"/> throws. It names the file by
        /// the path that the file is opened with, which is the export path.
        /// </summary>
        public static IOException GetFileExistsException(IAbsoluteFilePath file)
        {
            return new IOException($"The file '{file.PathExport}' already exists.", unchecked((int)0x80070000) | WindowsNative.Errors.FILE_EXISTS);
        }
    }
}
