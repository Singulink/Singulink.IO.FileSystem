using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;

namespace Singulink.IO;

/// <summary>
/// Provides formatting for OS specific and universal path formats.
/// </summary>
public abstract partial class PathFormat
{
    #region Singleton Instances

    /// <summary>
    /// Gets a path format compatible with the Windows platform.
    /// </summary>
    public static PathFormat Windows { get; } = new WindowsPathFormat();

    /// <summary>
    /// Gets a path format compatible with Unix-based platforms like macOS, iOS, Android and Linux.
    /// </summary>
    public static PathFormat Unix { get; } = new UnixPathFormat();

    /// <summary>
    /// Gets a universal cross-platform path format that plays nice across all operating systems. Only non-rooted relative paths are supported.
    /// </summary>
    /// <remarks>
    /// <para>The universal path format is useful for storing relative paths in a cross-platform compatible fashion and only allows paths that are valid on
    /// all platforms. It only supports the forward slash (<c>/</c>) character as a path separator, which works on both Windows and Unix-based systems
    /// alike. Attempting to parse paths containing backslashes (<c>\</c>) will throw an exception, but you can convert a <see cref="Windows"/> format path
    /// with backslashes to a <see cref="Universal"/> format path with methods like `<see cref="IRelativePath.ToPathFormat(PathFormat, PathOptions)"/>.
    /// </para>
    /// </remarks>
    public static PathFormat Universal { get; } = new UniversalPathFormat();

    /// <summary>
    /// Gets the path format for the current platform.
    /// </summary>
    ///
    public static PathFormat Current { get; } = RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? Windows : Unix;

    #endregion

    /// <summary>
    /// Gets the standard path separator character. Alternate path characters are normalized to use the standard path separator.
    /// </summary>
    public char Separator { get; }

    internal string SeparatorAsString { get; }

    /// <summary>
    /// Gets a value indicating whether the path format supports relative rooted paths, i.e. relative paths that start with a path separator.
    /// </summary>
    public abstract bool SupportsRelativeRootedPaths { get; }

    /// <summary>
    /// Gets the relative directory that represents the current directory (i.e. <c>"."</c>).
    /// </summary>
    public IRelativeDirectoryPath RelativeCurrentDirectory { get; }

    /// <summary>
    /// Gets the relative directory that represents the parent directory (i.e. <c>".."</c>).
    /// </summary>
    public IRelativeDirectoryPath RelativeParentDirectory { get; }

    internal PathFormat(char separator)
    {
        Separator = separator;
        SeparatorAsString = separator.ToString();

        RelativeCurrentDirectory = DirectoryPath.ParseRelative(".", this, PathOptions.None);
        RelativeParentDirectory = DirectoryPath.ParseRelative("..", this, PathOptions.None);
    }

    /// <summary>
    /// Builds a relative path consisting of <paramref name="parentDirNavCount"/> consecutive parent-directory navigation segments
    /// (e.g. <c>"../../"</c>). Returns the cached <see cref="RelativeParentDirectory"/> path when <paramref name="parentDirNavCount"/>
    /// is 1 to avoid allocation.
    /// </summary>
    internal string GetRelativeParentNavPath(int parentDirNavCount)
    {
        string nav = RelativeParentDirectory.PathDisplay;

        if (parentDirNavCount is 1)
            return nav;

        if (parentDirNavCount <= 0)
            return string.Empty;

        return string.Create(nav.Length * parentDirNavCount, nav, static (span, source) => {
            var src = source.AsSpan();
            for (int i = 0; i < span.Length; i += src.Length)
                src.CopyTo(span[i..]);
        });
    }

    /// <summary>
    /// Determines whether the given file extension is a valid single extension for this path format.
    /// </summary>
    /// <param name="extension">The extension to check.</param>
    /// <param name="options">The options the extension is checked with.</param>
    /// <remarks>
    /// <para>
    /// The empty extension is valid for all path formats.</para>
    /// <para>
    /// If non-empty, the extension should begin with a <c>.</c> character, and not have any <c>.</c> characters after the first one. A lone <c>.</c> is
    /// valid.</para>
    /// <para>
    /// <see cref="IFilePath.HasExtension(string)"/>, <see cref="IFilePath.RemoveExtension(string, PathOptions)"/>, <see
    /// cref="IFilePath.AddExtension(string?, PathOptions)"/> and <see cref="IFilePath.WithExtension(string?, PathOptions)"/> take an extension that is
    /// valid with <see cref="PathOptions.None"/>.</para>
    /// </remarks>
    public virtual bool IsValidExtension(ReadOnlySpan<char> extension, PathOptions options = PathOptions.NoUnfriendlyNames)
    {
        return extension.Length is 0 || CheckExtension(extension, options, allowMulti: false, checkParts: true, out _, wantsError: false);
    }

    /// <summary>
    /// Determines whether the given file extension is a valid multi-extension for this path format. A multi-extension has one or more parts (e.g.
    /// <c>".gz"</c> or <c>".tar.gz"</c>).
    /// </summary>
    /// <param name="extension">The extension to check.</param>
    /// <param name="options">The options each part of the extension is checked with.</param>
    /// <remarks>
    /// <para>
    /// The empty extension is valid for all path formats.</para>
    /// <para>
    /// If non-empty, the extension is a lone <c>.</c> or one or more parts, each a <c>.</c> followed by at least one character other than a <c>.</c>. Each
    /// part is checked exactly as <see cref="IsValidExtension(ReadOnlySpan{char}, PathOptions)"/> checks a single extension with <paramref
    /// name="options"/>.</para>
    /// <para>
    /// <see cref="IFilePath.HasMultiExtension(string)"/>, <see cref="IFilePath.GetMultiExtension(ReadOnlySpan{string})"/>, <see
    /// cref="IFilePath.RemoveMultiExtension(string, PathOptions)"/> and <see cref="IFilePath.AddMultiExtension(string?, PathOptions)"/> take an extension
    /// that is valid with <see cref="PathOptions.None"/>.</para>
    /// </remarks>
    public bool IsValidMultiExtension(ReadOnlySpan<char> extension, PathOptions options = PathOptions.NoUnfriendlyNames)
    {
        return extension.Length is 0 || CheckExtension(extension, options, allowMulti: true, checkParts: true, out _, wantsError: false);
    }

    /// <summary>
    /// Determines whether the given name is a valid single file or directory name for this path format.
    /// </summary>
    /// <param name="name">The name to check.</param>
    /// <param name="options">The options the name is checked with.</param>
    /// <remarks>
    /// <para>
    /// The name is valid if it is not empty, has no character that this path format reads as a separator, is not <c>.</c> or <c>..</c> (with any options),
    /// and passes the checks that parsing applies to each entry name of a path with <paramref name="options"/>.</para>
    /// <para>
    /// If the name is valid, combining a directory path of this format with it and the same options, with <see
    /// cref="IDirectoryPath.CombineFile(ReadOnlySpan{char}, PathOptions)"/> or <see cref="IDirectoryPath.CombineDirectory(ReadOnlySpan{char}, PathOptions)"/>,
    /// gives a direct child of that directory whose <see cref="IPath.Name"/> is exactly <paramref name="name"/>. If it is not valid, the combination fails
    /// or gives something else.</para>
    /// </remarks>
    public bool IsValidEntryName(ReadOnlySpan<char> name, PathOptions options = PathOptions.NoUnfriendlyNames)
    {
        return name is not "." and not ".." && CheckEntryName(name, options, allowWildcards: false, collect: false, out _, wantsError: false) is 0;
    }

    /// <summary>
    /// Gets the name of the path format.
    /// </summary>
    public abstract override string ToString();

    /// <summary>
    /// Gets the kind of path that the given path will be interpreted as.
    /// </summary>
    /// <remarks>
    /// <para>This method does the minimum work necessary to categorize a given path into one of the three kinds of paths (<see cref="PathKind.Absolute"/>,
    /// <see cref="PathKind.Relative"/> or <see cref="PathKind.RelativeRooted"/>). It never throws an exception and does not validate that the path is
    /// actually in a correct format.
    /// </para>
    /// <para>The <see cref="Universal"/> path format always returns <see cref="PathKind.Relative"/> since that is the only path format it supports. The
    /// <see cref="Unix"/> path format never returns <see cref="PathKind.RelativeRooted"/> since those are always interpreted as absolute paths.</para>
    /// </remarks>
    internal abstract PathKind GetPathKind(ReadOnlySpan<char> path);

    internal abstract bool IsUncPath(string path);

    internal virtual ReadOnlySpan<char> NormalizeSeparators(ReadOnlySpan<char> path) => path;

    /// <summary>
    /// Determines whether the shape of the supplied (separator-normalized) path requires it to refer to a directory. A path is directory-shaped when it ends
    /// with a separator or with a trailing navigational segment (<c>.</c> or <c>..</c>); otherwise it could refer to either a file or a directory.
    /// </summary>
    internal bool IsDirectoryShaped(ReadOnlySpan<char> separatorNormalizedPath)
    {
        // An empty path can only represent the current directory (files can never have an empty path).
        if (separatorNormalizedPath.Length is 0)
            return true;

        char last = separatorNormalizedPath[^1];

        if (last == Separator)
            return true;

        if (last is not '.')
            return false;

        // Trailing '.': directory-shaped only if it forms a "." or ".." segment (preceded by start of path or separator).
        if (separatorNormalizedPath.Length is 1)
            return true;

        char prev = separatorNormalizedPath[^2];

        if (prev == Separator)
            return true;

        if (prev is not '.')
            return false;

        // Trailing "..": standalone ".." segment only if it is the entire path or is preceded by a separator (e.g. "foo/..");
        // otherwise it is just the tail of a filename like "foo..".
        return separatorNormalizedPath.Length is 2 || separatorNormalizedPath[^3] == Separator;
    }

    /// <summary>
    /// Gets the options that the checks of this format apply when parsing with the specified options.
    /// </summary>
    internal abstract PathOptions GetEffectiveOptions(PathOptions options);

    // 'wantsError' indicates whether we should potentially allocate a useful error message or just return a possibly generic one or none.
    internal bool ValidateEntryName(ReadOnlySpan<char> name, PathOptions options, bool allowWildcards, [NotNullWhen(false)] out string? error, bool wantsError = true)
    {
        return CheckEntryName(name, options, allowWildcards, collect: false, out error, wantsError) is 0;
    }

    /// <summary>
    /// Runs the entry name checks in order, skipping the checks of options that aren't set. Without <paramref name="collect"/>, it stops at the first failed
    /// check and outputs its error. With <paramref name="collect"/>, it runs every remaining check and outputs a null error. Returns the options of the failed
    /// checks, with <see cref="PathValidity.Basic"/> for checks that apply regardless of options.
    /// </summary>
    internal virtual PathOptions CheckEntryName(ReadOnlySpan<char> name, PathOptions options, bool allowWildcards, bool collect, out string? error, bool wantsError)
    {
        PathOptions failed = 0;

        // The remaining checks need a character, so an empty name stops in both modes.
        if (name.IsEmpty) {
            error = collect ? null : "Empty entry name.";
            return PathValidity.Basic;
        }

        if (name.IndexOfAny(Separator, (char)0) is int i and >= 0) {
            if (!collect) {
                error = wantsError ? $"Invalid character '{name[i]}' in entry name '{name}'." : "Invalid.";
                return PathValidity.Basic;
            }

            failed |= PathValidity.Basic;
        }

        if (options.HasAllFlags(PathOptions.NoControlCharacters)) {
            int idx = name.IndexOfAnyInRange((char)1, (char)31);
            if (idx >= 0) {
                if (!collect) {
                    error = wantsError ? $"Invalid control character '{name[idx]}' in entry name '{name}'." : "Invalid.";
                    return PathOptions.NoControlCharacters;
                }

                failed |= PathOptions.NoControlCharacters;
            }
        }

        if (options.HasAllFlags(PathOptions.NoLeadingSpaces) && name[0] is ' ') {
            if (!collect) {
                error = "Entry name starts with a space.";
                return PathOptions.NoLeadingSpaces;
            }

            failed |= PathOptions.NoLeadingSpaces;
        }

        if (options.HasAllFlags(PathOptions.NoTrailingDots) && name[^1] is '.') {
            if (!collect) {
                error = "Entry name ends with a dot.";
                return PathOptions.NoTrailingDots;
            }

            failed |= PathOptions.NoTrailingDots;
        }

        if (options.HasAllFlags(PathOptions.NoTrailingSpaces) && name[^1] is ' ') {
            if (!collect) {
                error = "Entry name ends with a space.";
                return PathOptions.NoTrailingSpaces;
            }

            failed |= PathOptions.NoTrailingSpaces;
        }

        error = null;
        return failed;
    }

    internal bool TryNormalizeRelativePath(ReadOnlySpan<char> path, PathOptions options, bool appendSeparator, [NotNullWhen(true)] out string? finalPath, out int rootLength, [NotNullWhen(false)] out string? error)
    {
        finalPath = null;
        rootLength = 0;
        error = null;

        var pathKind = GetPathKind(path);

        if (pathKind is PathKind.Absolute) {
            error = "Path is not a relative path.";
            return false;
        }

        if (pathKind is PathKind.RelativeRooted) {
            if (options.HasAllFlags(PathOptions.NoNavigation)) {
                error = "Rooted relative paths are not allowed for this path.";
                return false;
            }

            if (path.Length == 1) {
                rootLength = 1;
                finalPath = SeparatorAsString;
                return true;
            }

            path = path[1..];
        }
        else if (path.Length is 0 || path.SequenceEqual(".")) {
            if (path.Length is 1 && options.HasAllFlags(PathOptions.NoNavigation)) {
                error = "Invalid navigational path segment.";
                return false;
            }

            rootLength = 0;
            finalPath = string.Empty;
            return true;
        }

        if (!TrySplitNonRootedRelativePath(path, options, out var segments, out error))
            return false;

        if (pathKind is PathKind.RelativeRooted) {
            if (segments.Count > 0 && segments[0] is "..") {
                error = "Attempt to navigate past root directory.";
                return false;
            }

            rootLength = 1;

            if (segments.Count is 0) {
                finalPath = SeparatorAsString;
                return true;
            }

            segments.Insert(0, string.Empty);
        }
        else {
            rootLength = 0;
        }

        // Directory paths always end with a separator (except for the empty relative "current directory" path).
        if (appendSeparator && segments is not [.., ""])
            segments.Add(string.Empty);

        finalPath = string.Join(SeparatorAsString, segments);
        return true;
    }

    internal bool TryNormalizeAbsolutePath(ReadOnlySpan<char> path, PathOptions options, bool asDirectory, [NotNullWhen(true)] out string? finalPath, out int rootLength, [NotNullWhen(false)] out string? error)
    {
        finalPath = null;
        rootLength = 0;

        var pathKind = GetPathKind(path);

        if (pathKind is not PathKind.Absolute) {
            error = "Path is not an absolute path.";
            return false;
        }

        if (!TrySplitAbsoluteRoot(path, out var root, out var rest, out error) || !TrySplitNonRootedRelativePath(rest, options, out var segments, out error))
            return false;

        if (segments.Count > 0 && segments[0] is "..") {
            error = "Attempt to navigate past root directory.";
            return false;
        }

        rootLength = root.Length;

        if (segments.Count is 0) {
            finalPath = root.ToString();
            return true;
        }

        if (asDirectory)
            segments.Add(string.Empty);

        string tail = string.Join(Separator, segments);
        finalPath = $"{root}{tail}";
        return true;
    }

    /// <summary>
    /// Works out in one pass over the names of a path which options parsing its <see cref="IPath.PathDisplay"/> again, as the same kind of path, would succeed
    /// with. Returns the validity bits described in <see cref="PathValidity"/>, without <see cref="PathValidity.Computed"/>.
    /// </summary>
    /// <remarks>
    /// The root of an absolute path isn't checked: it was checked when the path was parsed, and no option applies to it.
    /// </remarks>
    internal int GetValidity(ReadOnlySpan<char> pathDisplay, int rootLength, bool isAbsolute, bool isFile)
    {
        PathOptions failed = 0;

        // Parsing fails for a rooted relative path with NoNavigation (see TryNormalizeRelativePath) and for a directory-shaped file path.

        if (!isAbsolute && rootLength > 0)
            failed |= PathOptions.NoNavigation;

        if (isFile && IsDirectoryShaped(pathDisplay))
            failed |= PathValidity.Basic;

        var names = pathDisplay[rootLength..];

        if (names.Length > 0 && names[^1] == Separator)
            names = names[..^1];

        while (names.Length > 0) {
            int separatorIndex = names.IndexOf(Separator);
            var segment = separatorIndex < 0 ? names : names[..separatorIndex];
            names = separatorIndex < 0 ? default : names[(separatorIndex + 1)..];

            failed |= CheckSegment(segment, PathValidity.Restrictions, collect: true, out _);
        }

        return (int)((PathValidity.Restrictions | PathValidity.Basic) & ~failed);
    }

    internal abstract string GetAbsolutePathExportString(string pathDisplay);

    /// <summary>
    /// Splits out any relative parent navigation from the rest of the path and outputs the number of parent directories to drill down into.
    /// </summary>
    internal StringOrSpan SplitRelativeNavigation(StringOrSpan path, out int parentDirNavCount)
    {
        if (GetPathKind(path) is PathKind.RelativeRooted) {
            parentDirNavCount = -1;
            return path.Span[1..];
        }

        parentDirNavCount = 0;

        while (path.Span is ".." || path.Span.StartsWith(RelativeParentDirectory.PathDisplay)) {
            parentDirNavCount++;
            path = path.Span[Math.Min(path.Length, 3)..];
        }

        return path;
    }

    internal void ValidateSearchPattern(ReadOnlySpan<char> searchPattern, string paramName)
    {
        if (searchPattern is "*")
            return;

        if (!ValidateEntryName(searchPattern, PathOptions.None, allowWildcards: true, out string error))
            throw new ArgumentException($"Invalid search pattern: {error}", paramName);
    }

    /// <summary>
    /// Gets a mutually acceptable path format for combining two paths.
    /// </summary>
    /// <returns>
    /// If both formats match then the matching format, if one is universal then the other format, otherwise null to indicate that the
    /// paths are incompatible for combining.
    /// </returns>
    internal static PathFormat? GetMutualFormat(PathFormat first, PathFormat second)
    {
        if (first == second || second == Universal)
            return first;

        if (first == Universal)
            return second;

        return null;
    }

    internal static StringOrSpan ConvertRelativePathToMutualFormat(StringOrSpan path, PathFormat sourceFormat, PathFormat destinationFormat)
    {
        if (sourceFormat.Separator != destinationFormat.Separator)
            path = path.Replace(sourceFormat.Separator, destinationFormat.Separator);

        return path;
    }

    internal static bool TryConvertRelativePathFormat(
        StringOrSpan path, PathFormat sourceFormat, PathFormat destinationFormat, out StringOrSpan convertedPath, [NotNullWhen(false)] out string? error)
    {
        if (sourceFormat.Separator != destinationFormat.Separator) {
            if (path.Span.Contains(destinationFormat.SeparatorAsString, StringComparison.Ordinal)) {
                convertedPath = default;
                error = $"Invalid separator character '{destinationFormat.Separator}' in path entry.";
                return false;
            }
            else if (sourceFormat.GetPathKind(path) == PathKind.RelativeRooted && !destinationFormat.SupportsRelativeRootedPaths) {
                convertedPath = default;
                error = "Destination path format does not support relative rooted paths.";
                return false;
            }
            else {
                path = path.Replace(sourceFormat.Separator, destinationFormat.Separator);
            }
        }

        convertedPath = path;
        error = null;
        return true;
    }

    internal string? ChangeFileNameExtension(string path, string? extension, int rootLength, PathOptions options)
    {
        // The characters are checked as part of the new file name.
        if (extension?.Length > 0)
            ValidateExtension(extension, allowMulti: false, checkParts: false, nameof(extension));

        string newFileName = $"{GetFileNameWithoutExtension(path).Span}{extension}";
        ValidateNewFileName(newFileName, options, nameof(extension));

        if (GetEntryName(path, rootLength).Span.SequenceEqual(newFileName))
            return null;

        var parentDir = GetParentDirectoryPath(path, rootLength);

        // parentDir always ends with a separator under the directory-path invariant.
        return $"{parentDir}{newFileName}";
    }

    internal string? AddFileNameExtension(string path, string? extension, int rootLength, PathOptions options, bool allowMulti)
    {
        // The characters are checked as part of the new file name.
        if (extension?.Length > 0)
            ValidateExtension(extension, allowMulti, checkParts: false, nameof(extension));

        StringOrSpan fileName = GetEntryName(path, rootLength);

        string newFileName = $"{fileName.Span}{extension}";
        ValidateNewFileName(newFileName, options, nameof(extension));

        if (fileName.Span.SequenceEqual(newFileName))
            return null;

        var parentDir = GetParentDirectoryPath(path, rootLength);

        // parentDir always ends with a separator under the directory-path invariant.
        return $"{parentDir}{newFileName}";
    }

    internal string? RemoveFileNameExtension(string path, string extension, int rootLength, PathOptions options, bool allowMulti)
    {
        if (extension.Length is 0)
            return null;

        ValidateExtension(extension, allowMulti, checkParts: true, nameof(extension));

        StringOrSpan fileName = GetEntryName(path, rootLength);

        if (!fileName.Span.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException($"File name '{fileName}' does not end with the extension '{extension}'.", nameof(extension));

        if (fileName.Length == extension.Length)
            throw new ArgumentException($"Extension '{extension}' is the whole file name, so removing it leaves no name.", nameof(extension));

        string newFileName = fileName.Span[..^extension.Length].ToString();
        ValidateNewFileName(newFileName, options, nameof(extension));

        var parentDir = GetParentDirectoryPath(path, rootLength);

        // parentDir always ends with a separator under the directory-path invariant.
        return $"{parentDir}{newFileName}";
    }

    /// <summary>
    /// Throws <see cref="ArgumentException"/> for an empty extension and where <see cref="IsValidExtension(ReadOnlySpan{char}, PathOptions)"/>, or <see
    /// cref="IsValidMultiExtension(ReadOnlySpan{char}, PathOptions)"/> with <paramref name="allowMulti"/>, returns <see langword="false"/> with <see
    /// cref="PathOptions.None"/>. Without <paramref name="checkParts"/>, only the shape is checked, for callers that check the characters another way.
    /// </summary>
    internal void ValidateExtension(ReadOnlySpan<char> extension, bool allowMulti, bool checkParts, string paramName)
    {
        if (extension.Length is 0)
            throw new ArgumentException("Invalid extension '': it can't be empty.", paramName);

        if (!CheckExtension(extension, PathOptions.None, allowMulti, checkParts, out string? error, wantsError: true))
            throw new ArgumentException($"Invalid extension '{extension}': {error}", paramName);
    }

    /// <summary>
    /// Checks the shape of a non-empty extension and, with <paramref name="checkParts"/>, each of its parts as an entry name with <paramref name="options"/>.
    /// See <see cref="IsValidExtension(ReadOnlySpan{char}, PathOptions)"/> and <see cref="IsValidMultiExtension(ReadOnlySpan{char}, PathOptions)"/>.
    /// </summary>
    private bool CheckExtension(
        ReadOnlySpan<char> extension, PathOptions options, bool allowMulti, bool checkParts, [NotNullWhen(false)] out string? error, bool wantsError)
    {
        // A multi-extension is a lone dot or parts that each are a dot followed by at least one character other than a dot. A single extension is a dot
        // followed by zero or more characters other than a dot.
        bool isShaped = allowMulti
            ? extension is "." || (extension is ['.', .., not '.'] && !extension.Contains("..", StringComparison.Ordinal))
            : extension is ['.', .. var rest] && !rest.Contains('.');

        if (!isShaped) {
            error = allowMulti
                ? "it must be a lone dot '.' or start with a dot and have a character other than a dot after every dot (e.g. \".gz\" or \".tar.gz\")."
                : "it must start with a dot '.' and have no other dots.";

            return false;
        }

        if (checkParts) {
            // Resolve PathFormatDependent first, so the name checks can't set the relaxed flags again.
            options = GetEffectiveOptions(options).ClearFlags(
                PathOptions.PathFormatDependent | PathOptions.NoReservedDeviceNames | PathOptions.NoLeadingSpaces | PathOptions.NoTrailingDots);

            while (extension.Length > 0) {
                int nextDotIndex = extension[1..].IndexOf('.') + 1;
                var part = nextDotIndex is 0 ? extension : extension[..nextDotIndex];
                extension = extension[part.Length..];

                if (!ValidateEntryName(part, options, allowWildcards: false, out error, wantsError))
                    return false;
            }
        }

        error = null;
        return true;
    }

    /// <summary>
    /// Validates the new name of a file whose extension changes. Besides the entry name rules, the name can't be <c>.</c> or <c>..</c>, which are
    /// navigational segments and would make the path a directory path.
    /// </summary>
    private void ValidateNewFileName(string newFileName, PathOptions options, string paramName)
    {
        if (newFileName is "." or "..")
            throw new ArgumentException($"Invalid new file name: '{newFileName}' is a navigational path segment.", paramName);

        if (!ValidateEntryName(newFileName, options, allowWildcards: false, out string error))
            throw new ArgumentException($"Invalid new file name: {error}", paramName);
    }

    /// <summary>
    /// Gets the parent directory path of the given path. The returned path always ends with the path separator, satisfying the directory-path invariant.
    /// Returns an empty span if the path has no parent (i.e. it is a relative path with no separators).
    /// </summary>
    internal ReadOnlySpan<char> GetParentDirectoryPath(ReadOnlySpan<char> path, int rootLength)
    {
        // Strip a single trailing separator if present (and the path is not the root itself) so that LastIndexOf finds the
        // separator preceding the last entry rather than the trailing one.
        if (path.Length > rootLength && path[^1] == Separator)
            path = path[..^1];

        int lastSeparatorIndex = path.LastIndexOf(Separator);

        if (lastSeparatorIndex < 0)
            return ReadOnlySpan<char>.Empty;

        // Include the trailing separator in the parent directory path. For paths whose last separator is the root separator,
        // returning rootLength bytes (which already includes the separator) yields the root directory.
        return path[..Math.Max(lastSeparatorIndex + 1, rootLength)];
    }

    /// <summary>
    /// Gets a value indicating whether a relative path is a single entry name: a file name, or a directory name with its trailing separator. Appending it
    /// to a directory path makes a path whose parent directory is that directory. Navigation segments are not entry names.
    /// </summary>
    internal bool IsSingleEntry(ReadOnlySpan<char> relativePath)
    {
        int separatorIndex = relativePath.IndexOf(Separator);

        if (separatorIndex >= 0 && separatorIndex != relativePath.Length - 1)
            return false;

        var name = separatorIndex < 0 ? relativePath : relativePath[..separatorIndex];
        return name.Length > 0 && name is not "." and not "..";
    }

    internal StringOrSpan GetEntryName(StringOrSpan path, int rootLength)
    {
        if (path.Length is 0)
            return path;

        if (path.Length is 1)
            return GetPathKind(path) is PathKind.RelativeRooted ? StringOrSpan.Empty : path;

        if (path.Span[^1] == Separator)
            path = path.Span[..^1];

        if (path.Length <= rootLength)
            return path;

        int lastSeparatorIndex = path.Span.LastIndexOf(Separator);

        StringOrSpan name = lastSeparatorIndex < 0 ? path : path.Span[(lastSeparatorIndex + 1)..];

        if (name.Span.SequenceEqual(".."))
            return string.Empty;

        return name;
    }

    /// <summary>
    /// Gets the first entry of a non-rooted relative path.
    /// </summary>
    internal StringOrSpan GetFirstEntry(StringOrSpan path)
    {
        int separatorIndex = path.Span.IndexOf(Separator);
        return separatorIndex < 0 ? path : path.Span[..separatorIndex];
    }

    internal StringOrSpan GetFileNameWithoutExtension(string path)
    {
        StringOrSpan fileName = GetEntryName(path, 0);
        int extensionIndex = fileName.Span.LastIndexOf('.');

        if (extensionIndex < 0)
            return fileName;

        return fileName.Span[..extensionIndex];
    }

    internal StringOrSpan GetFileNameExtension(string path)
    {
        StringOrSpan fileName = GetEntryName(path, 0);
        int extensionIndex = fileName.Span.LastIndexOf('.');

        if (extensionIndex < 0)
            return string.Empty;

        return fileName.Span[extensionIndex..];
    }

    internal void EnsureCurrent()
    {
        if (this != Current)
            throw new InvalidOperationException("The path format is not the correct type for the current platform.");
    }

    internal void EnsureCurrent(string? paramName)
    {
        if (this != Current)
            throw new ArgumentException("The path format is not the correct type for the current platform.", paramName);
    }

    /// <summary>
    /// Outputs the root of the absolute path and the remaining non-rooted relative component of the path.
    /// </summary>
    private protected abstract bool TrySplitAbsoluteRoot(ReadOnlySpan<char> path, out ReadOnlySpan<char> root, out ReadOnlySpan<char> rest, [NotNullWhen(false)] out string? error);

    /// <summary>
    /// Splits a normalized non-rooted relative path into a list of parts.
    /// </summary>
    private bool TrySplitNonRootedRelativePath(ReadOnlySpan<char> path, PathOptions options, [NotNullWhen(true)] out List<string>? segments, [NotNullWhen(false)] out string? error)
    {
        // Add extra capacity for possible prepended+appended empty segments (to insert separators) in the methods that call this.
        int maxSegmentCount = 3;

        foreach (char c in path) {
            if (c == Separator)
                maxSegmentCount++;
        }

        segments = new List<string>(maxSegmentCount);

        while (path.Length > 0) {
            int separatorIndex = path.IndexOf(Separator);

            ReadOnlySpan<char> segment;

            if (separatorIndex < 0) {
                segment = path;
                path = default;
            }
            else {
                segment = path[..separatorIndex];
                path = path[(separatorIndex + 1)..];
            }

            if (CheckSegment(segment, options, collect: false, out error) is not 0) {
                Debug.Assert(error is not null, "A failed check outputs an error.");
                return false;
            }

            if (segment is "..") {
                if (segments.Count is 0 || segments[^1] is "..")
                    segments.Add("..");
                else
                    segments.RemoveAt(segments.Count - 1);
            }
            else if (segment.Length > 0 && segment is not ".") {
                segments.Add(segment.ToString());
            }
        }

        error = null;
        return true;
    }

    /// <summary>
    /// Checks a segment of a non-rooted relative path: an empty directory, a navigational segment (<c>.</c> or <c>..</c>) or an entry name. Works like <see
    /// cref="CheckEntryName"/>.
    /// </summary>
    private PathOptions CheckSegment(ReadOnlySpan<char> segment, PathOptions options, bool collect, out string? error)
    {
        if (segment.Length is 0) {
            if (options.HasAllFlags(PathOptions.AllowEmptyDirectories)) {
                error = null;
                return 0;
            }

            error = collect ? null : "Invalid empty directory in path.";
            return PathValidity.Basic;
        }

        if (segment is "." or "..") {
            if (!options.HasAllFlags(PathOptions.NoNavigation)) {
                error = null;
                return 0;
            }

            error = collect ? null : "Invalid navigational path segment.";
            return PathOptions.NoNavigation;
        }

        return CheckEntryName(segment, options, allowWildcards: false, collect, out error, wantsError: !collect);
    }
}
