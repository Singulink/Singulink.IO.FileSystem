<div class="article">

# Move, Create and Delete Results

This page gives the exact outcomes of the operations that return a result, instead of throwing, for what can happen when several parties share files. They are <xref:Singulink.IO.IAbsoluteFilePath.TryMoveToExclusive*?displayProperty=nameWithType>, <xref:Singulink.IO.IAbsoluteDirectoryPath.TryMoveToExclusive*?displayProperty=nameWithType>, <xref:Singulink.IO.IAbsoluteFilePath.TryCreateNew*?displayProperty=nameWithType> and <xref:Singulink.IO.IAbsoluteFilePath.TryDelete*?displayProperty=nameWithType>, plus the throwing <xref:Singulink.IO.IAbsoluteFilePath.MoveToExclusive*?displayProperty=nameWithType>. Each result has a `Status` that names the outcome and a `ThrowIfFailed` method that throws the exception for it. For how to use them, see [Claiming Files and Directories](../guides/exclusive-moves.md).

## Exclusive Guarantee

When several exclusive moves of the same file or directory are attempted at the same time, at most one of them succeeds. The guarantee is between callers of the exclusive moves: <xref:Singulink.IO.IAbsoluteFilePath.MoveToExclusive*> and <xref:Singulink.IO.IAbsoluteFilePath.TryMoveToExclusive*> for files, and <xref:Singulink.IO.IAbsoluteDirectoryPath.TryMoveToExclusive*?displayProperty=nameWithType> for directories.

<xref:Singulink.IO.IAbsoluteFilePath.MoveTo*?displayProperty=nameWithType> does not give it. On Windows, when the same file is moved to two different names at the same time, both moves report success and the file ends up under the name that was applied last.

How the exclusive moves differ from <xref:Singulink.IO.IAbsoluteFilePath.MoveTo*> and <xref:Singulink.IO.IAbsoluteDirectoryPath.MoveTo*>:

| | Exclusive moves |
|---|---|
| Copying | Never. When the move could only be made by copying, such as to another volume, the `Try` methods return `RequiresCopy` and <xref:Singulink.IO.IAbsoluteFilePath.MoveToExclusive*> throws an <xref:System.IO.IOException>. See [Requires Copy](#requires-copy). |
| Open handles on Windows | Handles that share deletion (<xref:System.IO.FileShare.Delete?displayProperty=nameWithType>), such as those of readers and of a writer appending to a file, do not block a file move and stay valid. |
| Open handles on Unix | Never block the move. |
| Symbolic links | A symbolic link to a directory is moved itself, not the directory that it points to. |

#### Existing Destination

A file move with `overwrite: false`, and every directory move, refuse an existing destination. Where that check is made depends on the platform and the file system:

| Platform and file system | The existing destination is refused | So |
|---|---|---|
| Windows, Linux and Apple platforms | As part of the rename | When several parties move different files or directories to the same destination at the same time, one succeeds, and no file is lost. |
| Other Unix platforms, and file systems that do not support it there (NFS on Linux and exFAT on macOS, for example) | By a check before the rename | For a file move, a file that is created at the destination between the check and the rename is replaced. For a directory move, an empty directory that is created there is replaced. |

A directory move never replaces a destination that it finds there, and never merges anything into it, whatever it is. A plain rename on Unix replaces an empty directory. On the platforms that check before the rename, the rename itself still refuses a file or a directory that is not empty, even one that appears after the check.

#### Requires Copy

The exclusive moves never copy: they only rename. When the move could only be made by copying, <xref:Singulink.IO.IAbsoluteFilePath.TryMoveToExclusive*?displayProperty=nameWithType> returns <xref:Singulink.IO.FileMoveStatus.RequiresCopy>, <xref:Singulink.IO.IAbsoluteDirectoryPath.TryMoveToExclusive*?displayProperty=nameWithType> returns <xref:Singulink.IO.DirectoryMoveStatus.RequiresCopy>, and <xref:Singulink.IO.IAbsoluteFilePath.MoveToExclusive*> throws an <xref:System.IO.IOException>. A destination on another volume is the usual reason, since the system can rename only within a volume. The file or directory stays where it was, nothing is created at the destination, and the directory it was to be moved into exists. Whether something exists at the destination is not known, except on macOS for a directory move and for a file move with `overwrite: false`: there, an existing destination gives `DestinationExists` instead. Trying again gives the same status until the paths or the mounts change.

The other reasons include some on the same volume:

| Platform | Other reasons |
|---|---|
| Windows | A volume mounted in a folder, a junction or symbolic link in the path that leads to another volume, and a move between a local path and a network (UNC) path or between different shares, even when both lead to the same volume (such as from `C:\a` to `\\localhost\C$\b`). |
| Linux | Another mount of the same file system, such as a bind mount. On an overlay file system, as containers use, a directory that comes from a lower layer (for a container, its image), even when it is renamed within its own parent directory, unless `redirect_dir` is turned on for the overlay. |
| macOS | Another APFS volume in the same container. |

It is not given for a `subst` drive on Windows, which is on the volume of its folder, or for paths through the firmlinks that join the system and data volumes on macOS, such as `/Users`.

## File Moves

<xref:Singulink.IO.IAbsoluteFilePath.TryMoveToExclusive*> returns a <xref:Singulink.IO.FileMoveResult> whose <xref:Singulink.IO.FileMoveResult.Status> is one of these:

| Status | Meaning |
|--------|---------|
| <xref:Singulink.IO.FileMoveStatus.Moved> | The file was moved. |
| <xref:Singulink.IO.FileMoveStatus.SourceNotFound> | The file does not exist, and its parent directory does. This is what a party that loses gets once the file has been moved. |
| <xref:Singulink.IO.FileMoveStatus.SourceDirectoryNotFound> | The file's parent directory does not exist, which includes a volume that is not there and, on Windows, a directory whose deletion is pending. Whether the file exists is not known. |
| <xref:Singulink.IO.FileMoveStatus.SourceInUse> | Windows only. The file exists, and another party has a handle open on it that does not share deletion, which is the case while another party is moving it. Trying again moves the file once that handle is closed. |
| <xref:Singulink.IO.FileMoveStatus.SourceDeletePending> | Windows only. The file was deleted and stays until the handles that are open on it are closed. It cannot be moved any more, its deletion completes by itself, and a later attempt returns <xref:Singulink.IO.FileMoveStatus.SourceNotFound>. |
| <xref:Singulink.IO.FileMoveStatus.DestinationDirectoryNotFound> | The file exists, and the directory it was to be moved into does not, which includes, on Windows, a directory whose deletion is pending. |
| <xref:Singulink.IO.FileMoveStatus.DestinationExists> | The file exists, and so does a file or directory at the destination, with `overwrite: false`. |
| <xref:Singulink.IO.FileMoveStatus.RequiresCopy> | The move could only be made by copying the file, usually because the destination is on another volume. The file exists, and so does the directory it was to be moved into. Whether something exists at the destination is not known. See [Requires Copy](#requires-copy). |
| <xref:Singulink.IO.FileMoveStatus.DestinationDeletePending> | Windows only, with `overwrite: true`. The file exists, and the file at the destination was deleted and stays until the handles that are open on it are closed. It cannot be replaced until then, its deletion completes by itself, and a later attempt moves the file. |

If more than one of these is the case, a status about the file takes priority over a status about the destination.

Every other failure throws:

| Exception | When |
|---|---|
| <xref:Singulink.IO.UnauthorizedIOAccessException> | Access is denied. |
| <xref:System.IO.IOException> | The file's path points to a directory, or the destination is a directory that would have to be overwritten. |

> [!IMPORTANT]
> On Windows, <xref:Singulink.IO.FileMoveStatus.SourceInUse> does not say that another party moved the file: any handle that is open on it without sharing deletion causes it. A caller that tries again either moves the file or, when the status is <xref:Singulink.IO.FileMoveStatus.SourceNotFound>, has lost.

A destination that another party merely has open still throws <xref:Singulink.IO.UnauthorizedIOAccessException> on Windows. Windows reports it as access denied, and nothing tells it apart from a destination that is read-only or that the caller may not delete.

#### Throwing Move

<xref:Singulink.IO.IAbsoluteFilePath.MoveToExclusive*> is <xref:Singulink.IO.IAbsoluteFilePath.TryMoveToExclusive*> followed by <xref:Singulink.IO.FileMoveResult.ThrowIfFailed*> (see [Throwing on Failure](#throwing-on-failure)). For the outcomes that a competing party sees, that means:

| Outcome | <xref:Singulink.IO.IAbsoluteFilePath.MoveToExclusive*> throws |
|---|---|
| Another party has moved the file | <xref:System.IO.FileNotFoundException> |
| Another party's attempt overlaps this one (Windows) | <xref:System.IO.IOException> for a sharing violation |
| The file's deletion is pending (Windows) | <xref:Singulink.IO.FileDeletePendingException> |

On Windows, any handle that is open on the file without sharing deletion causes the same sharing violation, so that exception alone does not say that another party moved the file. A caller that tries again has lost when the attempt throws <xref:System.IO.FileNotFoundException>.

## Directory Moves

<xref:Singulink.IO.IAbsoluteDirectoryPath.TryMoveToExclusive*?displayProperty=nameWithType> returns a <xref:Singulink.IO.DirectoryMoveResult> whose <xref:Singulink.IO.DirectoryMoveResult.Status> is one of these:

| Status | Meaning |
|--------|---------|
| <xref:Singulink.IO.DirectoryMoveStatus.Moved> | The directory was moved, with everything in it. |
| <xref:Singulink.IO.DirectoryMoveStatus.SourceNotFound> | The directory does not exist, and its parent directory does. This is what a party that loses gets once the directory has been moved. |
| <xref:Singulink.IO.DirectoryMoveStatus.SourceParentNotFound> | The parent directory of the directory does not exist, which includes a volume that is not there and, on Windows, a directory whose deletion is pending. Whether the directory exists is not known. |
| <xref:Singulink.IO.DirectoryMoveStatus.SourceInUse> | Windows only. The directory exists, and another party has a handle open on it that does not share deletion, or has a file or directory in it open, at any depth. Trying again moves the directory once those handles are closed. |
| <xref:Singulink.IO.DirectoryMoveStatus.SourceDeletePending> | Windows only. The directory was deleted and stays until the handles that are open on it are closed. It cannot be moved any more, and its deletion completes by itself. |
| <xref:Singulink.IO.DirectoryMoveStatus.DestinationParentNotFound> | The directory exists, and the directory it was to be moved into does not, which includes, on Windows, a directory whose deletion is pending. |
| <xref:Singulink.IO.DirectoryMoveStatus.DestinationExists> | The directory exists, and so does a file, a symbolic link or a directory at the destination. |
| <xref:Singulink.IO.DirectoryMoveStatus.RequiresCopy> | The move could only be made by copying the directory, usually because the destination is on another volume. The directory exists, and so does the directory it was to be moved into. Whether something exists at the destination is not known. See [Requires Copy](#requires-copy). |

If more than one of these is the case, a status about the directory takes priority over a status about the destination. The names differ from those of <xref:Singulink.IO.FileMoveStatus> in one way: a missing directory other than the moved one is named as a parent, such as <xref:Singulink.IO.DirectoryMoveStatus.SourceParentNotFound> where a file move has <xref:Singulink.IO.FileMoveStatus.SourceDirectoryNotFound>. The reason is that "the source directory was not found" would read as the directory that was to be moved.

Every other failure throws:

| Exception | When |
|---|---|
| <xref:Singulink.IO.UnauthorizedIOAccessException> | Access is denied. |
| <xref:System.IO.IOException> | The destination is in the directory itself, the directory is a root directory, or the path points to a file. |

The move is not flushed to disk. The entry of the directory moves from one parent directory to another, so a caller that needs the move to survive a power loss flushes both of them afterwards (see [Flushing to Disk by Platform](flushing.md#directories)).

## Creating a New File

<xref:Singulink.IO.IAbsoluteFilePath.TryCreateNew*?displayProperty=nameWithType> does what <xref:Singulink.IO.IAbsoluteFilePath.OpenHandle*> does with <xref:System.IO.FileMode.CreateNew?displayProperty=nameWithType> for a caller that disposes the handle at once. The differences are that it hands out no handle and does not throw for a file that is there. It creates the file only if nothing has its name, checking and creating as one operation. So when several parties create the same file at the same time, one gets <xref:Singulink.IO.FileCreateStatus.Created> and every other one <xref:Singulink.IO.FileCreateStatus.AlreadyExists>.

It returns a <xref:Singulink.IO.FileCreateResult> whose <xref:Singulink.IO.FileCreateResult.Status> is one of these:

| Status | Meaning |
|--------|---------|
| <xref:Singulink.IO.FileCreateStatus.Created> | The file was not there and was created, empty. |
| <xref:Singulink.IO.FileCreateStatus.AlreadyExists> | A file, a directory or a symbolic link exists at the path. A link is not followed: it has the name whether or not its target exists. What is there was not changed. |
| <xref:Singulink.IO.FileCreateStatus.DirectoryNotFound> | The parent directory of the file does not exist, which includes a volume that is not there and, on Windows, a directory whose deletion is pending. The directory is not created. |
| <xref:Singulink.IO.FileCreateStatus.DeletePending> | Windows only. A file or directory with the name was deleted and stays, with its name, until the handles that are open on it are closed. Trying again creates the file once its deletion has completed, which it does by itself. |

Every other failure throws as it does from <xref:Singulink.IO.IAbsoluteFilePath.OpenHandle*>, such as <xref:Singulink.IO.UnauthorizedIOAccessException> for a directory that the caller may not create files in.

The file is not flushed to disk: after a power loss or an operating system crash it may not be there. A caller that needs the file to be durable flushes it as any other new file (see [Making Writes Survive a Crash](../guides/durable-writes.md)). A caller that does not need that pays for neither flush.

## Deleting a File

<xref:Singulink.IO.IAbsoluteFilePath.TryDelete*?displayProperty=nameWithType> makes the same delete as <xref:Singulink.IO.IAbsoluteFilePath.Delete*> and returns a <xref:Singulink.IO.FileDeleteResult> whose <xref:Singulink.IO.FileDeleteResult.Status> is one of these:

| Status | Meaning |
|--------|---------|
| <xref:Singulink.IO.FileDeleteStatus.Deleted> | The file was there and was deleted. |
| <xref:Singulink.IO.FileDeleteStatus.NotFound> | The file does not exist, and its parent directory does. |
| <xref:Singulink.IO.FileDeleteStatus.DirectoryNotFound> | The file's parent directory does not exist, which includes a volume that is not there and, on Windows, a directory whose deletion is pending. Whether the file exists is not known. |
| <xref:Singulink.IO.FileDeleteStatus.InUse> | Windows only. The file exists, and another party has a handle open on it that does not share deletion. The file was not deleted, and trying again deletes it once that handle is closed. |
| <xref:Singulink.IO.FileDeleteStatus.DeletePending> | Windows only. The file was already deleted and stays until the handles that are open on it are closed, when the deletion completes by itself. A caller that only wants the file gone is done. Until then the name cannot be used for a new file. |

The library tells these statuses apart in the same way as the statuses of a [file move](#file-moves) for the file that it moves.

Every other failure throws as it does from <xref:Singulink.IO.IAbsoluteFilePath.Delete*>:

| Exception | When |
|---|---|
| <xref:Singulink.IO.UnauthorizedIOAccessException> | Access is denied, which includes a read-only file on Windows. |
| <xref:System.IO.IOException> | The path points to a directory. |

On Unix, open handles never keep a file from being deleted, so <xref:Singulink.IO.FileDeleteStatus.InUse> and <xref:Singulink.IO.FileDeleteStatus.DeletePending> do not occur there.

On every platform, a symbolic link is deleted itself, not its target. A link to a directory counts as a directory on Windows and is deleted on Unix, the same as with <xref:Singulink.IO.IAbsoluteFilePath.Delete*>.

## Deletion Pending on Windows

On Windows, a file or directory that was deleted stays, with its name, until the handles that were open on it are closed. Until then it cannot be opened, moved or replaced, and its name cannot be used for a new file. Its deletion completes by itself. Windows itself reports such an entry as access denied.

The statuses name it:

| Operation | Status |
|---|---|
| File move, the file was deleted | <xref:Singulink.IO.FileMoveStatus.SourceDeletePending> |
| File move with `overwrite: true`, the destination was deleted | <xref:Singulink.IO.FileMoveStatus.DestinationDeletePending> |
| Directory move, the directory was deleted | <xref:Singulink.IO.DirectoryMoveStatus.SourceDeletePending> |
| Creating a file, what had its name was deleted | <xref:Singulink.IO.FileCreateStatus.DeletePending> |
| Deleting a file that was already deleted | <xref:Singulink.IO.FileDeleteStatus.DeletePending> |

The members that throw report such a file with a <xref:Singulink.IO.FileDeletePendingException> instead of access denied. They are <xref:Singulink.IO.IAbsoluteFilePath.MoveToExclusive*> and every other member that opens, flushes, copies, moves, replaces, deletes or sets attributes of a file. The exception is an <xref:System.IO.IOException> with the same <xref:System.Exception.HResult> as a sharing violation, so a caller that only catches <xref:System.IO.IOException> sees the same situation as a file in use. A caller that needs to tell a file whose deletion is pending from one that another handle merely keeps open catches <xref:Singulink.IO.FileDeletePendingException>.

A directory is only deleted while it is empty, so nothing is in a directory whose deletion is pending, and a path in it is reported as one in a directory that is not there: the statuses above become the `DirectoryNotFound` and `ParentNotFound` statuses, the other members answer and throw as they do for a missing directory, `Exists` is `false`, and `State` is <xref:Singulink.IO.EntryState.ParentDoesNotExist>. The pending directory itself still gets the statuses above. There are two exceptions. <xref:Singulink.IO.IAbsoluteDirectoryPath.Create*> still throws <xref:Singulink.IO.UnauthorizedIOAccessException>, because it creates missing parent directories rather than reporting them. <xref:Singulink.IO.IAbsoluteDirectoryPath.MoveTo*> still throws the <xref:System.IO.IOException> for access denied that the runtime gives it, which does not say what was denied.

## How Windows Reports a Directory in Use

On Windows, a directory cannot be moved while a file or a directory in it is open, at any depth and whatever that handle shares. That includes a directory in it that is the current directory of a process. Windows reports that as access denied, and nothing says that a handle is open in a directory.

So the library cannot observe this case, and concludes <xref:Singulink.IO.DirectoryMoveStatus.SourceInUse> instead:

- The move was denied, and the library found that both rights the move needs are granted: the right to delete the directory, and the right to add a directory to the parent directory of the destination.
- If the second right is not granted, the move throws <xref:Singulink.IO.UnauthorizedIOAccessException> instead.
- Anything else that denies a move although both rights are granted, such as a file system filter, also gives <xref:Singulink.IO.DirectoryMoveStatus.SourceInUse>.

## How Unix Finds What Was Missing

On Unix, a rename that fails does not say what was not found, so the library looks it up afterwards. This applies to file and directory moves alike:

1. The library looks for the file or directory by opening its parent directory and looking for its name there.
2. Then it looks for the directory of the destination.
3. If it finds everything after all, it tries the rename again.

The result is true of one moment during the call. That moment differs from the moment of the rename only if something else creates or removes the file or one of the directories at the same time. A result is always something that was found. So if another party keeps creating and removing the file or one of the directories, and every attempt ends that way, the move throws an <xref:System.IO.IOException> after 64 attempts (a few milliseconds) instead of guessing what was missing.

Open handles never keep a file or directory from being moved on Unix, so <xref:Singulink.IO.DirectoryMoveStatus.SourceInUse> and <xref:Singulink.IO.DirectoryMoveStatus.SourceDeletePending> do not occur there, and neither do the file statuses that are marked Windows only.

## Throwing on Failure

A caller that gives up on a result needs an exception for it. Each result has a `ThrowIfFailed` method that throws the exception for its status, and does nothing for the success status:

| Result type | The exception is the one that |
|---|---|
| <xref:Singulink.IO.FileMoveResult> | <xref:Singulink.IO.IAbsoluteFilePath.MoveToExclusive*> throws for the same outcome, with the same type, message and <xref:System.Exception.HResult> |
| <xref:Singulink.IO.FileDeleteResult> | <xref:Singulink.IO.IAbsoluteFilePath.Delete*> throws for the same outcome with `ignoreNotFound: false`, so <xref:Singulink.IO.FileDeleteStatus.NotFound> gives a <xref:System.IO.FileNotFoundException> |
| <xref:Singulink.IO.FileCreateResult> | stands for the status |
| <xref:Singulink.IO.DirectoryMoveResult> | stands for the status |

A caller checks the statuses that it handles itself first, and then calls `ThrowIfFailed` for the rest:

```csharp
FileMoveResult result = job.TryMoveToExclusive(claimedJob);

if (result.Status is FileMoveStatus.SourceNotFound)
    return false;               // another party claimed the job

result.ThrowIfFailed();         // throws for every other failure
return true;
```

The success statuses are <xref:Singulink.IO.FileMoveStatus.Moved>, <xref:Singulink.IO.DirectoryMoveStatus.Moved>, <xref:Singulink.IO.FileDeleteStatus.Deleted> and <xref:Singulink.IO.FileCreateStatus.Created>. The `default` value of each result has its success status, so its `ThrowIfFailed` does nothing. The `ToString` method of a result gives the name of its status.

Nothing is allocated for any result of the four `Try` operations, including the success results.

</div>
