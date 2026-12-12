namespace Singulink.IO;

/// <summary>
/// Specifies the outcome of a delete of a file that returns its expected outcomes instead of throwing, such as <see cref="IAbsoluteFilePath.TryDelete"/>.
/// </summary>
/// <remarks>
/// It is the <see cref="FileDeleteResult.Status"/> of a <see cref="FileDeleteResult"/>, whose <see cref="FileDeleteResult.ThrowIfFailed"/> throws the
/// exception that stands for it.
/// </remarks>
public enum FileDeleteStatus
{
    /// <summary>
    /// The file was there and was deleted.
    /// </summary>
    Deleted,

    /// <summary>
    /// The file was not deleted because it does not exist. Its parent directory exists.
    /// </summary>
    NotFound,

    /// <summary>
    /// The file was not deleted because its parent directory does not exist, which includes a volume that is not there and, on Windows, a directory whose
    /// deletion is pending. Whether the file exists is not known.
    /// </summary>
    DirectoryNotFound,

    /// <summary>
    /// The file cannot be deleted now because another party has a handle open on it that does not share deletion (<see cref="FileShare.Delete"/>). The
    /// file exists and stays when that handle is closed: a caller that tries again then deletes it, or finds it gone (<see cref="NotFound"/>) if another
    /// party did. Windows only.
    /// </summary>
    InUse,

    /// <summary>
    /// The file was already deleted: it stays, and cannot be opened, until the handles that other parties have open on it are closed, and then its
    /// deletion completes by itself. Nothing is left to do for a caller that only wants the file gone, and one that tries again after that finds it gone
    /// (<see cref="NotFound"/>). The name cannot be used for a new file until then. Windows only.
    /// </summary>
    /// <remarks>
    /// A file in a directory whose deletion is pending gets <see cref="DirectoryNotFound"/> instead.
    /// </remarks>
    DeletePending,
}
