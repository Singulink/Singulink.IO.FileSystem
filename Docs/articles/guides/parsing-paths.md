<div class="article">

# Parsing Paths

Every path in this library starts as a string that you parse into a strongly-typed object. You parse through one of two static gateway classes, <xref:Singulink.IO.FilePath> and <xref:Singulink.IO.DirectoryPath>. Parsing is the only step that validates a path string, and after it no method ever silently rewrites or "fixes" a path.

## Parse Methods

<xref:Singulink.IO.FilePath> and <xref:Singulink.IO.DirectoryPath> each expose three parse methods. Pick the one that matches what you statically know about the input. All of them throw <xref:System.ArgumentException> when the input is invalid, and each has a non-throwing counterpart covered in [Parsing Without Exceptions](#parsing-without-exceptions) below.

#### Parse: Auto Detect

Use <xref:Singulink.IO.FilePath.Parse*?displayProperty=nameWithType> or <xref:Singulink.IO.DirectoryPath.Parse*?displayProperty=nameWithType> when the input could be either absolute or relative.

```csharp
IFilePath file = FilePath.Parse(userInput);
IDirectoryPath dir = DirectoryPath.Parse(userInput);
```

The return type is the broader interface (<xref:Singulink.IO.IFilePath> or <xref:Singulink.IO.IDirectoryPath>). Pattern match on the result to recover the specific type:

```csharp
if (file is IAbsoluteFilePath absolute) { /* ... */ }
else { /* it's IRelativeFilePath */ }
```

#### ParseAbsolute

Use <xref:Singulink.IO.FilePath.ParseAbsolute*?displayProperty=nameWithType> or <xref:Singulink.IO.DirectoryPath.ParseAbsolute*?displayProperty=nameWithType> when the input must be absolute. The return type is the specific absolute interface, so no cast is needed.

```csharp
IAbsoluteFilePath logFile = FilePath.ParseAbsolute(@"C:\Logs\app.log");
IAbsoluteDirectoryPath docs = DirectoryPath.ParseAbsolute("/var/data");
```

If the input is not absolute, the method throws an <xref:System.ArgumentException>.

#### ParseRelative

Use <xref:Singulink.IO.FilePath.ParseRelative*?displayProperty=nameWithType> or <xref:Singulink.IO.DirectoryPath.ParseRelative*?displayProperty=nameWithType> when the input must be relative.

```csharp
IRelativeFilePath relFile = FilePath.ParseRelative("config/app.json");
IRelativeDirectoryPath relDir = DirectoryPath.ParseRelative("../shared");
```

If the input is absolute, the method throws an <xref:System.ArgumentException>.

> [!TIP]
> Prefer <xref:Singulink.IO.FilePath.ParseAbsolute*?displayProperty=nameWithType> / <xref:Singulink.IO.FilePath.ParseRelative*?displayProperty=nameWithType> over <xref:Singulink.IO.FilePath.Parse*?displayProperty=nameWithType> whenever you know the expected kind. The static return type makes the rest of your code simpler and catches mismatches at parse time.

## Parsing Without Exceptions

Every parse method has a `Try` counterpart that returns `false` instead of throwing when the input is invalid:

| Throwing | Non-throwing |
|----------|--------------|
| <xref:Singulink.IO.FilePath.Parse*?displayProperty=nameWithType> | <xref:Singulink.IO.FilePath.TryParse*?displayProperty=nameWithType> |
| <xref:Singulink.IO.FilePath.ParseAbsolute*?displayProperty=nameWithType> | <xref:Singulink.IO.FilePath.TryParseAbsolute*?displayProperty=nameWithType> |
| <xref:Singulink.IO.FilePath.ParseRelative*?displayProperty=nameWithType> | <xref:Singulink.IO.FilePath.TryParseRelative*?displayProperty=nameWithType> |
| <xref:Singulink.IO.DirectoryPath.Parse*?displayProperty=nameWithType> | <xref:Singulink.IO.DirectoryPath.TryParse*?displayProperty=nameWithType> |
| <xref:Singulink.IO.DirectoryPath.ParseAbsolute*?displayProperty=nameWithType> | <xref:Singulink.IO.DirectoryPath.TryParseAbsolute*?displayProperty=nameWithType> |
| <xref:Singulink.IO.DirectoryPath.ParseRelative*?displayProperty=nameWithType> | <xref:Singulink.IO.DirectoryPath.TryParseRelative*?displayProperty=nameWithType> |

Use them when a failed parse is an ordinary outcome, such as text typed by a user or values read from a file that may be malformed:

```csharp
if (FilePath.TryParseAbsolute(userInput, out IAbsoluteFilePath? file))
{
    // file is a fully validated path here
}
else
{
    // userInput is not a valid absolute file path
}
```

The method returns the parsed path through the `out` parameter, which is `null` whenever the method returns `false`. The parameter's annotation tells the compiler that it is non-null after a successful call, so you need no null-forgiving operator inside the `if` block.

The return types mirror the throwing methods, so the auto-detecting variants still pair naturally with pattern matching:

```csharp
if (DirectoryPath.TryParse(userInput, out IDirectoryPath? dir) && dir is IAbsoluteDirectoryPath absoluteDir)
    absoluteDir.Create();
```

Both families run the same parsing code. A `Try` method accepts a string exactly when the matching throwing method accepts it, and the two produce equal paths.

> [!NOTE]
> The `Try` methods report only success or failure. When you need to tell a user *why* a path was rejected, call the throwing method and show the <xref:System.Exception.Message?displayProperty=nameWithType> of the <xref:System.ArgumentException>, which names the exact rule that failed. See [Handling Errors](exception-handling.md#parse-time-errors).

## Format and Options

Every parse method accepts a path format and a set of path options. The throwing methods take them as optional parameters:

```csharp
FilePath.ParseAbsolute(path, format: PathFormat.Windows, options: PathOptions.NoUnfriendlyNames);
```

The `Try` methods take the same two values through overloads, placed between the input string and the `out` parameter:

```csharp
FilePath.TryParseAbsolute(path, out var file);
FilePath.TryParseAbsolute(path, PathFormat.Windows, out file);
FilePath.TryParseAbsolute(path, PathOptions.None, out file);
FilePath.TryParseAbsolute(path, PathFormat.Windows, PathOptions.None, out file);
```

The defaults are the same for both families.

#### Format: Which Format to Parse As

The default is <xref:Singulink.IO.PathFormat.Current?displayProperty=nameWithType>: Windows on Windows, Unix on Unix. Pass an explicit <xref:Singulink.IO.PathFormat> to parse paths from another platform or to use the cross-platform <xref:Singulink.IO.PathFormat.Universal?displayProperty=nameWithType>:

```csharp
// Parse a Unix path on Windows for manipulation/storage purposes:
var unixPath = FilePath.ParseRelative("home/user/notes.txt", PathFormat.Unix);

// Parse a path that must be portable across all platforms:
var portable = FilePath.ParseRelative("data/users.json", PathFormat.Universal);
```

See [Windows, Unix and Portable Paths](path-formats.md) for the full story.

#### Options: How Strict to Be

The default is <xref:Singulink.IO.PathOptions.NoUnfriendlyNames?displayProperty=nameWithType>, which rejects paths likely to cause trouble (trailing dots, leading/trailing spaces, reserved device names, control characters). Use <xref:Singulink.IO.PathOptions.None?displayProperty=nameWithType> to accept any technically valid path, for example when re-opening a path the user just selected in an OS file dialog.

See [Choosing Path Options](path-options.md) for every flag and when each one is appropriate.

## What Parsing Validates

Parsing normalizes the string and checks it in one step, so a path object is always valid:

```csharp
DirectoryPath.ParseRelative("a/b/../c", PathFormat.Universal);   // "a/c/": . and .. resolved
FilePath.ParseAbsolute("C:/data/file.txt", PathFormat.Windows);  // "C:\data\file.txt": separators normalized
DirectoryPath.ParseRelative("a//b");                             // ArgumentException: empty directory
FilePath.ParseAbsolute(@"C:\Logs\");                             // ArgumentException: a directory path, no file name
DirectoryPath.ParseAbsolute(@"C:\Logs");                         // "C:\Logs\": a directory with or without the separator
```

> [!IMPORTANT]
> Parsing **never** alters named segments. A path entry with a trailing space, leading space or trailing dot is either rejected (per <xref:Singulink.IO.PathOptions>) or preserved exactly. This eliminates an entire class of bugs where the same path string appears to point at different entries depending on which API touched it last.

[Path Rules](../reference/path-rules.md) lists every normalization step and what file and directory parsing each reject.

## Past-Root Navigation

Walking past the root is always an error, regardless of how the navigation segments were arranged:

```csharp
DirectoryPath.ParseAbsolute(@"C:\foo\..\..\bar");   // ArgumentException
DirectoryPath.ParseRelative("../../..", PathFormat.Universal);  // OK: relative paths can keep ascending
```

> [!CAUTION]
> Past-root navigation is a frequent source of silent bugs in `System.IO`. The library treats it as a parse-time error so the problem surfaces immediately rather than producing a path that quietly resolves to the wrong location.

## Round-Trip Parsing

Both <xref:Singulink.IO.IPath.PathDisplay?displayProperty=nameWithType> and <xref:Singulink.IO.IAbsolutePath.PathExport?displayProperty=nameWithType> (on absolute paths) round-trip cleanly through the matching parse method:

```csharp
var original = FilePath.ParseAbsolute(@"C:\Data\users.json");
var copy = FilePath.ParseAbsolute(original.PathDisplay);
copy.Equals(original);   // true
```

<xref:Singulink.IO.IAbsolutePath.PathExport> is the only string form safe to hand to non-library APIs (such as the <xref:System.IO.FileStream> constructor). See [Windows, Unix and Portable Paths](path-formats.md#three-string-forms).

## From FileInfo and DirectoryInfo

To turn a <xref:System.IO.FileInfo> or <xref:System.IO.DirectoryInfo> into a path, use <xref:Singulink.IO.SystemExtensions.ToPath*?displayProperty=nameWithType>. [Moving From System.IO](../system.io/interop-and-migration.md#fileinfo--directoryinfo--paths) shows it, and what `System.IO` may already have trimmed from the name.

## Next Steps

These guides cover the topics that parsing touches on:

- [Accepting Paths From Users](accepting-user-paths.md): parsing text that a user or a request supplies.
- [Choosing Path Options](path-options.md): fine-grained control over what counts as a valid path.
- [Windows, Unix and Portable Paths](path-formats.md): Windows vs Unix vs Universal.
- [Paths in Configuration and JSON](type-converters.md): creating paths from strings through type converters, JSON serialization and configuration binding.

</div>
