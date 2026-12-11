<div class="article">

# Making Writes Survive a Crash

Closing a stream does not put its data on the disk. It hands the data to the operating system, which writes it some time later. A power loss or an operating system crash before then loses it. This page shows how to write a file so that it is on the disk, under its name, when your code moves on.

### Who Needs This

Most apps can skip this page: a crash that loses the last few seconds of writes is not a problem for them. This page is for code that has to know a write is safe, such as a store, a journal or a queue.

## Write, Flush, Rename, Flush

Write the new contents under a temporary name, so that the final name never holds a half-written file. Then flush in this order, which works on both Windows and Unix:

```csharp
IAbsoluteFilePath finalFile = dataDir.CombineFile("state.json");
IAbsoluteFilePath tempFile = finalFile.AddExtension(".tmp");

using (FileStream s = tempFile.OpenStream(FileMode.Create, FileAccess.Write))
    s.Write(data);                              // the stream is disposed, so the OS has all the data

tempFile.FlushToDisk();                         // 1. the contents, before the file gets its final name
tempFile.MoveTo(finalFile, overwrite: true);    // 2. the rename
finalFile.FlushToDisk();                        // 3. Windows: forces the rename to disk
finalFile.ParentDirectory.FlushToDisk();        // 4. Unix: flushes the entries of the directory
```

Steps 3 and 4 are there because the name of a file is an entry of its directory, not part of the file. The two platforms make that entry durable in different ways:

| Platform | A change to a directory is durable once |
|---|---|
| Windows | A file on the same volume is flushed **after** the change. NTFS records directory changes in its log, and a file flush forces the log to disk. <xref:Singulink.IO.IAbsoluteDirectoryPath.FlushToDisk*?displayProperty=nameWithType> flushes nothing there. |
| Unix | The directory itself is flushed after the change, which <xref:Singulink.IO.IAbsoluteDirectoryPath.FlushToDisk*?displayProperty=nameWithType> does. |

> [!IMPORTANT]
> On Windows the file flush has to come after the rename. Flushing a file and then renaming it leaves the rename unflushed there, no matter which directories are flushed afterwards.

The same rule covers a file that was just created in place, as in the first two flushes of [Working with Files](file-operations.md#flushing-to-disk): flush the file after creating it, then flush its directory.

## Replacing an Existing File

<xref:Singulink.IO.IAbsoluteFilePath.Replace*> replaces the contents of an existing file with the temporary file and can keep the old contents as a backup. It changes the directory as a rename does, so the flushes after it are the same:

```csharp
tempFile.FlushToDisk();                                 // the new contents

if (finalFile.Exists)
    tempFile.Replace(finalFile, backupFile: backupFile);    // the old contents become backupFile
else
    tempFile.MoveTo(finalFile);                         // the first time, there is nothing to replace

finalFile.FlushToDisk();                                // Windows: the change to the directory
finalFile.ParentDirectory.FlushToDisk();                // Unix: the change to the directory
```

Pass `backupFile: null` to keep no backup. A backup file in another directory changes that directory too, so flush that directory as well on Unix.

## Flushing Through an Open Handle

Code that writes through a handle from <xref:Singulink.IO.IAbsoluteFilePath.OpenHandle*> flushes through the same handle with <xref:Singulink.IO.FilePath.FlushToDisk(Microsoft.Win32.SafeHandles.SafeFileHandle)?displayProperty=nameWithType>:

```csharp
using (SafeFileHandle handle = tempFile.OpenHandle(FileMode.CreateNew, FileAccess.Write, preallocationSize: data.Length))
{
    RandomAccess.Write(handle, data, fileOffset: 0);
    FilePath.FlushToDisk(handle);               // throws for every failure of the flush
}
```

Use it rather than <xref:System.IO.RandomAccess.FlushToDisk*?displayProperty=nameWithType>, which returns normally for some flushes that did not happen, such as on a volume that ext4 has made read-only after an error. On Windows the handle needs write access. See [Through an Open Handle](../reference/flushing.md#through-an-open-handle).

## Files That May Be Gone

A flush of a file or directory that does not exist throws by default: nothing was made durable, and that is usually a mistake. Where another process may delete the file at any time, pass `ignoreNotFound: true`:

```csharp
file.FlushToDisk(ignoreNotFound: true);         // a missing file is fine; a missing directory still throws
```

On Windows, `ignoreNotFound: true` on a directory flush skips the only check that it makes, so nothing at all is checked there. [Missing Files and Directories](../reference/flushing.md#missing-files-and-directories) gives each case.

## Moved Directories and New Files

The operations that change directories do not flush anything themselves:

| Operation | To make it durable, flush afterwards |
|---|---|
| <xref:Singulink.IO.IAbsoluteDirectoryPath.MoveTo*?displayProperty=nameWithType> or <xref:Singulink.IO.IAbsoluteDirectoryPath.TryMoveToExclusive*?displayProperty=nameWithType> | Both parent directories, the old one and the new one. On Windows, a file on the same volume flushed after the move is what makes it durable. |
| <xref:Singulink.IO.IAbsoluteFilePath.TryCreateNew*?displayProperty=nameWithType> | The new file, then its directory |
| <xref:Singulink.IO.IAbsoluteFilePath.TryMoveToExclusive*?displayProperty=nameWithType> | The moved file, then its new directory |

## Where Flushing Cannot Help

A flush is only as good as the file system under it:

- On Windows, file systems that keep no log of directory changes, such as FAT32 and exFAT, give no guarantee for names.
- On Unix, some file systems, network mounts in particular, refuse to flush a directory. The library tolerates that: the call returns normally, and the names are only as durable as that file system makes them.

[Flushing to Disk by Platform](../reference/flushing.md) gives the exact behaviour.

</div>
