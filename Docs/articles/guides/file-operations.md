<div class="article">

# Working with Files

File operations live on <xref:Singulink.IO.IAbsoluteFilePath>. Relative file paths can describe a file but cannot perform I/O; combine them with an absolute directory first (see [Combining and Navigating Paths](combining-and-navigating.md)).

Every method described here can throw <xref:System.IO.IOException> (or one of its subtypes: <xref:System.IO.FileNotFoundException>, <xref:System.IO.DirectoryNotFoundException>, <xref:Singulink.IO.UnauthorizedIOAccessException>, etc.). See [Handling Errors](exception-handling.md) for patterns.

## Existence Checks

#### Exists

<xref:Singulink.IO.IAbsolutePath.Exists?displayProperty=nameWithType> gives a quick boolean:

```csharp
if (file.Exists)
    file.Delete();
```

#### State

For richer information, use <xref:Singulink.IO.IAbsolutePath.State?displayProperty=nameWithType>. It returns one of four <xref:Singulink.IO.EntryState> values:

| Value | Meaning |
|-------|---------|
| <xref:Singulink.IO.EntryState.Exists> | The file exists. |
| <xref:Singulink.IO.EntryState.ParentExists> | The file does not exist, but its parent directory does. |
| <xref:Singulink.IO.EntryState.ParentDoesNotExist> | Neither the file nor its parent directory exist. |
| <xref:Singulink.IO.EntryState.WrongType> | A different kind of entry (e.g. a directory) exists at this path. |

```csharp
switch (file.State)
{
    case EntryState.Exists:             /* open and read */ break;
    case EntryState.ParentExists:       /* prompt user, can create */ break;
    case EntryState.ParentDoesNotExist: /* would need to create the directory tree */ break;
    case EntryState.WrongType:          /* a directory is here: refuse */ break;
}
```

> [!TIP]
> Use <xref:Singulink.IO.IAbsolutePath.State?displayProperty=nameWithType> over <xref:Singulink.IO.IAbsolutePath.Exists?displayProperty=nameWithType> when your error handling needs to distinguish between "missing" and "wrong type". <xref:Singulink.IO.EntryState.WrongType?displayProperty=nameWithType> in particular catches a class of bugs that `System.IO`'s boolean checks silently obscure.

## Opening Streams

#### OpenStream

<xref:Singulink.IO.IAbsoluteFilePath.OpenStream*> has the following signature:

```csharp
FileStream OpenStream(
    FileMode mode = FileMode.Open,
    FileAccess access = FileAccess.ReadWrite,
    FileShare share = FileShare.None,
    int bufferSize = 4096,
    FileOptions options = FileOptions.None);
```

Always wrap the returned <xref:System.IO.FileStream> in `using`:

```csharp
using FileStream stream = configFile.OpenStream(FileMode.Open, FileAccess.Read, FileShare.Read);
using StreamReader reader = new(stream);
string text = reader.ReadToEnd();
```

For writes, choose the appropriate <xref:System.IO.FileMode>:

| <xref:System.IO.FileMode> | Behavior |
|---|---|
| <xref:System.IO.FileMode.Open> | File must exist; throws otherwise. |
| <xref:System.IO.FileMode.OpenOrCreate> | Open if exists, create if not. |
| <xref:System.IO.FileMode.Create> | Always create (truncates if exists). |
| <xref:System.IO.FileMode.CreateNew> | Create; throw if exists. |
| <xref:System.IO.FileMode.Append> | Open for append (write only); create if missing. |
| <xref:System.IO.FileMode.Truncate> | Open and truncate; file must exist. |

#### OpenAsyncStream

<xref:Singulink.IO.IAbsoluteFilePath.OpenAsyncStream*> has an identical signature to <xref:Singulink.IO.IAbsoluteFilePath.OpenStream*> but always sets <xref:System.IO.FileOptions.Asynchronous?displayProperty=nameWithType>:

```csharp
using FileStream stream = file.OpenAsyncStream(FileMode.Create, FileAccess.Write);
await stream.WriteAsync(buffer);
```

> [!NOTE]
> The OS may not support asynchronous I/O for the underlying handle, and then the runtime falls back to synchronous I/O internally. The <xref:System.IO.FileOptions.Asynchronous?displayProperty=nameWithType> option only opts in to true async where the platform allows it.

## Opening Handles

A <xref:System.IO.FileStream> keeps a position and a buffer. Code that reads or writes a file in a few large pieces, at offsets it already knows, needs neither. Such code can work with the file's handle directly, through the static methods of <xref:System.IO.RandomAccess>, which take the handle and an offset.

#### OpenHandle

<xref:Singulink.IO.IAbsoluteFilePath.OpenHandle*> returns a <xref:Microsoft.Win32.SafeHandles.SafeFileHandle>. It takes the same arguments as <xref:Singulink.IO.IAbsoluteFilePath.OpenStream*> with the same defaults, except that it has no buffer size and adds a preallocation size:

```csharp
SafeFileHandle OpenHandle(
    FileMode mode = FileMode.Open,
    FileAccess access = FileAccess.ReadWrite,
    FileShare share = FileShare.None,
    FileOptions options = FileOptions.None,
    long preallocationSize = 0);
```

Dispose the handle like a stream:

```csharp
using SafeFileHandle handle = file.OpenHandle(FileMode.Open, FileAccess.Read, FileShare.Read);

byte[] header = new byte[16];
int read = RandomAccess.Read(handle, header, fileOffset: 0);
long length = RandomAccess.GetLength(handle);
```

```csharp
using SafeFileHandle handle = file.OpenHandle(FileMode.CreateNew, FileAccess.Write, preallocationSize: data.Length);

RandomAccess.Write(handle, data, fileOffset: 0);
FilePath.FlushToDisk(handle);       // see Flushing to Disk below
```

The preallocation size is a hint to the file system. It only has an effect when a file is created or overwritten with write access, and it does not change the length of the file.

> [!TIP]
> Each call on <xref:System.IO.RandomAccess> goes straight to the operating system, so a handle suits a few large reads or writes. For many small ones, the buffer of a <xref:System.IO.FileStream> is what makes them fast.

#### OpenAsyncHandle

<xref:Singulink.IO.IAbsoluteFilePath.OpenAsyncHandle*> has an identical signature to <xref:Singulink.IO.IAbsoluteFilePath.OpenHandle*> but always sets <xref:System.IO.FileOptions.Asynchronous?displayProperty=nameWithType>, for use with <xref:System.IO.RandomAccess.ReadAsync*?displayProperty=nameWithType> and <xref:System.IO.RandomAccess.WriteAsync*?displayProperty=nameWithType>:

```csharp
using SafeFileHandle handle = file.OpenAsyncHandle(FileMode.Create, FileAccess.Write);
await RandomAccess.WriteAsync(handle, buffer, fileOffset: 0);
```

## Creating Empty Files

#### TryCreateNew

Some files say everything by being there: a marker, a placeholder, a file that claims a name. <xref:Singulink.IO.IAbsoluteFilePath.TryCreateNew*> creates the file as a new, empty file without handing out a handle, and returns a <xref:Singulink.IO.FileCreateResult> that says whether this call created it:

```csharp
if (marker.TryCreateNew().Status is FileCreateStatus.Created)
{
    // This call created the marker. Of several parties that try at once, only one gets here.
}
```

The other statuses say that something already has the name, that the directory is missing, or (on Windows) that a deleted file still holds the name. [Creating a Marker File](exclusive-moves.md#creating-a-marker-file) shows them all, and [Move, Create and Delete Results](../reference/operation-results.md#creating-a-new-file) gives what each one means.

> [!NOTE]
> The new file is not flushed to disk, so after a power loss it may not be there. See [Making Writes Survive a Crash](durable-writes.md) if it must be.

## File Properties

#### Length and IsReadOnly

Use <xref:Singulink.IO.IAbsoluteFilePath.Length> and <xref:Singulink.IO.IAbsoluteFilePath.IsReadOnly>:

```csharp
long bytes = file.Length;
bool readOnly = file.IsReadOnly;
file.IsReadOnly = true;   // toggle the read-only attribute
```

#### Attributes and Timestamps

These members are inherited from <xref:Singulink.IO.IAbsolutePath>:

```csharp
FileAttributes attributes = file.Attributes;
DateTime created = file.CreationTime;          // local time
DateTime createdUtc = file.CreationTimeUtc;
DateTime accessed = file.LastAccessTime;
DateTime written = file.LastWriteTime;
DateTime writtenUtc = file.LastWriteTimeUtc;

file.Attributes |= FileAttributes.Hidden;
file.LastWriteTimeUtc = DateTime.UtcNow;
```

> [!TIP]
> Each attribute/timestamp access touches the file system. If you'll read several at once, prefer <xref:Singulink.IO.IAbsoluteFilePath.GetInfo*> which fetches everything in a single call. See [Reading Metadata in One Call](cached-entry-info.md).

## Copy, Move, Replace

#### CopyTo

Use <xref:Singulink.IO.IAbsoluteFilePath.CopyTo*>:

```csharp
file.CopyTo(destination);                 // throws if destination exists
file.CopyTo(destination, overwrite: true);
```

#### MoveTo

Use <xref:Singulink.IO.IAbsoluteFilePath.MoveTo*>:

```csharp
file.MoveTo(destination);
file.MoveTo(destination, overwrite: true);
```

> [!NOTE]
> <xref:Singulink.IO.IAbsoluteFilePath.MoveTo*> and <xref:Singulink.IO.IAbsoluteFilePath.CopyTo*> accept any <xref:Singulink.IO.IAbsoluteFilePath> as the destination, including across directories or drives. The destination's parent must already exist; call <xref:Singulink.IO.IAbsoluteDirectoryPath.Create*?displayProperty=nameWithType> on the destination's <xref:Singulink.IO.IAbsoluteFilePath.ParentDirectory?displayProperty=nameWithType> first if needed.

#### Replace

<xref:Singulink.IO.IAbsoluteFilePath.Replace*> atomically replaces the contents of an existing file with this file, optionally producing a backup of the replaced file:

```csharp
newFile.Replace(originalFile, backupFile: null);
newFile.Replace(originalFile, backupFile: backupPath, ignoreMetadataErrors: true);
```

<xref:Singulink.IO.IAbsoluteFilePath.Replace*> is the recommended way to atomically commit changes: write to a temporary file, then call it to swap the temp file into place. To make the result survive a crash as well, see [Making Writes Survive a Crash](durable-writes.md).

#### MoveToExclusive

A move can decide between parties, such as workers that each claim a job file by moving it to a name of their own. That only works if one of them wins, and <xref:Singulink.IO.IAbsoluteFilePath.MoveTo*> does not ensure it on Windows. <xref:Singulink.IO.IAbsoluteFilePath.MoveToExclusive*> moves the file so that, when several attempts move the same file at the same time, at most one of them succeeds:

```csharp
try
{
    job.MoveToExclusive(claimedJob);
    // This worker has the job.
}
catch (FileNotFoundException)
{
    // Another worker has it.
}
```

The file is never copied: a move that could only be made by copying, such as to another volume, throws an <xref:System.IO.IOException> (see [Requires Copy](../reference/operation-results.md#requires-copy)). On Windows, a party whose attempt overlaps the winner's gets an <xref:System.IO.IOException> for a sharing violation instead. See [Claiming Files and Directories](exclusive-moves.md) for the patterns, and [Exclusive Guarantee](../reference/operation-results.md#exclusive-guarantee) for exactly what is promised.

#### TryMoveToExclusive

Losing is an ordinary outcome for a party that competes for a file, and an exception is a costly way to be told. <xref:Singulink.IO.IAbsoluteFilePath.TryMoveToExclusive*> makes the same move, with the same guarantee. For the outcomes that can happen to a shared file, it returns a <xref:Singulink.IO.FileMoveResult> instead of throwing:

```csharp
switch (job.TryMoveToExclusive(claimedJob).Status)
{
    case FileMoveStatus.Moved:
        // This worker has the job.
        break;

    case FileMoveStatus.SourceNotFound:
        // Another worker has it.
        break;
}
```

The status also says which directory was missing, whether the move could only be made by copying, such as to another volume, and on Windows whether the file is in use or its deletion is pending. [Claiming a Job File](exclusive-moves.md#claiming-a-job-file) handles each status, and [File Moves](../reference/operation-results.md#file-moves) gives what each one means.

## Deleting

Use <xref:Singulink.IO.IAbsoluteFilePath.Delete*>:

```csharp
file.Delete();                      // ignores not-found by default
file.Delete(ignoreNotFound: false); // throws FileNotFoundException if absent
```

#### TryDelete

<xref:Singulink.IO.IAbsoluteFilePath.Delete*> cannot tell apart two cases:

- A file that is not there, which is often an ordinary outcome.
- A directory that is not there, which usually means that something is wrong, such as a volume that has gone away.

<xref:Singulink.IO.IAbsoluteFilePath.TryDelete*> makes the same delete and returns a <xref:Singulink.IO.FileDeleteResult> that tells them apart:

```csharp
FileDeleteResult result = record.TryDelete();

if (result.Status is FileDeleteStatus.Deleted or FileDeleteStatus.NotFound)
{
    // The record is gone.
}
```

[Deleting When Gone Is Fine](exclusive-moves.md#deleting-when-gone-is-fine) handles every status, and [Deleting a File](../reference/operation-results.md#deleting-a-file) gives what each one means.

## Flushing to Disk

Writing to a file and closing its stream only hands the data to the operating system, which writes it to the disk some time later. Until then, a power loss or an operating system crash can lose it. <xref:Singulink.IO.IAbsoluteFilePath.FlushToDisk*> forces the data and metadata of an existing file onto the disk before it returns:

```csharp
using (FileStream s = file.OpenStream(FileMode.Create, FileAccess.Write))
    s.Write(data);                      // the stream is disposed, so the OS has the data

file.FlushToDisk();                     // the contents are on the disk
file.ParentDirectory.FlushToDisk();     // the name is on the disk too (on Unix)
```

Three things to know:

- **The name is separate.** A file that was just created, renamed or moved also needs its directory flushed, and the order matters on Windows. [Making Writes Survive a Crash](durable-writes.md) shows the pattern that works on both.
- **An open handle** is flushed with <xref:Singulink.IO.FilePath.FlushToDisk(Microsoft.Win32.SafeHandles.SafeFileHandle)?displayProperty=nameWithType>, not <xref:System.IO.RandomAccess.FlushToDisk*?displayProperty=nameWithType>, which ignores some failures.
- **A missing file throws** <xref:System.IO.FileNotFoundException>, unlike <xref:Singulink.IO.IAbsoluteFilePath.Delete*>. Pass `ignoreNotFound: true` where a missing file is expected.

[Flushing to Disk by Platform](../reference/flushing.md) gives the exact behaviour.

## Cached Snapshots

If you want a single consistent view of a file's metadata (size, attributes, timestamps), call <xref:Singulink.IO.IAbsoluteFilePath.GetInfo*> to obtain a <xref:Singulink.IO.CachedFileInfo>. See [Reading Metadata in One Call](cached-entry-info.md).

## Next Steps

File work usually goes hand in hand with these topics:

- [Working with Directories](directory-operations.md): many file workflows start by creating a directory.
- [Searching and Enumeration](searching-and-enumeration.md): find the files you want to operate on.
- [Handling Errors](exception-handling.md): catch I/O errors cleanly.

</div>
