using System.Buffers;
using System.Runtime.InteropServices;

namespace Singulink.IO;

internal static partial class Interop
{
    internal static partial class Windows
    {
        /// <summary>
        /// Renames a file through a handle that keeps every other rename and deletion of it out for as long as it is open. Returns a status instead of
        /// throwing where something was not found, the destination exists, the move requires a copy, the source is in use or the deletion of the source
        /// or of a destination that was to be overwritten is pending, and allocates nothing for those statuses. This is the one implementation of the
        /// move: the throwing form throws the exception that stands for the status (see <see cref="FileMoveResult.ThrowIfFailed"/>).
        /// </summary>
        /// <remarks>
        /// <para>
        /// <c>MoveFileEx</c>, which <see cref="File.Move(string, string, bool)"/> calls, opens the source sharing deletion, so two of them moving the same
        /// file both open it and both rename it, and both report success. Here the source is opened with delete access (which a rename needs) but without
        /// sharing deletion: a second open that asks for delete access fails with a sharing violation while the first handle is open, and with file not
        /// found once the file is renamed. Handles that only read or write and share deletion conflict with neither.</para>
        /// <para>
        /// A reparse point is opened as itself, so a link is renamed and not its target. A directory cannot be opened this way (that needs
        /// <c>FILE_FLAG_BACKUP_SEMANTICS</c>), so it fails with access denied.</para>
        /// </remarks>
        public static FileMoveStatus TryMoveFileExclusive(IAbsoluteFilePath.Impl source, IAbsoluteFilePath destination, bool overwrite)
        {
            int error = MoveExclusive(source, destination, overwrite, isDirectory: false, out bool sourceOpened);

            if (error is 0)
                return FileMoveStatus.Moved;

            if (!sourceOpened)
            {
                // A file that is not found here is the source file, and a path that is not found is its parent directory. A sharing violation means that
                // a handle is open on the source without sharing deletion, which the handle of another exclusive move is for as long as that move takes.
                // A pending delete means that the source was deleted and stays until the handles that are open on it are closed.
                switch (error)
                {
                    case WindowsNative.Errors.FILE_NOT_FOUND:
                        return FileMoveStatus.SourceNotFound;
                    case WindowsNative.Errors.PATH_NOT_FOUND:
                        return FileMoveStatus.SourceDirectoryNotFound;
                    case WindowsNative.Errors.SHARING_VIOLATION:
                        return FileMoveStatus.SourceInUse;
                    case WindowsNative.Errors.DELETE_PENDING:
                        return FileMoveStatus.SourceDeletePending;
                }
            }
            else
            {
                // The source is open, so anything that is not found here is the directory that the file was to be moved to. Access is denied where the
                // destination cannot be replaced, which is told apart for a file whose deletion is pending and for nothing else: a destination that is
                // open, read-only or a directory, and one that the caller may not delete, all open without an error when they are looked at again.
                // Access is also denied, with or without overwrite, in a directory whose deletion is pending, which is a directory that is not found.
                switch (error)
                {
                    case WindowsNative.Errors.FILE_NOT_FOUND or WindowsNative.Errors.PATH_NOT_FOUND:
                        return FileMoveStatus.DestinationDirectoryNotFound;
                    case WindowsNative.Errors.ALREADY_EXISTS or WindowsNative.Errors.FILE_EXISTS when !overwrite:
                        return FileMoveStatus.DestinationExists;
                    case WindowsNative.Errors.ACCESS_DENIED when IsDeniedInDirectoryWithPendingDelete(destination):
                        return FileMoveStatus.DestinationDirectoryNotFound;
                    case WindowsNative.Errors.ACCESS_DENIED when overwrite && IsFileWithPendingDelete(destination):
                        return FileMoveStatus.DestinationDeletePending;

                    // The destination is not on the device of the file, which the system finds before it looks for a destination to refuse or replace.
                    // For a local volume it finds a missing directory first, but a network path is on another device before that directory is looked
                    // for, so it is looked up. That is only done for this failure, and costs a move that succeeds nothing.
                    case WindowsNative.Errors.NOT_SAME_DEVICE:
                        return IsExistingDirectory(destination.ParentDirectory)
                            ? FileMoveStatus.RequiresCopy
                            : FileMoveStatus.DestinationDirectoryNotFound;

                    // Some versions of Windows (Windows Server 2025) fail the rename as an invalid parameter where a file has the name of the directory
                    // that the source was to be moved to. So that directory is looked at, and it is the result if it is not there.
                    case WindowsNative.Errors.INVALID_PARAMETER when !IsExistingDirectory(destination.ParentDirectory):
                        return FileMoveStatus.DestinationDirectoryNotFound;
                }
            }

            // Not a result: the error is about the source if that could not be opened, and otherwise about where it was to be renamed to.
            throw GetException(error, sourceOpened ? destination : source);
        }

        /// <summary>
        /// Does the rename of a file, or of a directory if <paramref name="isDirectory"/> is set, and returns zero or the error that failed it: the
        /// error of opening the source if <paramref name="sourceOpened"/> is <see langword="false"/>, otherwise the error of renaming it through the
        /// handle.
        /// </summary>
        /// <remarks>
        /// <para>
        /// A directory is opened with <c>FILE_FLAG_BACKUP_SEMANTICS</c>, which opens a file as readily, and a path that ends with a separator opens a
        /// file too. So what was opened is asked whether it is a directory, and a file is not renamed: that is returned as <see
        /// cref="WindowsNative.Errors.DIRECTORY"/> with <paramref name="sourceOpened"/> not set. The new path of a directory is passed without its
        /// trailing separator, unless it is a root. A directory is renamed with <c>NtSetInformationFile</c>, which <c>SetFileInformationByHandle</c>
        /// calls for a file, so that the status of the rename is known: a pending delete of the directory that the source is moved into is returned
        /// as <see cref="WindowsNative.Errors.DELETE_PENDING"/> with <paramref name="sourceOpened"/> set, and not as access denied.</para>
        /// <para>
        /// Windows reports a source with a pending delete (one that was deleted and stays until the handles that are open on it are closed) as access
        /// denied. That is told apart here and returned as <see cref="WindowsNative.Errors.DELETE_PENDING"/>, which no Win32 function reports by itself.
        /// The status that says so cannot be had from the open that failed: <c>RtlGetLastNtStatus</c> gives what was last recorded for the thread, which
        /// is that open's status only as long as every way that it fails records one and nothing that the runtime does on the thread comes in between.
        /// So the source is opened once more in a way that returns its status (see <see cref="GetOpenStatus(string)"/>), and only a pending delete that this
        /// second look finds is reported as one. If it is that of a directory above the source (see <see cref="IsInDirectoryWithPendingDelete"/>), it is
        /// returned as <see cref="WindowsNative.Errors.PATH_NOT_FOUND"/>.</para>
        /// <para>
        /// The second look comes a moment later, and a pending delete seldom lasts that long: usually the file is gone by then. Then the source is
        /// opened again, which says what is not found (or opens a file that was created since). Anything else that the second look finds leaves the
        /// access denied error as it is.</para>
        /// </remarks>
        private static unsafe int MoveExclusive(IAbsolutePath.Impl source, IAbsolutePath destination, bool overwrite, bool isDirectory, out bool sourceOpened)
        {
            const int StackBufferSize = 1024;
            const int MaxOpenAttempts = 3;

            const FileShare Share = FileShare.Read | FileShare.Write;
            uint flags = isDirectory
                ? WindowsNative.FILE_FLAG_OPEN_REPARSE_POINT | WindowsNative.FILE_FLAG_BACKUP_SEMANTICS
                : WindowsNative.FILE_FLAG_OPEN_REPARSE_POINT;

            nint handle;
            int openError = 0;

            for (int attempt = 1; ; attempt++)
            {
                using (MediaInsertionPromptGuard.Enter())
                {
                    handle = WindowsNative.CreateFile(source.PathExport, WindowsNative.DELETE, Share, 0, WindowsNative.OPEN_EXISTING, flags, 0);

                    // Read before the guard is disposed, which sets the last error again.
                    if (handle is WindowsNative.INVALID_HANDLE_VALUE)
                        openError = Marshal.GetLastWin32Error();
                }

                if (handle is not WindowsNative.INVALID_HANDLE_VALUE || openError is not WindowsNative.Errors.ACCESS_DENIED)
                    break;

                int status = GetOpenStatus(source.PathExport);

                // A pending delete of a directory above the source is one of a directory that is not found.
                if (status is WindowsNative.STATUS_DELETE_PENDING)
                {
                    openError = IsInDirectoryWithPendingDelete(source) ? WindowsNative.Errors.PATH_NOT_FOUND : WindowsNative.Errors.DELETE_PENDING;
                    break;
                }

                // Only a file that has gone since is worth opening again, and not forever if files keep being deleted under this name.
                if (status is not (WindowsNative.STATUS_OBJECT_NAME_NOT_FOUND or WindowsNative.STATUS_OBJECT_PATH_NOT_FOUND) || attempt >= MaxOpenAttempts)
                    break;
            }

            sourceOpened = handle is not WindowsNative.INVALID_HANDLE_VALUE;

            if (!sourceOpened)
                return openError;

            if (isDirectory)
            {
                WindowsNative.FILE_ATTRIBUTE_TAG_INFO tagInfo;
                int typeError = 0;

                if (!WindowsNative.GetFileInformationByHandleEx(handle, WindowsNative.FileAttributeTagInfo, &tagInfo, (uint)sizeof(WindowsNative.FILE_ATTRIBUTE_TAG_INFO)))
                    typeError = Marshal.GetLastWin32Error();
                else if (!((FileAttributes)tagInfo.FileAttributes).HasAllFlags(FileAttributes.Directory))
                    typeError = WindowsNative.Errors.DIRECTORY;

                if (typeError is not 0)
                {
                    WindowsNative.CloseHandle(handle);
                    sourceOpened = false;

                    return typeError;
                }
            }

            // The new path follows the header, with a terminating null character. The export path is in the form that the rename accepts for any length.
            ReadOnlySpan<char> newPath = destination.PathExport;

            if (destination is IAbsoluteDirectoryPath { IsRoot: false })
                newPath = newPath[..^1];

            int size = sizeof(WindowsNative.FILE_RENAME_INFO) + (newPath.Length * sizeof(char));
            byte[]? rented = null;
            int renameError = 0;

            try
            {
                Span<byte> buffer = size <= StackBufferSize ? stackalloc byte[StackBufferSize] : (rented = ArrayPool<byte>.Shared.Rent(size));

                fixed (byte* bufferPtr = buffer)
                {
                    var info = (WindowsNative.FILE_RENAME_INFO*)bufferPtr;
                    info->ReplaceIfExists = overwrite ? 1u : 0u;
                    info->RootDirectory = 0;
                    info->FileNameLength = (uint)(newPath.Length * sizeof(char));

                    var fileName = new Span<char>(&info->FileName, newPath.Length + 1);
                    newPath.CopyTo(fileName);
                    fileName[newPath.Length] = '\0';

                    if (isDirectory)
                    {
                        // The system is asked directly, with the path under its own name for it (see GetOpenStatus), because the Win32 function
                        // reports a pending delete of the directory that the source is moved into as access denied, like a directory with something
                        // open in it. Every other status is the error that the Win32 function reports it as.
                        fileName[1] = '?';

                        WindowsNative.IO_STATUS_BLOCK ioStatus;
                        int status = WindowsNative.NtSetInformationFile(handle, &ioStatus, info, (uint)size, WindowsNative.FileRenameInformation);

                        if (status is WindowsNative.STATUS_DELETE_PENDING)
                            renameError = WindowsNative.Errors.DELETE_PENDING;
                        else if (status < 0)
                            renameError = (int)WindowsNative.RtlNtStatusToDosError(status);
                    }
                    else if (!WindowsNative.SetFileInformationByHandle(handle, WindowsNative.FileRenameInfo, info, (uint)size))
                    {
                        renameError = Marshal.GetLastWin32Error();
                    }
                }
            }
            finally
            {
                WindowsNative.CloseHandle(handle);

                if (rented is not null)
                    ArrayPool<byte>.Shared.Return(rented);
            }

            return renameError;
        }

        /// <summary>
        /// Gets the exception for a file or directory that was not moved because a handle is open on it that does not share deletion.
        /// </summary>
        public static IOException GetSourceInUseException(IAbsolutePath source) => GetException(WindowsNative.Errors.SHARING_VIOLATION, source);

        /// <summary>
        /// Gets the exception for a move that did not replace what is at the destination, which is the error of the rename that found it there.
        /// </summary>
        public static IOException GetDestinationExistsException(IAbsolutePath destination) => GetException(WindowsNative.Errors.ALREADY_EXISTS, destination);

        /// <summary>
        /// Gets the exception for a move that was not made because the destination is not on the device of the source, which is the error of the rename.
        /// </summary>
        public static IOException GetNotSameDeviceException(IAbsolutePath destination) => GetException(WindowsNative.Errors.NOT_SAME_DEVICE, destination);

        private static IOException GetException(int error, IAbsolutePath path)
        {
            // The system's message for the error. Elsewhere the number means something else, and only the errors that stand for results get here.
            string errorMessage = OperatingSystem.IsWindows()
                ? Marshal.GetPInvokeErrorMessage(error)
                : error switch {
                    WindowsNative.Errors.SHARING_VIOLATION => "The process cannot access the file because it is being used by another process.",
                    WindowsNative.Errors.ALREADY_EXISTS => "Cannot create a file when that file already exists.",
                    WindowsNative.Errors.NOT_SAME_DEVICE => "The system cannot move the file to a different disk drive.",
                    _ => $"Windows error {error}.",
                };

            string message = $"{errorMessage} Path: '{path.PathDisplay}'.";
            int hresult = unchecked((int)0x80070000) | error;

            return error switch {
                WindowsNative.Errors.ACCESS_DENIED => new UnauthorizedIOAccessException(message, hresult),
                WindowsNative.Errors.FILENAME_EXCED_RANGE => new PathTooLongException(message),
                _ => new IOException(message, hresult),
            };
        }
    }
}
