<div class="article">

# Working with Directories

Directory operations live on <xref:Singulink.IO.IAbsoluteDirectoryPath>. Like files, relative directory paths can describe a location but cannot perform I/O; combine them with an absolute base directory first. This article covers existence checks, creation, deletion, moving, flushing to disk and the small set of directory-specific properties. Enumeration has a page of its own, [Searching and Enumeration](searching-and-enumeration.md).

## Existence Checks

Directories use the same model as files: <xref:Singulink.IO.IAbsolutePath.Exists?displayProperty=nameWithType> for a quick boolean, <xref:Singulink.IO.IAbsolutePath.State?displayProperty=nameWithType> for a richer answer:

```csharp
if (!dir.Exists)
    dir.Create();

switch (dir.State)
{
    case EntryState.Exists:             /* good to go */ break;
    case EntryState.ParentExists:       /* parent is there, can create */ break;
    case EntryState.ParentDoesNotExist: /* Create() will still work */ break;
    case EntryState.WrongType:          /* a file is here */ break;
}
```

See the table in [Working with Files](file-operations.md#state) for the full meaning of each <xref:Singulink.IO.EntryState> value.

## Creating Directories

<xref:Singulink.IO.IAbsoluteDirectoryPath.Create*> creates the directory and any missing parent directories. It is idempotent; calling it on an already-existing directory does nothing.

```csharp
IAbsoluteDirectoryPath logsDir = appBase.CombineDirectory("logs/2026/04");
logsDir.Create();   // creates logs, 2026 and 04 as needed
```

> [!TIP]
> Before writing a file at a new location, the simplest pattern is to call <xref:Singulink.IO.IAbsoluteDirectoryPath.Create*> on the file's <xref:Singulink.IO.IAbsoluteFilePath.ParentDirectory?displayProperty=nameWithType>. That single call ensures every directory in the chain exists.

## Deleting Directories

<xref:Singulink.IO.IAbsoluteDirectoryPath.Delete*> has the following signature:

```csharp
void Delete(bool recursive = false, bool ignoreNotFound = true);
```

Default behavior:

- Non-recursive: the directory must be empty, or the call throws an <xref:System.IO.IOException>.
- Missing directories are ignored silently.

```csharp
dir.Delete();                             // empty directories only
dir.Delete(recursive: true);              // remove children too
dir.Delete(ignoreNotFound: false);        // throw if absent
dir.Delete(recursive: true, ignoreNotFound: false);
```

> [!CAUTION]
> `recursive: true` is destructive: every file and subdirectory below the path is removed. Confirm the path is what you expect before calling it on user-influenced input.

## Moving Directories

Use <xref:Singulink.IO.IAbsoluteDirectoryPath.MoveTo*> to rename or relocate a directory:

```csharp
dir.MoveTo(targetDir);
```

The argument is the new path of the directory itself, not its parent. The destination must be on the same volume and must not already exist; otherwise the call throws an <xref:System.IO.IOException>. To move across volumes, enumerate the contents and copy them instead (see the [Mirror a Structure](#mirror-a-structure) pattern below).

#### TryMoveToExclusive

A directory is often moved to take it out of use or to claim it. Examples are a working directory that is moved into place when it is complete, and a directory that is moved aside before it is deleted. Then it matters why a move did not happen, but a <xref:System.IO.DirectoryNotFoundException> from <xref:Singulink.IO.IAbsoluteDirectoryPath.MoveTo*> can mean any of three directories: the directory itself, its parent directory or the directory it was to be moved into. <xref:Singulink.IO.IAbsoluteDirectoryPath.TryMoveToExclusive*> moves the directory and returns a <xref:Singulink.IO.DirectoryMoveResult> instead:

```csharp
switch (workDir.TryMoveToExclusive(finalDir).Status)
{
    case DirectoryMoveStatus.Moved:
        // The directory is in place, with everything in it.
        break;

    case DirectoryMoveStatus.DestinationExists:
        // Another party was first. Nothing was replaced or merged.
        break;
}
```

When several attempts move the same directory at the same time, at most one of them succeeds. A destination that is there is never replaced, not even an empty directory, which a plain rename replaces on Unix. [Publishing a Directory](exclusive-moves.md#publishing-a-directory) handles every status, and [Directory Moves](../reference/operation-results.md#directory-moves) gives what each one means.

## Flushing to Disk

Creating, renaming, moving or deleting a file or directory changes the entries of the directory it is in. The operating system writes those changes to the disk some time later. <xref:Singulink.IO.IAbsoluteDirectoryPath.FlushToDisk*> forces the entries of an existing directory onto the disk, so that what was created in, renamed into or removed from it survives a power loss or an operating system crash:

```csharp
IAbsoluteFilePath file = dir.CombineFile("journal.dat");

using (FileStream s = file.OpenStream(FileMode.CreateNew, FileAccess.Write))
{
    s.Write(data);
    s.Flush(flushToDisk: true);   // the contents, after the file was created
}

dir.FlushToDisk();                // the name
```

The flush covers only the directory's own entries, not the files in it or its subdirectories. What a directory flush does differs between Windows and Unix, so the order of the flushes matters: see [Making Writes Survive a Crash](durable-writes.md) for the pattern, and [Flushing to Disk by Platform](../reference/flushing.md#directories) for the exact behaviour.

> [!NOTE]
> A missing directory throws <xref:System.IO.DirectoryNotFoundException> by default, unlike <xref:Singulink.IO.IAbsoluteDirectoryPath.Delete*>. Pass `ignoreNotFound: true` where a missing directory is expected.

## Useful Properties

#### IsRoot

<xref:Singulink.IO.IAbsoluteDirectoryPath.IsRoot> is `true` for a root directory (`C:\`, `/`, a UNC share root). Roots have no parent, so <xref:Singulink.IO.IPath.HasParentDirectory?displayProperty=nameWithType> is `false`.

```csharp
bool isRoot = file.RootDirectory.IsRoot;   // true
```

#### IsEmpty

<xref:Singulink.IO.IAbsoluteDirectoryPath.IsEmpty> returns `true` if the directory exists and contains no entries:

```csharp
if (dir.Exists && dir.IsEmpty)
    dir.Delete();
```

<xref:Singulink.IO.IAbsoluteDirectoryPath.IsEmpty> requires the directory to exist; otherwise the underlying API throws.

## Attributes and Timestamps

These members are inherited from <xref:Singulink.IO.IAbsolutePath>, the same as for files:

```csharp
FileAttributes attributes = dir.Attributes;
DateTime createdUtc = dir.CreationTimeUtc;
dir.LastWriteTimeUtc = DateTime.UtcNow;
```

For a single consistent snapshot, call <xref:Singulink.IO.IAbsoluteDirectoryPath.GetInfo*> to obtain a <xref:Singulink.IO.CachedDirectoryInfo>. See [Reading Metadata in One Call](cached-entry-info.md).

## Common Patterns

#### Clear a Directory

```csharp
dir.Delete(recursive: true);
dir.Create();
```

This is the simplest reliable way to start from an empty directory. It avoids enumerate-and-delete races.

#### Mirror a Structure

```csharp
foreach (IRelativeFilePath rel in source.GetRelativeChildFiles("*", new SearchOptions { Recursive = true }))
{
    IAbsoluteFilePath dest = target + rel;
    dest.ParentDirectory.Create();
    (source + rel).CopyTo(dest, overwrite: true);
}
```

See [Searching and Enumeration](searching-and-enumeration.md) for the full enumeration surface.

#### Prune Old Files

```csharp
foreach (IAbsoluteFilePath log in dir.GetChildFiles("*.log"))
{
    if (log.LastWriteTimeUtc < DateTime.UtcNow.AddDays(-7))
        log.Delete();
}
```

## Disk Space and Drive Type

Every absolute directory exposes disk-space information for the volume it lives on via <xref:Singulink.IO.IAbsoluteDirectoryPath.AvailableFreeSpace>, <xref:Singulink.IO.IAbsoluteDirectoryPath.TotalFreeSpace>, <xref:Singulink.IO.IAbsoluteDirectoryPath.TotalSize>, <xref:Singulink.IO.IAbsoluteDirectoryPath.DriveType> and <xref:Singulink.IO.IAbsoluteDirectoryPath.FileSystem>:

```csharp
long available = dir.AvailableFreeSpace;
long totalFree = dir.TotalFreeSpace;
long totalSize = dir.TotalSize;
DriveType driveType = dir.DriveType;
string fileSystem = dir.FileSystem;   // e.g. "NTFS"
```

See [Drive and Disk Information](drive-and-disk-info.md).

## Next Steps

These guides extend what you can do with a directory:

- [Searching and Enumeration](searching-and-enumeration.md): query the contents of a directory.
- [Reading Metadata in One Call](cached-entry-info.md): work with consistent metadata snapshots.
- [Drive and Disk Information](drive-and-disk-info.md): pre-flight free-space checks and drive metadata.

</div>
