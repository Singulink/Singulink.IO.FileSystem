using System.Runtime.InteropServices;

namespace Singulink.IO;

internal static partial class Interop
{
    internal static partial class Unix
    {
        /// <summary>
        /// Creates a new, empty file and returns a result instead of throwing where something exists at its path or its directory was not found.
        /// Nothing is allocated, and nothing is looked up after the creation: its error says which of the two it is.
        /// </summary>
        /// <remarks>
        /// <para>
        /// The file is created through <c>fopen</c> with the mode <c>wx</c>, which is <c>open</c> with <c>O_WRONLY</c>, <c>O_CREAT</c> and
        /// <c>O_EXCL</c>: the file is created only if nothing has its name, as one operation, so of several parties that create the same file at the
        /// same time, one creates it and the others are told that it exists. A link at the path is something that exists, whether or not its target
        /// does, and is not followed. The stream is closed at once. <c>open</c> itself is not called because it takes the permissions of the new file
        /// as a variadic argument (see <see cref="UnixNative.FOpen"/>). The <c>x</c> is part of C11 and is what glibc, musl, bionic and the C
        /// libraries of the BSDs and of Apple platforms read it as. The <c>e</c> that follows it asks for close-on-exec where the C library knows
        /// it, and is ignored where it does not: the descriptor is closed right away either way.</para>
        /// <para>
        /// Something at the path fails the creation with <c>EEXIST</c>, be it a file, a directory or a link. A parent directory that is missing fails
        /// it with <c>ENOENT</c>, and a file in the way of a directory with <c>ENOTDIR</c>. Unlike a rename or a delete, a creation does not fail
        /// that way for the file itself, which is not supposed to be there, so both are the directory and nothing has to be looked up.</para>
        /// </remarks>
        public static unsafe FileCreateStatus TryCreateNewFile(IAbsoluteFilePath.Impl file)
        {
            string path = file.PathExport;

            fixed (byte* mode = "wxe\0"u8)
            {
                while (true)
                {
                    nint stream = UnixNative.FOpen(path, mode);

                    if (stream is not 0)
                    {
                        // Nothing was written, so there is nothing that closing the stream could fail to write.
                        _ = UnixNative.FClose(stream);
                        return FileCreateStatus.Created;
                    }

                    int errno = Marshal.GetLastPInvokeError();

                    if (errno is UnixNative.Errors.EINTR)
                        continue;

                    if (errno is UnixNative.Errors.EEXIST or UnixNative.Errors.EISDIR)
                        return FileCreateStatus.AlreadyExists;

                    if (errno is UnixNative.Errors.ENOENT or UnixNative.Errors.ENOTDIR)
                        return FileCreateStatus.DirectoryNotFound;

                    string message = $"Failed to create file '{file.PathDisplay}': fopen failed with error {errno} ({Marshal.GetPInvokeErrorMessage(errno)}).";

                    if (errno is UnixNative.Errors.EACCES or UnixNative.Errors.EPERM)
                        throw new UnauthorizedIOAccessException(message, errno);

                    if (errno == UnixNative.Errors.ENAMETOOLONG)
                        throw new PathTooLongException(message);

                    throw new IOException(message, errno);
                }
            }
        }

        /// <summary>
        /// Gets the exception for a file that was not created because something exists at its path: the one that <see cref="File.OpenHandle"/> throws
        /// for a file that exists when it is to create a new one, which is what <see cref="IAbsoluteFilePath.OpenHandle"/> throws.
        /// </summary>
        public static IOException GetFileExistsException(IAbsoluteFilePath file)
        {
            return new IOException($"The file '{file.PathExport}' already exists.", UnixNative.Errors.EEXIST);
        }
    }
}
