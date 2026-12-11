<div class="article">

# Paths in Configuration and JSON

Path properties work in options classes, configuration files and JSON with no setup. The path interfaces carry a <xref:System.ComponentModel.TypeConverter> (attached with <xref:System.ComponentModel.TypeConverterAttribute>) and a `System.Text.Json` converter, so the configuration binder and the JSON serializer turn strings into paths and paths back into strings.

## Configuration Binding

Declare the options properties with the path type that you expect:

```json
{
  "Storage": {
    "Directory": "D:\\data\\uploads",
    "SavedRangesPath": "D:\\data\\ranges.bin"
  }
}
```

```csharp
public class StorageOptions
{
    public IAbsoluteDirectoryPath? Directory { get; set; }     // D:\data\uploads\

    public IAbsoluteFilePath? SavedRangesPath { get; set; }    // D:\data\ranges.bin
}

services.Configure<StorageOptions>(configuration.GetSection("Storage"));
```

The reflection-based configuration binder in `Microsoft.Extensions.Configuration.Binder` converts string values through type converters. So options properties of the path types bind from configuration values with `Get<T>()`, `Bind()`, `services.Configure<T>(section)` and `AddOptions<T>().Bind(section)`, including in nested options objects, collections and dictionaries.

A value that doesn't parse makes the binder throw an <xref:System.InvalidOperationException> naming the value, the configuration key and the target type. Its inner exception is a <xref:System.FormatException> with the string and the reason.

> [!NOTE]
> The converters read strings in the current platform's format with <xref:Singulink.IO.PathOptions.None?displayProperty=nameWithType>, so a Windows absolute path in a configuration file fails to bind to an absolute path type on Unix. [Path Strings in Converters and JSON](../reference/converter-strings.md) gives every rule.

### Configuration Binding Source Generator

The configuration binding source generator (`EnableConfigurationBindingGenerator`, used for trimmed and native AOT apps) does not use type converters. It reports warnings `SYSLIB1100` and `SYSLIB1101` for properties of path types and leaves them unset. With the source generator, read the path values from configuration as strings and parse them with <xref:Singulink.IO.FilePath> and <xref:Singulink.IO.DirectoryPath>:

```csharp
var section = configuration.GetSection("Storage");

services.AddOptions<StorageOptions>().Configure(o => {
    o.Directory = DirectoryPath.ParseAbsolute(section["Directory"]!);           // parse the string yourself
    o.SavedRangesPath = FilePath.ParseAbsolute(section["SavedRangesPath"]!);
});
```

## Validating Path Options

<xref:Singulink.IO.ValidPathAttribute> is a DataAnnotations <xref:System.ComponentModel.DataAnnotations.ValidationAttribute> that checks a path member with <xref:Singulink.IO.IPath.IsValidFor*> against the path options it names:

```csharp
public class StorageOptions
{
    [ValidPath(PathOptions.NoUnfriendlyNames)]       // rejects a name such as "data " that binds with PathOptions.None
    public IAbsoluteDirectoryPath? Directory { get; set; }
}
```

Paths bind with <xref:Singulink.IO.PathOptions.None?displayProperty=nameWithType>, so this attribute is how an options class insists on stricter names. The attribute works with <xref:System.ComponentModel.DataAnnotations.Validator?displayProperty=nameWithType>, with options validation through `ValidateDataAnnotations()`, and with the options validation source generator (`[OptionsValidator]`), which is trim and native AOT compatible.

| Value | Result | Default message |
|---|---|---|
| `null` | Valid. <xref:System.ComponentModel.DataAnnotations.RequiredAttribute> is what requires a value. | |
| A path that is valid for the options | Valid | |
| A path that is not | Invalid | `The Directory field is not a valid path. Entry name ends with a space.` |
| A value of any other type, including a string | Invalid. It isn't parsed. | `The Directory field is not a valid path. Value of type String is not a path.` |

The default message is `The {0} field is not a valid path. {1}`. In it, `{0}` is the member's display name and `{1}` is the reason: the parse error, or the type of a value that isn't a path. To replace the message, set <xref:System.ComponentModel.DataAnnotations.ValidationAttribute.ErrorMessage>, or <xref:System.ComponentModel.DataAnnotations.ValidationAttribute.ErrorMessageResourceType> and <xref:System.ComponentModel.DataAnnotations.ValidationAttribute.ErrorMessageResourceName>. Your message can use the same placeholders.

## JSON Serialization

Properties, collection elements, dictionary keys and values of the path types serialize as JSON strings:

```csharp
public class UploadState
{
    public IAbsoluteDirectoryPath? Directory { get; set; }

    public IRelativeFilePath? LastFile { get; set; }
}

string json = JsonSerializer.Serialize(state);
// Windows: {"Directory":"C:\\data\\uploads\\","LastFile":"2026/upload.bin"}
// Unix:    {"Directory":"/data/uploads/","LastFile":"2026/upload.bin"}
```

Relative paths are written in the universal format, with `/` separators, so that they read on either platform. An invalid value throws a <xref:System.Text.Json.JsonException> whose <xref:System.Text.Json.JsonException.Path> points at the value.

Source-generated contexts (<xref:System.Text.Json.Serialization.JsonSerializerContext>) use the attached converters as well, including in trimmed and native AOT apps. The converters are public types in the `Singulink.IO.Json` namespace, attached with <xref:System.Text.Json.Serialization.JsonConverterAttribute>. You can also list them explicitly, for example in <xref:System.Text.Json.Serialization.JsonSourceGenerationOptionsAttribute.Converters?displayProperty=nameWithType> or <xref:System.Text.Json.JsonSerializerOptions.Converters?displayProperty=nameWithType>:

| Type | Converter |
| --- | --- |
| <xref:Singulink.IO.IAbsoluteDirectoryPath> | <xref:Singulink.IO.Json.AbsoluteDirectoryPathJsonConverter> |
| <xref:Singulink.IO.IAbsoluteFilePath> | <xref:Singulink.IO.Json.AbsoluteFilePathJsonConverter> |
| <xref:Singulink.IO.IRelativeDirectoryPath> | <xref:Singulink.IO.Json.RelativeDirectoryPathJsonConverter> |
| <xref:Singulink.IO.IRelativeFilePath> | <xref:Singulink.IO.Json.RelativeFilePathJsonConverter> |
| <xref:Singulink.IO.IDirectoryPath> | <xref:Singulink.IO.Json.DirectoryPathJsonConverter> |
| <xref:Singulink.IO.IFilePath> | <xref:Singulink.IO.Json.FilePathJsonConverter> |
| <xref:Singulink.IO.IPath> | <xref:Singulink.IO.Json.PathJsonConverter> |
| <xref:Singulink.IO.IAbsolutePath> | <xref:Singulink.IO.Json.AbsolutePathJsonConverter> |
| <xref:Singulink.IO.IRelativePath> | <xref:Singulink.IO.Json.RelativePathJsonConverter> |

## What Gets Converted

Each path type accepts the strings of its kind of path:

| Type | String it accepts |
| --- | --- |
| <xref:Singulink.IO.IAbsoluteDirectoryPath> | An absolute directory path. |
| <xref:Singulink.IO.IAbsoluteFilePath> | An absolute file path. |
| <xref:Singulink.IO.IRelativeDirectoryPath> | A relative directory path. |
| <xref:Singulink.IO.IRelativeFilePath> | A relative file path. |
| <xref:Singulink.IO.IDirectoryPath> | An absolute or relative directory path; the result is an <xref:Singulink.IO.IAbsoluteDirectoryPath> or an <xref:Singulink.IO.IRelativeDirectoryPath>. |
| <xref:Singulink.IO.IFilePath> | An absolute or relative file path; the result is an <xref:Singulink.IO.IAbsoluteFilePath> or an <xref:Singulink.IO.IRelativeFilePath>. |
| <xref:Singulink.IO.IPath> | An absolute or relative file or directory path. |
| <xref:Singulink.IO.IAbsolutePath> | An absolute file or directory path; the result is an <xref:Singulink.IO.IAbsoluteDirectoryPath> or an <xref:Singulink.IO.IAbsoluteFilePath>. |
| <xref:Singulink.IO.IRelativePath> | A relative file or directory path; the result is an <xref:Singulink.IO.IRelativeDirectoryPath> or an <xref:Singulink.IO.IRelativeFilePath>. |

For the types that accept both, these strings read as a directory:

- a string that ends with a separator,
- an empty string,
- a string that ends with a `.` or `..` segment.

Any other string reads as a file. So write directory paths with their trailing separator: `C:\data\uploads` without one reads as a file.

Anything else that converts strings through <xref:System.ComponentModel.TypeDescriptor.GetConverter*?displayProperty=nameWithType> can use the converters too:

```csharp
var converter = TypeDescriptor.GetConverter(typeof(IAbsoluteDirectoryPath));
var dir = (IAbsoluteDirectoryPath)converter.ConvertFromInvariantString(@"C:\data\uploads")!;   // read
string text = converter.ConvertToInvariantString(dir)!;                                       // "C:\data\uploads\"
```

## Path Formats

The converters read strings in the format of the platform the app runs on. They write absolute paths as their <xref:Singulink.IO.IPath.PathDisplay>, and relative paths in the universal format. [Path Strings in Converters and JSON](../reference/converter-strings.md) gives the rules for each platform, the error messages, and which written paths read back.

</div>
