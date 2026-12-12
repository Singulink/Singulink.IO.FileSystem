namespace Singulink.IO;

/// <summary>
/// Specifies the outcome of a move of a directory that returns its expected outcomes instead of throwing, such as <see
/// cref="IAbsoluteDirectoryPath.TryMoveToExclusive(IAbsoluteDirectoryPath)"/>.
/// </summary>
/// <remarks>
/// <para>
/// It is the <see cref="DirectoryMoveResult.Status"/> of a <see cref="DirectoryMoveResult"/>, whose <see cref="DirectoryMoveResult.ThrowIfFailed"/>
/// throws the exception that stands for it.</para>
/// <para>
/// The values are those of <see cref="FileMoveStatus"/> that apply to a move that never overwrites. What is not found beside the directory itself is
/// named by its parent here (<see cref="SourceParentNotFound"/>, <see cref="DestinationParentNotFound"/>), because for a directory "the source directory
/// was not found" would read as the directory that was to be moved.</para>
/// </remarks>
public enum DirectoryMoveStatus
{
    /// <summary>
    /// The directory was moved, with everything in it.
    /// </summary>
    Moved,

    /// <summary>
    /// The directory was not moved because it does not exist. Its parent directory exists.
    /// </summary>
    SourceNotFound,

    /// <summary>
    /// The directory was not moved because its parent directory does not exist, which includes a volume that is not there and, on Windows, a directory
    /// whose deletion is pending. Whether the directory exists is not known.
    /// </summary>
    SourceParentNotFound,

    /// <summary>
    /// The directory cannot be moved now because another party has a handle open on it that does not share deletion (<see cref="FileShare.Delete"/>),
    /// which is the case while another party is moving it and while it is the current directory of a process, or because another party has a file or a
    /// directory in it open, at any depth and whatever that handle shares. The directory exists. A caller that tries again once those handles are closed
    /// moves the directory, or finds it gone (<see cref="SourceNotFound"/>) if another party moved or deleted it. Windows only.
    /// </summary>
    SourceInUse,

    /// <summary>
    /// The directory cannot be moved because it was deleted: it stays, and cannot be opened, until the handles that other parties have open on it are
    /// closed, and then its deletion completes by itself. A caller that tries again after that finds it gone (<see cref="SourceNotFound"/>). Windows
    /// only.
    /// </summary>
    /// <remarks>
    /// A directory in a directory whose deletion is pending gets <see cref="SourceParentNotFound"/> instead.
    /// </remarks>
    SourceDeletePending,

    /// <summary>
    /// The directory was not moved because the parent directory of the destination does not exist, which includes, on Windows, a directory whose
    /// deletion is pending. The directory exists.
    /// </summary>
    DestinationParentNotFound,

    /// <summary>
    /// The directory was not moved because a file or directory exists at the destination, be it an empty directory or one whose deletion is pending.
    /// The directory exists.
    /// </summary>
    DestinationExists,

    /// <summary>
    /// The directory was not moved because the move could only be made by copying it, which an exclusive move never does. A destination on another volume
    /// is the usual reason. The directory exists, and so does the parent directory of the destination. Whether something exists at the destination is not
    /// known.
    /// </summary>
    /// <remarks>
    /// Trying again gives the same status until the paths or the mounts change. The other reasons include some on the same volume, such as a directory
    /// that comes from the image of a Linux container, even when it is renamed within its own parent directory: see <see
    /// cref="IAbsoluteDirectoryPath.TryMoveToExclusive(IAbsoluteDirectoryPath)"/>.
    /// </remarks>
    RequiresCopy,
}
