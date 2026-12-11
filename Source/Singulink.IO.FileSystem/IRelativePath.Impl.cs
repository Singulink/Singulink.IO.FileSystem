using System.Diagnostics.CodeAnalysis;

namespace Singulink.IO;

/// <content>
/// Contains the implementation of IRelativePath.
/// </content>
public partial interface IRelativePath
{
    internal new abstract class Impl(string path, int rootLength, PathFormat pathFormat, int validity)
        : IPath.Impl(path, rootLength, pathFormat, validity), IRelativePath
    {
        public override abstract IRelativeDirectoryPath? ParentDirectory { get; }

        /// <summary>
        /// Gets or sets the parent directory once it is known: computed by <see cref="ParentDirectory"/>, or set when this path is made from its parent.
        /// It is <see langword="null"/> until then, and always for a rooted path's root. It must only ever be set to the directory that <see
        /// cref="ParentDirectory"/> would compute. Not part of the path's value. Deliberately not volatile or locked: a reference is read and written
        /// atomically and the parent is fully constructed before it is stored, so a race only computes an equal parent again.
        /// </summary>
        internal IRelativeDirectoryPath? KnownParentDirectory { get; set; }

        public abstract IRelativePath ToPathFormat(PathFormat format, PathOptions options = PathOptions.NoUnfriendlyNames);

        /// <summary>
        /// Converts the path to use a different format, like <see cref="ToPathFormat(PathFormat, PathOptions)"/>, but returns <see langword="false"/> with
        /// the reason instead of throwing when the path can't be converted.
        /// </summary>
        internal abstract bool TryToPathFormat(PathFormat format, PathOptions options, [NotNullWhen(true)] out IRelativePath? path, [NotNullWhen(false)] out string? error);
    }
}
