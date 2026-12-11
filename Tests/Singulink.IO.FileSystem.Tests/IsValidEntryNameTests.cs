namespace Singulink.IO.FileSystem.Tests;

[PrefixTestClass]
public class IsValidEntryNameTests
{
    private static readonly string[] Names = [
        "file.txt", ".gitignore", "", ".", "..", "a/b", "a\\b", "a/", "/a", "a\\", "\\a", "con", "COM\u00B9.txt", "lpt\u00B3", " a", "a ", "a.", "a:b",
        "a*b", "a?b", "a\u0001b", "a\0b",
        "./x", ".\\x", "../x", "..\\x", "x/.", "x\\.",
    ];

    private static readonly PathOptions[] Options = [PathOptions.NoUnfriendlyNames, PathOptions.None, PathOptions.PathFormatDependent];

    [TestMethod]
    [DataRow("Windows", "", PathOptions.None, false)]
    [DataRow("Windows", ".", PathOptions.None, false)]
    [DataRow("Unix", "..", PathOptions.None, false)]
    [DataRow("Windows", "./x", PathOptions.None, false)]
    [DataRow("Windows", ".\\x", PathOptions.None, false)]
    [DataRow("Unix", "./x", PathOptions.None, false)]
    [DataRow("Unix", ".\\x", PathOptions.None, true)]
    [DataRow("Universal", ".\\x", PathOptions.None, false)]
    [DataRow("Windows", "a/b", PathOptions.None, false)]
    [DataRow("Windows", "a\\b", PathOptions.None, false)]
    [DataRow("Unix", "a/b", PathOptions.None, false)]
    [DataRow("Unix", "a\\b", PathOptions.None, true)]
    [DataRow("Universal", "a\\b", PathOptions.None, false)]
    [DataRow("Windows", "COM\u00B9", PathOptions.NoUnfriendlyNames, false)]
    [DataRow("Windows", "COM\u00B9", PathOptions.None, true)]
    [DataRow("Unix", "con", PathOptions.NoUnfriendlyNames, true)]
    [DataRow("Universal", "con", PathOptions.NoUnfriendlyNames, false)]
    [DataRow("Windows", "a.", PathOptions.NoUnfriendlyNames, false)]
    [DataRow("Windows", "a.", PathOptions.None, true)]
    [DataRow("Windows", "a*b", PathOptions.None, false)]
    [DataRow("Unix", "a*b", PathOptions.None, true)]
    [DataRow("Windows", "a\u0001b", PathOptions.None, false)]
    [DataRow("Unix", "a\u0001b", PathOptions.None, true)]
    [DataRow("Unix", "a\u0001b", PathOptions.NoUnfriendlyNames, false)]
    [DataRow("Universal", ".gitignore", PathOptions.NoUnfriendlyNames, true)]
    public void IsValidEntryName(string formatName, string name, PathOptions options, bool expected)
    {
        GetFormat(formatName).IsValidEntryName(name, options).ShouldBe(expected);
    }

    [TestMethod]
    public void IsValidEntryName_AgreesWithCombine()
    {
        foreach (var format in Formats)
        {
            foreach (var dir in GetDirectories(format))
            {
                foreach (string name in Names)
                {
                    foreach (var options in Options)
                    {
                        bool valid = format.IsValidEntryName(name, options);
                        string context = $"[{format}] '{dir}' + '{name}' ({options})";

                        IsDirectChild(dir, () => dir.CombineFile(name, options), name).ShouldBe(valid, context + " file");
                        IsDirectChild(dir, () => dir.CombineDirectory(name, options), name).ShouldBe(valid, context + " directory");
                    }
                }
            }
        }
    }

    private static IEnumerable<IDirectoryPath> GetDirectories(PathFormat format)
    {
        yield return DirectoryPath.ParseRelative("base", format, PathOptions.None);

        if (format == PathFormat.Windows)
            yield return DirectoryPath.ParseAbsolute(@"C:\base", format, PathOptions.None);
        else if (format == PathFormat.Unix)
            yield return DirectoryPath.ParseAbsolute("/base", format, PathOptions.None);
    }

    private static bool IsDirectChild(IDirectoryPath dir, Func<IPath> combine, string name)
    {
        IPath child;

        try
        {
            child = combine();
        }
        catch (ArgumentException)
        {
            return false;
        }

        return child.Name == name && child.ParentDirectory?.PathDisplay == dir.PathDisplay;
    }
}
