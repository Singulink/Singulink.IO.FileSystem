<div class="article">

# Extension Rules

This page gives the exact rules of the extension members of <xref:Singulink.IO.IFilePath>: which extensions they take, what an empty extension does, how the new file name is checked, and what a successful call guarantees. For how to use them, see [File Names and Extensions](../guides/file-names-and-extensions.md).

## Single and Multi-Extensions

The members come in two families, and their names say which:

| Family | Members | Take |
|---|---|---|
| Single extension | <xref:Singulink.IO.IFilePath.HasExtension*>, <xref:Singulink.IO.IFilePath.WithExtension*>, <xref:Singulink.IO.IFilePath.AddExtension*>, <xref:Singulink.IO.IFilePath.RemoveExtension*> | A single extension: a dot and no other dots |
| Multi-extension | <xref:Singulink.IO.IFilePath.HasMultiExtension*>, <xref:Singulink.IO.IFilePath.GetMultiExtension*>, <xref:Singulink.IO.IFilePath.AddMultiExtension*>, <xref:Singulink.IO.IFilePath.RemoveMultiExtension*> | A multi-extension: one or more parts, each a dot followed by a character other than a dot |

Both families throw <xref:System.ArgumentException> for an extension of any other shape. A single extension member throws for a multi-extension with several parts too.

| Extension | Single | Multi |
|---|---|---|
| `.gz` | Accepted | Accepted |
| `.tar.gz` | Rejected: more than one part | Accepted |
| `.` | Accepted | Accepted |
| `gz` | Rejected: no leading dot | Rejected |
| `..` | Rejected | Rejected |
| `..gz` | Rejected | Rejected: a dot followed by a dot |
| `.tar..gz` | Rejected | Rejected: an empty part |
| `.tar.` | Rejected | Rejected: ends with a dot |
| `.a?b` | Rejected on Windows and in the universal format | Rejected on Windows and in the universal format |

Both families accept a lone dot `.`, because that is the <xref:Singulink.IO.IFilePath.Extension> of a name that ends with a dot. Both reject characters that names can't have in the path format, such as `?` on Windows.

The extensions that each family takes are exactly the ones for which the format's check returns `true` with <xref:Singulink.IO.PathOptions.None?displayProperty=nameWithType>:

```csharp
bool single = format.IsValidExtension(extension, PathOptions.None);      // what the single extension members take
bool multi = format.IsValidMultiExtension(extension, PathOptions.None);  // what the multi-extension members take
```

The members that make a new name also check that name with the options you give them (see [Validation of the New Name](#validation-of-the-new-name)).

With an extension of one part, the multi-extension members give the same results as the single extension members.

## What an Empty Extension Does

A `null` or empty extension:

| Member | Effect |
|---|---|
| <xref:Singulink.IO.IFilePath.AddExtension*>, <xref:Singulink.IO.IFilePath.AddMultiExtension*> | The path is unchanged |
| <xref:Singulink.IO.IFilePath.RemoveExtension*>, <xref:Singulink.IO.IFilePath.RemoveMultiExtension*> | The path is unchanged |
| <xref:Singulink.IO.IFilePath.WithExtension*> | The last extension is removed |
| <xref:Singulink.IO.IFilePath.HasExtension*>, <xref:Singulink.IO.IFilePath.HasMultiExtension*>, <xref:Singulink.IO.IFilePath.GetMultiExtension*> | Throws <xref:System.ArgumentException> |

## Case

<xref:Singulink.IO.IFilePath.HasExtension*>, <xref:Singulink.IO.IFilePath.RemoveExtension*>, <xref:Singulink.IO.IFilePath.HasMultiExtension*>, <xref:Singulink.IO.IFilePath.GetMultiExtension*> and <xref:Singulink.IO.IFilePath.RemoveMultiExtension*> ignore case on every platform:

```csharp
var photo = FilePath.ParseRelative("photo.JPG", PathFormat.Unix);
photo.HasExtension(".jpg");   // true, on Unix too
```

## Validation of the New Name

<xref:Singulink.IO.IFilePath.WithExtension*>, <xref:Singulink.IO.IFilePath.AddExtension*>, <xref:Singulink.IO.IFilePath.AddMultiExtension*>, <xref:Singulink.IO.IFilePath.RemoveExtension*> and <xref:Singulink.IO.IFilePath.RemoveMultiExtension*> validate the **new file name** against the supplied <xref:Singulink.IO.PathOptions> (default <xref:Singulink.IO.PathOptions.NoUnfriendlyNames?displayProperty=nameWithType>). They do not re-parse the rest of the path.

```csharp
var path = FilePath.ParseRelative("data");

path.WithExtension(".txt ");                     // throws: new name "data.txt " ends with a space
path.WithExtension(".");                         // throws: new name "data." ends with a dot
path.WithExtension(".txt ", PathOptions.None);   // "data.txt " (validation relaxed)
```

The new name also can't be `.` or `..`, which would make the path a directory path.

The remove members also throw <xref:System.ArgumentException>:

- when the name doesn't end with the extension;
- when the extension is the whole name, such as <xref:Singulink.IO.IFilePath.RemoveExtension*> on a file named `.gitignore` or <xref:Singulink.IO.IFilePath.RemoveMultiExtension*> on a file named `.tar.gz`.

#### Checking an Extension Yourself

<xref:Singulink.IO.PathFormat.IsValidExtension*?displayProperty=nameWithType> checks a single extension, the kind the single extension members take:

```csharp
PathFormat.Universal.IsValidExtension(".tar.gz");   // false: multiple dots
PathFormat.Universal.IsValidExtension("gz");        // false: no leading dot
PathFormat.Universal.IsValidExtension(".gz");       // true
PathFormat.Universal.IsValidExtension("");          // true: empty is valid
```

<xref:Singulink.IO.PathFormat.IsValidMultiExtension*?displayProperty=nameWithType> checks a multi-extension. It checks each part the way <xref:Singulink.IO.PathFormat.IsValidExtension*> checks a single extension, with the given options, or <xref:Singulink.IO.PathOptions.NoUnfriendlyNames?displayProperty=nameWithType> when none are given:

```csharp
PathFormat.Universal.IsValidMultiExtension(".tar.gz");                     // true
PathFormat.Universal.IsValidMultiExtension(".tar .gz");                    // false: ".tar " ends with a space
PathFormat.Universal.IsValidMultiExtension(".tar .gz", PathOptions.None);  // true
PathFormat.Universal.IsValidMultiExtension(".tar..gz");                    // false: empty part
```

## Guarantees

A successful call keeps <xref:Singulink.IO.IFilePath.Extension> accurate. For any non-empty extension `x` that the members accept:

```csharp
// Single extension members:
bool replaced = path.WithExtension(x).Extension == x;       // true
bool added = path.AddExtension(x).Extension == x;           // true
bool has = path.HasExtension(x);                            // true exactly when path.Extension equals x, ignoring case
path.RemoveExtension(x);                                    // succeeds only when path.HasExtension(x) is true

// Multi-extension members:
IFilePath longer = path.AddMultiExtension(x);
bool hasMulti = longer.HasMultiExtension(x);                // true
bool matched = longer.GetMultiExtension(x) == x;            // true
bool removed = longer.RemoveMultiExtension(x) == path;      // true: gives back path
```

</div>
