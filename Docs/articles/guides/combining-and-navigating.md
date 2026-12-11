<div class="article">

# Combining and Navigating Paths

Paths are immutable, so every "modification" returns a new path object. You build new paths from existing ones with the `+` operator, the combine methods on <xref:Singulink.IO.IDirectoryPath> (<xref:Singulink.IO.IDirectoryPath.Combine*>, <xref:Singulink.IO.IDirectoryPath.CombineDirectory*> and <xref:Singulink.IO.IDirectoryPath.CombineFile*>) and navigation members such as <xref:Singulink.IO.IPath.ParentDirectory?displayProperty=nameWithType> and <xref:Singulink.IO.IAbsolutePath.RootDirectory?displayProperty=nameWithType>. Every combination keeps the strong type: combining an absolute directory with a relative file produces an absolute file, and so on.

## The + Operator

<xref:Singulink.IO.IDirectoryPath> defines `+` overloads for every relative path type:

```csharp
IAbsoluteDirectoryPath baseDir = DirectoryPath.GetAppBase();
IRelativeDirectoryPath subDir = DirectoryPath.ParseRelative("logs");
IRelativeFilePath logFile = FilePath.ParseRelative("today.log");

IAbsoluteDirectoryPath logsDir = baseDir + subDir;       // IAbsoluteDirectoryPath
IAbsoluteFilePath fullLogPath  = logsDir + logFile;      // IAbsoluteFilePath
IAbsoluteFilePath inOneStep    = baseDir + (subDir + logFile);
```

Return types are inferred from the operands. Absolute + relative produces absolute; relative + relative produces relative.

## Combine With a Pre-Parsed Path

When you already have a relative path object, use <xref:Singulink.IO.IDirectoryPath.Combine*?displayProperty=nameWithType>:

```csharp
IAbsoluteFilePath result = baseDir.Combine(logFile);
```

This is identical to the `+` operator, just spelled out.

## Combine With a String

When the relative segment is a string (e.g. read from configuration), use <xref:Singulink.IO.IDirectoryPath.CombineDirectory*?displayProperty=nameWithType> or <xref:Singulink.IO.IDirectoryPath.CombineFile*?displayProperty=nameWithType>. These overloads parse the string in one step:

```csharp
IAbsoluteFilePath cfgFile = baseDir.CombineFile("config/app.json");
IAbsoluteDirectoryPath dataDir = baseDir.CombineDirectory("data");
```

By default, these methods parse the string with the parent's <xref:Singulink.IO.IPath.PathFormat?displayProperty=nameWithType> and with <xref:Singulink.IO.PathOptions.NoUnfriendlyNames?displayProperty=nameWithType>. You can override either:

```csharp
IAbsoluteFilePath portable = baseDir.CombineFile("data/users.json", PathFormat.Universal);
IAbsoluteDirectoryPath relaxed = baseDir.CombineDirectory(rawDir, PathOptions.None);
```

The `format` argument on these overloads is the <xref:Singulink.IO.PathFormat> that the method parses the string with. It always parses the string as a relative path. Only two formats combine cleanly with the base:

- <xref:Singulink.IO.PathFormat.Universal?displayProperty=nameWithType>, which always works.
- The base directory's own <xref:Singulink.IO.IPath.PathFormat?displayProperty=nameWithType>, the default when you pass no format.

A platform-specific format other than the base's throws, unless the base itself is <xref:Singulink.IO.PathFormat.Universal?displayProperty=nameWithType>. See [Windows, Unix and Portable Paths](path-formats.md#combining-across-formats) for the cross-format combine rules.

> [!TIP]
> If you'll combine the same relative path more than once, parse it into an <xref:Singulink.IO.IRelativePath> once and reuse it. Combining a parsed relative path is cheaper and skips re-validation.

#### Combining Untrusted Strings

The string overloads throw <xref:System.ArgumentException> when the string is not a valid relative path. For a string from a user or a request, parse it first and combine the result, as [Keep It Inside a Directory](accepting-user-paths.md#keep-it-inside-a-directory) shows.

## Generic Combine

For code that works with arbitrary relative paths, the <xref:Singulink.IO.IDirectoryPath.Combine*?displayProperty=nameWithType> overload that takes an <xref:Singulink.IO.IRelativePath> returns the unifying base type: <xref:Singulink.IO.IPath>, <xref:Singulink.IO.IAbsolutePath> or <xref:Singulink.IO.IRelativePath>, depending on the directory you call it on. Pattern match on the result if you need the specific type:

```csharp
IAbsolutePath result = baseDir.Combine(someRelative);

if (result is IAbsoluteFilePath file) { /* ... */ }
```

## Walking Upward: ParentDirectory

Every path has a <xref:Singulink.IO.IPath.ParentDirectory?displayProperty=nameWithType>. For a file it is always the containing directory. For a directory it is `null` when the path is a root or otherwise has no parent, so check <xref:Singulink.IO.IPath.HasParentDirectory?displayProperty=nameWithType> first.

```csharp
IAbsoluteFilePath cfg = FilePath.ParseAbsolute(@"C:\Apps\MyApp\config\app.json");
IAbsoluteDirectoryPath cfgDir = cfg.ParentDirectory;       // C:\Apps\MyApp\config\
IAbsoluteDirectoryPath appDir = cfgDir.ParentDirectory!;   // C:\Apps\MyApp\
```

A common pattern: ensure a file's directory exists before writing to it:

```csharp
file.ParentDirectory.Create();   // creates the directory tree if missing
using var stream = file.OpenStream(FileMode.Create);
```

## Walking to the Root

Use <xref:Singulink.IO.IAbsolutePath.RootDirectory?displayProperty=nameWithType> (on absolute paths) to jump straight to the root, or loop with <xref:Singulink.IO.IPath.HasParentDirectory?displayProperty=nameWithType>:

```csharp
IAbsoluteDirectoryPath root = cfg.RootDirectory;     // C:\

IDirectoryPath current = cfg.ParentDirectory;
while (current.HasParentDirectory)
    current = current.ParentDirectory!;
```

## GetLastExistingDirectory

When working with a path that may not exist yet, <xref:Singulink.IO.IAbsolutePath.GetLastExistingDirectory*?displayProperty=nameWithType> walks up the path until it finds a directory that does:

```csharp
var maybeMissing = FilePath.ParseAbsolute(@"C:\Apps\NewApp\data\users.json");
IAbsoluteDirectoryPath existing = maybeMissing.GetLastExistingDirectory();
long free = existing.AvailableFreeSpace;   // useful for pre-flight checks
```

See [Drive and Disk Information](drive-and-disk-info.md) for more on disk-space queries.

## Navigation in Relative Paths

Relative paths can encode upward navigation with `..`. The library resolves these as far as possible during parsing:

```csharp
DirectoryPath.ParseRelative("a/b/../c");      // "a/c/"
DirectoryPath.ParseRelative("../../shared");  // "../../shared/" (kept: can't resolve further)
```

Navigating past the root of an absolute path is always an error (see [Parsing Paths](parsing-paths.md#past-root-navigation)).

> [!NOTE]
> Every path is normalized as part of parsing. After parsing, the <xref:Singulink.IO.IPath.PathDisplay?displayProperty=nameWithType> you see is what the library will use everywhere; there is no separate "canonical form".

## Cross-Format Combines

Combining works seamlessly when one side uses <xref:Singulink.IO.PathFormat.Universal?displayProperty=nameWithType>:

```csharp
IRelativeFilePath portableCfg = FilePath.ParseRelative("config/app.json", PathFormat.Universal);
IAbsoluteDirectoryPath baseDir = DirectoryPath.GetAppBase();   // current format
IAbsoluteFilePath cfg = baseDir + portableCfg;                 // current format
```

Combining two specific formats that don't match (e.g. Windows + Unix) is an error. See the table in [Windows, Unix and Portable Paths](path-formats.md#combining-across-formats).

## Next Steps

Once you can build paths, these guides cover what to do with them:

- [File Names and Extensions](file-names-and-extensions.md): manipulate the trailing segment of a path.
- [Working with Directories](directory-operations.md): once you've combined a path, do something with it.

</div>
