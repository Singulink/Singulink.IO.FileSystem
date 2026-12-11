using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

#pragma warning disable SA1310 // Field names should not contain underscore

namespace Singulink.IO;

internal static partial class Interop
{
    private static class WindowsNative
    {
        public const uint SEM_FAILCRITICALERRORS = 0x0001;
        public const int INVALID_FILE_ATTRIBUTES = -1;
        public const nint INVALID_HANDLE_VALUE = -1;

        public const uint DELETE = 0x00010000;
        public const uint GENERIC_WRITE = 0x40000000;
        public const uint CREATE_NEW = 1;
        public const uint OPEN_EXISTING = 3;
        public const uint FILE_ATTRIBUTE_NORMAL = 0x00000080;
        public const uint FILE_FLAG_OPEN_REPARSE_POINT = 0x00200000;

        /// <summary>
        /// The <see cref="CreateFile"/> flag that a directory is opened with.
        /// </summary>
        public const uint FILE_FLAG_BACKUP_SEMANTICS = 0x02000000;

        public const uint FILE_READ_ATTRIBUTES = 0x0080;

        /// <summary>
        /// The right to create a directory in a directory, which moving a directory into it needs.
        /// </summary>
        public const uint FILE_ADD_SUBDIRECTORY = 0x0004;

        /// <summary>
        /// The <see cref="NtOpenFile"/> option that opens a reparse point as itself. The same value as <see cref="FILE_FLAG_OPEN_REPARSE_POINT"/>.
        /// </summary>
        public const uint FILE_OPEN_REPARSE_POINT = 0x00200000;

        /// <summary>
        /// The <see cref="OBJECT_ATTRIBUTES"/> attribute that matches names without regard to case, as the Win32 functions do.
        /// </summary>
        public const uint OBJ_CASE_INSENSITIVE = 0x40;

        public const int STATUS_ACCESS_DENIED = unchecked((int)0xC0000022);
        public const int STATUS_OBJECT_NAME_NOT_FOUND = unchecked((int)0xC0000034);
        public const int STATUS_OBJECT_PATH_NOT_FOUND = unchecked((int)0xC000003A);

        /// <summary>
        /// The status of opening a file that was deleted and stays until the handles that are open on it are closed. The Win32 functions report it as
        /// <see cref="Errors.ACCESS_DENIED"/>.
        /// </summary>
        public const int STATUS_DELETE_PENDING = unchecked((int)0xC0000056);

        public const int STATUS_NAME_TOO_LONG = unchecked((int)0xC0000106);

        /// <summary>
        /// The <c>FILE_INFO_BY_HANDLE_CLASS</c> value that <see cref="FILE_RENAME_INFO"/> is passed with.
        /// </summary>
        public const int FileRenameInfo = 3;

        /// <summary>
        /// The <c>FILE_INFORMATION_CLASS</c> value that <see cref="FILE_RENAME_INFO"/> is passed to <see cref="NtSetInformationFile"/> with, which is the
        /// same information under the name <c>FILE_RENAME_INFORMATION</c>.
        /// </summary>
        public const int FileRenameInformation = 10;

        /// <summary>
        /// The <c>FILE_INFO_BY_HANDLE_CLASS</c> value that <see cref="FILE_ATTRIBUTE_TAG_INFO"/> is read with.
        /// </summary>
        public const int FileAttributeTagInfo = 9;

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool SetThreadErrorMode(uint dwNewMode, out uint lpOldMode);

        /// <summary>
        /// Returns <see cref="INVALID_HANDLE_VALUE"/> if it fails.
        /// </summary>
        [DllImport("kernel32.dll", EntryPoint = "CreateFileW", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern nint CreateFile(string lpFileName, uint dwDesiredAccess, FileShare dwShareMode, nint lpSecurityAttributes, uint dwCreationDisposition, uint dwFlagsAndAttributes, nint hTemplateFile);

        [DllImport("kernel32.dll", EntryPoint = "DeleteFileW", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool DeleteFile(string lpFileName);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern unsafe bool SetFileInformationByHandle(nint hFile, int fileInformationClass, void* lpFileInformation, uint dwBufferSize);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern unsafe bool GetFileInformationByHandleEx(nint hFile, int fileInformationClass, void* lpFileInformation, uint dwBufferSize);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool CloseHandle(nint hObject);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool FlushFileBuffers(SafeFileHandle hFile);

        /// <summary>
        /// The size in bytes of <c>WIN32_FIND_DATAW</c>, which starts with the attributes of the entry.
        /// </summary>
        public const int WIN32_FIND_DATA_SIZE = 592;

        // Finds the entry with the given name in its directory, which also finds one that can no longer be opened because its deletion is pending. The
        // data is a buffer of WIN32_FIND_DATA_SIZE bytes. Returns INVALID_HANDLE_VALUE if nothing is found, otherwise a handle for FindClose.
        [DllImport("kernel32.dll", EntryPoint = "FindFirstFileW", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern unsafe nint FindFirstFile(string lpFileName, void* lpFindFileData);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool FindClose(nint hFindFile);

        /// <summary>
        /// Returns the <c>NTSTATUS</c> of the open itself, which is negative if it failed.
        /// </summary>
        [DllImport("ntdll.dll")]
        public static extern unsafe int NtOpenFile(
            nint* fileHandle, uint desiredAccess, OBJECT_ATTRIBUTES* objectAttributes, IO_STATUS_BLOCK* ioStatusBlock, FileShare shareAccess, uint openOptions);

        /// <summary>
        /// Returns the <c>NTSTATUS</c> of the change itself, which is negative if it failed. A path in the information is one of the system itself
        /// (<c>\??\</c>), which the Win32 function that does the same converts a path to.
        /// </summary>
        [DllImport("ntdll.dll")]
        public static extern unsafe int NtSetInformationFile(nint fileHandle, IO_STATUS_BLOCK* ioStatusBlock, void* fileInformation, uint length, int fileInformationClass);

        /// <summary>
        /// Gets the Win32 error that the Win32 functions report a status as.
        /// </summary>
        [DllImport("ntdll.dll")]
        public static extern uint RtlNtStatusToDosError(int status);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GetDiskFreeSpaceEx(string lpDirectoryName, out long lpFreeBytesAvailable, out long lpTotalNumberOfBytes, out long lpTotalNumberOfFreeBytes);

        /// <summary>
        /// Returns <see cref="INVALID_FILE_ATTRIBUTES"/> if it fails.
        /// </summary>
        [DllImport("kernel32.dll", EntryPoint = "GetFileAttributesW", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern int GetFileAttributes(string lpFileName);

        /// <summary>
        /// A trailing backslash is required.
        /// </summary>
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        public static extern DriveType GetDriveType(string lpRootPathName);

        /// <summary>
        /// A trailing backslash is required.
        /// </summary>
        [DllImport("kernel32.dll", EntryPoint = "GetVolumeInformation", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern unsafe bool GetVolumeInformation(string drive, char* volumeName, int volumeNameBufLen, int* volSerialNumber, int* maxFileNameLen, out int fileSystemFlags, char* fileSystemName, int fileSystemNameBufLen);

        /// <summary>
        /// The header of the information that a file is renamed with, which the new path follows from <see cref="FileName"/> on.
        /// </summary>
        [StructLayout(LayoutKind.Sequential)]
        public struct FILE_RENAME_INFO
        {
            /// <summary>
            /// A <c>BOOLEAN</c> in a union with the flags of <c>FileRenameInfoEx</c>, so it takes four bytes.
            /// </summary>
            public uint ReplaceIfExists;

            public nint RootDirectory;

            /// <summary>
            /// The length of the new path in bytes, without its terminating null character.
            /// </summary>
            public uint FileNameLength;

            public char FileName;
        }

        /// <summary>
        /// The attributes of an open file or directory, and the tag of its reparse point if it is one.
        /// </summary>
        [StructLayout(LayoutKind.Sequential)]
        public struct FILE_ATTRIBUTE_TAG_INFO
        {
            public uint FileAttributes;
            public uint ReparseTag;
        }

        /// <summary>
        /// A string that is counted and not terminated, with its lengths in bytes.
        /// </summary>
        [StructLayout(LayoutKind.Sequential)]
        public unsafe struct UNICODE_STRING
        {
            public ushort Length;
            public ushort MaximumLength;
            public char* Buffer;
        }

        [StructLayout(LayoutKind.Sequential)]
        public unsafe struct OBJECT_ATTRIBUTES
        {
            public uint Length;
            public nint RootDirectory;
            public UNICODE_STRING* ObjectName;
            public uint Attributes;
            public void* SecurityDescriptor;
            public void* SecurityQualityOfService;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct IO_STATUS_BLOCK
        {
            public nint Status;
            public nint Information;
        }

        internal static class Errors
        {
            public const int FILE_NOT_FOUND = 0x2;
            public const int PATH_NOT_FOUND = 0x3;
            public const int ACCESS_DENIED = 0x5;
            public const int INVALID_DRIVE = 0xF;
            public const int NOT_SAME_DEVICE = 0x11;
            public const int SHARING_VIOLATION = 0x20;
            public const int BAD_NETPATH = 0x35;
            public const int BAD_NET_NAME = 0x43;
            public const int FILE_EXISTS = 0x50;
            public const int INVALID_PARAMETER = 0x57;
            public const int INVALID_NAME = 0x7B;
            public const int DIR_NOT_ROOT = 0x90;
            public const int ALREADY_EXISTS = 0xB7;
            public const int FILENAME_EXCED_RANGE = 0xCE;

            /// <summary>
            /// The error for a path that does not point to a directory where one is required.
            /// </summary>
            public const int DIRECTORY = 0x10B;

            /// <summary>
            /// The error that says what <see cref="STATUS_DELETE_PENDING"/> means. No Win32 function reports it for that status, so it only comes from
            /// this library's own check.
            /// </summary>
            public const int DELETE_PENDING = 0x12F;
        }
    }
}
