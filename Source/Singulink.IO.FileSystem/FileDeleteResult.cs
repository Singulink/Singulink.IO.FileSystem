using System.Diagnostics;

namespace Singulink.IO;

/// <summary>
/// Represents the outcome of a delete of a file that returns its expected outcomes instead of throwing, such as <see cref="IAbsoluteFilePath.TryDelete"/>.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Status"/> says what happened, and <see cref="ThrowIfFailed"/> throws the exception that stands for it if the file was not deleted. A caller
/// that handles some statuses itself checks them first and calls <see cref="ThrowIfFailed"/> for the rest, so that it neither words a message of its own
/// nor has to know error codes.</para>
/// <para>
/// The <see langword="default"/> value has the status <see cref="FileDeleteStatus.Deleted"/>, and its <see cref="ThrowIfFailed"/> does nothing.</para>
/// </remarks>
public readonly struct FileDeleteResult
{
    // Null only in the default value, whose status is Deleted, for which nothing reads it.
    private readonly IAbsoluteFilePath _file;

    internal FileDeleteResult(FileDeleteStatus status, IAbsoluteFilePath file)
    {
        Status = status;
        _file = file;
    }

    /// <summary>
    /// Gets the outcome of the delete: <see cref="FileDeleteStatus.Deleted"/> if the file was deleted; otherwise the reason that it was not.
    /// </summary>
    public FileDeleteStatus Status { get; }

    /// <summary>
    /// Throws the exception that <see cref="IAbsoluteFilePath.Delete(bool)"/> throws for the same outcome when it does not ignore a file that is not
    /// found, unless the file was deleted.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The exception has the type, message and <see cref="Exception.HResult"/> that <see cref="IAbsoluteFilePath.Delete(bool)"/> throws:</para>
    /// <list type="bullet">
    /// <item><see cref="FileDeleteStatus.NotFound"/>: a <see cref="FileNotFoundException"/> for the file.</item>
    /// <item><see cref="FileDeleteStatus.DirectoryNotFound"/>: a <see cref="DirectoryNotFoundException"/> for the parent directory of the file.</item>
    /// <item><see cref="FileDeleteStatus.InUse"/>: the <see cref="IOException"/> for a sharing violation on the file.</item>
    /// <item><see cref="FileDeleteStatus.DeletePending"/>: a <see cref="FileDeletePendingException"/> for the file, with the <see
    /// cref="Exception.HResult"/> of a sharing violation.</item>
    /// </list>
    /// <para>
    /// <see cref="IAbsoluteFilePath.Delete(bool)"/> that ignores a file that is not found throws nothing for <see cref="FileDeleteStatus.NotFound"/>, and
    /// for <see cref="FileDeleteStatus.DirectoryNotFound"/> it throws a <see cref="DirectoryNotFoundException"/> with the message of <see
    /// cref="File.Delete(string)"/>, which names the file and not the directory. The exceptions here are those of the form that does not ignore it.</para>
    /// <para>
    /// <see cref="FileDeleteStatus.InUse"/> and <see cref="FileDeleteStatus.DeletePending"/> only occur on Windows. Nothing but the exception is
    /// allocated, and no file is looked at.</para>
    /// </remarks>
    /// <exception cref="FileNotFoundException">The file was not deleted because it does not exist.</exception>
    /// <exception cref="DirectoryNotFoundException">The file was not deleted because its parent directory does not exist.</exception>
    /// <exception cref="FileDeletePendingException">The file was not deleted because its deletion is already pending (Windows).</exception>
    /// <exception cref="IOException">The file was not deleted because it is in use (Windows).</exception>
    public void ThrowIfFailed()
    {
        if (Status is not FileDeleteStatus.Deleted)
            throw GetException();
    }

    /// <summary>
    /// Returns the name of the <see cref="Status"/>.
    /// </summary>
    /// <returns>The name of the <see cref="FileDeleteStatus"/> value of <see cref="Status"/>.</returns>
    public override string ToString() => Status.ToString();

    private IOException GetException()
    {
        return Status switch {
            FileDeleteStatus.NotFound => Ex.NotFound(_file),
            FileDeleteStatus.DirectoryNotFound => Ex.NotFound(_file.ParentDirectory),
            FileDeleteStatus.InUse => Interop.Windows.GetDeleteInUseException(_file),
            FileDeleteStatus.DeletePending => Interop.Windows.GetDeletePendingException(_file),
            _ => throw new UnreachableException(),
        };
    }
}
