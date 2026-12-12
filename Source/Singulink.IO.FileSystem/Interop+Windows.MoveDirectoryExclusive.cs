namespace Singulink.IO;

internal static partial class Interop
{
    internal static partial class Windows
    {
        /// <summary>
        /// Renames a directory as <see cref="TryMoveFileExclusive"/> renames a file: through a handle that keeps every other rename and deletion of it
        /// out for as long as it is open, and without ever replacing what is at the destination. Returns a result instead of throwing where something
        /// was not found, the destination exists, the move requires a copy, the directory or something in it is in use or its deletion is pending, and
        /// allocates nothing for those results.
        /// </summary>
        /// <remarks>
        /// <para>
        /// What is not found when the directory is opened is the directory (a file that is not found) or its parent directory (a path that is not
        /// found), and what is not found when it is renamed is the parent directory of the destination. A sharing violation on the open means that a
        /// handle is open on the directory itself without sharing deletion, as the handle of another move of this kind is, and as the handle is that
        /// a process holds on its current directory.</para>
        /// <para>
        /// Windows does not rename a directory while a file or a directory in it is open, at any depth and whatever that handle shares, and reports
        /// that as access denied (<c>STATUS_ACCESS_DENIED</c>, with <c>FileRenameInformationEx</c> and its POSIX semantics as well). That status is
        /// taken from the rename itself, so it is not the access denied that the Win32 functions make of other statuses, such as that of a pending
        /// delete of the directory that the source is moved into, which is reported as a directory that is not found. What else denies a
        /// rename is a right that the caller does not have. The right to delete the directory was granted when it was opened, and what the rename
        /// needs beside it is the right to add a directory to the parent directory of the destination. So that parent directory is opened for that
        /// right alone, which conflicts with no other handle (see <see cref="GetOpenStatus(ReadOnlySpan{char}, uint, uint)"/>). If it opens, neither
        /// right is what was denied, and the result is that the directory is in use. If it is not there or is being deleted, or a directory above it
        /// is, the result is that it is not found. Otherwise the access
        /// denied error is thrown as it is. Unlike the other results this one is concluded and not observed: nothing that Windows offers says that
        /// a handle is open in a directory. Something else that denies the rename with both rights granted, such as a file system filter, is
        /// reported as in use too, and so is a right that was denied at the moment of the rename and is granted a moment later.</para>
        /// <para>
        /// The rename opens the parent directory of the destination before it looks for open handles, so a directory that is moved into a directory
        /// in itself is denied the same way, by a handle of its own, or fails as an invalid parameter if it is moved into itself. That is not a
        /// result, and it is told apart by the paths: see <see cref="IsInside"/>.</para>
        /// </remarks>
        public static DirectoryMoveStatus TryMoveDirectoryExclusive(IAbsoluteDirectoryPath.Impl source, IAbsoluteDirectoryPath destination)
        {
            int error = MoveExclusive(source, destination, overwrite: false, isDirectory: true, out bool sourceOpened);

            if (error is 0)
                return DirectoryMoveStatus.Moved;

            if (!sourceOpened)
            {
                switch (error)
                {
                    case WindowsNative.Errors.FILE_NOT_FOUND:
                        return DirectoryMoveStatus.SourceNotFound;
                    case WindowsNative.Errors.PATH_NOT_FOUND:
                        return DirectoryMoveStatus.SourceParentNotFound;
                    case WindowsNative.Errors.SHARING_VIOLATION:
                        return DirectoryMoveStatus.SourceInUse;
                    case WindowsNative.Errors.DELETE_PENDING:
                        return DirectoryMoveStatus.SourceDeletePending;
                    case WindowsNative.Errors.DIRECTORY:
                        throw Ex.DirIsFile(source);
                }
            }
            else
            {
                // A root is not a name that a directory can be given, and what the rename says to one depends on where it is (an invalid name on the
                // volume of the source). It is a directory that exists, if it does.
                if (destination.IsRoot && IsExistingDirectory(destination))
                    return DirectoryMoveStatus.DestinationExists;

                switch (error)
                {
                    case WindowsNative.Errors.FILE_NOT_FOUND or WindowsNative.Errors.PATH_NOT_FOUND:
                        return DirectoryMoveStatus.DestinationParentNotFound;
                    case WindowsNative.Errors.ALREADY_EXISTS or WindowsNative.Errors.FILE_EXISTS:
                        return DirectoryMoveStatus.DestinationExists;

                    // A network path is on another device before the directory that the source was to be moved into is looked for, so it is looked up
                    // (see TryMoveFileExclusive).
                    case WindowsNative.Errors.NOT_SAME_DEVICE:
                        return destination.ParentDirectory is { } destinationParent && !IsExistingDirectory(destinationParent)
                            ? DirectoryMoveStatus.DestinationParentNotFound
                            : DirectoryMoveStatus.RequiresCopy;

                    case WindowsNative.Errors.ACCESS_DENIED or WindowsNative.Errors.INVALID_PARAMETER when IsInside(destination, source):
                        throw Ex.DirMovedIntoItself(source, destination);

                    // Some versions of Windows (Windows Server 2025) fail the rename as an invalid parameter where a file has the name of the directory
                    // that the source was to be moved into. So that directory is looked at, and it is the result if it is not there.
                    case WindowsNative.Errors.INVALID_PARAMETER when destination.ParentDirectory is { } parent && !IsExistingDirectory(parent):
                        return DirectoryMoveStatus.DestinationParentNotFound;

                    case WindowsNative.Errors.ACCESS_DENIED:
                        int status = GetAddDirectoryToParentStatus(destination);

                        if (status >= 0)
                            return DirectoryMoveStatus.SourceInUse;

                        // A pending delete of that directory, or of one above it, is a directory that is not found.
                        if (status is WindowsNative.STATUS_OBJECT_NAME_NOT_FOUND or WindowsNative.STATUS_OBJECT_PATH_NOT_FOUND
                            or WindowsNative.STATUS_DELETE_PENDING)
                            return DirectoryMoveStatus.DestinationParentNotFound;

                        break;

                    // The directory that the source was to be moved into is being deleted, which is a directory that is not found.
                    case WindowsNative.Errors.DELETE_PENDING:
                        return DirectoryMoveStatus.DestinationParentNotFound;
                }
            }

            // Not a result: the error is about the source if that could not be opened, and otherwise about where it was to be renamed to.
            throw GetException(error, sourceOpened ? destination : source);
        }

        /// <summary>
        /// Returns whether the path of a directory is in the directory of another path, going by the paths alone, without regard to case.
        /// </summary>
        /// <remarks>
        /// Only to explain a rename that failed. A path that goes through a link can be in a directory without its path saying so, and the other
        /// way around, which is why a move is not refused for this before it is tried.
        /// </remarks>
        private static bool IsInside(IAbsoluteDirectoryPath path, IAbsoluteDirectoryPath.Impl dir)
        {
            // Both end with a separator, so a path that starts with the other one is in it or is the same.
            return path.PathExport.Length > dir.PathExport.Length && path.PathExport.StartsWith(dir.PathExport, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Opens the parent directory of the path of a directory for the right to add a directory to it, following links, and returns the status of
        /// that open, which is negative if it failed (see <see cref="GetOpenStatus(ReadOnlySpan{char}, uint, uint)"/>). Nothing is allocated.
        /// </summary>
        private static int GetAddDirectoryToParentStatus(IAbsoluteDirectoryPath dir)
        {
            // A root has no parent directory, and nothing can be moved to it.
            if (dir.IsRoot)
                return WindowsNative.STATUS_ACCESS_DENIED;

            // The path ends with a separator, and so does the path of its parent directory: everything up to the name.
            ReadOnlySpan<char> path = dir.PathExport.AsSpan()[..^1];
            var parent = path[..(path.LastIndexOf('\\') + 1)];

            return GetOpenStatus(parent, WindowsNative.FILE_ADD_SUBDIRECTORY, 0);
        }
    }
}
