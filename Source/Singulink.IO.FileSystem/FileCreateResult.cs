using System.Diagnostics;

namespace Singulink.IO;

/// <summary>
/// Represents the outcome of a creation of a file that returns its expected outcomes instead of throwing, such as <see
/// cref="IAbsoluteFilePath.TryCreateNew"/>.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Status"/> says what happened, and <see cref="ThrowIfFailed"/> throws the exception that stands for it if the file was not created. A caller
/// that handles some statuses itself checks them first and calls <see cref="ThrowIfFailed"/> for the rest, so that it neither words a message of its own
/// nor has to know error codes.</para>
/// <para>
/// The <see langword="default"/> value has the status <see cref="FileCreateStatus.Created"/>, and its <see cref="ThrowIfFailed"/> does nothing.</para>
/// </remarks>
public readonly struct FileCreateResult
{
    // Null only in the default value, whose status is Created, for which nothing reads it.
    private readonly IAbsoluteFilePath _file;

    internal FileCreateResult(FileCreateStatus status, IAbsoluteFilePath file)
    {
        Status = status;
        _file = file;
    }

    /// <summary>
    /// Gets the outcome of the creation: <see cref="FileCreateStatus.Created"/> if the file was created; otherwise the reason that it was not.
    /// </summary>
    public FileCreateStatus Status { get; }

    /// <summary>
    /// Throws the exception that stands for the outcome of the creation, unless the file was created.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <see cref="IAbsoluteFilePath.TryCreateNew"/> has no form that throws. What comes closest is <see cref="IAbsoluteFilePath.OpenHandle"/> with <see
    /// cref="FileMode.CreateNew"/>, and the exceptions are of the types that it throws:</para>
    /// <list type="bullet">
    /// <item><see cref="FileCreateStatus.AlreadyExists"/>: the <see cref="IOException"/> that <see cref="IAbsoluteFilePath.OpenHandle"/> throws for a
    /// file that exists, with its message and <see cref="Exception.HResult"/>: the error that a file exists on Windows and <c>EEXIST</c> on Unix. It is
    /// the same exception if what exists is a directory, for which <see cref="IAbsoluteFilePath.OpenHandle"/> throws another <see cref="IOException"/>
    /// on Windows.</item>
    /// <item><see cref="FileCreateStatus.DirectoryNotFound"/>: a <see cref="DirectoryNotFoundException"/> for the parent directory of the file, which is
    /// the type that <see cref="IAbsoluteFilePath.OpenHandle"/> throws, with a message that names the directory and not the file.</item>
    /// <item><see cref="FileCreateStatus.DeletePending"/>: a <see cref="FileDeletePendingException"/> for the file, with the <see
    /// cref="Exception.HResult"/> of a sharing violation, as <see cref="IAbsoluteFilePath.OpenHandle"/> throws.</item>
    /// </list>
    /// <para>
    /// <see cref="FileCreateStatus.DeletePending"/> only occurs on Windows. Nothing but the exception is allocated, and no file is looked at.</para>
    /// </remarks>
    /// <exception cref="DirectoryNotFoundException">The file was not created because its parent directory does not exist.</exception>
    /// <exception cref="FileDeletePendingException">The file was not created because the deletion of a file or directory with its name is pending
    /// (Windows).</exception>
    /// <exception cref="IOException">The file was not created because something exists at its path.</exception>
    public void ThrowIfFailed()
    {
        if (Status is not FileCreateStatus.Created)
            throw GetException();
    }

    /// <summary>
    /// Returns the name of the <see cref="Status"/>.
    /// </summary>
    /// <returns>The name of the <see cref="FileCreateStatus"/> value of <see cref="Status"/>.</returns>
    public override string ToString() => Status.ToString();

    private IOException GetException()
    {
        return Status switch {
            FileCreateStatus.AlreadyExists when _file.PathFormat == PathFormat.Windows => Interop.Windows.GetFileExistsException(_file),
            FileCreateStatus.AlreadyExists => Interop.Unix.GetFileExistsException(_file),
            FileCreateStatus.DirectoryNotFound => Ex.NotFound(_file.ParentDirectory),
            FileCreateStatus.DeletePending => Interop.Windows.GetDeletePendingException(_file),
            _ => throw new UnreachableException(),
        };
    }
}
