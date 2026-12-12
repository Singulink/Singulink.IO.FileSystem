<div class="article">

# Claiming Files and Directories

When several workers or processes compete for the same file, exactly one of them must win. This page shows the operations for that: moves that only one party can make, a file that only one party can create, and a delete that tells "already gone" from "something is wrong". An app that is the only user of its files does not need these operations.

## Why MoveTo Is Not Enough

A common way to claim a job is to move its file to a name of your own. With <xref:Singulink.IO.IAbsoluteFilePath.MoveTo*>, two workers can both think they won:

```csharp
// Worker A and worker B, at the same time, on Windows:
job.MoveTo(claimedByA);   // returns normally
job.MoveTo(claimedByB);   // also returns normally: the file ends up under the name applied last
```

The exclusive moves guarantee that when several attempts move the same file or directory at the same time, at most one of them succeeds.

## Claiming a Job File

<xref:Singulink.IO.IAbsoluteFilePath.TryMoveToExclusive*> returns a <xref:Singulink.IO.FileMoveResult> instead of throwing, so losing costs no exception:

```csharp
switch (job.TryMoveToExclusive(claimedJob).Status)
{
    case FileMoveStatus.Moved:
        // This worker has the job.
        break;

    case FileMoveStatus.SourceNotFound:
        // Another worker has it.
        break;

    case FileMoveStatus.DestinationDirectoryNotFound:
        claimedJob.ParentDirectory.Create();
        // The job is still there: try again.
        break;

    case FileMoveStatus.SourceDirectoryNotFound:
        // The job directory is gone or its volume is not there. Nothing is known about the job.
        break;

    case FileMoveStatus.SourceInUse:
        // Windows only: something has the job file open. Try again later.
        break;
}
```

The file is never copied: a move that could only be made by copying, such as to another volume, gives <xref:Singulink.IO.FileMoveStatus.RequiresCopy> and leaves the file where it was. The other statuses not shown here are <xref:Singulink.IO.FileMoveStatus.DestinationExists> (with `overwrite: false`) and the Windows statuses for a deletion that is pending.

#### Trying Again, Then Giving Up

A caller that tries a number of times and then gives up needs an exception for the status it is left with. <xref:Singulink.IO.FileMoveResult.ThrowIfFailed*> throws the one that <xref:Singulink.IO.IAbsoluteFilePath.MoveToExclusive*> throws for the same outcome, with the same type, message and <xref:System.Exception.HResult>. It does nothing if the file was moved:

```csharp
FileMoveResult result = default;

for (int attempt = 1; attempt <= 5; attempt++)
{
    result = job.TryMoveToExclusive(claimedJob);

    if (result.Status is not FileMoveStatus.SourceInUse)   // only "in use" is worth waiting for
        break;

    Thread.Sleep(10 * attempt);
}

if (result.Status is FileMoveStatus.SourceNotFound)
    return false;                                           // another worker has the job

result.ThrowIfFailed();                                     // throws for every other failure
return true;
```

<xref:Singulink.IO.IAbsoluteFilePath.MoveToExclusive*> is the throwing form: <xref:Singulink.IO.IAbsoluteFilePath.TryMoveToExclusive*> followed by <xref:Singulink.IO.FileMoveResult.ThrowIfFailed*>. A party that loses gets a <xref:System.IO.FileNotFoundException> from it.

## Publishing a Directory

Build a directory under a working name, then move it into place when it is complete. <xref:Singulink.IO.IAbsoluteDirectoryPath.TryMoveToExclusive*?displayProperty=nameWithType> never replaces a destination that is there and never merges anything into it. So of two publishers only one wins, and the other's directory is left where it was:

```csharp
switch (workDir.TryMoveToExclusive(finalDir).Status)
{
    case DirectoryMoveStatus.Moved:
        // The directory is in place, with everything in it.
        break;

    case DirectoryMoveStatus.DestinationExists:
        // Another party was first. Nothing was replaced or merged.
        break;

    case DirectoryMoveStatus.DestinationParentNotFound:
        finalDir.ParentDirectory!.Create();
        // The directory is still there: try again.
        break;

    case DirectoryMoveStatus.SourceNotFound:
        // Another party moved or deleted the directory.
        break;

    case DirectoryMoveStatus.SourceInUse:
        // Windows only: the directory or something in it is open. Try again later.
        break;
}
```

A caller that gives up on a status gets an exception for it from <xref:Singulink.IO.DirectoryMoveResult.ThrowIfFailed*>:

```csharp
var result = workDir.TryMoveToExclusive(finalDir);

if (result.Status is DirectoryMoveStatus.DestinationExists)
    return false;               // another party was first

result.ThrowIfFailed();         // throws for every other failure
return true;
```

> [!CAUTION]
> On Windows, a directory cannot be moved while any file or directory in it is open, at any depth, including a directory that is some process's current directory. Close everything in the working directory before you publish it.

## Creating a Marker File

<xref:Singulink.IO.IAbsoluteFilePath.TryCreateNew*> creates a new, empty file only if nothing has its name, and it checks and creates as one operation. When several parties create the same file at the same time, one of them gets <xref:Singulink.IO.FileCreateStatus.Created>:

```csharp
switch (marker.TryCreateNew().Status)
{
    case FileCreateStatus.Created:
        // This call created the marker.
        break;

    case FileCreateStatus.AlreadyExists:
        // The marker was there, or another party created it first.
        break;

    case FileCreateStatus.DirectoryNotFound:
        marker.ParentDirectory.Create();
        // Try again.
        break;

    case FileCreateStatus.DeletePending:
        // Windows only: a file with this name was deleted and goes when the handles that are open on it are closed. Try again later.
        break;
}
```

It does what <xref:Singulink.IO.IAbsoluteFilePath.OpenHandle*> with <xref:System.IO.FileMode.CreateNew?displayProperty=nameWithType> does for a caller that disposes the handle at once. The differences are that it hands out no handle and does not throw for a file that is there. A symbolic link at the path counts as something that has the name, whether or not its target exists.

## Deleting When Gone Is Fine

<xref:Singulink.IO.IAbsoluteFilePath.TryDelete*> tells apart a file that is already gone, which is usually fine, and a directory that is gone, which usually means that something is wrong:

```csharp
switch (record.TryDelete().Status)
{
    case FileDeleteStatus.Deleted:
    case FileDeleteStatus.NotFound:
        // The record is gone.
        break;

    case FileDeleteStatus.DirectoryNotFound:
        // The record directory is gone or its volume is not there. Nothing is known about the record.
        break;

    case FileDeleteStatus.DeletePending:
        // Windows only: the record was deleted and goes when the handles that are open on it are closed.
        break;

    case FileDeleteStatus.InUse:
        // Windows only: another party has the record open. Try again later.
        break;
}
```

## What to Know on Windows

On Windows, code that only catches <xref:System.IO.IOException> cannot tell two situations apart. The statuses can:

| Status | What it means | What to do |
|---|---|---|
| <xref:Singulink.IO.FileMoveStatus.SourceInUse>, <xref:Singulink.IO.FileDeleteStatus.InUse> | Something has the file open without sharing deletion. That may be another party that is moving it, or any other handle. | Try again: the attempt succeeds once the handle is closed, or a file move returns <xref:Singulink.IO.FileMoveStatus.SourceNotFound> if another party won. |
| The `DeletePending` statuses | The file was deleted and stays until its handles are closed. | Nothing can move it any more. Its deletion completes by itself. |

> [!IMPORTANT]
> On Windows, "in use" does not say that another party moved the file. A caller has lost only when the status is <xref:Singulink.IO.FileMoveStatus.SourceNotFound>.

On Unix, open handles never block a move or a delete, so none of these statuses occur there. [Move, Create and Delete Results](../reference/operation-results.md) gives every status on every platform, and what is still thrown.

## Next Steps

These pages go with this one:

- [Making Writes Survive a Crash](durable-writes.md): none of these operations flush to disk.
- [Move, Create and Delete Results](../reference/operation-results.md): the exact outcomes.

</div>
