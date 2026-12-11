using System.Buffers;
using System.Diagnostics.CodeAnalysis;

namespace Singulink.IO;

/// <content>
/// Contains formatting for the Windows path format.
/// </content>
public abstract partial class PathFormat
{
    private sealed class WindowsPathFormat : PathFormat
    {
        private static readonly SearchValues<char> InvalidNameChars =
            SearchValues.Create(['<', '>', ':', '"', '|', '/', '\\', '?', '*']);
        private static readonly SearchValues<char> InvalidNameCharsWithoutWildcards =
            SearchValues.Create(['<', '>', ':', '"', '|', '/', '\\']);

        internal WindowsPathFormat() : base('\\') { }

        public override bool SupportsRelativeRootedPaths => true;

        internal override ReadOnlySpan<char> NormalizeSeparators(ReadOnlySpan<char> path)
        {
            const char AltPathSeparatorChar = '/';

            int altSeparatorIndex = path.IndexOf(AltPathSeparatorChar);

            if (altSeparatorIndex < 0)
                return path;

            char[] normalizedPath = path.ToArray();

            for (int i = altSeparatorIndex; i < normalizedPath.Length; i++)
            {
                if (normalizedPath[i] == AltPathSeparatorChar)
                    normalizedPath[i] = Separator;
            }

            return normalizedPath;
        }

        internal override PathKind GetPathKind(ReadOnlySpan<char> path)
        {
            if (path.Length >= 2)
            {
                if (path[1] is ':' || path.StartsWith(@"\\") || path.StartsWith("//"))
                    return PathKind.Absolute;
            }

            return path.Length > 0 && path[0] == Separator ? PathKind.RelativeRooted : PathKind.Relative;
        }

        internal override PathOptions GetEffectiveOptions(PathOptions options)
        {
            options = options.SetFlags(PathOptions.NoControlCharacters);

            if (options.HasAllFlags(PathOptions.PathFormatDependent))
                options = options.SetFlags(PathOptions.NoUnfriendlyNames);

            return options;
        }

        internal override PathOptions CheckEntryName(ReadOnlySpan<char> name, PathOptions options, bool allowWildcards, bool collect, out string? error, bool wantsError)
        {
            options = GetEffectiveOptions(options);

            var failed = base.CheckEntryName(name, options, allowWildcards, collect, out error, wantsError);

            if (failed is not 0 && !collect)
                return failed;

            if (allowWildcards)
            {
                int idx = name.IndexOfAny(InvalidNameCharsWithoutWildcards);
                if (idx >= 0)
                {
                    if (!collect)
                    {
                        error = wantsError
                            ? $"Invalid character '{name[idx]}' in entry name '{name}'. Invalid characters include: < > : \" | / \\"
                            : "Invalid.";
                        return PathValidity.Basic;
                    }

                    failed |= PathValidity.Basic;
                }
            }
            else
            {
                int idx = name.IndexOfAny(InvalidNameChars);
                if (idx >= 0)
                {
                    if (!collect)
                    {
                        error = wantsError
                            ? $"Invalid character '{name[idx]}' in entry name '{name}'. Invalid characters include: < > : \" | ? * / \\"
                            : "Invalid.";
                        return PathValidity.Basic;
                    }

                    failed |= PathValidity.Basic;
                }
            }

            if (options.HasAllFlags(PathOptions.NoReservedDeviceNames))
            {
                const StringComparison cmp = StringComparison.OrdinalIgnoreCase;

                // File name without extension also cannot match a reserved device name.

                if (name.IndexOf('.') is int nameLength && nameLength >= 0)
                    name = name[..nameLength];

                // Reserved device names:
                // CON, PRN, AUX, NUL, COM1 to COM9, LPT1 to LPT9, and COM or LPT followed by superscript 1, 2 or 3 (U+00B9, U+00B2, U+00B3)

                if ((name.Length == 3 && (name.Equals("CON", cmp) || name.Equals("PRN", cmp) || name.Equals("AUX", cmp) || name.Equals("NUL", cmp))) ||
                    (name.Length == 4 && (name[3] is (>= '1' and <= '9') or '\u00B9' or '\u00B2' or '\u00B3') &&
                     (name.StartsWith("COM", cmp) || name.StartsWith("LPT", cmp))))
                {
                    if (!collect)
                    {
                        error = wantsError ? $"Invalid reserved device name in entry name '{name}'." : "Invalid.";
                        return PathOptions.NoReservedDeviceNames;
                    }

                    failed |= PathOptions.NoReservedDeviceNames;
                }
            }

            error = null;
            return failed;
        }

        internal override bool IsUncPath(string path) => path[1] != ':';

        private protected override bool TrySplitAbsoluteRoot(ReadOnlySpan<char> path, out ReadOnlySpan<char> root, out ReadOnlySpan<char> rest, [NotNullWhen(false)] out string? error)
        {
            if (path.StartsWith(@"\\?\") || path.StartsWith(@"\\.\"))
            {
                path = path[4..];

                if (path.StartsWith(@"UNC\"))
                    path = $@"\\{path[4..]}";
            }

            int firstIndex = path.IndexOf(Separator);

            if (firstIndex == 0)
            {
                if (path.Length < 5 || path[1] != Separator)
                    return Fail("Invalid absolute path root.", out root, out rest, out error);

                int serverLength = path[2..].IndexOf(Separator);
                int shareStart = 3 + serverLength;

                if (serverLength <= 0 || path.Length <= shareStart)
                    return Fail("Invalid absolute path root.", out root, out rest, out error);

                var server = path.Slice(2, serverLength);

                if (!IsValidServerName(server))
                    return Fail("Invalid UNC server name.", out root, out rest, out error);

                int shareLength = path[shareStart..].IndexOf(Separator);

                ReadOnlySpan<char> share;

                if (shareLength <= 0)
                {
                    root = $"{path}{Separator}";
                    rest = default;
                    share = path[shareStart..];
                }
                else
                {
                    root = path[..(shareStart + shareLength + 1)];
                    rest = path[root.Length..];
                    share = path.Slice(shareStart, shareLength);
                }

                // Share names can contain trailing dots but no leading or trailing spaces. Reserved device names do not apply to the share name.

                if (!ValidateEntryName(share, PathOptions.NoLeadingSpaces | PathOptions.NoTrailingSpaces, false, out error))
                    return Fail($"Invalid UNC share name: {error}", out root, out rest, out error);
            }
            else
            {
                if (path.Length < 2 || (path.Length >= 3 && firstIndex is not 2) || (char.ToUpperInvariant(path[0]) is < 'A' or > 'Z') || path[1] is not ':')
                    return Fail("Invalid absolute path root.", out root, out rest, out error);

                if (path.Length is 2)
                {
                    root = $"{path}{Separator}";
                    rest = default;
                }
                else
                {
                    root = path[..3];
                    rest = path[3..];
                }
            }

            error = null;
            return true;

            static bool IsValidServerName(ReadOnlySpan<char> server)
            {
                // Server name can be any valid hostname

                if (server[0] == '.' || server[^1] == '.' || server.IndexOf("..", StringComparison.Ordinal) >= 0)
                    return false;

                foreach (char c in server)
                {
                    if (!char.IsLetter(c) && !char.IsDigit(c) && c != '.' && c != '-')
                        return false;
                }

                return true;
            }

            static bool Fail(string message, out ReadOnlySpan<char> root, out ReadOnlySpan<char> rest, out string error)
            {
                root = rest = default;
                error = message;
                return false;
            }
        }

        internal override string GetAbsolutePathExportString(string pathDisplay) =>
            pathDisplay[1] == ':' ? @"\\?\" + pathDisplay : $@"\\?\UNC\{pathDisplay.AsSpan()[2..]}";

        public override string ToString() => "Windows";
    }
}
