using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Serialization;
using Singulink.IO.Json;

namespace Singulink.IO;

/// <content>
/// Contains the implementation of IRelativeFilePath.
/// </content>
public partial interface IRelativeFilePath
{
    [JsonConverter(typeof(RelativeFilePathJsonConverter))]
    internal new sealed class Impl(string path, int rootLength, PathFormat pathFormat, int validity)
        : IRelativePath.Impl(path, rootLength, pathFormat, validity), IRelativeFilePath
    {
        public override bool HasParentDirectory => true;

        public override IRelativeDirectoryPath ParentDirectory => KnownParentDirectory ??= CreateParentDirectory();

        private IRelativeDirectoryPath CreateParentDirectory()
        {
            var parentPath = PathFormat.GetParentDirectoryPath(PathDisplay, RootLength);

            // A single name is in the current directory, so the format's shared instance is returned instead of a new one. That is safe because nothing in
            // a path object depends on the paths it came from: its value is its text, format and kind, which are the same, and its cached state is about
            // that text only. The cached name, parent and validity bits are always true of the empty path, a write to them only ever stores a value
            // another thread would compute too, and IsValidFor works out any validity bit that is not known, so it gives the same answers as a new
            // parent would. Only which bits are known differs, which is not observable.
            if (parentPath.Length is 0)
                return PathFormat.RelativeCurrentDirectory;

            return new IRelativeDirectoryPath.Impl(parentPath.ToString(), RootLength, PathFormat, InheritedValidity);
        }

        /// <summary>
        /// Creates a file path in the same directory as this one, which therefore has the same parent directory.
        /// </summary>
        private Impl CreateSibling(string newPath, PathOptions options)
        {
            return new Impl(newPath, RootLength, PathFormat, InheritedValidity & PathValidity.FromNewFileName(PathFormat, options)) {
                KnownParentDirectory = KnownParentDirectory,
            };
        }

        public IRelativeFilePath WithExtension(string? extension, PathOptions options)
        {
            string newPath = PathFormat.ChangeFileNameExtension(PathDisplay, extension, RootLength, options);

            if (newPath is null)
                return this;

            return CreateSibling(newPath, options);
        }

        public IRelativeFilePath AddExtension(string? extension, PathOptions options) => AddExtensionCore(extension, options, allowMulti: false);

        public IRelativeFilePath AddMultiExtension(string? extension, PathOptions options) => AddExtensionCore(extension, options, allowMulti: true);

        public IRelativeFilePath RemoveExtension(string extension, PathOptions options) => RemoveExtensionCore(extension, options, allowMulti: false);

        public IRelativeFilePath RemoveMultiExtension(string extension, PathOptions options) => RemoveExtensionCore(extension, options, allowMulti: true);

        private Impl AddExtensionCore(string? extension, PathOptions options, bool allowMulti)
        {
            string newPath = PathFormat.AddFileNameExtension(PathDisplay, extension, RootLength, options, allowMulti);

            if (newPath is null)
                return this;

            return CreateSibling(newPath, options);
        }

        private Impl RemoveExtensionCore(string extension, PathOptions options, bool allowMulti)
        {
            string newPath = PathFormat.RemoveFileNameExtension(PathDisplay, extension, RootLength, options, allowMulti);

            if (newPath is null)
                return this;

            return CreateSibling(newPath, options);
        }

        public override IRelativeFilePath ToPathFormat(PathFormat format, PathOptions options)
        {
            if (!TryToPathFormat(format, options, out IRelativeFilePath? path, out string? error))
                throw new ArgumentException(error);

            return path;
        }

        internal bool TryToPathFormat(PathFormat format, PathOptions options, [NotNullWhen(true)] out IRelativeFilePath? path, [NotNullWhen(false)] out string? error)
        {
            if (!PathFormat.TryConvertRelativePathFormat(PathDisplay, PathFormat, format, out var convertedPath, out error))
            {
                path = null;
                return false;
            }

            return FilePath.TryParseRelative(convertedPath.Span, format, options, out path, out error);
        }

        internal override bool TryToPathFormat(PathFormat format, PathOptions options, [NotNullWhen(true)] out IRelativePath? path, [NotNullWhen(false)] out string? error)
        {
            bool success = TryToPathFormat(format, options, out IRelativeFilePath? filePath, out error);
            path = filePath;

            return success;
        }

        private protected override bool TryParseAgain(PathOptions options, [NotNullWhen(false)] out string? error)
        {
            return FilePath.TryParseRelative(PathDisplay, PathFormat, options, out _, out error);
        }
    }
}
