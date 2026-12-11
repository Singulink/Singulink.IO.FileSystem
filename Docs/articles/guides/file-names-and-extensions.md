<div class="article">

# File Names and Extensions

Every path has a <xref:Singulink.IO.IPath.Name?displayProperty=nameWithType>: the final segment of the path. File paths additionally split that name into a base portion and an extension. The library's helpers read those parts and derive new file paths with a different extension, and they always validate the result against the path's <xref:Singulink.IO.PathFormat> and <xref:Singulink.IO.PathOptions>.

## Reading the Name

<xref:Singulink.IO.IPath.Name?displayProperty=nameWithType> returns the final segment for any path:

```csharp
_ = FilePath.ParseAbsolute(@"C:\Apps\MyApp\data.json").Name;   // "data.json"
_ = DirectoryPath.ParseAbsolute(@"C:\Apps\MyApp").Name;        // "MyApp"
```

A directory's name does not include the trailing separator that its <xref:Singulink.IO.IPath.PathDisplay?displayProperty=nameWithType> ends with. For roots, <xref:Singulink.IO.IPath.Name> returns the root segment (e.g. `"C:"` for a Windows drive root or `"/"` on Unix).

## Single Extensions and Multi-Extensions

A file name doesn't say where its extension starts: `backup.tar.gz` has the extension `.tar.gz`, but `my.report.v2.pdf` has the extension `.pdf`. So the file path members come in two families, and the member names say which:

- `…Extension` members work with the last extension (`.gz`).
- `…MultiExtension` members work with an extension of one or more parts (`.gz` or `.tar.gz`).

| Member | What it does | On `backup.tar.gz` |
|---|---|---|
| <xref:Singulink.IO.IFilePath.Extension> | The last extension, from the last dot | `.gz` |
| <xref:Singulink.IO.IFilePath.NameWithoutExtension> | The name without the last extension | `backup.tar` |
| <xref:Singulink.IO.IFilePath.HasExtension*> | Whether the last extension is the given one | `HasExtension(".gz")` is `true` |
| <xref:Singulink.IO.IFilePath.WithExtension*> | Replaces the last extension | `WithExtension(".bz2")` gives `backup.tar.bz2` |
| <xref:Singulink.IO.IFilePath.AddExtension*> | Appends a single extension | `AddExtension(".enc")` gives `backup.tar.gz.enc` |
| <xref:Singulink.IO.IFilePath.RemoveExtension*> | Removes a single extension from the end | `RemoveExtension(".gz")` gives `backup.tar` |
| <xref:Singulink.IO.IFilePath.HasMultiExtension*> | Whether the name ends with the given multi-extension | `HasMultiExtension(".tar.gz")` is `true` |
| <xref:Singulink.IO.IFilePath.GetMultiExtension*> | The longest of the known multi-extensions that the name ends with, otherwise the last extension | `GetMultiExtension(".tar.gz", ".zip")` is `.tar.gz` |
| <xref:Singulink.IO.IFilePath.AddMultiExtension*> | Appends a multi-extension | `AddMultiExtension(".sig")` gives `backup.tar.gz.sig` |
| <xref:Singulink.IO.IFilePath.RemoveMultiExtension*> | Removes a multi-extension from the end | `RemoveMultiExtension(".tar.gz")` gives `backup` |

The members that check or remove an extension ignore case on every platform, so `photo.JPG` has the extension `.jpg` on Unix too. A single extension member throws <xref:System.ArgumentException> for an extension with more than one part. [Extension Rules](../reference/extension-rules.md) says which extensions each family takes and what a successful call guarantees.

## File Name Without Extension

<xref:Singulink.IO.IFilePath.NameWithoutExtension?displayProperty=nameWithType> returns the file name with the trailing extension and its dot removed:

```csharp
_ = FilePath.ParseRelative("report.pdf").NameWithoutExtension;        // "report"
_ = FilePath.ParseRelative("archive.tar.gz").NameWithoutExtension;    // "archive.tar"
_ = FilePath.ParseRelative("Makefile").NameWithoutExtension;          // "Makefile"
```

Only the **last** dot delimits the extension. A file name like `archive.tar.gz` has extension `.gz` and base name `archive.tar`.

## Extension

<xref:Singulink.IO.IFilePath.Extension?displayProperty=nameWithType> returns the extension **including** the leading dot, or an empty string if the file has none:

```csharp
_ = FilePath.ParseRelative("report.pdf").Extension;        // ".pdf"
_ = FilePath.ParseRelative("archive.tar.gz").Extension;    // ".gz"
_ = FilePath.ParseRelative("Makefile").Extension;          // ""
_ = FilePath.ParseRelative(".gitignore").Extension;        // ".gitignore"
```

> [!NOTE]
> The last-dot rule has two edge cases. The first: a name whose only dot is the leading one, such as `.gitignore`, is all extension. <xref:Singulink.IO.IFilePath.Extension?displayProperty=nameWithType> returns the whole name and <xref:Singulink.IO.IFilePath.NameWithoutExtension?displayProperty=nameWithType> returns an empty string.

The second edge case is a file name that ends with a dot, which is only possible when parsing with <xref:Singulink.IO.PathOptions.None?displayProperty=nameWithType>. Its extension is `"."`: the trailing dot is preserved verbatim and treated as the extension.

## HasExtension: Check

<xref:Singulink.IO.IFilePath.HasExtension*?displayProperty=nameWithType> tells whether the last extension is the given single extension, ignoring case:

```csharp
var archive = FilePath.ParseRelative("backups/archive.TAR.GZ");

archive.HasExtension(".gz");       // true
archive.HasExtension(".tar");      // false: not the last extension
archive.HasExtension(".tar.gz");   // ArgumentException: more than one part (see HasMultiExtension)
archive.HasExtension("");          // ArgumentException: the extension is empty
```

A name that consists only of the extension has that extension: `.gitignore` has the extension `.gitignore`, which is also what <xref:Singulink.IO.IFilePath.Extension> returns. For a name without an extension, <xref:Singulink.IO.IFilePath.Extension> is an empty string.

## WithExtension: Replace

<xref:Singulink.IO.IFilePath.WithExtension*?displayProperty=nameWithType> returns a new path with the last extension replaced. The new extension must be null or empty, or start with a single `.` and contain no further dots.

```csharp
var report = FilePath.ParseAbsolute(@"C:\out\report.pdf");

report.WithExtension(".html");   // C:\out\report.html
report.WithExtension(null);      // C:\out\report     (extension removed)
report.WithExtension(".tar.gz"); // ArgumentException: more than one part
```

For multi-extension files, only the last extension is replaced:

```csharp
var archive = FilePath.ParseRelative("backups/archive.tar.gz");
archive.WithExtension(".bz2");   // backups/archive.tar.bz2
archive.WithExtension(null);     // backups/archive.tar
```

## AddExtension: Append

<xref:Singulink.IO.IFilePath.AddExtension*?displayProperty=nameWithType> appends a single extension without removing any existing one:

```csharp
var src = FilePath.ParseRelative("backups/archive.tar");
src.AddExtension(".gz");        // backups/archive.tar.gz
src.AddExtension(".tar.gz");    // ArgumentException: more than one part (see AddMultiExtension)
```

A null or empty extension leaves the path unchanged. The added extension becomes the last extension.

## RemoveExtension: Strip

<xref:Singulink.IO.IFilePath.RemoveExtension*?displayProperty=nameWithType> returns a new path with a single extension removed from the end of the file name, ignoring case:

```csharp
var archive = FilePath.ParseAbsolute(@"C:\out\archive.TAR.GZ");

archive.RemoveExtension(".gz");       // C:\out\archive.TAR
archive.RemoveExtension(".zip");      // ArgumentException: the name doesn't end with the extension
archive.RemoveExtension(".tar.gz");   // ArgumentException: more than one part (see RemoveMultiExtension)
archive.RemoveExtension("");          // C:\out\archive.TAR.GZ (unchanged)
```

It throws <xref:System.ArgumentException> if:

- the name doesn't end with the extension,
- the extension is the whole name (a file named `.gitignore`), or
- the remaining name is invalid for the supplied <xref:Singulink.IO.PathOptions> (see [Validation](#validation)).

## HasMultiExtension: Check

<xref:Singulink.IO.IFilePath.HasMultiExtension*?displayProperty=nameWithType> tells whether the file name ends with a multi-extension, ignoring case:

```csharp
var archive = FilePath.ParseRelative("backups/archive.TAR.GZ");

archive.HasMultiExtension(".tar.gz");   // true
archive.HasMultiExtension(".gz");       // true
archive.HasMultiExtension(".tar");      // false
archive.HasMultiExtension("");          // ArgumentException: the extension is empty
```

A name that consists only of the extension ends with it: `.gitignore` has the multi-extension `.gitignore`, and `.tar.gz` has the multi-extension `.tar.gz`.

## GetMultiExtension: Match

You pass <xref:Singulink.IO.IFilePath.GetMultiExtension*?displayProperty=nameWithType> the multi-extensions that you know. It returns the longest of them that the file name ends with, exactly as you passed it, or <xref:Singulink.IO.IFilePath.Extension> when none matches:

```csharp
FilePath.ParseRelative("backup.tar.gz").GetMultiExtension(".tar.gz", ".tar.bz2");    // ".tar.gz"
FilePath.ParseRelative("BACKUP.TAR.GZ").GetMultiExtension(".tar.gz", ".tar.bz2");    // ".tar.gz"
FilePath.ParseRelative("photo.jpg").GetMultiExtension(".tar.gz", ".tar.bz2");        // ".jpg"
FilePath.ParseRelative("Makefile").GetMultiExtension(".tar.gz", ".tar.bz2");         // ""
FilePath.ParseRelative("backup.tar.gz").GetMultiExtension(".gz", ".tar.gz");         // ".tar.gz" (the longest match)
```

You can pass its result to <xref:Singulink.IO.IFilePath.RemoveMultiExtension*>, which leaves a name without an extension unchanged:

```csharp
var file = FilePath.ParseRelative("backups/archive.tar.gz");
file.RemoveMultiExtension(file.GetMultiExtension(".tar.gz", ".tar.bz2"));   // backups/archive
```

For a name that is all extension, such as `.gitignore`, <xref:Singulink.IO.IFilePath.RemoveMultiExtension*> throws, because no name would remain.

## AddMultiExtension: Append

<xref:Singulink.IO.IFilePath.AddMultiExtension*?displayProperty=nameWithType> appends a multi-extension without removing any existing one:

```csharp
var data = FilePath.ParseRelative("backups/archive");
data.AddMultiExtension(".tar.gz");   // backups/archive.tar.gz
data.AddMultiExtension(".gz");       // backups/archive.gz
```

A null or empty extension leaves the path unchanged. The new name ends with the added multi-extension.

## RemoveMultiExtension: Strip

<xref:Singulink.IO.IFilePath.RemoveMultiExtension*?displayProperty=nameWithType> returns a new path with a multi-extension removed from the end of the file name, ignoring case:

```csharp
var archive = FilePath.ParseAbsolute(@"C:\out\archive.TAR.GZ");

archive.RemoveMultiExtension(".tar.gz");   // C:\out\archive
archive.RemoveMultiExtension(".gz");       // C:\out\archive.TAR
archive.RemoveMultiExtension(".zip");      // ArgumentException: the name doesn't end with the extension
archive.RemoveMultiExtension("");          // C:\out\archive.TAR.GZ (unchanged)
```

It throws <xref:System.ArgumentException> if:

- the name doesn't end with the extension,
- the extension is the whole name (a file named `.tar.gz`), or
- the remaining name is invalid for the supplied <xref:Singulink.IO.PathOptions> (see [Validation](#validation)).

## Extension Rules

A single extension starts with a dot and has no other dots, such as `.gz`. A multi-extension has one or more such parts, such as `.tar.gz`. An empty extension:

- leaves the path unchanged when you add or remove it,
- removes the last extension in <xref:Singulink.IO.IFilePath.WithExtension*>, and
- throws in the members that check for an extension.

[Extension Rules](../reference/extension-rules.md) gives every case.

## Validation

The members that make a new file name check that name against the <xref:Singulink.IO.PathOptions> you give them, <xref:Singulink.IO.PathOptions.NoUnfriendlyNames?displayProperty=nameWithType> by default. So giving the file `data` the extension `.txt ` throws, because the new name ends with a space. To check an extension yourself, use <xref:Singulink.IO.PathFormat.IsValidExtension*?displayProperty=nameWithType> or <xref:Singulink.IO.PathFormat.IsValidMultiExtension*?displayProperty=nameWithType>. See [Validation of the New Name](../reference/extension-rules.md#validation-of-the-new-name).

## Renaming

The library does not expose a "rename" method on file paths directly. Renaming is just combining the parent directory with a new file name:

```csharp
var oldPath = FilePath.ParseAbsolute(@"C:\out\report.pdf");
var newPath = oldPath.ParentDirectory.CombineFile("report-final.pdf");

oldPath.MoveTo(newPath);
```

This pattern composes nicely with extension changes:

```csharp
var temp = FilePath.ParseAbsolute(@"C:\out\report.pdf.tmp");
var final = temp.WithExtension(null);   // strip ".tmp"
temp.MoveTo(final);
```

## Return Types

<xref:Singulink.IO.IFilePath.WithExtension*>, <xref:Singulink.IO.IFilePath.AddExtension*>, <xref:Singulink.IO.IFilePath.AddMultiExtension*>, <xref:Singulink.IO.IFilePath.RemoveExtension*> and <xref:Singulink.IO.IFilePath.RemoveMultiExtension*> preserve the static type of the path: calling them on <xref:Singulink.IO.IAbsoluteFilePath> returns <xref:Singulink.IO.IAbsoluteFilePath>, and on <xref:Singulink.IO.IRelativeFilePath> returns <xref:Singulink.IO.IRelativeFilePath>. No casts required.

## Next Steps

These guides pick up where renaming leaves off:

- [Combining and Navigating Paths](combining-and-navigating.md): combine works hand-in-hand with renaming.
- [Working with Files](file-operations.md): apply renames with <xref:Singulink.IO.IAbsoluteFilePath.MoveTo*?displayProperty=nameWithType>.

</div>
