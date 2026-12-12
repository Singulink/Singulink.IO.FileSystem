using System.Diagnostics;

namespace Singulink.IO;

/// <summary>
/// Represents the outcome of a move of a file that returns its expected outcomes instead of throwing, such as <see
/// cref="IAbsoluteFilePath.TryMoveToExclusive(IAbsoluteFilePath, bool)"/>.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Status"/> says what happened, and <see cref="ThrowIfFailed"/> throws the exception that stands for it if the file was not moved. A caller
/// that handles some statuses itself checks them first and calls <see cref="ThrowIfFailed"/> for the rest, so that it neither words a message of its own
/// nor has to know error codes.</para>
/// <para>
/// The <see langword="default"/> value has the status <see cref="FileMoveStatus.Moved"/>, and its <see cref="ThrowIfFailed"/> does nothing.</para>
/// </remarks>
public readonly struct FileMoveResult
{
    // Null only in the default value, whose status is Moved, for which nothing reads them.
    private readonly IAbsoluteFilePath _source;
    private readonly IAbsoluteFilePath _destination;

    internal FileMoveResult(FileMoveStatus status, IAbsoluteFilePath source, IAbsoluteFilePath destination)
    {
        Status = status;
        _source = source;
        _destination = destination;
    }

    /// <summary>
    /// Gets the outcome of the move: <see cref="FileMoveStatus.Moved"/> if the file was moved; otherwise the reason that it was not.
    /// </summary>
    public FileMoveStatus Status { get; }

    /// <summary>
    /// Throws the exception that <see cref="IAbsoluteFilePath.MoveToExclusive"/> throws for the same outcome of the same move, unless the file was
    /// moved.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <see cref="IAbsoluteFilePath.MoveToExclusive"/> is <see cref="IAbsoluteFilePath.TryMoveToExclusive"/> followed by a call of this method, so the two
    /// cannot differ. The exception has the type, message and <see cref="Exception.HResult"/> that the move gets on the platform that the paths are
    /// for:</para>
    /// <list type="bullet">
    /// <item><see cref="FileMoveStatus.SourceNotFound"/>: a <see cref="FileNotFoundException"/> for the file.</item>
    /// <item><see cref="FileMoveStatus.SourceDirectoryNotFound"/>: a <see cref="DirectoryNotFoundException"/> for the parent directory of the
    /// file.</item>
    /// <item><see cref="FileMoveStatus.SourceInUse"/>: the <see cref="IOException"/> for a sharing violation on the file.</item>
    /// <item><see cref="FileMoveStatus.SourceDeletePending"/>: a <see cref="FileDeletePendingException"/> for the file, with the <see
    /// cref="Exception.HResult"/> of a sharing violation.</item>
    /// <item><see cref="FileMoveStatus.DestinationDirectoryNotFound"/>: a <see cref="DirectoryNotFoundException"/> for the parent directory of the
    /// destination.</item>
    /// <item><see cref="FileMoveStatus.DestinationExists"/>: the <see cref="IOException"/> of the rename that found the destination there, which is
    /// <c>ERROR_ALREADY_EXISTS</c> on Windows and <c>EEXIST</c> on Unix.</item>
    /// <item><see cref="FileMoveStatus.DestinationDeletePending"/>: a <see cref="FileDeletePendingException"/> for the destination, with the <see
    /// cref="Exception.HResult"/> of a sharing violation.</item>
    /// <item><see cref="FileMoveStatus.RequiresCopy"/>: the <see cref="IOException"/> of the rename that could not be made, which is
    /// <c>ERROR_NOT_SAME_DEVICE</c> on Windows and <c>EXDEV</c> on Unix.</item>
    /// </list>
    /// <para>
    /// <see cref="FileMoveStatus.SourceInUse"/>, <see cref="FileMoveStatus.SourceDeletePending"/> and <see cref="FileMoveStatus.DestinationDeletePending"/>
    /// only occur on Windows, and the message of the first is the operating system's there. Nothing but the exception is allocated, and no file is looked
    /// at.</para>
    /// </remarks>
    /// <exception cref="FileNotFoundException">The file was not moved because it does not exist.</exception>
    /// <exception cref="DirectoryNotFoundException">The file was not moved because its parent directory or the parent directory of the destination does
    /// not exist.</exception>
    /// <exception cref="FileDeletePendingException">The file was not moved because its deletion or that of the destination that was to be overwritten is
    /// pending (Windows).</exception>
    /// <exception cref="IOException">The file was not moved because it is in use (Windows), the destination exists or the move could only be made
    /// by copying.</exception>
    public void ThrowIfFailed()
    {
        if (Status is not FileMoveStatus.Moved)
            throw GetException();
    }

    /// <summary>
    /// Returns the name of the <see cref="Status"/>.
    /// </summary>
    /// <returns>The name of the <see cref="FileMoveStatus"/> value of <see cref="Status"/>.</returns>
    public override string ToString() => Status.ToString();

    private IOException GetException()
    {
        return Status switch {
            FileMoveStatus.SourceNotFound => Ex.NotFound(_source),
            FileMoveStatus.SourceDirectoryNotFound => Ex.NotFound(_source.ParentDirectory),
            FileMoveStatus.SourceInUse => Interop.Windows.GetSourceInUseException(_source),
            FileMoveStatus.SourceDeletePending => Interop.Windows.GetDeletePendingException(_source),
            FileMoveStatus.DestinationDirectoryNotFound => Ex.NotFound(_destination.ParentDirectory),
            FileMoveStatus.DestinationExists when _source.PathFormat == PathFormat.Windows => Interop.Windows.GetDestinationExistsException(_destination),
            FileMoveStatus.DestinationExists => Interop.Unix.GetDestinationExistsException(_source, _destination),
            FileMoveStatus.DestinationDeletePending => Interop.Windows.GetDeletePendingException(_destination),
            FileMoveStatus.RequiresCopy when _source.PathFormat == PathFormat.Windows => Interop.Windows.GetNotSameDeviceException(_destination),
            FileMoveStatus.RequiresCopy => Interop.Unix.GetCrossDeviceException(_source, _destination),
            _ => throw new UnreachableException(),
        };
    }
}
