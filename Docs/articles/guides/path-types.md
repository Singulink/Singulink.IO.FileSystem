<div class="article">

# How Paths Work

The whole library rests on a few ideas: a path has one of four types, a string becomes a path once, only an absolute path touches the disk, and a path has three strings for three jobs. This page explains each, so that the rest of the guides read as details.

## Four Kinds of Path

The type of every path tells you two facts: whether it is **absolute** or **relative**, and whether it points to a **file** or a **directory**. That gives four interfaces, and every path object is one of them:

| | File | Directory |
|---|---|---|
| **Absolute** | <xref:Singulink.IO.IAbsoluteFilePath> | <xref:Singulink.IO.IAbsoluteDirectoryPath> |
| **Relative** | <xref:Singulink.IO.IRelativeFilePath> | <xref:Singulink.IO.IRelativeDirectoryPath> |

Each axis also has an interface of its own, for code that only cares about one fact: <xref:Singulink.IO.IAbsolutePath> and <xref:Singulink.IO.IRelativePath>, <xref:Singulink.IO.IFilePath> and <xref:Singulink.IO.IDirectoryPath>. All of them extend <xref:Singulink.IO.IPath>.

Use the most specific interface you can in your APIs. Then the compiler catches the mistakes that `System.IO` only reports at run time:

```csharp
void OpenLog(IAbsoluteFilePath path) { /* ... */ }

OpenLog(someDirectoryPath);          // compile error: a directory is not a file
OpenLog(someRelativeFilePath);       // compile error: relative is not absolute
```

The [API documentation](../../api/Singulink.IO.yml) lists the members of each interface.

## Parse at the Edge

A string becomes a path once, where it enters your code: from a user, a configuration file, another API. From then on your code passes path objects, never strings:

```csharp
IAbsoluteDirectoryPath dataDir = DirectoryPath.ParseAbsolute(settings.DataDirectory);   // throws ArgumentException if invalid

IAbsoluteFilePath usersFile = dataDir.CombineFile("users.json");   // no string handling from here on
```

Parsing is the only place where a path string is checked, and it never changes the names in it: a name with a trailing space or a trailing dot is rejected or kept exactly. [Parsing Paths](parsing-paths.md) shows the methods, and [Accepting Paths From Users](accepting-user-paths.md) the case of untrusted text.

## Only Absolute Paths Touch the Disk

The members that do I/O, such as <xref:Singulink.IO.IAbsoluteFilePath.OpenStream*> or <xref:Singulink.IO.IAbsoluteDirectoryPath.Create*>, exist only on the absolute interfaces. A relative path describes a location but cannot be opened, so you always say what it is relative to:

```csharp
IRelativeFilePath logFile = FilePath.ParseRelative("logs/today.log");

IAbsoluteFilePath fullPath = DirectoryPath.GetAppBase() + logFile;   // relative to the app's directory, never to the current directory by accident
using FileStream stream = fullPath.OpenStream(FileMode.Append, FileAccess.Write);
```

The absolute path must also be in the format of the platform the app runs on. I/O on a path parsed in another platform's format throws an <xref:System.InvalidOperationException> (see [Format Restrictions on I/O](path-formats.md#format-restrictions-on-io)).

## Three Strings

A path has three string forms, each for one job:

| Member | Use it for | `C:\Apps\MyApp\` gives |
|---|---|---|
| <xref:Singulink.IO.IPath.PathDisplay?displayProperty=nameWithType> | Messages, logs, and storage that this library parses again | `C:\Apps\MyApp\` |
| <xref:Singulink.IO.IAbsolutePath.PathExport?displayProperty=nameWithType> | Handing to any other API, such as `System.IO` or native code | `\\?\C:\Apps\MyApp\` |
| <xref:Singulink.IO.IPath.ToString*?displayProperty=nameWithType> | Debugging only. It is not a usable path. | `[Windows] "C:\Apps\MyApp\"` |

A directory's strings always end with the separator and a file's never do, so the string itself says which it is. [Three String Forms](path-formats.md#three-string-forms) has the details.

> [!IMPORTANT]
> Use <xref:Singulink.IO.IAbsolutePath.PathExport?displayProperty=nameWithType>, never <xref:Singulink.IO.IPath.PathDisplay?displayProperty=nameWithType>, when calling APIs outside this library. <xref:Singulink.IO.IPath.PathDisplay> looks normal, but lower-level path handling can silently rewrite it.

## Three Formats

Every path also has a <xref:Singulink.IO.PathFormat>, the rules it follows:

| Format | Separator | Use it for |
|---|---|---|
| <xref:Singulink.IO.PathFormat.Windows?displayProperty=nameWithType> | `\` | Windows paths, on any platform |
| <xref:Singulink.IO.PathFormat.Unix?displayProperty=nameWithType> | `/` | Unix paths, on any platform |
| <xref:Singulink.IO.PathFormat.Universal?displayProperty=nameWithType> | `/` | Relative paths that you store and read on every platform |

<xref:Singulink.IO.PathFormat.Current?displayProperty=nameWithType> is Windows or Unix, whichever the app runs on, and it is the default everywhere. Most code never names a format. [Windows, Unix and Portable Paths](path-formats.md) covers the rest.

## When You Don't Know the Kind

Sometimes the static type does not say which kind of path you have. <xref:Singulink.IO.FilePath.Parse*?displayProperty=nameWithType>, for example, returns an <xref:Singulink.IO.IFilePath>. Use pattern matching to find out:

```csharp
IFilePath file = FilePath.Parse(userInput);

if (file is IAbsoluteFilePath absolute)
{
    using FileStream s = absolute.OpenStream();
    // ...
}
else
{
    IRelativeFilePath relative = (IRelativeFilePath)file;
    IAbsoluteFilePath resolved = DirectoryPath.GetCurrent() + relative;
    // ...
}
```

> [!TIP]
> If you know up front that a string must be absolute (or must be relative), call <xref:Singulink.IO.FilePath.ParseAbsolute*?displayProperty=nameWithType> or <xref:Singulink.IO.FilePath.ParseRelative*?displayProperty=nameWithType> directly. The return type is the specific interface, so no cast or pattern match is needed.

## Equality

Two paths are equal when they are the same kind of path, in the same format, with the same names. The root (a drive letter or UNC name) ignores case, and the rest of the path is case-sensitive:

```csharp
var a = FilePath.ParseAbsolute(@"C:\Apps\MyApp\config.json");
var b = FilePath.ParseAbsolute(@"c:\Apps\MyApp\config.json");
var c = FilePath.ParseAbsolute(@"C:\apps\MyApp\config.json");

bool ab = a == b;   // true: the root differs only in case
bool ac = a == c;   // false: "apps" and "Apps" differ
```

Equality compares the paths, not what they point to on disk. [Equality](../reference/path-rules.md#equality) gives the exact rule.

## Next Steps

With the model in hand, these are the pages most readers need next:

- [Handling Errors](exception-handling.md): what parsing and I/O throw, and how to catch it.
- [Parsing Paths](parsing-paths.md): every way to turn a string into a path.
- [Working with Files](file-operations.md): opening, copying, moving and deleting files.

</div>
