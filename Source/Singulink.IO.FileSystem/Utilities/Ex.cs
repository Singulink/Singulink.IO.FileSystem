namespace Singulink.IO.Utilities;

internal static class Ex
{
    public static DirectoryNotFoundException NotFound(IAbsoluteDirectoryPath dir)
    {
        return new DirectoryNotFoundException($"Could not find directory '{dir.PathDisplay}'.");
    }

    public static FileNotFoundException NotFound(IAbsoluteFilePath file)
    {
        return new FileNotFoundException($"Could not find file '{file.PathDisplay}'.", file.PathDisplay);
    }

    public static IOException FileIsDir(IAbsolutePath file)
    {
        return new IOException($"The path '{file.PathDisplay}' points to a directory, not a file.");
    }

    public static IOException DirIsFile(IAbsolutePath dir)
    {
        return new IOException($"The path '{dir.PathDisplay}' points to a file, not a directory.");
    }

    public static IOException DirMovedIntoItself(IAbsoluteDirectoryPath dir, IAbsoluteDirectoryPath destination)
    {
        return new IOException($"The directory '{dir.PathDisplay}' cannot be moved to '{destination.PathDisplay}', which is in the directory itself.");
    }

    public static UnauthorizedIOAccessException Convert(UnauthorizedAccessException ex)
    {
        return new UnauthorizedIOAccessException(ex.Message, ex);
    }

    /// <summary>
    /// Converts access denied to a path, which Windows also reports for a path in a directory whose deletion is pending: that gets the exception for a
    /// path that is not found instead (see <see cref="Interop.Windows.IsInDirectoryWithPendingDelete"/>). Only to be called once access was denied.
    /// </summary>
    public static Exception Convert(UnauthorizedAccessException ex, IAbsolutePath path)
    {
        if (path.PathFormat == PathFormat.Windows && Interop.Windows.IsDeniedInDirectoryWithPendingDelete(path))
            return path is IAbsoluteDirectoryPath dir ? NotFound(dir) : NotFound((IAbsoluteFilePath)path);

        return Convert(ex);
    }
}
