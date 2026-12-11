namespace Singulink.IO;

/// <content>
/// Contains the implementation of IAbsolutePath.
/// </content>
public partial interface IAbsolutePath
{
    internal new abstract class Impl(string path, int rootLength, PathFormat pathFormat, int validity)
        : IPath.Impl(path, rootLength, pathFormat, validity), IAbsolutePath
    {
        public string PathExport => field ??= PathFormat.GetAbsolutePathExportString(PathDisplay);

        public bool IsUnc => PathFormat.IsUncPath(PathDisplay);

        public abstract bool Exists { get; }

        public abstract EntryState State { get; }

        public abstract FileAttributes Attributes { get; set; }

        public IAbsoluteDirectoryPath RootDirectory
        {
            get {
                if (PathDisplay.Length == RootLength && this is IAbsoluteDirectoryPath dir)
                    return dir;

                return new IAbsoluteDirectoryPath.Impl(PathDisplay[..RootLength], RootLength, PathFormat, InheritedValidity);
            }
        }

        public override abstract IAbsoluteDirectoryPath? ParentDirectory { get; }

        /// <summary>
        /// Gets or sets the parent directory once it is known: computed by <see cref="ParentDirectory"/>, or set when this path is made from its parent.
        /// It is <see langword="null"/> until then, and always for a root directory. It must only ever be set to the directory that <see
        /// cref="ParentDirectory"/> would compute. Not part of the path's value. Deliberately not volatile or locked: a reference is read and written
        /// atomically and the parent is fully constructed before it is stored, so a race only computes an equal parent again.
        /// </summary>
        internal IAbsoluteDirectoryPath? KnownParentDirectory { get; set; }

        public DateTime CreationTime
        {
            get {
                EnsureExists();
                return File.GetCreationTime(PathExport);
            }
            set {
                EnsureExists();
                File.SetCreationTime(PathExport, value);
            }
        }

        public DateTime CreationTimeUtc
        {
            get {
                EnsureExists();
                return File.GetCreationTimeUtc(PathExport);
            }
            set {
                EnsureExists();
                File.SetCreationTimeUtc(PathExport, value);
            }
        }

        public DateTime LastAccessTime
        {
            get {
                EnsureExists();
                return File.GetLastAccessTime(PathExport);
            }
            set {
                EnsureExists();
                File.SetLastAccessTime(PathExport, value);
            }
        }

        public DateTime LastAccessTimeUtc
        {
            get {
                EnsureExists();
                return File.GetLastAccessTimeUtc(PathExport);
            }
            set {
                EnsureExists();
                File.SetLastAccessTimeUtc(PathExport, value);
            }
        }

        public DateTime LastWriteTime
        {
            get {
                EnsureExists();
                return File.GetLastWriteTime(PathExport);
            }
            set {
                EnsureExists();
                File.SetLastWriteTime(PathExport, value);
            }
        }

        public DateTime LastWriteTimeUtc
        {
            get {
                EnsureExists();
                return File.GetLastWriteTimeUtc(PathExport);
            }
            set {
                EnsureExists();
                File.SetLastWriteTimeUtc(PathExport, value);
            }
        }

        public abstract CachedEntryInfo GetInfo();

        public abstract IAbsoluteDirectoryPath GetLastExistingDirectory();

        /// <summary>
        /// This method is necessary before calling some operations because they work on both files and directories.
        /// </summary>
        internal abstract void EnsureExists();
    }
}
