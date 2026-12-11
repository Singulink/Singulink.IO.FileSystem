<div class="article">

# Windows, Unix and Portable Paths

Every path carries a <xref:Singulink.IO.PathFormat> describing the rules it follows: separator character, what counts as a valid entry name, whether absolute or rooted-relative paths are allowed, and so on. The library exposes three format singletons plus <xref:Singulink.IO.PathFormat.Current?displayProperty=nameWithType>. Choosing the right format up front lets you parse paths from any platform, store paths in a portable way, and convert between formats explicitly.

## Three Formats

#### PathFormat.Windows

<xref:Singulink.IO.PathFormat.Windows?displayProperty=nameWithType> provides native Windows path handling. It uses the backslash separator, and parsing normalizes forward slashes to backslashes. It supports drive-letter roots (`C:\...`), UNC roots (`\\server\share\...`) and rooted-relative paths (`\Some\Path`).

#### PathFormat.Unix

<xref:Singulink.IO.PathFormat.Unix?displayProperty=nameWithType> provides native Unix path handling. It uses the forward-slash separator and supports absolute paths (`/var/data`) and non-rooted relative paths (`some/path`). It does not support rooted-relative paths: anything starting with `/` is absolute.

#### PathFormat.Universal

<xref:Singulink.IO.PathFormat.Universal?displayProperty=nameWithType> is a cross-platform format that only allows constructs valid on **every** platform:

- Forward-slash separator only (backslashes are rejected, since they're valid filename characters on Unix).
- **Only relative, non-rooted paths.** Absolute paths and rooted-relative paths are platform concepts and don't belong in the universal format.
- Strict entry name validation that rejects anything Windows would object to.

> [!TIP]
> Use <xref:Singulink.IO.PathFormat.Universal?displayProperty=nameWithType> when storing relative paths in databases, configuration files or any data that may be read from another platform. The format guarantees that the stored string parses and behaves identically everywhere.

#### PathFormat.Current

<xref:Singulink.IO.PathFormat.Current?displayProperty=nameWithType> returns <xref:Singulink.IO.PathFormat.Windows?displayProperty=nameWithType> on Windows and <xref:Singulink.IO.PathFormat.Unix?displayProperty=nameWithType> on Unix-based platforms (Linux, macOS, etc.). This is the default for every parse method when no format is specified.

## Format Restrictions on I/O

File system operations (such as <xref:Singulink.IO.IAbsoluteFilePath.OpenStream*?displayProperty=nameWithType>, <xref:Singulink.IO.IAbsoluteDirectoryPath.Create*?displayProperty=nameWithType>, <xref:Singulink.IO.IAbsoluteDirectoryPath.Delete*?displayProperty=nameWithType>, enumeration, etc.) only work on absolute paths whose <xref:Singulink.IO.IPath.PathFormat?displayProperty=nameWithType> matches <xref:Singulink.IO.PathFormat.Current?displayProperty=nameWithType>. I/O on a path in any other format throws an <xref:System.InvalidOperationException>, or an <xref:System.ArgumentException> when the path is a method argument.

```csharp
var winPath = FilePath.ParseAbsolute(@"C:\data\file.txt", PathFormat.Windows);
winPath.OpenStream();   // works on Windows; throws on Unix
```

> [!IMPORTANT]
> Parsing a path with a non-current format is purely for manipulation, conversion or storage. To actually access the file system, the path must be in the current platform's format.

## Format Conversion

Relative paths can be converted between formats with <xref:Singulink.IO.IRelativePath.ToPathFormat*?displayProperty=nameWithType>:

```csharp
IRelativeFilePath universal = FilePath.ParseRelative("data/users.json", PathFormat.Universal);
IRelativeFilePath windows = universal.ToPathFormat(PathFormat.Windows);    // "data\users.json"
IRelativeFilePath unix    = universal.ToPathFormat(PathFormat.Unix);       // "data/users.json"
```

Conversion throws <xref:System.ArgumentException> if the target format can't represent the path. An example is a Unix path with a character that is valid in Unix file names but reserved on Windows:

```csharp
var unixPath = FilePath.ParseRelative("some/file?.txt", PathFormat.Unix, PathOptions.None);
unixPath.ToPathFormat(PathFormat.Windows);   // throws: '?' is not valid in Windows
```

> [!NOTE]
> Absolute paths are platform-specific by definition and cannot be format-converted. To "move" an absolute path to another platform's format, take its relative remainder (relative to a known root) and convert that.

## Combining Across Formats

When combining a directory with a relative path, the formats are reconciled as follows:

| Directory format  | Relative format   | Result format     |
|-------------------|-------------------|-------------------|
| Windows           | Windows           | Windows           |
| Unix              | Unix              | Unix              |
| Universal         | Universal         | Universal         |
| Windows           | Universal         | Windows           |
| Unix              | Universal         | Unix              |
| Universal         | Windows           | Windows           |
| Universal         | Unix              | Unix              |
| Windows           | Unix              | **error**         |
| Unix              | Windows           | **error**         |

In short: matching formats win, <xref:Singulink.IO.PathFormat.Universal?displayProperty=nameWithType> yields to whichever specific format is on the other side, and mixing two specific formats is an error. This means a <xref:Singulink.IO.PathFormat.Universal?displayProperty=nameWithType> relative path is freely combinable with any platform-specific directory.

```csharp
IRelativeFilePath cfg = FilePath.ParseRelative("config/app.json", PathFormat.Universal);
IAbsoluteDirectoryPath baseDir = DirectoryPath.GetAppBase();   // current format
IAbsoluteFilePath fullPath = baseDir + cfg;                    // current format
```

## Three String Forms

Every path has three string representations. Use the right one for the job.

#### PathDisplay

<xref:Singulink.IO.IPath.PathDisplay?displayProperty=nameWithType> is friendly and human-readable. Use it for:

- Display in UI, logs and error messages.
- Storage and serialization that you'll re-parse with this library.

<xref:Singulink.IO.IPath.PathDisplay> round-trips cleanly through the matching parse method.

```csharp
_ = file.PathDisplay;   // "C:\Apps\MyApp\config.json"
_ = dir.PathDisplay;    // "C:\Apps\MyApp\"   (note the trailing separator)
```

> [!NOTE]
> Non-empty directory paths always end with the format's separator in both <xref:Singulink.IO.IPath.PathDisplay?displayProperty=nameWithType> and <xref:Singulink.IO.IAbsolutePath.PathExport?displayProperty=nameWithType>; file paths never do. Empty relative directory paths (`PathDisplay == ""`) are the one exception: there is no segment to suffix.

This invariant serves two purposes. First, a path's text says unambiguously whether it points to a file or a directory, so directory and file strings stay distinguishable when they leave the type system (logs, config, databases, etc.). Second, raw string concatenation is safe: you can concatenate an absolute directory's string with any number of relative directory strings and an optional trailing file name string, and get a valid path with no need to insert or de-duplicate separators between segments.

#### PathExport (absolute paths only)

<xref:Singulink.IO.IAbsolutePath.PathExport?displayProperty=nameWithType> is specially formatted for handing to non-library APIs. On Windows it typically starts with the `\\?\` extended-path prefix, so that the file system never silently mutates the path (no whitespace trimming, no reserved-name remapping).

Use <xref:Singulink.IO.IAbsolutePath.PathExport> whenever you need a string for `System.IO`, native interop, or any third-party API that takes a path string:

```csharp
using var stream = new FileStream(file.PathExport, FileMode.Open);
```

> [!IMPORTANT]
> Use <xref:Singulink.IO.IAbsolutePath.PathExport?displayProperty=nameWithType>, never <xref:Singulink.IO.IPath.PathDisplay?displayProperty=nameWithType>, when calling APIs outside this library. <xref:Singulink.IO.IPath.PathDisplay> looks normal, but lower-level path handling can silently rewrite it. It cannot rewrite <xref:Singulink.IO.IAbsolutePath.PathExport>.

#### ToString()

<xref:Singulink.IO.IPath.ToString*?displayProperty=nameWithType> returns a deliberately unusable diagnostic string of the form `[Format] "<pathDisplay>"`. It is useful in debug output, exceptions and logs, but **never pass it to anything that expects a path**.

```csharp
file.ToString();   // [Windows] "C:\Apps\MyApp\config.json"
```

## Format-Aware Members

A few <xref:Singulink.IO.PathFormat> members are useful from application code:

- <xref:Singulink.IO.PathFormat.Separator>: the format's path separator character.
- <xref:Singulink.IO.PathFormat.SupportsRelativeRootedPaths>: `true` for Windows only.
- <xref:Singulink.IO.PathFormat.RelativeCurrentDirectory>, <xref:Singulink.IO.PathFormat.RelativeParentDirectory>: pre-built `.` and `..` paths in the format.
- <xref:Singulink.IO.PathFormat.IsValidExtension*>, <xref:Singulink.IO.PathFormat.IsValidMultiExtension*>: validate a file extension against the format's rules.
- <xref:Singulink.IO.PathFormat.IsValidEntryName*>: validates a single file or directory name against the format's rules.

```csharp
_ = PathFormat.Windows.Separator;                        // '\\'
PathFormat.Universal.IsValidExtension(".tar.gz");        // false: multiple dots
PathFormat.Universal.IsValidExtension(".gz");            // true

PathFormat.Universal.IsValidMultiExtension(".tar.gz");   // true

PathFormat.Windows.IsValidEntryName("report.txt");       // true
PathFormat.Windows.IsValidEntryName("data/report.txt");  // false: a separator
PathFormat.Unix.IsValidEntryName("a\\b");                // true: '\' is a valid character on Unix
```

<xref:Singulink.IO.PathFormat.IsValidExtension*> checks a single extension, in the form that the single extension members such as <xref:Singulink.IO.IFilePath.WithExtension*?displayProperty=nameWithType> take. <xref:Singulink.IO.PathFormat.IsValidMultiExtension*> checks a multi-extension, which has one or more parts (e.g. `.gz` or `.tar.gz`). It checks each part the way <xref:Singulink.IO.PathFormat.IsValidExtension*> checks a single extension. <xref:Singulink.IO.IFilePath.HasMultiExtension*?displayProperty=nameWithType>, <xref:Singulink.IO.IFilePath.GetMultiExtension*?displayProperty=nameWithType>, <xref:Singulink.IO.IFilePath.RemoveMultiExtension*?displayProperty=nameWithType> and <xref:Singulink.IO.IFilePath.AddMultiExtension*?displayProperty=nameWithType> take multi-extensions; see [File Names and Extensions](file-names-and-extensions.md).

<xref:Singulink.IO.PathFormat.IsValidEntryName*> checks a name that is exactly one entry: not empty, without a separator of the format, not `.` or `..`, and passing the checks that parsing applies to each entry name with the given options, or <xref:Singulink.IO.PathOptions.NoUnfriendlyNames?displayProperty=nameWithType> when none are given. A name it accepts, combined with a directory of that format and the same options (<xref:Singulink.IO.IDirectoryPath.CombineFile*?displayProperty=nameWithType>, <xref:Singulink.IO.IDirectoryPath.CombineDirectory*?displayProperty=nameWithType>), gives a direct child of that directory with exactly that name.

## Next Steps

Formats come up again in these guides:

- [Choosing Path Options](path-options.md): interacts with <xref:Singulink.IO.PathFormat> (e.g. <xref:Singulink.IO.PathOptions.PathFormatDependent?displayProperty=nameWithType>).
- [Combining and Navigating Paths](combining-and-navigating.md): cross-format combine rules in practice.
- [Moving From System.IO](../system.io/interop-and-migration.md): when to use <xref:Singulink.IO.IAbsolutePath.PathExport?displayProperty=nameWithType>.
- [Paths in Configuration and JSON](type-converters.md#path-formats): the formats paths are written and read in by the type converters and JSON converters.

</div>
