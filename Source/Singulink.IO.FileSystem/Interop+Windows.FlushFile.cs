using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Singulink.IO;

internal static partial class Interop
{
    internal static partial class Windows
    {
        /// <summary>
        /// Flushes a file to disk through an open handle, throwing for every error. <see cref="RandomAccess.FlushToDisk"/> is not used: on Windows it ignores
        /// the access denied error of a handle without write access and returns without flushing.
        /// </summary>
        /// <param name="handle">An open handle to the file that the caller has validated.</param>
        /// <param name="file">The path of the file for the message of an exception, or <see langword="null"/> if it is not known.</param>
        public static void FlushFile(SafeFileHandle handle, IAbsoluteFilePath.Impl? file)
        {
            if (WindowsNative.FlushFileBuffers(handle))
                return;

            int error = Marshal.GetLastWin32Error();
            var win32Ex = new Win32Exception(error);
            string name = file is null ? "file" : $"file '{file.PathDisplay}'";
            string message = $"Failed to flush {name} to disk: FlushFileBuffers failed with error {error} ({win32Ex.Message}).";

            if (error is WindowsNative.Errors.ACCESS_DENIED)
                throw new UnauthorizedIOAccessException(message, win32Ex);

            throw new IOException(message, win32Ex);
        }
    }
}
