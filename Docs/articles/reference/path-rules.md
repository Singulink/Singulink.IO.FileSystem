<div class="article">

# Path Rules

This page gives the exact rules that parsing applies to a path string, what each kind of path rejects, when two paths are equal, and how a path is checked against a set of path options. For how to parse, see [Parsing Paths](../guides/parsing-paths.md).

## Normalization

Parsing performs all of the following before it returns a path:

| Step | Input | Result |
|---|---|---|
| Separators are normalized for the format | `C:/data/file.txt` (Windows) | `C:\data\file.txt` |
| `.` segments are removed | `a/./b` | `a/b/` |
| `..` segments are resolved where possible | `a/b/../c` | `a/c/` |
| `..` segments that cannot be resolved are kept in a relative path | `../../shared` | `../../shared/` |
| Navigating past the root of an absolute path is an error | `C:\foo\..\..\bar` | <xref:System.ArgumentException> |
| Empty segments are an error, unless <xref:Singulink.IO.PathOptions.AllowEmptyDirectories?displayProperty=nameWithType> is set, which removes them | `a//b` | <xref:System.ArgumentException>, or `a/b/` |
| Characters that are invalid in the format are an error | `a\b.txt` (Universal) | <xref:System.ArgumentException> |
| Names that the path options reject are an error, such as the unfriendly names that <xref:Singulink.IO.PathOptions.NoUnfriendlyNames?displayProperty=nameWithType> rejects | `C:\data \report.pdf` | <xref:System.ArgumentException> |

The relative directory examples are in the universal format. Parsing **never** alters a named segment. A name with a trailing space, a leading space or a trailing dot is either rejected (per <xref:Singulink.IO.PathOptions>) or preserved exactly.

Every path is normalized as part of parsing. After parsing, the <xref:Singulink.IO.IPath.PathDisplay?displayProperty=nameWithType> that you see is what the library uses everywhere: there is no separate "canonical form".

## File and Directory Strings

The string forms of a path, <xref:Singulink.IO.IPath.PathDisplay?displayProperty=nameWithType> and <xref:Singulink.IO.IAbsolutePath.PathExport?displayProperty=nameWithType>, follow one rule:

```csharp
string dir = DirectoryPath.ParseAbsolute(@"C:\Logs").PathDisplay;      // "C:\Logs\": a directory ends with the separator
string file = FilePath.ParseAbsolute(@"C:\Logs\app.log").PathDisplay;  // "C:\Logs\app.log": a file never does
string empty = DirectoryPath.ParseRelative(".").PathDisplay;           // "": the empty relative directory, the one exception
```

The rule serves two purposes:

- **The string says what the path is.** Directory and file strings stay distinguishable when they leave the type system: logs, configuration, databases.
- **Raw string concatenation is safe.** You can concatenate an absolute directory's string with any number of relative directory strings and an optional trailing file name string, and the result is a valid path. There is no need to insert or remove separators between segments.

## What Each Kind Rejects

<xref:Singulink.IO.FilePath> parsing rejects every string that cannot name a file:

| Input | Why |
|---|---|
| `""` | Empty |
| `C:\Logs\` | Ends with a separator, so it is a directory path |
| `logs/..` | Ends with a `.` or `..` segment, which can only refer to a directory |
| `C:\` | Only a root, with no file name |

```csharp
FilePath.ParseAbsolute(@"C:\Logs\");        // ArgumentException: No file name in path.
FilePath.ParseRelative("");                 // ArgumentException: No file name in path.
FilePath.ParseRelative("logs/..");          // ArgumentException: No file name in path.
```

<xref:Singulink.IO.DirectoryPath> parsing accepts a directory written with or without a trailing separator. Both forms produce the same path:

```csharp
var a = DirectoryPath.ParseAbsolute(@"C:\Logs");
var b = DirectoryPath.ParseAbsolute(@"C:\Logs\");

a.Equals(b);     // true
string display = a.PathDisplay;   // "C:\Logs\"
```

These relative directory strings all give the empty relative directory, whose <xref:Singulink.IO.IPath.PathDisplay?displayProperty=nameWithType> is `""`:

```text
""       empty
.        the current directory
a/..     resolves to nothing
```

## Equality

Two paths are equal when all of these hold:

| Condition | Example of paths that are not equal |
|---|---|
| They are the same kind of path, such as both <xref:Singulink.IO.IAbsoluteFilePath> | The file `C:\a` and the directory `C:\a\` |
| Their <xref:Singulink.IO.IPath.PathFormat?displayProperty=nameWithType> is the same | The relative directory `a/` in the universal format and `a\` in the Windows format |
| Their root segments (drive letter or UNC name) are equal, **ignoring case** | `C:\x` and `D:\x` |
| The rest of the path is equal, **case-sensitively** | `C:\Apps\x` and `C:\apps\x` |

```csharp
var a = FilePath.ParseAbsolute(@"C:\Apps\MyApp\config.json");
var b = FilePath.ParseAbsolute(@"c:\Apps\MyApp\config.json");
var c = FilePath.ParseAbsolute(@"C:\apps\MyApp\config.json");

bool ab = a == b;   // true: the root differs only in case, and the root ignores case
bool ac = a == c;   // false: the other segments are case-sensitive
```

> [!NOTE]
> Equality is **textual**. Two different paths that resolve to the same physical entry through symbolic links or case-insensitive file systems are not equal; equality reflects the path, not what it points to.

## Validity for Options

<xref:Singulink.IO.IPath.IsValidFor*?displayProperty=nameWithType> returns `true` exactly when this parse would succeed:

- the string: the path's <xref:Singulink.IO.IPath.PathDisplay>,
- the format: the path's own format,
- the kind: the same kind of path,
- the options: the given options.

The overload with an `out` parameter also gives the error message that parsing would give.

The options apply as they do when parsing:

| Option | Effect on the check |
|---|---|
| <xref:Singulink.IO.PathOptions.NoReservedDeviceNames> | No effect on Unix paths |
| <xref:Singulink.IO.PathOptions.NoControlCharacters> | No effect on Windows paths, where control characters are always invalid |
| <xref:Singulink.IO.PathOptions.PathFormatDependent> | Adds the unfriendly-name rules for Windows and universal paths only |
| <xref:Singulink.IO.PathOptions.AllowEmptyDirectories> | No difference, because paths never contain empty directories |

#### What a Path Remembers

A path remembers what it is known to be valid for:

- A parsed path is known to be valid for the options it was parsed with.
- Paths derived from it (its parent directory, root directory, combined paths and paths with a changed extension) keep what is known about the names they share.
- For any other path, such as a path from a directory listing, the path works out its validity the first time a check needs it, in one pass over the names, and remembers it for every later check.

</div>
