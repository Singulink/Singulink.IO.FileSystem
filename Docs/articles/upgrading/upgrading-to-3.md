<div class="article">

# Upgrading to 3.0

This guide covers upgrading an app from 2.x to 3.0. The one breaking change should have zero to minimal impact for most apps.

## Directory Paths End With a Separator

<xref:Singulink.IO.IPath.PathDisplay?displayProperty=nameWithType> and <xref:Singulink.IO.IAbsolutePath.PathExport?displayProperty=nameWithType> now follow a fixed rule: a non-empty directory path always ends with the separator, and a file path never does. In 2.x, both normalized to paths without any trailing separator.

```csharp
var dir = DirectoryPath.ParseAbsolute(@"C:\data");

string display = dir.PathDisplay;   // 3.0: "C:\data\"    2.x: "C:\data"
```

#### What to Check

Code that uses the strongly-typed path API needs no changes. Neither does code that drops down to strings but uses separator-aware helpers such as <xref:System.IO.Path.Combine*?displayProperty=nameWithType>. Check code that manipulates the strings it gets from <xref:Singulink.IO.IPath.PathDisplay> or <xref:Singulink.IO.IAbsolutePath.PathExport> directly, so that the new trailing separator doesn't break anything downstream:

```csharp
string file = dir.PathDisplay + @"\report.txt";   // 3.0: "C:\data\\report.txt", a separator too many
string fixedFile = dir.PathDisplay + "report.txt"; // 3.0: "C:\data\report.txt"
```

#### What You Can Rely on Now

You can concatenate an absolute directory string with any number of relative directory strings and an optional trailing relative file path string, and get a valid path with no separator handling. `absDir + relDir + relDir + relFile`, as <xref:Singulink.IO.IPath.PathDisplay> or <xref:Singulink.IO.IAbsolutePath.PathExport> strings, always works. See [File and Directory Strings](../reference/path-rules.md#file-and-directory-strings).

## Also New in 3.0

These additions need no changes to existing code:

| Addition | See |
|---|---|
| <xref:Singulink.IO.CachedEntryInfo.Create*?displayProperty=nameWithType>, and typed `Create` methods on <xref:Singulink.IO.CachedFileInfo> and <xref:Singulink.IO.CachedDirectoryInfo> that throw <xref:System.IO.IOException> on a type mismatch | [From a Path String](../guides/cached-entry-info.md#from-a-path-string-type-not-known) |
| <xref:Singulink.IO.IAbsoluteDirectoryPath.GetInfo*?displayProperty=nameWithType> overloads that take a relative path and resolve the entry under the directory in one call | [From a Relative Sub-Path](../guides/cached-entry-info.md#from-a-relative-sub-path) |
| <xref:Singulink.IO.IAbsoluteDirectoryPath.MoveTo*?displayProperty=nameWithType> | [Moving Directories](../guides/directory-operations.md#moving-directories) |
| <xref:Singulink.IO.SystemExtensions.ToCachedInfo*?displayProperty=nameWithType> on <xref:System.IO.FileInfo>, <xref:System.IO.DirectoryInfo> and <xref:System.IO.FileSystemInfo>, and <xref:Singulink.IO.SystemExtensions.ToPath*?displayProperty=nameWithType> on <xref:System.IO.FileSystemInfo>, which returns the path type that matches the info | [Moving From System.IO](../system.io/interop-and-migration.md#fileinfo--directoryinfo--paths) |

</div>
