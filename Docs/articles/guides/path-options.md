<div class="article">

# Choosing Path Options

<xref:Singulink.IO.PathOptions> is a flags enum that controls how strictly parsing validates path strings. Every parse method, every <xref:Singulink.IO.IDirectoryPath.CombineDirectory*?displayProperty=nameWithType> / <xref:Singulink.IO.IDirectoryPath.CombineFile*?displayProperty=nameWithType> overload that takes a string, and every extension-related method accepts a <xref:Singulink.IO.PathOptions> value, and each uses <xref:Singulink.IO.PathOptions.NoUnfriendlyNames> when you give none. That default protects you from path strings that are technically valid in some file systems but reliably cause trouble in real-world code. Loosen it only when you have a clear reason.

## Default: NoUnfriendlyNames

<xref:Singulink.IO.PathOptions.NoUnfriendlyNames> is the recommended default for almost all application code. It is a combination of:

- <xref:Singulink.IO.PathOptions.NoReservedDeviceNames>
- <xref:Singulink.IO.PathOptions.NoLeadingSpaces>
- <xref:Singulink.IO.PathOptions.NoTrailingSpaces>
- <xref:Singulink.IO.PathOptions.NoTrailingDots>
- <xref:Singulink.IO.PathOptions.NoControlCharacters>

A path that breaks any of those rules makes parsing throw an <xref:System.ArgumentException>, with a precise message about why it was rejected. The `Try` parse methods return `false` instead.

```csharp
FilePath.ParseAbsolute(@"C:\data \report.pdf");   // throws: entry name "data " ends with a space
FilePath.ParseAbsolute(@"C:\nul");                // throws: reserved device name
FilePath.ParseAbsolute(@"C:\data\file.");         // throws: entry name ends with a dot
```

> [!TIP]
> If your code is rejecting valid-looking paths and you don't know why, the exception message names the exact rule that fired. Use that to decide whether to fix the input or relax the option.

## Individual Flags

#### None

<xref:Singulink.IO.PathOptions.None?displayProperty=nameWithType> allows every path that is technically valid for the given format. Use this when you must work with whatever the file system contains, for example, paths returned by an OS file picker or paths read directly from an existing file system.

```csharp
string filePathString = openFileDialog.FileName;
var file = FilePath.ParseAbsolute(filePathString, PathOptions.None);
file.OpenStream();
```

> [!CAUTION]
> Don't store user-supplied "unfriendly" paths and re-display them later without care. Leading and trailing spaces are invisible in most UI; round-tripping a path string through a control that trims whitespace produces a different path that points at a different file.

#### AllowEmptyDirectories

By default, `a//b` (two consecutive separators producing an empty segment) is rejected because it is almost always a bug, for example a missing variable expansion. Set <xref:Singulink.IO.PathOptions.AllowEmptyDirectories> to silently collapse the empty segment instead:

```csharp
DirectoryPath.ParseRelative("path/to//some/dir");                                    // throws
DirectoryPath.ParseRelative("path/to//some/dir", PathOptions.AllowEmptyDirectories); // "path/to/some/dir/"
```

#### NoReservedDeviceNames

<xref:Singulink.IO.PathOptions.NoReservedDeviceNames> rejects entry names that match Windows reserved device names: `CON`, `PRN`, `AUX`, `NUL`, `COM1`-`COM9`, `LPT1`-`LPT9`. It has no effect when parsing with <xref:Singulink.IO.PathFormat.Unix?displayProperty=nameWithType>.

#### NoLeadingSpaces / NoTrailingSpaces

<xref:Singulink.IO.PathOptions.NoLeadingSpaces> and <xref:Singulink.IO.PathOptions.NoTrailingSpaces> reject entry names with a leading or trailing space. These names break Windows File Explorer, are difficult to handle in UI/serialization, and are a frequent source of silent failures in `System.IO`.

Only the very start and end of each entry name are checked. A space before the extension, as in `report .pdf`, is neither leading nor trailing and is accepted.

#### NoTrailingDots

<xref:Singulink.IO.PathOptions.NoTrailingDots> rejects entry names ending in `.`. The reason is the same as for spaces: Windows applications typically can't handle these reliably.

#### NoNavigation

<xref:Singulink.IO.PathOptions.NoNavigation> rejects any path that contains `.` or `..` segments and rejects rooted-relative paths (e.g. `\Some\Path` on Windows). Use this when you parse paths from untrusted input that must remain inside a known directory:

```csharp
// Reject "../../etc/passwd" style inputs up front:
var safe = FilePath.ParseRelative(userInput, PathOptions.NoUnfriendlyNames | PathOptions.NoNavigation);
```

> [!IMPORTANT]
> <xref:Singulink.IO.PathOptions.NoNavigation> is a parse-time check. It does **not** by itself sandbox a path. Combine the parsed relative path with a known-safe absolute base directory before doing any I/O.

#### NoControlCharacters

<xref:Singulink.IO.PathOptions.NoControlCharacters> rejects characters with ASCII codes 1-31 in entry names. It has no effect on <xref:Singulink.IO.PathFormat.Windows?displayProperty=nameWithType> (where these are always disallowed).

#### PathFormatDependent

<xref:Singulink.IO.PathOptions.PathFormatDependent> is a modifier flag. When it is set, parsing adds the <xref:Singulink.IO.PathOptions.NoUnfriendlyNames> rules for a path in the <xref:Singulink.IO.PathFormat.Windows?displayProperty=nameWithType> or <xref:Singulink.IO.PathFormat.Universal?displayProperty=nameWithType> format, and leaves them out for <xref:Singulink.IO.PathFormat.Unix?displayProperty=nameWithType>. Use this when you want your code to be friendly to Unix's more permissive file system without losing protection on Windows or in stored cross-platform data.

```csharp
// Strict on Windows / Universal, lenient on Unix:
var opts = PathOptions.PathFormatDependent;
```

> [!NOTE]
> Use the flag on its own (or with flags other than the unfriendly-name ones) to get this behavior. Combining it with <xref:Singulink.IO.PathOptions.NoUnfriendlyNames> makes parsing strict on every format, because those rules are then requested explicitly.

## Choosing the Right Options

| Scenario | Recommended options |
|----------|---------------------|
| App-defined path or user-typed input you'll store | <xref:Singulink.IO.PathOptions.NoUnfriendlyNames?displayProperty=nameWithType> (default) |
| Path returned from an OS file picker that you'll open and discard | <xref:Singulink.IO.PathOptions.None?displayProperty=nameWithType> |
| Path read from a file system enumeration | <xref:Singulink.IO.PathOptions.None?displayProperty=nameWithType> |
| Untrusted user input that must stay inside a known directory | <xref:Singulink.IO.PathOptions.NoUnfriendlyNames?displayProperty=nameWithType> + <xref:Singulink.IO.PathOptions.NoNavigation?displayProperty=nameWithType> |
| Cross-platform data that should be strict on Windows but accept everything Unix accepts | <xref:Singulink.IO.PathOptions.PathFormatDependent?displayProperty=nameWithType> |

## Storing Paths

Paths that you store must be read back with options that accept everything the original options accepted, or the round trip fails. [Storing What the User Gave](accepting-user-paths.md#storing-what-the-user-gave) shows how, and what to watch for in a storage layer that trims whitespace.

## Checking a Path Against Options

<xref:Singulink.IO.IPath.IsValidFor*?displayProperty=nameWithType> tells whether an existing path is valid for a set of options. Its answer is the one that parsing the path's <xref:Singulink.IO.IPath.PathDisplay> with those options would give. The overload with an `out` parameter also gives the error message that parsing would give.

```csharp
var dir = DirectoryPath.ParseAbsolute(@"C:\data \", PathOptions.None);

dir.IsValidFor(PathOptions.None);                                 // true
dir.IsValidFor(PathOptions.NoUnfriendlyNames, out string? error); // false, error: "Entry name ends with a space."
```

[Validity for Options](../reference/path-rules.md#validity-for-options) explains how each option applies to the check. To check options classes with DataAnnotations, mark the path properties with <xref:Singulink.IO.ValidPathAttribute> (see [Validating Path Options](type-converters.md#validating-path-options)).

## Next Steps

Continue with these related guides:

- [Accepting Paths From Users](accepting-user-paths.md): the options for text that a user or a request supplies.
- [Parsing Paths](parsing-paths.md): where <xref:Singulink.IO.PathOptions> is applied.
- [Windows, Unix and Portable Paths](path-formats.md): formats interact with options (e.g. <xref:Singulink.IO.PathOptions.PathFormatDependent?displayProperty=nameWithType>).

</div>
