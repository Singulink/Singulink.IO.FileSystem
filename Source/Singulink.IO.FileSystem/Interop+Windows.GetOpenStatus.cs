using System.Buffers;
using System.Diagnostics;

namespace Singulink.IO;

internal static partial class Interop
{
    internal static partial class Windows
    {
        /// <summary>
        /// Tells apart a file whose deletion is pending, after a Win32 function denied access to it: throws the exception that <see
        /// cref="GetDeletePendingException"/> gets if the deletion is pending, and returns whether the file has gone since, in which case the call that
        /// was denied is worth making again. Returns <see langword="false"/> for anything else, which leaves the access denied error as it is.
        /// </summary>
        /// <remarks>
        /// Only to be called once access was denied: it opens the file once more (see <see cref="GetOpenStatus(string)"/>).
        /// </remarks>
        public static bool IsGoneOrThrowIfDeletePending(IAbsoluteFilePath file)
        {
            if (IsDeletePending(file, out bool isGone))
                throw IsInDirectoryWithPendingDelete(file) ? Ex.NotFound(file.ParentDirectory) : GetDeletePendingException(file);

            return isGone;
        }

        /// <summary>
        /// Returns whether a path that access was denied to is in a directory whose deletion is pending, as <see cref="IsInDirectoryWithPendingDelete"/>
        /// does, after first opening the path to see whether a pending delete is what denied it. Nothing is allocated.
        /// </summary>
        public static bool IsDeniedInDirectoryWithPendingDelete(IAbsolutePath path)
        {
            return GetOpenStatus(path.PathExport) is WindowsNative.STATUS_DELETE_PENDING && IsInDirectoryWithPendingDelete(path);
        }

        /// <summary>
        /// Returns whether the pending delete that an open of a path found is that of its parent directory or of a directory above it, rather than that
        /// of the entry at the path. Nothing is allocated.
        /// </summary>
        /// <remarks>
        /// Windows reports every path in a directory whose deletion is pending as pending itself, and the same for a path that goes through a missing
        /// directory below it. So the parent directory is opened, following links as the path does: if that is pending as well, it is a directory
        /// above the entry that is being deleted. A directory is only deleted while it is empty, so nothing is in it, and the path is one in a
        /// directory that is not found. Only to be called once an open of the path found a pending delete.
        /// </remarks>
        public static bool IsInDirectoryWithPendingDelete(IAbsolutePath path)
        {
            ReadOnlySpan<char> exportPath = path.PathExport;

            // The path of a directory ends with a separator, and a root has no parent directory.
            if (path is IAbsoluteDirectoryPath dir)
            {
                if (dir.IsRoot)
                    return false;

                exportPath = exportPath[..^1];
            }

            var parent = exportPath[..(exportPath.LastIndexOf('\\') + 1)];
            return GetOpenStatus(parent, WindowsNative.FILE_READ_ATTRIBUTES, 0) is WindowsNative.STATUS_DELETE_PENDING;
        }

        /// <summary>
        /// Tells apart a file whose deletion is pending, after a Win32 function denied access to it, as <see cref="IsGoneOrThrowIfDeletePending"/> does,
        /// and returns that instead of throwing. Whether the file has gone since is returned in <paramref name="isGone"/>.
        /// </summary>
        public static bool IsDeletePending(IAbsoluteFilePath file, out bool isGone)
        {
            int status = GetOpenStatus(file.PathExport);
            isGone = status is WindowsNative.STATUS_OBJECT_NAME_NOT_FOUND or WindowsNative.STATUS_OBJECT_PATH_NOT_FOUND;

            return status is WindowsNative.STATUS_DELETE_PENDING;
        }

        /// <summary>
        /// Returns whether the entry at the path is one whose deletion is pending and is not a directory, after a Win32 function denied access to it.
        /// Nothing is allocated.
        /// </summary>
        /// <remarks>
        /// An entry whose deletion is pending cannot be opened, so the open only says that it is pending and not what it is. Its directory still lists
        /// it with its attributes, which is where a directory is told apart: that is a path that points to a directory, whatever is happening to it. If
        /// the entry is no longer listed, its deletion has completed since the open, and it is taken for the file that the open found.
        /// </remarks>
        public static unsafe bool IsFileWithPendingDelete(IAbsoluteFilePath file)
        {
            if (GetOpenStatus(file.PathExport) is not WindowsNative.STATUS_DELETE_PENDING)
                return false;

            byte* data = stackalloc byte[WindowsNative.WIN32_FIND_DATA_SIZE];
            nint handle;

            using (MediaInsertionPromptGuard.Enter())
                handle = WindowsNative.FindFirstFile(file.PathExport, data);

            if (handle is WindowsNative.INVALID_HANDLE_VALUE)
                return true;

            WindowsNative.FindClose(handle);

            return !((FileAttributes)(*(int*)data)).HasAllFlags(FileAttributes.Directory);
        }

        /// <summary>
        /// Gets the exception for a file that cannot be used because it is being deleted, which is the only place that builds it. As with a sharing
        /// violation, it is the handles that others have open on the file that keep it from being used, so it derives from <see cref="IOException"/> and
        /// has the <see cref="Exception.HResult"/> of a sharing violation, with a type and a message that say what is the case. A directory whose
        /// deletion is pending gets the same exception, with a message that says that it is one.
        /// </summary>
        public static FileDeletePendingException GetDeletePendingException(IAbsolutePath path)
        {
            string kind = path is IAbsoluteDirectoryPath ? "directory" : "file";
            string message = $"The {kind} '{path.PathDisplay}' is being deleted: it stays until the handles that are open on it are closed.";
            return new FileDeletePendingException(message, unchecked((int)0x80070000) | WindowsNative.Errors.SHARING_VIOLATION);
        }

        /// <summary>
        /// Opens the entry at an export path for nothing but reading its attributes, closes it again, and returns the <c>NTSTATUS</c> of the open, which
        /// is negative if it failed. Nothing is allocated.
        /// </summary>
        /// <remarks>
        /// <para>
        /// The Win32 functions turn several unrelated statuses into access denied, most notably <see cref="WindowsNative.STATUS_DELETE_PENDING"/>: a file
        /// that was deleted and stays until the handles that are open on it are closed. This asks the system directly, so the status is the one of this
        /// very open and not one that was recorded for the thread by some earlier call (which is what <c>RtlGetLastNtStatus</c> gives).</para>
        /// <para>
        /// The open asks for no access to the data and shares everything, so it conflicts with no other handle, and it opens a reparse point as itself
        /// and a directory as readily as a file.</para>
        /// </remarks>
        public static int GetOpenStatus(string exportPath)
        {
            return GetOpenStatus(exportPath, WindowsNative.FILE_READ_ATTRIBUTES, WindowsNative.FILE_OPEN_REPARSE_POINT);
        }

        /// <summary>
        /// Opens the entry at an export path, or at a part of one that ends where a name does, for the given access, closes it again, and returns the
        /// <c>NTSTATUS</c> of the open, which is negative if it failed. Nothing is allocated.
        /// </summary>
        /// <remarks>
        /// The open shares everything, so access that is only to the entry itself and not to its data (reading its attributes, or the right to add a
        /// directory to a directory) conflicts with no other handle. With no options a reparse point is followed, as it is where a path goes through
        /// it.
        /// </remarks>
        public static unsafe int GetOpenStatus(ReadOnlySpan<char> exportPath, uint access, uint options)
        {
            const int StackBufferSize = 512;

            Debug.Assert(exportPath.StartsWith(@"\\?\", StringComparison.Ordinal), "not an export path");

            // The length of the name is passed in bytes in 16 bits.
            if (exportPath.Length > ushort.MaxValue / sizeof(char))
                return WindowsNative.STATUS_NAME_TOO_LONG;

            char[]? rented = null;

            try
            {
                Span<char> buffer = exportPath.Length <= StackBufferSize
                    ? stackalloc char[StackBufferSize]
                    : (rented = ArrayPool<char>.Shared.Rent(exportPath.Length));

                // An export path (\\?\C:\... or \\?\UNC\...) is passed on as it is by the Win32 functions, with its prefix replaced by the one of the
                // system's own name for the same thing (\??\).
                exportPath.CopyTo(buffer);
                buffer[1] = '?';

                fixed (char* bufferPtr = buffer)
                {
                    WindowsNative.UNICODE_STRING name;
                    name.Length = name.MaximumLength = (ushort)(exportPath.Length * sizeof(char));
                    name.Buffer = bufferPtr;

                    WindowsNative.OBJECT_ATTRIBUTES attributes = default;
                    attributes.Length = (uint)sizeof(WindowsNative.OBJECT_ATTRIBUTES);
                    attributes.ObjectName = &name;
                    attributes.Attributes = WindowsNative.OBJ_CASE_INSENSITIVE;

                    const FileShare Share = FileShare.ReadWrite | FileShare.Delete;

                    WindowsNative.IO_STATUS_BLOCK ioStatus;
                    nint handle;
                    int status;

                    using (MediaInsertionPromptGuard.Enter())
                        status = WindowsNative.NtOpenFile(&handle, access, &attributes, &ioStatus, Share, options);

                    if (status >= 0)
                        WindowsNative.CloseHandle(handle);

                    return status;
                }
            }
            finally
            {
                if (rented is not null)
                    ArrayPool<char>.Shared.Return(rented);
            }
        }
    }
}
