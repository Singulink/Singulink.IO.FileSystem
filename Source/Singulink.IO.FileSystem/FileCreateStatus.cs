namespace Singulink.IO;

/// <summary>
/// Specifies the outcome of a creation of a file that returns its expected outcomes instead of throwing, such as <see
/// cref="IAbsoluteFilePath.TryCreateNew"/>.
/// </summary>
/// <remarks>
/// It is the <see cref="FileCreateResult.Status"/> of a <see cref="FileCreateResult"/>, whose <see cref="FileCreateResult.ThrowIfFailed"/> throws the
/// exception that stands for it.
/// </remarks>
public enum FileCreateStatus
{
    /// <summary>
    /// The file was not there and was created, empty.
    /// </summary>
    Created,

    /// <summary>
    /// The file was not created because a file, a directory or a symbolic link exists at its path. What is there was not changed.
    /// </summary>
    AlreadyExists,

    /// <summary>
    /// The file was not created because its parent directory does not exist, which includes a volume that is not there and, on Windows, a directory
    /// whose deletion is pending.
    /// </summary>
    DirectoryNotFound,

    /// <summary>
    /// The file cannot be created now because a file or directory with its name was deleted: that one stays, and keeps its name, until the handles that
    /// other parties have open on it are closed, and then its deletion completes by itself. A caller that tries again after that creates the file.
    /// Windows only.
    /// </summary>
    /// <remarks>
    /// A file in a directory whose deletion is pending gets <see cref="DirectoryNotFound"/> instead.
    /// </remarks>
    DeletePending,
}
