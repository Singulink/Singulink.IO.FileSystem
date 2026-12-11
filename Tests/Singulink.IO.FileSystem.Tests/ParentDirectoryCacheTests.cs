namespace Singulink.IO.FileSystem.Tests;

/// <summary>
/// Tests that a path keeps its parent directory once it is known, that a path made from its parent directory starts with that directory as its parent,
/// and that the parent is always the one that would be computed from the path itself.
/// </summary>
[PrefixTestClass]
public class ParentDirectoryCacheTests
{
    private const string TestDirName = "_test_parent_cache";

    #region Repeated calls

    [TestMethod]
    [DataRow("Windows", @"C:\a\b\c")]
    [DataRow("Windows", @"C:\a")]
    [DataRow("Windows", @"\\server\share\a\b")]
    [DataRow("Unix", "/a/b/c")]
    [DataRow("Unix", "/a")]
    public void Absolute_RepeatedCalls_ReturnSameInstance(string formatName, string path)
    {
        var format = GetFormat(formatName);

        var dir = DirectoryPath.ParseAbsolute(path, format, PathOptions.None);
        var dirParent = dir.ParentDirectory.ShouldNotBeNull();
        dir.ParentDirectory.ShouldBeSameAs(dirParent);
        ((IPath)dir).ParentDirectory.ShouldBeSameAs(dirParent);
        ShouldBeComputedParent(dir, dirParent);

        var file = FilePath.ParseAbsolute(path, format, PathOptions.None);
        var fileParent = file.ParentDirectory;
        file.ParentDirectory.ShouldBeSameAs(fileParent);
        ((IPath)file).ParentDirectory.ShouldBeSameAs(fileParent);
        ShouldBeComputedParent(file, fileParent);
    }

    [TestMethod]
    [DataRow("Universal", "a/b/c")]
    [DataRow("Universal", "a")]
    [DataRow("Universal", "../a")]
    [DataRow("Universal", "../../a/b")]
    [DataRow("Windows", @"\a\b")]
    [DataRow("Windows", @"\a")]
    [DataRow("Unix", "a/b")]
    public void Relative_RepeatedCalls_ReturnSameInstance(string formatName, string path)
    {
        var format = GetFormat(formatName);

        var dir = DirectoryPath.ParseRelative(path, format, PathOptions.None);
        var dirParent = dir.ParentDirectory.ShouldNotBeNull();
        dir.ParentDirectory.ShouldBeSameAs(dirParent);
        ShouldBeComputedParent(dir, dirParent);

        var file = FilePath.ParseRelative(path, format, PathOptions.None);
        var fileParent = file.ParentDirectory;
        file.ParentDirectory.ShouldBeSameAs(fileParent);
        ShouldBeComputedParent(file, fileParent);
    }

    [TestMethod]
    [DataRow("Universal", "")]
    [DataRow("Universal", "..")]
    [DataRow("Universal", "../..")]
    [DataRow("Windows", "..")]
    public void RelativeNavigation_RepeatedCalls_ReturnSameInstance(string formatName, string path)
    {
        var format = GetFormat(formatName);

        var dir = DirectoryPath.ParseRelative(path, format, PathOptions.None);
        var parent = dir.ParentDirectory.ShouldNotBeNull();
        dir.ParentDirectory.ShouldBeSameAs(parent);
        ShouldBeComputedParent(dir, parent);
        parent.PathDisplay.ShouldBe(dir.PathDisplay + format.RelativeParentDirectory.PathDisplay);
    }

    [TestMethod]
    public void SingleName_ParentIsCurrentDirectory()
    {
        foreach (var format in Formats)
        {
            IPath[] paths = [FilePath.ParseRelative("file.txt", format), DirectoryPath.ParseRelative("dir", format)];

            foreach (var path in paths)
            {
                var parent = path.ParentDirectory;
                parent.ShouldBe(format.RelativeCurrentDirectory);
                path.ParentDirectory.ShouldBeSameAs(parent);
                ShouldBeComputedParent(path, parent);
            }
        }
    }

    [TestMethod]
    [DataRow("Windows", @"C:\")]
    [DataRow("Windows", @"\\server\share\")]
    [DataRow("Unix", "/")]
    public void AbsoluteRoot_HasNoParent(string formatName, string path)
    {
        var root = DirectoryPath.ParseAbsolute(path, GetFormat(formatName), PathOptions.None);

        for (int i = 0; i < 3; i++)
        {
            root.HasParentDirectory.ShouldBeFalse();
            root.ParentDirectory.ShouldBeNull();
        }

        // A child of the root has the root as its parent, and the root still has none.
        var child = root.CombineDirectory("a", PathOptions.None);
        child.ParentDirectory.ShouldBeSameAs(root);
        ShouldBeComputedParent(child, child.ParentDirectory);
        root.ParentDirectory.ShouldBeNull();
    }

    [TestMethod]
    public void RelativeRoot_HasNoParent()
    {
        var root = DirectoryPath.ParseRelative(@"\", PathFormat.Windows, PathOptions.None);

        for (int i = 0; i < 3; i++)
        {
            root.HasParentDirectory.ShouldBeFalse();
            root.ParentDirectory.ShouldBeNull();
        }

        var child = root.CombineDirectory("a", PathOptions.None);
        child.ParentDirectory.ShouldBeSameAs(root);
        ShouldBeComputedParent(child, child.ParentDirectory);
        root.ParentDirectory.ShouldBeNull();
    }

    #endregion

    #region Combine hand-over

    [TestMethod]
    [DataRow("Windows", @"C:\a\b")]
    [DataRow("Windows", @"C:\")]
    [DataRow("Windows", @"\\server\share\")]
    [DataRow("Windows", @"\\server\share\a")]
    [DataRow("Unix", "/a/b")]
    [DataRow("Unix", "/")]
    public void AbsoluteCombine_SingleEntry_ParentIsSameInstance(string formatName, string path)
    {
        var format = GetFormat(formatName);
        var dir = DirectoryPath.ParseAbsolute(path, format, PathOptions.None);

        IPath[] children = [
            dir.CombineDirectory("c", PathOptions.None),
            dir.CombineDirectory("c/", PathOptions.None),
            dir.CombineDirectory("./c", PathOptions.None),
            dir.CombineDirectory("c", PathFormat.Universal, PathOptions.None),
            dir.CombineDirectory(format == PathFormat.Windows ? @"c\" : "c/", format, PathOptions.None),
            dir.CombineFile("f.txt", PathOptions.None),
            dir.CombineFile("f.txt", PathFormat.Universal, PathOptions.None),
            dir.Combine(DirectoryPath.ParseRelative("c", format, PathOptions.None)),
            dir.Combine(FilePath.ParseRelative("f.txt", format, PathOptions.None)),
            dir.Combine((IRelativePath)DirectoryPath.ParseRelative("c", PathFormat.Universal, PathOptions.None)),
            dir.Combine((IRelativePath)FilePath.ParseRelative("f.txt", PathFormat.Universal, PathOptions.None)),
            dir + DirectoryPath.ParseRelative("c", format, PathOptions.None),
            dir + FilePath.ParseRelative("f.txt", format, PathOptions.None),
            ((IDirectoryPath)dir).CombineDirectory("c", PathOptions.None),
            ((IDirectoryPath)dir).CombineFile("f.txt", PathOptions.None),
        ];

        foreach (var child in children)
        {
            child.ParentDirectory.ShouldBeSameAs(dir, child.PathDisplay);
            ShouldBeComputedParent(child, child.ParentDirectory);
        }
    }

    [TestMethod]
    [DataRow("Universal", "a/b")]
    [DataRow("Universal", "../a")]
    [DataRow("Universal", "..")]
    [DataRow("Universal", "../..")]
    [DataRow("Windows", @"a\b")]
    [DataRow("Windows", @"\a")]
    [DataRow("Windows", @"\")]
    [DataRow("Unix", "a/b")]
    public void RelativeCombine_SingleEntry_ParentIsSameInstance(string formatName, string path)
    {
        var format = GetFormat(formatName);
        var dir = DirectoryPath.ParseRelative(path, format, PathOptions.None);

        IPath[] children = [
            dir.CombineDirectory("c", PathOptions.None),
            dir.CombineDirectory("c/", PathOptions.None),
            dir.CombineDirectory("./c", PathOptions.None),
            dir.CombineFile("f.txt", PathOptions.None),
            dir.CombineFile("f.txt", PathFormat.Universal, PathOptions.None),
            dir.Combine(DirectoryPath.ParseRelative("c", format, PathOptions.None)),
            dir.Combine(FilePath.ParseRelative("f.txt", format, PathOptions.None)),
            dir.Combine((IRelativePath)DirectoryPath.ParseRelative("c", PathFormat.Universal, PathOptions.None)),
            dir + FilePath.ParseRelative("f.txt", PathFormat.Universal, PathOptions.None),
            ((IDirectoryPath)dir).CombineDirectory("c", PathOptions.None),
        ];

        foreach (var child in children)
        {
            child.ParentDirectory.ShouldBeSameAs(dir, child.PathDisplay);
            ShouldBeComputedParent(child, child.ParentDirectory);
        }
    }

    [TestMethod]
    [DataRow("Windows", @"C:\a\b", "c/d", @"C:\a\b\c\")]
    [DataRow("Windows", @"C:\a\b", "c/./d", @"C:\a\b\c\")]
    [DataRow("Windows", @"C:\a\b", "../c", @"C:\a\")]
    [DataRow("Windows", @"C:\a\b", "..", @"C:\")]
    [DataRow("Windows", @"C:\a\b", "../..", null)]
    [DataRow("Windows", @"C:\a\b", "", @"C:\a\")]
    [DataRow("Windows", @"C:\a\b", ".", @"C:\a\")]
    [DataRow("Windows", @"C:\a\b", "c/..", @"C:\a\")]
    [DataRow("Windows", @"C:\a\b", "c/../d", @"C:\a\b\")]
    [DataRow("Windows", @"C:\a\b", "/", null)]
    [DataRow("Windows", @"C:\a\b", "/c", @"C:\")]
    [DataRow("Windows", @"C:\a\b", "/c/d", @"C:\c\")]
    [DataRow("Windows", @"C:\", "/c", @"C:\")]
    [DataRow("Windows", @"C:\", "c/d", @"C:\c\")]
    [DataRow("Windows", @"\\server\share\a", "..", null)]
    [DataRow("Windows", @"\\server\share\a", "b/c", @"\\server\share\a\b\")]
    [DataRow("Windows", @"\\server\share\a", "/b", @"\\server\share\")]
    [DataRow("Unix", "/a/b", "c/d", "/a/b/c/")]
    [DataRow("Unix", "/a/b", "../c", "/a/")]
    [DataRow("Unix", "/a/b", "..", "/")]
    [DataRow("Unix", "/a/b", "", "/a/")]
    [DataRow("Unix", "/", "c/d", "/c/")]
    public void AbsoluteCombineDirectory_NotSingleEntry_ParentIsComputed(string formatName, string path, string append, string? expectedParent)
    {
        var dir = DirectoryPath.ParseAbsolute(path, GetFormat(formatName), PathOptions.None);
        dir.ParentDirectory.ShouldNotBeSameAs(dir); // Fill this directory's own cache, which must not leak into the child's.

        foreach (var child in new IAbsoluteDirectoryPath[] {
            dir.CombineDirectory(append, dir.PathFormat, PathOptions.None),
            dir.Combine(DirectoryPath.ParseRelative(append, dir.PathFormat, PathOptions.None)),
        })
        {
            var parent = child.ParentDirectory;
            ShouldBeComputedParent(child, parent);
            parent?.PathDisplay.ShouldBe(expectedParent);

            if (expectedParent is null)
                parent.ShouldBeNull();
        }
    }

    [TestMethod]
    [DataRow("Windows", @"C:\a\b", "c/f.txt", @"C:\a\b\c\")]
    [DataRow("Windows", @"C:\a\b", "../f.txt", @"C:\a\")]
    [DataRow("Windows", @"C:\a\b", "../../f.txt", @"C:\")]
    [DataRow("Windows", @"C:\a\b", "/f.txt", @"C:\")]
    [DataRow("Windows", @"C:\a\b", "./c/../f.txt", @"C:\a\b\")]
    [DataRow("Windows", @"\\server\share\a", "../f.txt", @"\\server\share\")]
    [DataRow("Unix", "/a/b", "c/f.txt", "/a/b/c/")]
    [DataRow("Unix", "/a/b", "../f.txt", "/a/")]
    public void AbsoluteCombineFile_NotSingleEntry_ParentIsComputed(string formatName, string path, string append, string expectedParent)
    {
        var dir = DirectoryPath.ParseAbsolute(path, GetFormat(formatName), PathOptions.None);
        _ = dir.ParentDirectory;

        foreach (var child in new IAbsoluteFilePath[] {
            dir.CombineFile(append, dir.PathFormat, PathOptions.None),
            dir.Combine(FilePath.ParseRelative(append, dir.PathFormat, PathOptions.None)),
        })
        {
            ShouldBeComputedParent(child, child.ParentDirectory);
            child.ParentDirectory.PathDisplay.ShouldBe(expectedParent);
        }
    }

    [TestMethod]
    [DataRow("Universal", "a/b", "c/d", "a/b/c/")]
    [DataRow("Universal", "a/b", "../c", "a/")]
    [DataRow("Universal", "a/b", "..", "")]
    [DataRow("Universal", "a", "../c", "")]
    [DataRow("Universal", "a", "../..", "../../")]
    [DataRow("Universal", "a", "", "")]
    [DataRow("Universal", "a/b", ".", "a/")]
    [DataRow("Universal", "", "c", "")]
    [DataRow("Universal", "", "..", "../../")]
    [DataRow("Universal", "", "../c", "../")]
    [DataRow("Universal", "..", "c/d", "../c/")]
    [DataRow("Universal", "..", "../c", "../../")]
    [DataRow("Universal", "..", "..", "../../../")]
    [DataRow("Windows", @"\a\b", "/c", @"\")]
    [DataRow("Windows", @"\a\b", "/", null)]
    [DataRow("Windows", @"\a\b", "..", @"\")]
    [DataRow("Windows", @"\a\b", "../..", null)]
    [DataRow("Windows", @"a\b", "/c/d", @"\c\")]
    [DataRow("Windows", @"\", "c/d", @"\c\")]
    public void RelativeCombineDirectory_NotSingleEntry_ParentIsComputed(string formatName, string path, string append, string? expectedParent)
    {
        var dir = DirectoryPath.ParseRelative(path, GetFormat(formatName), PathOptions.None);
        _ = dir.ParentDirectory;

        foreach (var child in new IRelativeDirectoryPath[] {
            dir.CombineDirectory(append, dir.PathFormat, PathOptions.None),
            dir.Combine(DirectoryPath.ParseRelative(append, dir.PathFormat, PathOptions.None)),
        })
        {
            var parent = child.ParentDirectory;
            ShouldBeComputedParent(child, parent);
            parent?.PathDisplay.ShouldBe(expectedParent);

            if (expectedParent is null)
                parent.ShouldBeNull();
        }
    }

    [TestMethod]
    public void RelativeCombine_DifferentMutualFormat_ParentIsComputedInResultFormat()
    {
        // A universal directory combined with a Windows path gives a Windows path, so the universal directory is not its parent.
        var dir = DirectoryPath.ParseRelative("a/b", PathFormat.Universal, PathOptions.None);

        IPath[] children = [
            dir.Combine(DirectoryPath.ParseRelative("c", PathFormat.Windows, PathOptions.None)),
            dir.Combine(FilePath.ParseRelative("f.txt", PathFormat.Windows, PathOptions.None)),
            dir.CombineFile("f.txt", PathFormat.Windows, PathOptions.None),
        ];

        foreach (var child in children)
        {
            child.PathFormat.ShouldBe(PathFormat.Windows);

            var parent = child.ParentDirectory.ShouldNotBeNull();
            parent.ShouldNotBeSameAs(dir);
            parent.PathFormat.ShouldBe(PathFormat.Windows);
            parent.PathDisplay.ShouldBe(@"a\b\");
            ShouldBeComputedParent(child, parent);
        }
    }

    [TestMethod]
    public void CurrentDirectoryCombine_ReturnsArgumentWithItsOwnParent()
    {
        var current = PathFormat.Universal.RelativeCurrentDirectory;
        var path = DirectoryPath.ParseRelative("a/b", PathFormat.Universal, PathOptions.None);

        var combined = current.Combine(path);
        combined.ShouldBeSameAs(path);
        combined.ParentDirectory!.PathDisplay.ShouldBe("a/");
        ShouldBeComputedParent(combined, combined.ParentDirectory);
    }

    #endregion

    #region Siblings

    [TestMethod]
    public void AbsoluteFileExtensionChange_KeepsParentInstance()
    {
        var dir = DirectoryPath.ParseAbsolute(@"C:\a\b", PathFormat.Windows, PathOptions.None);
        var file = dir.CombineFile("f.tar.gz", PathOptions.None);

        IAbsoluteFilePath[] siblings = [
            file.WithExtension(".zip", PathOptions.None),
            file.WithExtension(null, PathOptions.None),
            file.AddExtension(".bak", PathOptions.None),
            file.AddMultiExtension(".x.y", PathOptions.None),
            file.RemoveExtension(".gz", PathOptions.None),
            file.RemoveMultiExtension(".tar.gz", PathOptions.None),
        ];

        foreach (var sibling in siblings)
        {
            sibling.ParentDirectory.ShouldBeSameAs(dir, sibling.PathDisplay);
            ShouldBeComputedParent(sibling, sibling.ParentDirectory);
        }

        // A file whose parent is not known yet gives siblings that work it out themselves.
        var parsed = FilePath.ParseAbsolute(@"C:\a\b\f.txt", PathFormat.Windows, PathOptions.None);
        var parsedSibling = parsed.WithExtension(".zip", PathOptions.None);
        ShouldBeComputedParent(parsedSibling, parsedSibling.ParentDirectory);
        parsedSibling.ParentDirectory.ShouldNotBeSameAs(parsed.ParentDirectory);
    }

    [TestMethod]
    public void RelativeFileExtensionChange_KeepsParentInstance()
    {
        var dir = DirectoryPath.ParseRelative("../a/b", PathFormat.Universal, PathOptions.None);
        var file = dir.CombineFile("f.tar.gz", PathOptions.None);

        IRelativeFilePath[] siblings = [
            file.WithExtension(".zip", PathOptions.None),
            file.AddExtension(".bak", PathOptions.None),
            file.AddMultiExtension(".x.y", PathOptions.None),
            file.RemoveExtension(".gz", PathOptions.None),
            file.RemoveMultiExtension(".tar.gz", PathOptions.None),
        ];

        foreach (var sibling in siblings)
        {
            sibling.ParentDirectory.ShouldBeSameAs(dir, sibling.PathDisplay);
            ShouldBeComputedParent(sibling, sibling.ParentDirectory);
        }
    }

    #endregion

    #region Enumeration

    [TestMethod]
    public void Enumeration_ChildrenHaveSearchDirectoryAsParent()
    {
        var testDir = CreateEmptyTestDirectory(TestDirName);

        try
        {
            // Parse the directory again so that its parent is not known, which must not matter for its children.
            var dir = DirectoryPath.ParseAbsolute(testDir.PathDisplay, PathOptions.None);
            var subDir = dir.CombineDirectory("sub");
            subDir.Create();
            dir.CombineFile("file.txt").OpenStream(FileMode.CreateNew).Dispose();
            subDir.CombineFile("nested.txt").OpenStream(FileMode.CreateNew).Dispose();

            var children = new List<IAbsolutePath>();
            children.AddRange(dir.GetChildFiles());
            children.AddRange(dir.GetChildDirectories());
            children.AddRange(dir.GetChildEntries());
            children.AddRange(dir.GetChildFiles("*.txt"));
            children.AddRange(dir.GetChildFilesInfo().Select(i => i.Path));
            children.AddRange(dir.GetChildDirectoriesInfo().Select(i => i.Path));
            children.AddRange(dir.GetChildEntriesInfo().Select(i => i.Path));

            children.Count.ShouldBe(9);

            foreach (var child in children)
            {
                child.ParentDirectory.ShouldBeSameAs(dir, child.PathDisplay);
                ShouldBeComputedParent(child, child.ParentDirectory);
            }

            // In a recursive search, the entries in subdirectories work out their own parent.
            var recursive = new SearchOptions { Recursive = true };
            var all = new List<IAbsolutePath>();
            all.AddRange(dir.GetChildEntries(recursive));
            all.AddRange(dir.GetChildFiles(recursive));
            all.AddRange(dir.GetChildEntriesInfo(recursive).Select(i => i.Path));
            all.AddRange(dir.GetChildFilesInfo(recursive).Select(i => i.Path));

            all.Count.ShouldBe(10);

            foreach (var entry in all)
            {
                ShouldBeComputedParent(entry, entry.ParentDirectory);

                if (entry.Name is "nested.txt")
                {
                    entry.ParentDirectory.ShouldNotBeSameAs(dir);
                    entry.ParentDirectory.ShouldBe(subDir);
                }
                else
                {
                    entry.ParentDirectory.ShouldBeSameAs(dir, entry.PathDisplay);
                }
            }

            // Relative child entries have the current directory as their parent.
            foreach (var entry in dir.GetRelativeChildEntries())
            {
                entry.ParentDirectory.ShouldBe(PathFormat.Current.RelativeCurrentDirectory);
                ShouldBeComputedParent(entry, entry.ParentDirectory);
            }

            foreach (var entry in dir.GetRelativeChildEntries(recursive))
                ShouldBeComputedParent(entry, entry.ParentDirectory);

            // A directory named without a trailing separator is first combined as a file, then rebuilt as a directory with the same parent.
            var info = dir.GetInfo("sub");
            info.ShouldBeOfType<CachedDirectoryInfo>();
            info.Path.ParentDirectory.ShouldBeSameAs(dir);
            ShouldBeComputedParent(info.Path, info.Path.ParentDirectory);
        }
        finally
        {
            testDir.Delete(true);
        }
    }

    #endregion

    #region Shared current directory

    private static readonly PathOptions[] OptionFlags = [
        PathOptions.AllowEmptyDirectories,
        PathOptions.NoReservedDeviceNames,
        PathOptions.NoLeadingSpaces,
        PathOptions.NoTrailingSpaces,
        PathOptions.NoTrailingDots,
        PathOptions.NoNavigation,
        PathOptions.NoControlCharacters,
        PathOptions.PathFormatDependent,
    ];

    /// <summary>
    /// Every combination of the option flags.
    /// </summary>
    private static readonly PathOptions[] AllOptions = [.. Enumerable.Range(0, 1 << OptionFlags.Length).Select(GetOptions)];

    private static readonly PathOptions[] ParseOptions = [
        PathOptions.None,
        PathOptions.NoUnfriendlyNames,
        PathOptions.NoNavigation,
        PathOptions.PathFormatDependent,
        PathOptions.NoUnfriendlyNames | PathOptions.NoNavigation,
        PathOptions.NoTrailingSpaces | PathOptions.NoReservedDeviceNames,
    ];

    private static readonly string[] SingleNames = ["a.txt", "a", "con", "x ", " y", "z.", "aux.txt", "..a", ".hidden"];

    [TestMethod]
    public void SingleName_ParentIsSharedCurrentDirectoryInstance()
    {
        foreach (var format in Formats)
        {
            foreach (var path in GetSingleNamePaths(format))
            {
                path.ParentDirectory.ShouldBeSameAs(format.RelativeCurrentDirectory, path.ToString());
                ShouldBeComputedParent(path, path.ParentDirectory);
            }
        }
    }

    [TestMethod]
    public void SharedCurrentDirectory_IsIndistinguishableFromComputedParent()
    {
        var combineParts = new IRelativePath[] {
            FilePath.ParseRelative("f.txt", PathFormat.Universal, PathOptions.None),
            DirectoryPath.ParseRelative("d/e", PathFormat.Universal, PathOptions.None),
            DirectoryPath.ParseRelative("../d", PathFormat.Universal, PathOptions.None),
            DirectoryPath.ParseRelative("", PathFormat.Universal, PathOptions.None),
        };

        foreach (var format in Formats)
        {
            foreach (var path in GetSingleNamePaths(format))
            {
                var shared = path.ParentDirectory!;

                // What ParentDirectory returned before the current directory was shared: a new empty path that keeps the validity bits the child knows.
                IRelativeDirectoryPath computed = new IRelativeDirectoryPath.Impl("", 0, format, ((IPath.Impl)path).InheritedValidity);
                string context = path.ToString();

                shared.ShouldBeSameAs(format.RelativeCurrentDirectory, context);
                shared.PathDisplay.ShouldBe(computed.PathDisplay, context);
                shared.PathFormat.ShouldBe(computed.PathFormat, context);
                shared.Name.ShouldBe(computed.Name, context);
                shared.Equals(computed).ShouldBeTrue(context);
                computed.Equals(shared).ShouldBeTrue(context);
                shared.GetHashCode().ShouldBe(computed.GetHashCode(), context);
                shared.ToString().ShouldBe(computed.ToString(), context);
                shared.IsRooted.ShouldBe(computed.IsRooted, context);
                shared.HasParentDirectory.ShouldBe(computed.HasParentDirectory, context);
                shared.ParentDirectory.ShouldBe(computed.ParentDirectory, context);
                ((IPath.Impl)shared).RootLength.ShouldBe(((IPath.Impl)computed).RootLength, context);

                foreach (var part in combineParts)
                {
                    if (PathFormat.GetMutualFormat(format, part.PathFormat) is null)
                        continue;

                    shared.Combine(part).ShouldBe(computed.Combine(part), context);
                }

                shared.CombineFile("f.txt", PathOptions.None).ShouldBe(computed.CombineFile("f.txt", PathOptions.None), context);
                shared.CombineDirectory("d", PathOptions.None).ShouldBe(computed.CombineDirectory("d", PathOptions.None), context);

                foreach (var otherFormat in Formats)
                {
                    shared.ToPathFormat(otherFormat, PathOptions.None).ShouldBe(computed.ToPathFormat(otherFormat, PathOptions.None), context);
                }
            }
        }
    }

    [TestMethod]
    public void SharedCurrentDirectory_GivesTheSameValidityAnswersAsComputedParent()
    {
        int count = 0;

        foreach (var format in Formats)
        {
            foreach (var path in GetSingleNamePaths(format))
            {
                int inherited = ((IPath.Impl)path).InheritedValidity;

                // The object that is now shared, one with the bits a computed parent started with, and one that knows nothing.
                var shared = path.ParentDirectory!;
                IRelativeDirectoryPath computed = new IRelativeDirectoryPath.Impl("", 0, format, inherited);
                var unknown = new IRelativeDirectoryPath.Impl("", 0, format, PathValidity.Unknown);

                foreach (var options in AllOptions)
                {
                    string context = $"{path} with {options}";

                    // The answer that parsing the parent's path with these options gives.
                    bool expected = DirectoryPath.TryParseRelative("", format, options, out _, out string? expectedError);

                    shared.IsValidFor(options).ShouldBe(expected, context);
                    computed.IsValidFor(options).ShouldBe(expected, context);
                    unknown.IsValidFor(options).ShouldBe(expected, context);

                    // Each answer with a message from an object in the state that the parent of the child starts in, and from the objects as they are now.
                    new IRelativeDirectoryPath.Impl("", 0, format, inherited).IsValidFor(options, out string? freshError).ShouldBe(expected, context);
                    shared.IsValidFor(options, out string? sharedError).ShouldBe(expected, context);
                    computed.IsValidFor(options, out string? computedError).ShouldBe(expected, context);

                    freshError.ShouldBe(expectedError, context);
                    sharedError.ShouldBe(expectedError, context);
                    computedError.ShouldBe(expectedError, context);

                    count++;
                }
            }
        }

        count.ShouldBeGreaterThan(10_000);
    }

    [TestMethod]
    public void SharedCurrentDirectory_ConcurrentValidityChecks_GiveCorrectAnswers()
    {
        // A new object in the state the shared one starts in, so that the race to compute its validity happens in every iteration.
        foreach (var format in Formats)
        {
            var expected = AllOptions.Select(o => DirectoryPath.TryParseRelative("", format, o, out _)).ToArray();

            for (int iteration = 0; iteration < 50; iteration++)
            {
                var shared = new IRelativeDirectoryPath.Impl("", 0, format, PathValidity.FromParse(format, PathOptions.None));
                var failures = new System.Collections.Concurrent.ConcurrentQueue<string>();
                using var barrier = new Barrier(8);

                var threads = Enumerable.Range(0, 8).Select(t => new Thread(() => {
                    barrier.SignalAndWait();

                    for (int i = 0; i < AllOptions.Length; i++)
                    {
                        // Each thread walks the options from a different starting point so that they compute and read at the same time.
                        int index = (i + (t * 31)) % AllOptions.Length;

                        if (shared.IsValidFor(AllOptions[index]) != expected[index])
                            failures.Enqueue($"{format} {AllOptions[index]}");
                    }
                })).ToList();

                threads.ForEach(t => t.Start());
                threads.ForEach(t => t.Join());

                failures.ShouldBeEmpty();
            }
        }
    }

    private static IEnumerable<IRelativePath> GetSingleNamePaths(PathFormat format)
    {
        foreach (var options in ParseOptions)
        {
            foreach (string name in SingleNames)
            {
                if (FilePath.TryParseRelative(name, format, options, out var file))
                    yield return file;

                if (DirectoryPath.TryParseRelative(name, format, options, out var dir) && dir.PathDisplay.Length > 0)
                    yield return dir;
            }
        }
    }

    private static PathOptions GetOptions(int combination)
    {
        var options = PathOptions.None;

        for (int i = 0; i < OptionFlags.Length; i++)
        {
            if ((combination & (1 << i)) is not 0)
                options |= OptionFlags[i];
        }

        return options;
    }

    #endregion

    #region Allocations and threads

    [TestMethod]
    public void ParentDirectory_SingleRelativeName_AllocatesNothing()
    {
        var files = Formats.Select(f => FilePath.ParseRelative("name-of-a-file.txt", f, PathOptions.None)).ToArray();
        var dirs = Formats.Select(f => DirectoryPath.ParseRelative("name-of-a-directory", f, PathOptions.None)).ToArray();

        // Warm up the code that is measured, on other paths so that the measured calls are the first on their paths.
        foreach (var format in Formats)
        {
            _ = FilePath.ParseRelative("w.txt", format, PathOptions.None).ParentDirectory;
            _ = DirectoryPath.ParseRelative("w", format, PathOptions.None).ParentDirectory;
        }

        _ = GC.GetAllocatedBytesForCurrentThread();
        long before = GC.GetAllocatedBytesForCurrentThread();

        for (int i = 0; i < files.Length; i++)
        {
            _ = files[i].ParentDirectory;
            _ = dirs[i].ParentDirectory;
        }

        long after = GC.GetAllocatedBytesForCurrentThread();

        (after - before).ShouldBe(0);
    }

    [TestMethod]
    public void ParentDirectory_RepeatedAndHandedOver_AllocatesNothing()
    {
        string longPath = string.Join('/', Enumerable.Range(0, 16).Select(i => "segment" + i)) + "/file-name-of-some-length.txt";

        var file = FilePath.ParseAbsolute("/" + longPath, PathFormat.Unix, PathOptions.None);
        var dir = file.ParentDirectory;
        var child = dir.CombineFile("other.txt", PathOptions.None);
        var relativeFile = FilePath.ParseRelative(longPath, PathFormat.Universal, PathOptions.None);
        _ = relativeFile.ParentDirectory;

        // Make sure that everything measured below has run once, so the measurement does not include one-time costs.
        WarmUp();

        long before = GC.GetAllocatedBytesForCurrentThread();

        for (int i = 0; i < 100; i++)
        {
            _ = file.ParentDirectory;
            _ = relativeFile.ParentDirectory;
        }

        long afterRepeated = GC.GetAllocatedBytesForCurrentThread();

        _ = child.ParentDirectory;

        long afterFirstCall = GC.GetAllocatedBytesForCurrentThread();

        (afterRepeated - before).ShouldBe(0);
        (afterFirstCall - afterRepeated).ShouldBe(0);
        child.ParentDirectory.ShouldBeSameAs(dir);

        void WarmUp()
        {
            var warmFile = FilePath.ParseAbsolute("/a/b.txt", PathFormat.Unix, PathOptions.None);
            _ = warmFile.ParentDirectory;
            _ = warmFile.ParentDirectory;
            _ = warmFile.ParentDirectory.CombineFile("c.txt", PathOptions.None).ParentDirectory;
            _ = FilePath.ParseRelative("w.txt", PathFormat.Universal, PathOptions.None).ParentDirectory;
            _ = GC.GetAllocatedBytesForCurrentThread();
        }
    }

    [TestMethod]
    public void ParentDirectory_ConcurrentFirstCalls_AllReturnTheComputedParent()
    {
        const int ThreadCount = 8;

        for (int iteration = 0; iteration < 200; iteration++)
        {
            var file = FilePath.ParseAbsolute(@$"C:\a\b{iteration}\c\file.txt", PathFormat.Windows, PathOptions.None);
            var dir = DirectoryPath.ParseRelative($"a/b{iteration}/c", PathFormat.Universal, PathOptions.None);
            var results = new IPath?[ThreadCount * 2];

            using var barrier = new Barrier(ThreadCount);

            var threads = Enumerable.Range(0, ThreadCount).Select(t => new Thread(() => {
                barrier.SignalAndWait();
                results[t * 2] = file.ParentDirectory;
                results[(t * 2) + 1] = dir.ParentDirectory;
            })).ToList();

            threads.ForEach(t => t.Start());
            threads.ForEach(t => t.Join());

            for (int t = 0; t < ThreadCount; t++)
            {
                results[t * 2].ShouldBe(DirectoryPath.ParseAbsolute(@$"C:\a\b{iteration}\c", PathFormat.Windows, PathOptions.None));
                results[(t * 2) + 1].ShouldBe(DirectoryPath.ParseRelative($"a/b{iteration}", PathFormat.Universal, PathOptions.None));
            }

            // Once the race is over, every later call returns the same instance.
            file.ParentDirectory.ShouldBeSameAs(file.ParentDirectory);
            dir.ParentDirectory.ShouldBeSameAs(dir.ParentDirectory);
        }
    }

    #endregion

    /// <summary>
    /// Checks that a parent directory is exactly what is computed for a fresh copy of the path, parsed again from its display string: an equal path
    /// in the same format and of the same kind.
    /// </summary>
    private static void ShouldBeComputedParent(IPath path, IDirectoryPath? parent)
    {
        IPath fresh = path switch {
            IAbsoluteDirectoryPath => DirectoryPath.ParseAbsolute(path.PathDisplay, path.PathFormat, PathOptions.None),
            IAbsoluteFilePath => FilePath.ParseAbsolute(path.PathDisplay, path.PathFormat, PathOptions.None),
            IRelativeDirectoryPath => DirectoryPath.ParseRelative(path.PathDisplay, path.PathFormat, PathOptions.None),
            IRelativeFilePath => FilePath.ParseRelative(path.PathDisplay, path.PathFormat, PathOptions.None),
            _ => throw new ArgumentException("Unknown path type.", nameof(path)),
        };

        fresh.ShouldBe(path);
        fresh.ShouldNotBeSameAs(path);

        var expected = fresh.ParentDirectory;
        path.HasParentDirectory.ShouldBe(expected is not null);

        if (expected is null)
        {
            parent.ShouldBeNull(path.PathDisplay);
            return;
        }

        parent.ShouldNotBeNull(path.PathDisplay);
        parent.ShouldBe(expected, path.PathDisplay);
        parent.PathDisplay.ShouldBe(expected.PathDisplay);
        parent.PathFormat.ShouldBe(expected.PathFormat);
        parent.GetType().ShouldBe(expected.GetType());
        (parent is IAbsolutePath).ShouldBe(path is IAbsolutePath);
        parent.HasParentDirectory.ShouldBe(expected.HasParentDirectory);
        parent.IsRooted.ShouldBe(expected.IsRooted);
    }
}
