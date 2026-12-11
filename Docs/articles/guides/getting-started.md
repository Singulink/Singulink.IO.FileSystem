<div class="article">

# Getting Started

**Singulink.IO.FileSystem** provides strongly-typed file and directory paths together with reliable, cross-platform file system access for .NET. It encodes your intent in the type system and keeps parsing explicit and separate from I/O. That removes whole categories of bugs that `System.IO` has: silent path modification, file/directory confusion, inconsistent exceptions and cross-platform mismatches. This article walks you through installation, the core concepts and a small end-to-end example.

### Installation

Install the package from NuGet:

```
dotnet add package Singulink.IO.FileSystem
```

**Supported runtimes**: .NET 10.0+

All public types live under the <xref:Singulink.IO> namespace.

## Core Concepts

The library is built around four ideas:

1. **Paths are strongly typed.** A path is never just a <xref:System.String>. It is one of four concrete interfaces: <xref:Singulink.IO.IAbsoluteFilePath>, <xref:Singulink.IO.IAbsoluteDirectoryPath>, <xref:Singulink.IO.IRelativeFilePath> or <xref:Singulink.IO.IRelativeDirectoryPath>.
2. **Parsing is separate from I/O.** You parse a path string into a path object up front, and parsing validates it. Once you have a path object, the I/O API surface is small and predictable.
3. **File system operations require absolute paths.** Relative paths can be combined, navigated and converted but cannot directly access the file system. This forces you to make explicit what a relative path is relative to.
4. **No silent path modification.** The library never trims, drops or "cleans up" the named segments of a path. Trailing dots, leading spaces and reserved device names are either rejected (default) or preserved exactly (when explicitly opted in).

Every path is one of four interfaces, by whether it is absolute or relative and whether it is a file or a directory. [How Paths Work](path-types.md) explains them.

## 30-Second Tour

#### Parse a Path

```csharp
using Singulink.IO;

IAbsoluteFilePath configFile = FilePath.ParseAbsolute(@"C:\Apps\MyApp\config.json");
IRelativeFilePath relativeLog = FilePath.ParseRelative("logs/today.log");

// Non-throwing variant for input that may not be a valid path:
if (!FilePath.TryParseAbsolute(userInput, out IAbsoluteFilePath? userFile))
    Console.WriteLine("That is not a valid absolute file path.");
```

The `Parse` methods throw <xref:System.ArgumentException> when the input is invalid, while the `TryParse` methods return `false` instead. See [Parsing Paths](parsing-paths.md) for the full set.

#### Combine Paths

```csharp
IAbsoluteDirectoryPath appBase = DirectoryPath.GetAppBase();
IAbsoluteFilePath logFile = appBase + relativeLog;          // operator +
IAbsoluteFilePath dataFile = appBase.CombineFile("data/users.json");
```

#### Do I/O

```csharp
logFile.ParentDirectory.Create();                            // ensure parent exists

using (FileStream stream = logFile.OpenStream(FileMode.Append, FileAccess.Write))
{
    // write to the file
}

if (dataFile.Exists)
    Console.WriteLine($"Size: {dataFile.Length} bytes");
```

#### Enumerate

```csharp
foreach (IAbsoluteFilePath csFile in appBase.GetChildFiles("*.cs", new SearchOptions { Recursive = true }))
    Console.WriteLine(csFile.PathDisplay);
```

## End-to-End Example

The following example loads a config file relative to the application base, processes it, and writes results to a temp file:

```csharp
using Singulink.IO;

// Resolve "config/app.json" relative to the application's base directory.
IAbsoluteDirectoryPath appBase = DirectoryPath.GetAppBase();
IAbsoluteFilePath configFile = appBase.CombineFile("config/app.json");

if (configFile.State is not EntryState.Exists)
    throw new FileNotFoundException($"Missing config file: {configFile.PathDisplay}");

// Read the config.
string json;
using (StreamReader reader = new(configFile.OpenStream(FileMode.Open, FileAccess.Read, FileShare.Read)))
    json = reader.ReadToEnd();

// Write a result to a uniquely named temp file.
IAbsoluteFilePath resultFile = FilePath.CreateTempFile();

using (StreamWriter writer = new(resultFile.OpenStream(FileMode.Truncate, FileAccess.Write)))
    writer.Write(Process(json));

Console.WriteLine($"Wrote results to: {resultFile.PathDisplay}");
```

> [!TIP]
> Use <xref:Singulink.IO.IPath.PathDisplay?displayProperty=nameWithType> for messages, logs and serialization. Use <xref:Singulink.IO.IAbsolutePath.PathExport?displayProperty=nameWithType> only when you need a string for an external API. Never use <xref:Singulink.IO.IPath.ToString*?displayProperty=nameWithType> for I/O; its output is intentionally not a usable path. See [Windows, Unix and Portable Paths](path-formats.md#three-string-forms) for the full story.

## Next Steps

These are the pages most readers need next:

- [How Paths Work](path-types.md): the four kinds of path, the three strings and the formats, in one short page.
- [Handling Errors](exception-handling.md): what parsing and I/O throw, and how to catch it.
- [Working with Files](file-operations.md): opening, copying, moving, deleting and flushing files.
- [Problems with System.IO](../system.io/problems-with-system-io.md): what is broken in `System.IO` and why, if you are coming from it.

</div>
