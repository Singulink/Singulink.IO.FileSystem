namespace Singulink.IO;

/// <summary>
/// Specifies the outcome of a move of a file that returns its expected outcomes instead of throwing, such as <see
/// cref="IAbsoluteFilePath.TryMoveToExclusive(IAbsoluteFilePath, bool)"/>.
/// </summary>
/// <remarks>
/// It is the <see cref="FileMoveResult.Status"/> of a <see cref="FileMoveResult"/>, whose <see cref="FileMoveResult.ThrowIfFailed"/> throws the
/// exception that stands for it.
/// </remarks>
public enum FileMoveStatus
{
    /// <summary>
    /// The file was moved.
    /// </summary>
    Moved,

    /// <summary>
    /// The file was not moved because it does not exist. Its parent directory exists.
    /// </summary>
    SourceNotFound,

    /// <summary>
    /// The file was not moved because its parent directory does not exist, which includes a volume that is not there and, on Windows, a directory whose
    /// deletion is pending. Whether the file exists is not known.
    /// </summary>
    SourceDirectoryNotFound,

    /// <summary>
    /// The file cannot be moved now because another party has a handle open on it that does not share deletion (<see cref="FileShare.Delete"/>), which
    /// is the case while another party is moving it. The file exists. A caller that tries again once that handle is closed moves the file, or finds it
    /// gone (<see cref="SourceNotFound"/>) if the other party moved or deleted it. Windows only.
    /// </summary>
    SourceInUse,

    /// <summary>
    /// The file cannot be moved because it was deleted: it stays, and cannot be opened, until the handles that other parties have open on it are closed,
    /// and then its deletion completes by itself. A caller that tries again after that finds it gone (<see cref="SourceNotFound"/>). Windows only.
    /// </summary>
    /// <remarks>
    /// A file in a directory whose deletion is pending gets <see cref="SourceDirectoryNotFound"/> instead.
    /// </remarks>
    SourceDeletePending,

    /// <summary>
    /// The file was not moved because the parent directory of the destination does not exist, which includes, on Windows, a directory whose deletion is
    /// pending. The file exists.
    /// </summary>
    DestinationDirectoryNotFound,

    /// <summary>
    /// The file was not moved because a file or directory exists at the destination and overwriting it was not allowed. The file exists.
    /// </summary>
    DestinationExists,

    /// <summary>
    /// The file cannot be moved now because the file at the destination, which was to be overwritten, was deleted: it stays, and cannot be replaced,
    /// until the handles that other parties have open on it are closed, and then its deletion completes by itself. The file exists. A caller that tries
    /// again after that moves the file. Without overwriting, such a destination is <see cref="DestinationExists"/>. Windows only.
    /// </summary>
    /// <remarks>
    /// A destination in a directory whose deletion is pending gets <see cref="DestinationDirectoryNotFound"/> instead.
    /// </remarks>
    DestinationDeletePending,

    /// <summary>
    /// The file was not moved because the move could only be made by copying it, which an exclusive move never does. A destination on another volume is
    /// the usual reason. The file exists, and so does the parent directory of the destination. Whether something exists at the destination is not known.
    /// </summary>
    /// <remarks>
    /// Trying again gives the same status until the paths or the mounts change. The other reasons include some on the same volume, such as a move from
    /// <c>C:\a</c> to <c>\\localhost\C$\b</c> on Windows: see <see cref="IAbsoluteFilePath.TryMoveToExclusive(IAbsoluteFilePath, bool)"/>.
    /// </remarks>
    RequiresCopy,
}
