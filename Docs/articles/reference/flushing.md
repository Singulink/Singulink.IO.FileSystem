<div class="article">

# Flushing to Disk by Platform

This page gives the exact behaviour of <xref:Singulink.IO.IAbsoluteFilePath.FlushToDisk*?displayProperty=nameWithType>, <xref:Singulink.IO.FilePath.FlushToDisk(Microsoft.Win32.SafeHandles.SafeFileHandle)?displayProperty=nameWithType> and <xref:Singulink.IO.IAbsoluteDirectoryPath.FlushToDisk*?displayProperty=nameWithType> on each platform. For the pattern that uses them, see [Making Writes Survive a Crash](../guides/durable-writes.md).

## Files

<xref:Singulink.IO.IAbsoluteFilePath.FlushToDisk*?displayProperty=nameWithType> forces the data and metadata of an existing file onto the disk before it returns, so that they survive a power loss or an operating system crash.

| Rule | Detail |
|---|---|
| Write access | The file is opened for writing while it is flushed, because Windows only flushes a file through a handle with write access. A read-only file therefore cannot be flushed, and throws <xref:Singulink.IO.UnauthorizedIOAccessException>. |
| Other handles | Other handles that are open on the file must share writing: the flush itself shares reading, writing and deletion. On Unix, where sharing is advisory, only a handle that shares nothing blocks the flush. |
| What is flushed | Only data that the operating system already has. If a <xref:System.IO.FileStream> on the file is still open, flush or dispose it first, or call <xref:System.IO.FileStream.Flush(System.Boolean)?displayProperty=nameWithType> on it with `true` instead, which writes the stream's buffer and then flushes the file to disk. |
| The name | Not flushed. The name of a file is an entry of its directory and not part of the file (see [Names of Files and Directories](#names-of-files-and-directories)). |
| Errors | Every error of the flush throws, as for [an open handle](#through-an-open-handle). |

#### Through an Open Handle

<xref:Singulink.IO.FilePath.FlushToDisk(Microsoft.Win32.SafeHandles.SafeFileHandle)?displayProperty=nameWithType> flushes a file through a handle that is already open, such as one from <xref:Singulink.IO.IAbsoluteFilePath.OpenHandle*>. It calls the operating system itself and throws for every error it reports. <xref:Singulink.IO.IAbsoluteFilePath.FlushToDisk*?displayProperty=nameWithType> flushes the same way.

<xref:System.IO.RandomAccess.FlushToDisk*?displayProperty=nameWithType> returns normally for some flushes that did not happen:

| Case | <xref:System.IO.RandomAccess.FlushToDisk*?displayProperty=nameWithType> | <xref:Singulink.IO.FilePath.FlushToDisk(Microsoft.Win32.SafeHandles.SafeFileHandle)?displayProperty=nameWithType> |
|---|---|---|
| Unix: `fsync` fails with `EROFS`, `EINVAL` or `ENOTSUP` | Ignores the error | Throws <xref:System.IO.IOException> |
| Windows: the handle has no write access, so nothing is flushed | Ignores the access denied error | Throws <xref:Singulink.IO.UnauthorizedIOAccessException> |

The first case matters: ext4 fails `fsync` with `EROFS` once it has made a volume read-only after an error, and the data that was not yet flushed is then lost.

The system calls are `FlushFileBuffers` on Windows and `fsync` on Unix. On Apple platforms the library tries `F_FULLFSYNC` first, because it also flushes the drive's write cache, and uses `fsync` if it fails.

The method checks the handle itself first:

| Handle | Throws |
|---|---|
| `null` | <xref:System.ArgumentNullException> |
| Invalid | <xref:System.ArgumentException> |
| Closed | <xref:System.ObjectDisposedException> |

## Directories

<xref:Singulink.IO.IAbsoluteDirectoryPath.FlushToDisk*?displayProperty=nameWithType> forces the entries of an existing directory onto the disk, so that what was created in, renamed into or removed from it survives a power loss or an operating system crash.

The flush covers only the directory's own entries: not the contents of the files in it, and not the entries of its subdirectories or of its parent directory. A directory's own name is an entry of its parent directory.

#### On Unix

The library opens the directory and flushes it with `fsync`. On Apple platforms it tries `F_FULLFSYNC` first, because it also flushes the drive's write cache, and uses `fsync` if it fails.

Some file systems, network mounts in particular, refuse to flush a directory. The library tolerates that: if `fsync` fails with `EINVAL`, `EBADF` or `ENOTSUP`, the call returns normally without flushing anything. The entries are then only as durable as that file system makes them by itself. Any other failure throws <xref:System.IO.IOException>.

#### On Windows

Nothing is flushed, and the call only checks that the directory exists. NTFS records changes to directories in its log, and flushing any file on the volume forces that log to disk. A change to a directory is therefore durable once a file on the same volume has been flushed after the change was made. Windows file systems that keep no such log, such as FAT32 and exFAT, give no equivalent guarantee.

> [!IMPORTANT]
> On Windows the file flush has to come after the change to the directory. Flushing a file and then renaming it leaves the rename unflushed there, no matter which directories are flushed afterwards.

## Names of Files and Directories

A file that was just created, renamed or moved is only durable under its name once its directory is flushed as well. Creating, renaming, moving or deleting a file or directory changes the entries of the directory it is in. The operating system writes those changes to the disk some time later, as it does with file data.

What makes such a change durable:

| Platform | The change to the directory is durable once |
|---|---|
| Unix | The directory is flushed with <xref:Singulink.IO.IAbsoluteDirectoryPath.FlushToDisk*?displayProperty=nameWithType> after the change. |
| Windows (NTFS) | A file on the same volume is flushed after the change. |

So code that must work on both flushes a file after the change to its directory, and then flushes the directory. [Making Writes Survive a Crash](../guides/durable-writes.md) shows it.

A moved directory is an entry of both its old and its new parent directory, so a caller flushes both of them after the move.

## Missing Files and Directories

A flush of a file or directory that does not exist throws by default. That differs from <xref:Singulink.IO.IAbsoluteFilePath.Delete*> and <xref:Singulink.IO.IAbsoluteDirectoryPath.Delete*> on purpose: if the entry is missing, nothing was made durable, and that is usually a mistake. Pass `ignoreNotFound: true` where a missing file or directory is expected, such as a file that another process may delete at any time.

| Case | File | Directory on Unix | Directory on Windows |
|---|---|---|---|
| Missing, by default | <xref:System.IO.FileNotFoundException> | <xref:System.IO.DirectoryNotFoundException> | <xref:System.IO.DirectoryNotFoundException> |
| Missing in a parent directory that exists, with `ignoreNotFound: true` | Ignored | Ignored | Ignored |
| Parent directory missing, with `ignoreNotFound: true` | <xref:System.IO.DirectoryNotFoundException> | <xref:System.IO.DirectoryNotFoundException> | Ignored |
| The path points to the other kind of entry, with `ignoreNotFound: true` | <xref:System.IO.IOException> | <xref:System.IO.IOException> | Ignored |

For files and for directories on Unix, what is ignored is the same as what `Delete` ignores: an entry that does not exist in a parent directory that does. On Windows, the existence of the directory is all that a flush checks, so with `ignoreNotFound: true` nothing is checked and no system call is made.

</div>
