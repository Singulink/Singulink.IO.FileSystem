<div class="article">

# Accepting Paths From Users

Text from a user, a request or an uploaded archive can name a path that escapes the directory it belongs in, or a name that breaks other tools. This page shows how to turn such text into a path that stays where it should.

## Parse Without Exceptions

A path that a user typed is often invalid, so parse it with a `Try` method, which returns `false` instead of throwing:

```csharp
if (!FilePath.TryParseRelative(userInput, out IRelativeFilePath? relative))
{
    // Not a valid relative file path. Tell the user and stop.
    return;
}
```

The `Try` methods don't say why the input was rejected. To show the user the rule that failed, call the throwing method and show the message of its <xref:System.ArgumentException>:

```csharp
try
{
    relative = FilePath.ParseRelative(userInput);
}
catch (ArgumentException ex)
{
    ShowError(ex.Message);   // e.g. "Entry name ends with a space."
}
```

## Keep It Inside a Directory

Parse the text as a relative path with <xref:Singulink.IO.PathOptions.NoNavigation?displayProperty=nameWithType>, then combine it with a directory that you chose:

```csharp
var options = PathOptions.NoUnfriendlyNames | PathOptions.NoNavigation;

if (FilePath.TryParseRelative(userInput, options, out IRelativeFilePath? relative))
{
    IAbsoluteFilePath target = uploadsDir + relative;   // always inside uploadsDir
    // ...
}
```

What <xref:Singulink.IO.PathOptions.NoNavigation> rejects:

```text
../../etc/passwd     rejected: .. segments
a/./b.txt            rejected: . segments
\x\y.txt             rejected on Windows: a rooted relative path
/etc/passwd          rejected: absolute on Unix, a rooted relative path on Windows
reports/q3.pdf       accepted
```

Without <xref:Singulink.IO.PathOptions.NoNavigation>, a relative path such as `../../x.txt` parses successfully. Combining it with a base directory then throws if its `..` segments walk past that directory's root.

> [!IMPORTANT]
> <xref:Singulink.IO.PathOptions.NoNavigation> is a parse-time check. It does **not** by itself sandbox a path. Combine the parsed relative path with a known-safe absolute base directory before doing any I/O.

## Names That Cause Trouble

The default options, <xref:Singulink.IO.PathOptions.NoUnfriendlyNames?displayProperty=nameWithType>, reject names that are valid in some file systems but reliably cause trouble:

| Option | Rejects | Example |
|---|---|---|
| <xref:Singulink.IO.PathOptions.NoLeadingSpaces> | A name that starts with a space | ` report.pdf` |
| <xref:Singulink.IO.PathOptions.NoTrailingSpaces> | A name that ends with a space | `data \report.pdf` |
| <xref:Singulink.IO.PathOptions.NoTrailingDots> | A name that ends with a dot | `file.` |
| <xref:Singulink.IO.PathOptions.NoReservedDeviceNames> | A Windows device name, on Windows and in the universal format | `nul`, `COM1` |
| <xref:Singulink.IO.PathOptions.NoControlCharacters> | Characters 1 to 31 | A tab in a name |

Keep the default for anything a user types and you will store. [Choosing Path Options](path-options.md) describes each flag.

## Paths From a File Picker

A path that the operating system hands back, such as from a file picker, names an entry that exists, even if its name is unfriendly. Parse it with <xref:Singulink.IO.PathOptions.None?displayProperty=nameWithType>, so that it opens:

```csharp
string fromPicker = openFileDialog.FileName;
var file = FilePath.ParseAbsolute(fromPicker, PathOptions.None);   // accepts "data " and "file."
using FileStream stream = file.OpenStream();
```

Such names are hard to see: leading and trailing spaces are invisible in most UI. Take care before you store one or show it again (see [Storing What the User Gave](#storing-what-the-user-gave)).

## Storing What the User Gave

When you store paths, the options that you parse them with later must accept everything that the original options accepted. Otherwise the round trip fails:

```csharp
// At save time:
var path = FilePath.ParseAbsolute(input, PathOptions.None);
File.WriteAllText("path.txt", path.PathDisplay);

// At load time (must use the same options):
var loaded = FilePath.ParseAbsolute(File.ReadAllText("path.txt"), PathOptions.None);
```

> [!WARNING]
> If your storage layer trims whitespace (a database column with `TRIM`, an INI parser, etc.), do not use <xref:Singulink.IO.PathOptions.None?displayProperty=nameWithType>; the round-tripped string won't match the original path on the file system. Either constrain inputs to <xref:Singulink.IO.PathOptions.NoUnfriendlyNames?displayProperty=nameWithType> or guarantee verbatim storage.

## Next Steps

These pages go further:

- [Choosing Path Options](path-options.md): every flag and when to use it.
- [Combining and Navigating Paths](combining-and-navigating.md): building paths from the parsed result.

</div>
