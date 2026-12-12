# Singulink.IO.FileSystem Version History

## Version 3.5

- Fixed: `IAbsoluteFilePath.TryMoveToExclusive` and `IAbsoluteDirectoryPath.TryMoveToExclusive` threw an `IOException` for a move that could only be made by copying, such as to another volume, instead of returning a status
- Fixed: on Windows, a path in a directory whose deletion is pending was reported as access denied or as a file being deleted; it is now reported as a path in a directory that is not found, except by `IAbsoluteDirectoryPath.Create` and `IAbsoluteDirectoryPath.MoveTo`
- New `FileMoveStatus.RequiresCopy` and `DirectoryMoveStatus.RequiresCopy` values for a move that could only be made by copying; see [Requires Copy](https://www.singulink.com/Docs/Singulink.IO.FileSystem/articles/reference/operation-results.html#requires-copy)

## Version 3.4

- Now targets .NET 10 and no longer supports .NET 8 and 9, which are out of support; version 3.3 remains the last version for them
- New `IAbsoluteFilePath.TryMoveToExclusive` method that makes the same move as `MoveToExclusive` and returns a result instead of throwing for expected failures; see [TryMoveToExclusive](https://www.singulink.com/Docs/Singulink.IO.FileSystem/articles/guides/file-operations.html#trymovetoexclusive)
- New `IAbsoluteFilePath.TryDelete` method that deletes a file and returns a result instead of throwing for expected failures; see [TryDelete](https://www.singulink.com/Docs/Singulink.IO.FileSystem/articles/guides/file-operations.html#trydelete)
- New `IAbsoluteFilePath.TryCreateNew` method that creates a new, empty file and returns a result instead of throwing if something exists at its path; see [TryCreateNew](https://www.singulink.com/Docs/Singulink.IO.FileSystem/articles/guides/file-operations.html#trycreatenew)
- New `IAbsoluteDirectoryPath.TryMoveToExclusive` method that moves a directory so that at most one of several concurrent moves succeeds, and never replaces an existing destination; see [TryMoveToExclusive](https://www.singulink.com/Docs/Singulink.IO.FileSystem/articles/guides/directory-operations.html#trymovetoexclusive)
- The results of these methods have a `Status` and a `ThrowIfFailed()` method that throws the exception for a failure that the caller does not handle; see [Throwing on Failure](https://www.singulink.com/Docs/Singulink.IO.FileSystem/articles/reference/operation-results.html#throwing-on-failure)
- New `FileDeletePendingException`, an `IOException` thrown on Windows for a file that was deleted and is still held open, so that it can be told from a file that is in use
- New `FilePath.FlushToDisk(SafeFileHandle)` method that flushes a file through an open handle and throws for every failure, unlike `RandomAccess.FlushToDisk`; see [Flushing to Disk](https://www.singulink.com/Docs/Singulink.IO.FileSystem/articles/guides/file-operations.html#flushing-to-disk)
- New `PathFormat.IsValidEntryName` method that checks whether a string is a single valid file or directory name; see [Format-Aware Members](https://www.singulink.com/Docs/Singulink.IO.FileSystem/articles/guides/path-formats.html#format-aware-members)
- Fixed: `IAbsoluteFilePath.FlushToDisk` returned normally on Unix for some `fsync` failures
- Fixed: more misleading "access denied" errors on Windows are now normalized
- Fixed: `PathOptions.NoReservedDeviceNames` now also refuses the reserved device names COM¹, COM², COM³, LPT¹, LPT² and LPT³

## Version 3.3

- New `FlushToDisk(ignoreNotFound)` methods on `IAbsoluteFilePath` and `IAbsoluteDirectoryPath` that flush a file, or the entries of a directory, to disk so that they survive a power loss; see [Flushing to Disk](https://www.singulink.com/Docs/Singulink.IO.FileSystem/articles/guides/file-operations.html#flushing-to-disk)
- New `IAbsoluteFilePath.MoveToExclusive` method that moves a file so that, of several concurrent attempts to move it, at most one succeeds, which `MoveTo` does not ensure on Windows; see [MoveToExclusive](https://www.singulink.com/Docs/Singulink.IO.FileSystem/articles/guides/file-operations.html#movetoexclusive)
- New `IAbsoluteFilePath.OpenHandle` and `OpenAsyncHandle` methods that open a `SafeFileHandle` to a file, for use with `RandomAccess`

## Version 3.2.1

- Fixed: on Linux and macOS, `GetChildEntriesInfo`, `GetChildFilesInfo` and `GetChildDirectoriesInfo` could throw `FileNotFoundException` or `DirectoryNotFoundException` if an entry was deleted in the brief window between the enumeration finding it and reading its info; such entries are now skipped

## Version 3.2

Paths now work with configuration binding, `System.Text.Json` and DataAnnotations validation, and file paths gain methods for extensions such as `.tar.gz`. There are no breaking changes.

### Fixes

- Combining a relative directory with a rooted relative path (e.g. `a\` with `\b` on Windows) gave a path that wasn't equal to the same path parsed directly
- `WithExtension` could give a file name of `.` or `..`; it now throws `ArgumentException` for those names

### New

- Type converters for all path types, so the configuration binder (`Get<T>()`, `Bind()`, `Configure<T>(section)`; not the configuration binding source generator) can create paths from configuration values; see the [Type Converters, JSON and Configuration Binding](https://www.singulink.com/Docs/Singulink.IO.FileSystem/articles/guides/type-converters.html) guide
- `System.Text.Json` converters for all path types (in the `Singulink.IO.Json` namespace), attached to the types so paths serialize as strings
- `IPath.IsValidFor(options)` methods that check whether an existing path is valid for a set of path options
- `ValidPathAttribute` to validate path members with DataAnnotations, e.g. `[ValidPath(PathOptions.NoUnfriendlyNames)]`
- Methods to check for and remove a file extension: `HasExtension`, `RemoveExtension`
- Methods to handle multi-extensions such as `.tar.gz`: `HasMultiExtension`, `GetMultiExtension`, `AddMultiExtension`, `RemoveMultiExtension` and `PathFormat.IsValidMultiExtension`

## Version 3.1.1

- Fixed: `IAbsoluteDirectoryPath.IsEmpty` returned the opposite value

## Version 3.1

- New `TryParse`, `TryParseAbsolute` and `TryParseRelative` methods on `FilePath` and `DirectoryPath` that return `false` instead of throwing when the path is invalid, with the same format / options overloads as the `Parse` methods (options default to `PathOptions.NoUnfriendlyNames` when omitted) - thanks to [@volkmnv](https://github.com/volkmnv) for the contribution ([#6](https://github.com/Singulink/Singulink.IO.FileSystem/pull/6))

## Version 3.0

The breaking changes in this release should have zero to minimal impact for the vast majority of expected usage patterns. Code that relies on the strongly-typed path API and uses separator-aware helpers (such as `Path.Combine`) when it does drop down to strings needs no changes. Consumers that were directly manipulating string paths obtained from `PathDisplay` / `PathExport` should audit those sites to ensure the new trailing separator on directory paths doesn't break anything downstream.

On the upside, projects referencing v3+ can rely on the new codified invariants: an absolute directory string can be concatenated with any number of relative directory strings and an optional trailing relative file path string to produce a valid path with no separator handling required. `absDir + relDir + relDir + relFile` (as `PathDisplay` / `PathExport` strings) always "just works" now.

- **Breaking:** `IAbsolutePath.PathExport` and `IPath.PathDisplay` now formalize new path invariants: non-empty directory paths always end with the separator and file paths never do (previously, both normalized to paths without any trailing separators, requiring explicit separator handling to combine them)
- New `CachedEntryInfo.Create(path, options)` factory, plus typed `Create` shadows on `CachedFileInfo` / `CachedDirectoryInfo` that throw `IOException` on a type mismatch
- New `IAbsoluteDirectoryPath.GetInfo(relativePath, ...)` overloads that combine and resolve an entry under the directory in a single call
- New `MoveTo(IAbsoluteDirectoryPath)` method on `IAbsoluteDirectoryPath`
- New `ToCachedInfo()` extensions on `FileInfo`, `DirectoryInfo` and `FileSystemInfo`, plus a `ToPath(this FileSystemInfo)` overload that returns the correct concrete `IAbsolutePath` type for the runtime type of the supplied info
- Various internal cleanups, perf improvements and a substantially expanded test suite.

## Version 2.0

- **Breaking:** Drop .NET Standard 2.1 - library now targets .NET 8.0+
- **Breaking:** `IsAbsolute` / `IsRelative` / `IsDirectory` / `IsFile` helpers removed in favor of direct type tests
- Restructured solution and cleaned up / modernized code significantly
- Added dependency on `Singulink.Enums` for enum handling
- Numerous internal cleanups and consistency improvements across the `IPath` hierarchy
