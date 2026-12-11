using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Microsoft.Win32.SafeHandles;

namespace Singulink.IO;

/// <summary>
/// Contains methods for parsing file paths, working with special files and flushing open file handles to disk.
/// </summary>
public static class FilePath
{
    #region File Parsing

    /// <summary>
    /// Parses an absolute or relative file path using the specified options and the current platform's format.
    /// </summary>
    /// <param name="path">A file path.</param>
    /// <param name="options">Specifies the path parsing options.</param>
    public static IFilePath Parse(ReadOnlySpan<char> path, PathOptions options = PathOptions.NoUnfriendlyNames)
    {
        return Parse(path, PathFormat.Current, options);
    }

    /// <summary>
    /// Parses an absolute or relative file path using the specified format and options.
    /// </summary>
    /// <param name="path">A file path.</param>
    /// <param name="format">The path's format.</param>
    /// <param name="options">Specifies the path parsing options.</param>
    public static IFilePath Parse(ReadOnlySpan<char> path, PathFormat format, PathOptions options = PathOptions.NoUnfriendlyNames)
    {
        if (format.GetPathKind(path) == PathKind.Absolute)
            return ParseAbsolute(path, format, options);

        return ParseRelative(path, format, options);
    }

    /// <summary>
    /// Attempts to parse an absolute or relative file path using the <see cref="PathOptions.NoUnfriendlyNames"/> option and the current platform's format.
    /// </summary>
    /// <param name="path">A file path.</param>
    /// <param name="result">When this method returns, contains the parsed path if parsing succeeded, otherwise <see langword="null"/>.</param>
    /// <returns><see langword="true"/> if the path was parsed successfully, otherwise <see langword="false"/>.</returns>
    public static bool TryParse(ReadOnlySpan<char> path, [NotNullWhen(true)] out IFilePath? result)
    {
        return TryParse(path, PathFormat.Current, PathOptions.NoUnfriendlyNames, out result);
    }

    /// <summary>
    /// Attempts to parse an absolute or relative file path using the specified format and the <see cref="PathOptions.NoUnfriendlyNames"/> option.
    /// </summary>
    /// <param name="path">A file path.</param>
    /// <param name="format">The path's format.</param>
    /// <param name="result">When this method returns, contains the parsed path if parsing succeeded, otherwise <see langword="null"/>.</param>
    /// <returns><see langword="true"/> if the path was parsed successfully, otherwise <see langword="false"/>.</returns>
    public static bool TryParse(ReadOnlySpan<char> path, PathFormat format, [NotNullWhen(true)] out IFilePath? result)
    {
        return TryParse(path, format, PathOptions.NoUnfriendlyNames, out result);
    }

    /// <summary>
    /// Attempts to parse an absolute or relative file path using the specified options and the current platform's format.
    /// </summary>
    /// <param name="path">A file path.</param>
    /// <param name="options">Specifies the path parsing options.</param>
    /// <param name="result">When this method returns, contains the parsed path if parsing succeeded, otherwise <see langword="null"/>.</param>
    /// <returns><see langword="true"/> if the path was parsed successfully, otherwise <see langword="false"/>.</returns>
    public static bool TryParse(ReadOnlySpan<char> path, PathOptions options, [NotNullWhen(true)] out IFilePath? result)
    {
        return TryParse(path, PathFormat.Current, options, out result);
    }

    /// <summary>
    /// Attempts to parse an absolute or relative file path using the specified format and options.
    /// </summary>
    /// <param name="path">A file path.</param>
    /// <param name="format">The path's format.</param>
    /// <param name="options">Specifies the path parsing options.</param>
    /// <param name="result">When this method returns, contains the parsed path if parsing succeeded, otherwise <see langword="null"/>.</param>
    /// <returns><see langword="true"/> if the path was parsed successfully, otherwise <see langword="false"/>.</returns>
    public static bool TryParse(ReadOnlySpan<char> path, PathFormat format, PathOptions options, [NotNullWhen(true)] out IFilePath? result)
    {
        if (format.GetPathKind(path) == PathKind.Absolute)
        {
            result = TryParseAbsolute(path, format, options, out var absolutePath) ? absolutePath : null;
            return result is not null;
        }

        result = TryParseRelative(path, format, options, out var relativePath) ? relativePath : null;
        return result is not null;
    }

    #endregion

    #region Absolute File Parsing

    /// <summary>
    /// Parses an absolute file path using the specified options and the current platform's format.
    /// </summary>
    /// <param name="path">An absolute file path.</param>
    /// <param name="options">Specifies the path parsing options.</param>
    public static IAbsoluteFilePath ParseAbsolute(ReadOnlySpan<char> path, PathOptions options = PathOptions.NoUnfriendlyNames)
    {
        return ParseAbsolute(path, PathFormat.Current, options);
    }

    /// <summary>
    /// Parses an absolute file path using the specified format and options.
    /// </summary>
    /// <param name="path">An absolute file path.</param>
    /// <param name="format">The path's format.</param>
    /// <param name="options">Specifies the path parsing options.</param>
    public static IAbsoluteFilePath ParseAbsolute(ReadOnlySpan<char> path, PathFormat format, PathOptions options = PathOptions.NoUnfriendlyNames)
    {
        if (!TryParseAbsolute(path, format, options, out var result, out string? error))
            throw new ArgumentException(error, nameof(path));

        return result;
    }

    /// <summary>
    /// Attempts to parse an absolute file path using the <see cref="PathOptions.NoUnfriendlyNames"/> option and the current platform's format.
    /// </summary>
    /// <param name="path">An absolute file path.</param>
    /// <param name="result">When this method returns, contains the parsed path if parsing succeeded, otherwise <see langword="null"/>.</param>
    /// <returns><see langword="true"/> if the path was parsed successfully, otherwise <see langword="false"/>.</returns>
    public static bool TryParseAbsolute(ReadOnlySpan<char> path, [NotNullWhen(true)] out IAbsoluteFilePath? result)
    {
        return TryParseAbsolute(path, PathFormat.Current, PathOptions.NoUnfriendlyNames, out result);
    }

    /// <summary>
    /// Attempts to parse an absolute file path using the specified format and the <see cref="PathOptions.NoUnfriendlyNames"/> option.
    /// </summary>
    /// <param name="path">An absolute file path.</param>
    /// <param name="format">The path's format.</param>
    /// <param name="result">When this method returns, contains the parsed path if parsing succeeded, otherwise <see langword="null"/>.</param>
    /// <returns><see langword="true"/> if the path was parsed successfully, otherwise <see langword="false"/>.</returns>
    public static bool TryParseAbsolute(ReadOnlySpan<char> path, PathFormat format, [NotNullWhen(true)] out IAbsoluteFilePath? result)
    {
        return TryParseAbsolute(path, format, PathOptions.NoUnfriendlyNames, out result);
    }

    /// <summary>
    /// Attempts to parse an absolute file path using the specified options and the current platform's format.
    /// </summary>
    /// <param name="path">An absolute file path.</param>
    /// <param name="options">Specifies the path parsing options.</param>
    /// <param name="result">When this method returns, contains the parsed path if parsing succeeded, otherwise <see langword="null"/>.</param>
    /// <returns><see langword="true"/> if the path was parsed successfully, otherwise <see langword="false"/>.</returns>
    public static bool TryParseAbsolute(ReadOnlySpan<char> path, PathOptions options, [NotNullWhen(true)] out IAbsoluteFilePath? result)
    {
        return TryParseAbsolute(path, PathFormat.Current, options, out result);
    }

    /// <summary>
    /// Attempts to parse an absolute file path using the specified format and options.
    /// </summary>
    /// <param name="path">An absolute file path.</param>
    /// <param name="format">The path's format.</param>
    /// <param name="options">Specifies the path parsing options.</param>
    /// <param name="result">When this method returns, contains the parsed path if parsing succeeded, otherwise <see langword="null"/>.</param>
    /// <returns><see langword="true"/> if the path was parsed successfully, otherwise <see langword="false"/>.</returns>
    public static bool TryParseAbsolute(ReadOnlySpan<char> path, PathFormat format, PathOptions options, [NotNullWhen(true)] out IAbsoluteFilePath? result)
    {
        return TryParseAbsolute(path, format, options, out result, out _);
    }

    internal static bool TryParseAbsolute(ReadOnlySpan<char> path, PathFormat format, PathOptions options, [NotNullWhen(true)] out IAbsoluteFilePath? result, [NotNullWhen(false)] out string? error)
    {
        result = null;
        path = format.NormalizeSeparators(path);

        if (format.IsDirectoryShaped(path))
        {
            error = "No file name in path.";
            return false;
        }

        if (!format.TryNormalizeAbsolutePath(path, options, asDirectory: false, out string? finalPath, out int rootLength, out error))
            return false;

        if (rootLength == finalPath.Length)
        {
            error = "No file name in path.";
            return false;
        }

        result = new IAbsoluteFilePath.Impl(finalPath, rootLength, format, PathValidity.FromParse(format, options));
        return true;
    }

    #endregion

    #region Relative Parsing

    /// <summary>
    /// Parses a relative file path using the specified options and the current platform's format.
    /// </summary>
    /// <param name="path">A relative file path.</param>
    /// <param name="options">Specifies the path parsing options.</param>
    public static IRelativeFilePath ParseRelative(ReadOnlySpan<char> path, PathOptions options = PathOptions.NoUnfriendlyNames)
    {
        return ParseRelative(path, PathFormat.Current, options);
    }

    /// <summary>
    /// Parses a relative file path using the specified format and options.
    /// </summary>
    /// <param name="path">A relative file path.</param>
    /// <param name="format">The path's format.</param>
    /// <param name="options">Specifies the path parsing options.</param>
    public static IRelativeFilePath ParseRelative(ReadOnlySpan<char> path, PathFormat format, PathOptions options = PathOptions.NoUnfriendlyNames)
    {
        if (!TryParseRelative(path, format, options, out var result, out string? error))
            throw new ArgumentException(error, nameof(path));

        return result;
    }

    /// <summary>
    /// Attempts to parse a relative file path using the <see cref="PathOptions.NoUnfriendlyNames"/> option and the current platform's format.
    /// </summary>
    /// <param name="path">A relative file path.</param>
    /// <param name="result">When this method returns, contains the parsed path if parsing succeeded, otherwise <see langword="null"/>.</param>
    /// <returns><see langword="true"/> if the path was parsed successfully, otherwise <see langword="false"/>.</returns>
    public static bool TryParseRelative(ReadOnlySpan<char> path, [NotNullWhen(true)] out IRelativeFilePath? result)
    {
        return TryParseRelative(path, PathFormat.Current, PathOptions.NoUnfriendlyNames, out result);
    }

    /// <summary>
    /// Attempts to parse a relative file path using the specified format and the <see cref="PathOptions.NoUnfriendlyNames"/> option.
    /// </summary>
    /// <param name="path">A relative file path.</param>
    /// <param name="format">The path's format.</param>
    /// <param name="result">When this method returns, contains the parsed path if parsing succeeded, otherwise <see langword="null"/>.</param>
    /// <returns><see langword="true"/> if the path was parsed successfully, otherwise <see langword="false"/>.</returns>
    public static bool TryParseRelative(ReadOnlySpan<char> path, PathFormat format, [NotNullWhen(true)] out IRelativeFilePath? result)
    {
        return TryParseRelative(path, format, PathOptions.NoUnfriendlyNames, out result);
    }

    /// <summary>
    /// Attempts to parse a relative file path using the specified options and the current platform's format.
    /// </summary>
    /// <param name="path">A relative file path.</param>
    /// <param name="options">Specifies the path parsing options.</param>
    /// <param name="result">When this method returns, contains the parsed path if parsing succeeded, otherwise <see langword="null"/>.</param>
    /// <returns><see langword="true"/> if the path was parsed successfully, otherwise <see langword="false"/>.</returns>
    public static bool TryParseRelative(ReadOnlySpan<char> path, PathOptions options, [NotNullWhen(true)] out IRelativeFilePath? result)
    {
        return TryParseRelative(path, PathFormat.Current, options, out result);
    }

    /// <summary>
    /// Attempts to parse a relative file path using the specified format and options.
    /// </summary>
    /// <param name="path">A relative file path.</param>
    /// <param name="format">The path's format.</param>
    /// <param name="options">Specifies the path parsing options.</param>
    /// <param name="result">When this method returns, contains the parsed path if parsing succeeded, otherwise <see langword="null"/>.</param>
    /// <returns><see langword="true"/> if the path was parsed successfully, otherwise <see langword="false"/>.</returns>
    public static bool TryParseRelative(ReadOnlySpan<char> path, PathFormat format, PathOptions options, [NotNullWhen(true)] out IRelativeFilePath? result)
    {
        return TryParseRelative(path, format, options, out result, out _);
    }

    internal static bool TryParseRelative(ReadOnlySpan<char> path, PathFormat format, PathOptions options, [NotNullWhen(true)] out IRelativeFilePath? result, [NotNullWhen(false)] out string? error)
    {
        result = null;
        path = format.NormalizeSeparators(path);

        if (format.IsDirectoryShaped(path))
        {
            error = "No file name in path.";
            return false;
        }

        if (!format.TryNormalizeRelativePath(path, options, appendSeparator: false, out string? finalPath, out int rootLength, out error))
            return false;

        result = new IRelativeFilePath.Impl(finalPath, rootLength, format, PathValidity.FromParse(format, options));
        return true;
    }

    #endregion

    #region Handles

    /// <summary>
    /// Flushes the data and metadata of the file that an open handle refers to onto the disk, so that they survive a power loss or an operating system
    /// crash. Every failure of the flush throws.
    /// </summary>
    /// <param name="handle">An open handle to the file, such as one from <see cref="IAbsoluteFilePath.OpenHandle"/>.</param>
    /// <remarks>
    /// <para>
    /// Use this method in place of <see cref="RandomAccess.FlushToDisk(SafeFileHandle)"/>, which returns normally for some flushes that were not made. On
    /// Unix it ignores the errors <c>EROFS</c>, <c>EINVAL</c> and <c>ENOTSUP</c> from <c>fsync</c>: ext4 fails <c>fsync</c> with <c>EROFS</c> once it has
    /// aborted its journal after an error and made the volume read-only, and the data that was written and not yet flushed is then lost although the
    /// flush reported success. On Windows it ignores the access denied error of a handle without write access, through which nothing is flushed. This
    /// method calls the operating system itself and throws for every error it reports: <c>FlushFileBuffers</c> on Windows, and <c>fsync</c> on Unix. On
    /// Apple platforms it first tries <c>F_FULLFSYNC</c>, which also flushes the drive's write cache, and calls <c>fsync</c> if that fails.</para>
    /// <para>
    /// The handle must have write access on Windows, where a file is only flushed through a handle that can write to it; a handle without it throws <see
    /// cref="UnauthorizedIOAccessException"/>. Only data that the operating system has already been given is flushed: what is in the buffer of a <see
    /// cref="FileStream"/> is not. The name of the file is an entry of its directory and is not part of the file; see <see
    /// cref="IAbsoluteFilePath.FlushToDisk(bool)"/>.</para>
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="handle"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="handle"/> is invalid.</exception>
    /// <exception cref="ObjectDisposedException"><paramref name="handle"/> is closed.</exception>
    /// <exception cref="UnauthorizedIOAccessException">The flush was denied, for example because the handle has no write access (Windows).</exception>
    /// <exception cref="IOException">The flush failed.</exception>
    public static void FlushToDisk(SafeFileHandle handle) => FlushToDisk(handle, null);

    internal static void FlushToDisk(SafeFileHandle handle, IAbsoluteFilePath.Impl? file)
    {
        ArgumentNullException.ThrowIfNull(handle);

        if (handle.IsInvalid)
            throw new ArgumentException("The handle is invalid.", nameof(handle));

        ObjectDisposedException.ThrowIf(handle.IsClosed, handle);

        if (OperatingSystem.IsWindows())
            Interop.Windows.FlushFile(handle, file);
        else
            Interop.Unix.FlushFile(handle, file);
    }

    #endregion

    #region Special Files

    /// <summary>
    /// Gets the file path to the specified assembly.
    /// </summary>
    public static IAbsoluteFilePath GetAssemblyLocation(Assembly assembly)
    {
#pragma warning disable IL3000 // Avoid accessing Assembly file path when publishing as a single file
        string location = assembly.Location;
#pragma warning restore IL3000

        if (string.IsNullOrEmpty(location))
            throw new InvalidOperationException("Assembly does not have a location.");

        return ParseAbsolute(location, PathOptions.None);
    }

    /// <summary>
    /// Creates a new uniquely named zero-byte temporary file.
    /// </summary>
    /// <returns>The path to the newly created file.</returns>
    public static IAbsoluteFilePath CreateTempFile() => ParseAbsolute(Path.GetTempFileName(), PathOptions.None);

    #endregion
}
