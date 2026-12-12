using System.Diagnostics;

namespace Singulink.IO;

/// <summary>
/// Represents the outcome of a move of a directory that returns its expected outcomes instead of throwing, such as <see
/// cref="IAbsoluteDirectoryPath.TryMoveToExclusive(IAbsoluteDirectoryPath)"/>.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Status"/> says what happened, and <see cref="ThrowIfFailed"/> throws the exception that stands for it if the directory was not moved. A
/// caller that handles some statuses itself checks them first and calls <see cref="ThrowIfFailed"/> for the rest, so that it neither words a message of
/// its own nor has to know error codes.</para>
/// <para>
/// The <see langword="default"/> value has the status <see cref="DirectoryMoveStatus.Moved"/>, and its <see cref="ThrowIfFailed"/> does nothing.</para>
/// </remarks>
public readonly struct DirectoryMoveResult
{
    // Null only in the default value, whose status is Moved, for which nothing reads them.
    private readonly IAbsoluteDirectoryPath _source;
    private readonly IAbsoluteDirectoryPath _destination;

    internal DirectoryMoveResult(DirectoryMoveStatus status, IAbsoluteDirectoryPath source, IAbsoluteDirectoryPath destination)
    {
        Status = status;
        _source = source;
        _destination = destination;
    }

    /// <summary>
    /// Gets the outcome of the move: <see cref="DirectoryMoveStatus.Moved"/> if the directory was moved; otherwise the reason that it was not.
    /// </summary>
    public DirectoryMoveStatus Status { get; }

    /// <summary>
    /// Throws the exception that stands for the outcome of the move, unless the directory was moved.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <see cref="IAbsoluteDirectoryPath.TryMoveToExclusive"/> has no form that throws. The exceptions are those that <see
    /// cref="FileMoveResult.ThrowIfFailed"/> throws for the same outcomes of a move of a file, for a directory:</para>
    /// <list type="bullet">
    /// <item><see cref="DirectoryMoveStatus.SourceNotFound"/>: a <see cref="DirectoryNotFoundException"/> for the directory.</item>
    /// <item><see cref="DirectoryMoveStatus.SourceParentNotFound"/>: a <see cref="DirectoryNotFoundException"/> for the parent directory of the
    /// directory.</item>
    /// <item><see cref="DirectoryMoveStatus.SourceInUse"/>: the <see cref="IOException"/> for a sharing violation on the directory, whether it is the
    /// directory or something in it that is open.</item>
    /// <item><see cref="DirectoryMoveStatus.SourceDeletePending"/>: a <see cref="FileDeletePendingException"/> for the directory, with the <see
    /// cref="Exception.HResult"/> of a sharing violation and a message that says that it is a directory.</item>
    /// <item><see cref="DirectoryMoveStatus.DestinationParentNotFound"/>: a <see cref="DirectoryNotFoundException"/> for the parent directory of the
    /// destination.</item>
    /// <item><see cref="DirectoryMoveStatus.DestinationExists"/>: the <see cref="IOException"/> of the rename that found the destination there, which is
    /// <c>ERROR_ALREADY_EXISTS</c> on Windows and <c>EEXIST</c> on Unix.</item>
    /// <item><see cref="DirectoryMoveStatus.RequiresCopy"/>: the <see cref="IOException"/> of the rename that could not be made, which is
    /// <c>ERROR_NOT_SAME_DEVICE</c> on Windows and <c>EXDEV</c> on Unix.</item>
    /// </list>
    /// <para>
    /// The two statuses for something that was not found beside the directory itself have the same type of exception as the one for the directory, and
    /// differ in the directory that the message names. <see cref="DirectoryMoveStatus.SourceInUse"/> and <see
    /// cref="DirectoryMoveStatus.SourceDeletePending"/> only occur on Windows, and the message of the first is that of the operating system there.
    /// Nothing but the exception is allocated, and no directory is looked at.</para>
    /// </remarks>
    /// <exception cref="DirectoryNotFoundException">The directory was not moved because it, its parent directory or the parent directory of the
    /// destination does not exist.</exception>
    /// <exception cref="FileDeletePendingException">The directory was not moved because its deletion is pending (Windows).</exception>
    /// <exception cref="IOException">The directory was not moved because it or something in it is in use (Windows), the destination exists or the
    /// move could only be made by copying.</exception>
    public void ThrowIfFailed()
    {
        if (Status is not DirectoryMoveStatus.Moved)
            throw GetException();
    }

    /// <summary>
    /// Returns the name of the <see cref="Status"/>.
    /// </summary>
    /// <returns>The name of the <see cref="DirectoryMoveStatus"/> value of <see cref="Status"/>.</returns>
    public override string ToString() => Status.ToString();

    private IOException GetException()
    {
        return Status switch {
            DirectoryMoveStatus.SourceNotFound => Ex.NotFound(_source),
            DirectoryMoveStatus.SourceParentNotFound => Ex.NotFound(_source.ParentDirectory ?? _source),
            DirectoryMoveStatus.SourceInUse => Interop.Windows.GetSourceInUseException(_source),
            DirectoryMoveStatus.SourceDeletePending => Interop.Windows.GetDeletePendingException(_source),
            DirectoryMoveStatus.DestinationParentNotFound => Ex.NotFound(_destination.ParentDirectory ?? _destination),
            DirectoryMoveStatus.DestinationExists when _source.PathFormat == PathFormat.Windows => Interop.Windows.GetDestinationExistsException(_destination),
            DirectoryMoveStatus.DestinationExists => Interop.Unix.GetDestinationExistsException(_source, _destination),
            DirectoryMoveStatus.RequiresCopy when _source.PathFormat == PathFormat.Windows =>
                Interop.Windows.GetNotSameDeviceException(_destination),
            DirectoryMoveStatus.RequiresCopy => Interop.Unix.GetCrossDeviceException(_source, _destination),
            _ => throw new UnreachableException(),
        };
    }
}
