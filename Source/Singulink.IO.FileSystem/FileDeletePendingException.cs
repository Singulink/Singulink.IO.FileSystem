namespace Singulink.IO;

/// <summary>
/// The exception that is thrown when a file cannot be used because it was deleted and stays until the handles that are open on it are closed.
/// </summary>
/// <remarks>
/// <para>
/// On Windows a file that was deleted while handles were open on it stays, and cannot be opened, until they are all closed, and then its deletion
/// completes by itself. Windows reports such a file as access denied. This library throws this exception for it instead, with the <see
/// cref="Exception.HResult"/> of a sharing violation, which is what an <see cref="IOException"/> for a file that another handle keeps from being used has:
/// for a caller that only catches <see cref="IOException"/> or checks the <see cref="Exception.HResult"/>, both are a file that is in use. This type tells
/// them apart: a file in use is still there when the handles are closed, and a file whose deletion is pending is not.</para>
/// <para>
/// Windows only.</para>
/// </remarks>
[Serializable]
public class FileDeletePendingException : IOException
{
    /// <summary>
    /// Initializes a new instance of the <see cref="FileDeletePendingException"/> class.
    /// </summary>
    public FileDeletePendingException() { }

    /// <summary>
    /// Initializes a new instance of the <see cref="FileDeletePendingException"/> class.
    /// </summary>
    public FileDeletePendingException(string message) : base(message) { }

    /// <summary>
    /// Initializes a new instance of the <see cref="FileDeletePendingException"/> class.
    /// </summary>
    public FileDeletePendingException(string message, Exception innerException) : base(message, innerException) { }

    /// <summary>
    /// Initializes a new instance of the <see cref="FileDeletePendingException"/> class.
    /// </summary>
    public FileDeletePendingException(string? message, int hresult) : base(message, hresult)
    {
    }
}
