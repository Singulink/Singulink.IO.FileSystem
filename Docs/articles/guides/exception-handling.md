<div class="article">

# Handling Errors

The library keeps exception handling predictable: parsing throws <xref:System.ArgumentException>, and file system operations throw <xref:System.IO.IOException>. That separation lets you write tidy `try`/`catch` blocks. You never need `catch (Exception)` to round up the mix of unrelated exception types that `System.IO` throws.

### Two Exception Families

| Where | Throws | Includes |
|---|---|---|
| Parsing and building paths | <xref:System.ArgumentException> and its subtypes | Every input-validation error during path construction |
| File system operations | <xref:System.IO.IOException> and its subtypes | Permission errors, as <xref:Singulink.IO.UnauthorizedIOAccessException> |

A few other exceptions mean a mistake in the code, such as I/O on a path in another platform's format, rather than a failure to handle. [Mistakes in the Code](#mistakes-in-the-code) lists them.

## Parse-Time Errors

Parsing and path-manipulation methods throw <xref:System.ArgumentException>, or <xref:System.ArgumentNullException> / <xref:System.ArgumentOutOfRangeException> for null or invalid arguments. Catch it where you accept untrusted input:

```csharp
IFilePath file;
try
{
    file = FilePath.Parse(userInput);
}
catch (ArgumentException ex)
{
    log.Warn($"Invalid path: {ex.Message}");
    return;
}
```

Exception messages are detailed enough to act on directly. They name the exact rule that failed (e.g. "Entry name ends with a dot.", "Attempt to navigate past root directory.").

#### Parsing Without Exceptions

When invalid input is a routine outcome and you don't need the reason, skip the exception entirely with the `Try` parse methods: <xref:Singulink.IO.FilePath.TryParse*?displayProperty=nameWithType>, <xref:Singulink.IO.FilePath.TryParseAbsolute*?displayProperty=nameWithType>, <xref:Singulink.IO.FilePath.TryParseRelative*?displayProperty=nameWithType> and their <xref:Singulink.IO.DirectoryPath> equivalents. They return `false` instead of throwing:

```csharp
if (!FilePath.TryParse(userInput, out IFilePath? file))
{
    log.Warn("Invalid path.");
    return;
}
```

> [!TIP]
> The `Try` methods don't say why the input was rejected. If you want to show the user the specific rule that failed, parse with the throwing method and report the exception message as in the first example. See [Parsing Paths](parsing-paths.md#parsing-without-exceptions).

## I/O-Time Errors

When a method that touches the file system fails, it throws <xref:System.IO.IOException> or one of its subtypes, on both Windows and Unix:

| Exception | Typical cause |
|-----------|---------------|
| <xref:System.IO.FileNotFoundException> | A file expected to exist is missing. |
| <xref:System.IO.DirectoryNotFoundException> | A directory expected to exist is missing. |
| <xref:System.IO.PathTooLongException> | The fully-qualified path exceeds the OS limit. |
| <xref:Singulink.IO.UnauthorizedIOAccessException> | The OS denied access. |
| <xref:Singulink.IO.FileDeletePendingException> | Windows only: the file was deleted and stays until the handles that are open on it are closed. |
| <xref:System.IO.IOException> | Anything else (file in use, disk full, network failure, etc.). |

A single base-type catch handles all of them:

```csharp
try
{
    using FileStream s = file.OpenStream(FileMode.Open, FileAccess.Read, FileShare.Read);
    return Read(s);
}
catch (IOException ex)
{
    log.Warn($"Could not read {file.PathDisplay}: {ex.Message}");
    return null;
}
```

#### Moving Without Exceptions

Some code claims files, or changes their state, by moving, creating or deleting them. For that code, not finding a file is a routine outcome. <xref:Singulink.IO.IAbsoluteFilePath.TryMoveToExclusive*?displayProperty=nameWithType>, <xref:Singulink.IO.IAbsoluteDirectoryPath.TryMoveToExclusive*?displayProperty=nameWithType>, <xref:Singulink.IO.IAbsoluteFilePath.TryCreateNew*?displayProperty=nameWithType> and <xref:Singulink.IO.IAbsoluteFilePath.TryDelete*?displayProperty=nameWithType> return a result for such outcomes instead of throwing:

```csharp
if (job.TryMoveToExclusive(claimedJob).Status is FileMoveStatus.SourceNotFound)
    return;   // another worker has it
```

Other failures, such as denied access, still throw. See [Claiming Files and Directories](exclusive-moves.md), and [Move, Create and Delete Results](../reference/operation-results.md) for every status.

## UnauthorizedIOAccessException

`System.IO` surfaces permission errors as <xref:System.UnauthorizedAccessException>, which does **not** derive from <xref:System.IO.IOException>. That forces you to catch two unrelated base types to handle "any I/O failure".

This library raises <xref:Singulink.IO.UnauthorizedIOAccessException> instead (a direct <xref:System.IO.IOException> subclass), so a single `catch (IOException)` covers every failure mode. If you specifically need to distinguish access denial:

```csharp
try
{
    file.Delete();
}
catch (UnauthorizedIOAccessException) { /* show "permission denied" UI */ }
catch (IOException)                    { /* something else went wrong */ }
```

> [!NOTE]
> The library converts <xref:System.UnauthorizedAccessException> thrown by underlying `System.IO` calls into <xref:Singulink.IO.UnauthorizedIOAccessException>. You should never need to catch <xref:System.UnauthorizedAccessException> from this library's surface.

## Cross-Platform Consistency

`System.IO` throws different exception types on Windows and Unix for the same operation. For example, <xref:System.IO.File.Delete*?displayProperty=nameWithType> on a directory throws <xref:System.UnauthorizedAccessException> on Windows but <xref:System.IO.IOException> on Unix. This library normalizes those: the exception type for a given failure is the same across platforms.

> [!IMPORTANT]
> If you're catching specific exception types in code that needs to behave the same on Windows and Unix, use this library's surface; `System.IO`'s exception types are not portable.

## Search-Time Errors

Enumeration is lazy. An exception can come from any step of a `foreach` loop, not just from the call that produced the enumerable. Put the `try` around the whole loop:

```csharp
try
{
    foreach (var f in dir.GetChildFiles("*", new SearchOptions { Recursive = true }))
        Process(f);
}
catch (UnauthorizedIOAccessException ex)
{
    log.Warn($"Search hit a forbidden directory: {ex.Message}");
}
```

The behavior on inaccessible directories is configurable. See [Searching and Enumeration](searching-and-enumeration.md#inaccessible-directories) and <xref:Singulink.IO.InaccessibleSearchBehavior>.

## Mistakes in the Code

These exceptions say that the code asked for something it cannot have. They are not failures to catch and handle, but bugs to fix:

| Exception | Thrown when |
|---|---|
| <xref:System.InvalidOperationException> | I/O on a path whose format is not the current platform's, such as a Windows path on Unix. When such a path is passed as an argument, the method throws <xref:System.ArgumentException> instead. See [Format Restrictions on I/O](path-formats.md#format-restrictions-on-io). |
| <xref:System.InvalidOperationException> | <xref:Singulink.IO.DirectoryPath.GetAppBase*?displayProperty=nameWithType> when the app has no base directory, and <xref:Singulink.IO.FilePath.GetAssemblyLocation*?displayProperty=nameWithType> or <xref:Singulink.IO.DirectoryPath.GetAssemblyLocation*?displayProperty=nameWithType> when the assembly has no location, as in a single-file app. See [Special Locations](special-locations.md). |
| <xref:System.ArgumentException>, <xref:System.ArgumentNullException>, <xref:System.ArgumentOutOfRangeException> | An invalid argument to an I/O method, such as a `null` handle or an undefined enum value. |
| <xref:System.ObjectDisposedException> | A closed handle passed to <xref:Singulink.IO.FilePath.FlushToDisk(Microsoft.Win32.SafeHandles.SafeFileHandle)?displayProperty=nameWithType>. |

When a converter reads an invalid path string, it throws the exception that its caller expects: a <xref:System.FormatException> from the type converters, a <xref:System.Text.Json.JsonException> from JSON, and an <xref:System.InvalidOperationException> from the configuration binder. See [Paths in Configuration and JSON](type-converters.md).

## Putting It Together

A typical input-handling pattern that keeps parsing and I/O concerns clean:

```csharp
// Phase 1: validate input. Only ArgumentException is possible here.
IAbsoluteFilePath file;
try
{
    file = FilePath.ParseAbsolute(userInput);
}
catch (ArgumentException ex)
{
    return Result.Invalid(ex.Message);
}

// Phase 2: do I/O. Only the IOException family is possible here, for a path in the current format.
try
{
    using FileStream s = file.OpenStream(FileMode.Open, FileAccess.Read, FileShare.Read);
    return Result.Ok(Read(s));
}
catch (FileNotFoundException)             { return Result.NotFound(); }
catch (UnauthorizedIOAccessException ex)  { return Result.Forbidden(ex.Message); }
catch (IOException ex)                    { return Result.Error(ex.Message); }
```

## Next Steps

The operations behind these exceptions are covered in:

- [Parsing Paths](parsing-paths.md): the throwing and non-throwing parse methods.
- [Working with Files](file-operations.md) and [Working with Directories](directory-operations.md): the operations covered by the I/O-side catches.
- [Claiming Files and Directories](exclusive-moves.md): the operations that return their outcomes.

</div>
