<div class="article">

# Path Strings in Converters and JSON

This page gives the exact rules by which the type converters and the `System.Text.Json` converters read paths from strings and write them as strings. For how to use them, see [Paths in Configuration and JSON](../guides/type-converters.md).

## Reading

The converters read strings with the same parsing as the `Parse` methods on <xref:Singulink.IO.FilePath> and <xref:Singulink.IO.DirectoryPath>, with these settings:

| Setting | Value |
|---|---|
| Format | The current platform's path format, <xref:Singulink.IO.PathFormat.Current?displayProperty=nameWithType> |
| Options | <xref:Singulink.IO.PathOptions.None?displayProperty=nameWithType>, so names that the `Parse` default <xref:Singulink.IO.PathOptions.NoUnfriendlyNames?displayProperty=nameWithType> rejects read too |
| Absolute or relative | Decided the same way as by the `Parse` methods |

<xref:Singulink.IO.IPath.IsValidFor*> and <xref:Singulink.IO.ValidPathAttribute> check a path that was read against other options (see [Validity for Options](path-rules.md#validity-for-options)).

#### Directory or File

For <xref:Singulink.IO.IPath>, <xref:Singulink.IO.IAbsolutePath> and <xref:Singulink.IO.IRelativePath>, the shape of the string decides between a directory and a file:

```text
""            directory: empty
data/         directory: ends with a separator
.             directory: a . segment
..            directory: a .. segment
data/..       directory: ends with a .. segment
data/file     file: anything else
C:\data\uploads   file: a hand-written directory path without its trailing separator reads as a file
```

Directory paths are always written with a trailing separator, except the empty relative directory, which is `""`. File paths never are. So every path converted to a string reads back as the same path, a directory or a file as it was. [What Reads Back](#what-reads-back) gives the names that don't.

#### Errors

A string that doesn't parse as the target type throws a <xref:System.FormatException> whose message contains the string and the reason. Examples are a relative path for an absolute type, and a path ending in a separator for a file type:

```text
Invalid absolute directory path 'data\uploads': Path is not an absolute path.
```

## Reading on Each Platform

The converters read strings in the format of the platform the app runs on, exactly as the `Parse` methods read them there:

| Platform | Separators | Notes |
|---|---|---|
| Windows | `\` and `/` | A string that starts with a single `/`, such as `/data/`, is a rooted relative path (relative to the root of the current drive). |
| Unix (Linux, macOS etc.) | `/` only | A `\` is part of a name, and a Windows absolute path such as `C:\data\` is a relative path whose name contains `:` and `\`. |

| String | Read as | On Windows | On Unix |
| --- | --- | --- | --- |
| `data/uploads/` | <xref:Singulink.IO.IRelativeDirectoryPath> | `data\uploads\` | `data/uploads/` |
| `../data/file.txt` | <xref:Singulink.IO.IPath> | relative file `..\data\file.txt` | relative file `../data/file.txt` |
| `data\uploads\` | <xref:Singulink.IO.IRelativeDirectoryPath> | `data\uploads\` | one directory named `data\uploads\` |
| `C:\data\` | <xref:Singulink.IO.IAbsoluteDirectoryPath> | `C:\data\` | error |
| `C:\data\` | <xref:Singulink.IO.IPath> | absolute directory `C:\data\` | relative file named `C:\data\` |
| `C:/data/` | <xref:Singulink.IO.IPath> | absolute directory `C:\data\` | relative directory `C:/data/` (names `C:` and `data`) |
| `/data/` | <xref:Singulink.IO.IAbsoluteDirectoryPath> | error | `/data/` |
| `/data/` | <xref:Singulink.IO.IPath> | rooted relative directory `\data\` | absolute directory `/data/` |

#### The Other Platform's Absolute Paths

When the target type is absolute (<xref:Singulink.IO.IAbsoluteDirectoryPath>, <xref:Singulink.IO.IAbsoluteFilePath> or <xref:Singulink.IO.IAbsolutePath>), a string in the other platform's absolute form fails with a message that says so:

| Platform | String | Message |
|---|---|---|
| Unix | A Windows absolute path, with a drive letter (`C:`, `C:\data\`, `C:/data/`) or a `\\` prefix (`\\server\share\`, `\\?\C:\data\`) | `Path is a Windows absolute path. Absolute paths are read in the format of the platform the app runs on (Unix).` |
| Windows | A string that starts with a single `/` | `Path is a Unix absolute path, which is a rooted relative path on Windows. Absolute paths are read in the format of the platform the app runs on (Windows).` |

## Writing

| Path | Written as |
| --- | --- |
| Absolute, e.g. `C:\data\` or `/data/` | Its <xref:Singulink.IO.IPath.PathDisplay>: `C:\data\` or `/data/` |
| Relative Windows path `..\data\file.txt` | `../data/file.txt` |
| Relative Unix path `data/uploads/` | `data/uploads/` |
| The empty relative directory | `""` |
| Windows rooted relative path `\data\` | `\data\` |
| Unix path `data/a:b.txt` | `data/a:b.txt` |
| Unix path `a\b.txt` (one name) | `a\b.txt` |
| Windows path `data \file.` (created with <xref:Singulink.IO.PathOptions.None?displayProperty=nameWithType>) | `data /file.` |

Relative paths are written in the universal format (<xref:Singulink.IO.PathFormat.Universal?displayProperty=nameWithType>), with `/` separators, so that they also read on the other platform: `data/uploads/` whether the path was created on Windows or on Unix. A relative path that can't be converted to the universal format is written as its <xref:Singulink.IO.IPath.PathDisplay>. That is the case for:

- a Windows rooted relative path, such as `\data\`;
- a Unix path with a name that isn't valid on Windows, such as `a:b.txt`, `a\b.txt` or a name with a control character.

## What Reads Back

- When a converter writes a path in the format of the platform the app runs on, the string reads back as the same path on that platform.
- That includes paths with names that <xref:Singulink.IO.PathOptions.NoUnfriendlyNames?displayProperty=nameWithType> rejects, such as `data \file.` or `con` on Windows.
- A path with a name that the platform's parse rejects even with <xref:Singulink.IO.PathOptions.None?displayProperty=nameWithType> doesn't read back. Only a directory listing can produce such a path.
- A relative path whose names are valid on the other platform also reads there, as the same names.
- A universal-format path reads back as a path in the platform's format.

## JSON Specifics

The `System.Text.Json` converters write and read paths with the same defaults and rules as the type converters, both as values and as dictionary keys. In addition:

| Case | Behaviour |
|---|---|
| A JSON `null` | Reads as `null`, and a `null` path is written as `null` |
| The empty relative directory | Written as `""` and reads back as the empty relative directory |
| A value that isn't a string, or a string that doesn't parse as the target type | Throws a <xref:System.Text.Json.JsonException> whose message contains the string and the reason, and whose <xref:System.Text.Json.JsonException.Path> points at the value |
| A path in a property, collection element or dictionary value of type `object` | Written as a string, since the converters are attached to the library's path classes as well. Reading such a value gives what the serializer reads for `object` (a <xref:System.Text.Json.JsonElement>), not a path. |

For example, an invalid value of a `Directory` property fails with the message `Invalid absolute directory path 'data\uploads': Path is not an absolute path.` and the path `$.Directory`.

</div>
