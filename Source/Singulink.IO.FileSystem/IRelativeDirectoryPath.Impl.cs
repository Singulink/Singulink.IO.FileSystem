using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Serialization;
using Singulink.IO.Json;

namespace Singulink.IO;

/// <content>
/// Contains the implementation of IRelativeDirectoryPath.
/// </content>
public partial interface IRelativeDirectoryPath
{
    [JsonConverter(typeof(RelativeDirectoryPathJsonConverter))]
    internal new sealed class Impl(string path, int rootLength, PathFormat pathFormat, int validity)
        : IRelativePath.Impl(path, rootLength, pathFormat, validity), IRelativeDirectoryPath
    {
        public override bool HasParentDirectory => !IsRooted || PathDisplay.Length > RootLength;

        public override IRelativeDirectoryPath? ParentDirectory
        {
            get {
                // The root of a rooted path has no parent and is never cached, so null here only means that the parent is not known yet.
                var parent = KnownParentDirectory;

                if (parent is not null)
                    return parent;

                if (!HasParentDirectory)
                    return null;

                return KnownParentDirectory = CreateParentDirectory();
            }
        }

        private IRelativeDirectoryPath CreateParentDirectory()
        {
            if (PathDisplay.Length is 0)
                return PathFormat.RelativeParentDirectory;

            string parentPath;

            if (!IsRooted && PathFormat.GetEntryName(PathDisplay, 0).Length is 0)
            {
                // PathDisplay is a series of "../" navigations; append another parent nav segment.
                parentPath = PathDisplay + PathFormat.RelativeParentDirectory.PathDisplay;
            }
            else
            {
                var parentSpan = PathFormat.GetParentDirectoryPath(PathDisplay, RootLength);

                // A single name is in the current directory, so the format's shared instance is returned instead of a new one. See the parent of a
                // relative file path for why sharing it is safe.
                if (parentSpan.Length is 0)
                    return PathFormat.RelativeCurrentDirectory;

                parentPath = parentSpan.ToString();
            }

            return new Impl(parentPath, RootLength, PathFormat, InheritedValidity);
        }

        public IRelativeDirectoryPath Combine(IRelativeDirectoryPath path) => (IRelativeDirectoryPath)Combine(path, nameof(path));

        public IRelativeDirectoryPath CombineDirectory(ReadOnlySpan<char> path, PathFormat format, PathOptions options)
        {
            return (IRelativeDirectoryPath)Combine(DirectoryPath.ParseRelative(path, format, options), nameof(path));
        }

#pragma warning disable SA1315 // Public API through the interface: a rename would change the parameter name its null check reports
        public IRelativeFilePath Combine(IRelativeFilePath file) => (IRelativeFilePath)Combine((IRelativePath)file);
#pragma warning restore SA1315

        public IRelativeFilePath CombineFile(ReadOnlySpan<char> path, PathFormat format, PathOptions options)
        {
            return (IRelativeFilePath)Combine(FilePath.ParseRelative(path, format, options), nameof(path));
        }

        public IRelativePath Combine(IRelativePath path) => Combine(path, nameof(path));

        private IRelativePath Combine(IRelativePath path, string? formatSourceParamName)
        {
            var mutualFormat = PathFormat.GetMutualFormat(PathFormat, path.PathFormat)
                ?? throw new ArgumentException("Cannot combine path formats that are not universal or do not match.", formatSourceParamName);

            if (PathDisplay.Length is 0)
                return path;

            if (path.PathDisplay.Length is 0)
                return this;

            var appendPath = path.PathFormat.SplitRelativeNavigation(path.PathDisplay, out int parentDirNavCount);
            appendPath = PathFormat.ConvertRelativePathToMutualFormat(appendPath, path.PathFormat, mutualFormat);

            StringOrSpan basePath = GetBasePathForAppending(parentDirNavCount) ??
                throw new ArgumentException("Invalid path combination: Attempt to navigate past root directory.", nameof(path));

            basePath = PathFormat.ConvertRelativePathToMutualFormat(basePath, PathFormat, mutualFormat);

            // basePath always ends with a separator (or is empty for the current-dir / rooted-relative cases),
            // so we can append directly to it.
            string newPath;

            if (parentDirNavCount == -1)
                newPath = $"{mutualFormat.SeparatorAsString}{appendPath.Span}";
            else if (appendPath.Length is 0)
                newPath = basePath.ToString();
            else
                newPath = $"{basePath.Span}{appendPath.Span}";

            // A rooted path replaces the base path, so the result is rooted whether or not this path is.
            int rootLength = parentDirNavCount is -1 ? 1 : RootLength;

            // A name that is valid in the universal format is also valid in the other formats with the same options.
            int validity = InheritedValidity & ((IPath.Impl)path).InheritedValidity;

            IRelativePath.Impl result = path is IDirectoryPath
                ? new Impl(newPath, rootLength, mutualFormat, validity)
                : new IRelativeFilePath.Impl(newPath, rootLength, mutualFormat, validity);

            // Appending a single entry name to this path, in this path's format, makes a path whose parent is this directory.
            if (parentDirNavCount is 0 && mutualFormat == PathFormat && PathFormat.IsSingleEntry(appendPath.Span))
                result.KnownParentDirectory = this;

            return result;
        }

        private string? GetBasePathForAppending(int parentDirNavCount)
        {
            if (parentDirNavCount is -1)
                return string.Empty;

            if (parentDirNavCount is 0)
                return PathDisplay;

            // Empty current-directory: each parent navigation becomes a leading "../" segment.
            if (PathDisplay.Length is 0)
                return PathFormat.GetRelativeParentNavPath(parentDirNavCount);

            // Walk backward stripping named segments, one per parent navigation, until we hit a ".." segment or the root boundary.
            // Any remaining navigations (after no more named segments are available) are prepended as "../" prefix.
            char separator = PathFormat.Separator;
            int endIndex = PathDisplay.Length; // exclusive end of the kept prefix; PathDisplay[endIndex - 1] is the trailing separator
            int remaining = parentDirNavCount;

            while (remaining > 0 && endIndex > RootLength)
            {
                int prevSep = PathDisplay.AsSpan(0, endIndex - 1).LastIndexOf(separator);
                int segStart = prevSep + 1;
                int segLen = (endIndex - 1) - segStart;

                // ".." segment marks the start of the leading navigation prefix; we cannot strip further, only add more navigation.
                if (segLen is 2 && PathDisplay[segStart] is '.' && PathDisplay[segStart + 1] is '.')
                    break;

                endIndex = segStart;
                remaining--;
            }

            if (remaining > 0 && IsRooted)
                return null;

            string basePath = endIndex == PathDisplay.Length ? PathDisplay : PathDisplay[..endIndex];

            if (remaining > 0)
                return PathFormat.GetRelativeParentNavPath(remaining) + basePath;

            return basePath;
        }

        public override IRelativeDirectoryPath ToPathFormat(PathFormat format, PathOptions options)
        {
            if (!TryToPathFormat(format, options, out IRelativeDirectoryPath? path, out string? error))
                throw new ArgumentException(error);

            return path;
        }

        internal bool TryToPathFormat(PathFormat format, PathOptions options, [NotNullWhen(true)] out IRelativeDirectoryPath? path, [NotNullWhen(false)] out string? error)
        {
            if (!PathFormat.TryConvertRelativePathFormat(PathDisplay, PathFormat, format, out var convertedPath, out error))
            {
                path = null;
                return false;
            }

            return DirectoryPath.TryParseRelative(convertedPath.Span, format, options, out path, out error);
        }

        internal override bool TryToPathFormat(PathFormat format, PathOptions options, [NotNullWhen(true)] out IRelativePath? path, [NotNullWhen(false)] out string? error)
        {
            bool success = TryToPathFormat(format, options, out IRelativeDirectoryPath? directoryPath, out error);
            path = directoryPath;

            return success;
        }

        private protected override bool TryParseAgain(PathOptions options, [NotNullWhen(false)] out string? error)
        {
            return DirectoryPath.TryParseRelative(PathDisplay, PathFormat, options, out _, out error);
        }
    }
}
