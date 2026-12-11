#pragma warning disable RCS1154 // Sort enum members.

namespace Singulink.IO;

/// <summary>
/// Provides options to control how path parsing is handled.
/// </summary>
/// <remarks>
/// <para>Most applications should not attempt to process unfriendly paths as the pitfalls and edge cases are numerous and difficult to predict. <see
/// cref="NoUnfriendlyNames"/> is generally the recommended option to use. Applications like file managers that must work with all possible paths including
/// those that are likely to be buggy/problematic should use <see cref="None"/> instead and take great care to ensure they are handled correctly. It is
/// safe to use <see cref="None"/> for paths that are obtained by directly querying the file system (as opposed to user input or file data) and never
/// stored for later use.
/// </para>
/// </remarks>
[Flags]
public enum PathOptions
{
    // Bit positions 1 and 2 are reserved: paths store PathValidity.Basic and PathValidity.Computed there, next to these flags.

    /// <summary>
    /// Default value with no options set which allows all possible valid file system paths without wildcard characters.
    /// </summary>
    None = 0,

    /// <summary>
    /// <para>Allows paths with empty directories to be processed without throwing an exception by removing them from the path.</para>
    /// <para>If this flag is set then paths like <c>some///path</c> get parsed to <c>some/path</c>.</para>
    /// </summary>
    AllowEmptyDirectories = 1,

    /// <summary>
    /// <para>Disallows entry names that match reserved device names. This flag has no effect on the <see cref="PathFormat.Unix"/> path format.</para>
    /// <para>Reserved device names in paths can cause problems for many Windows applications and are not supported by File Explorer. Reserved device
    /// names include CON, PRN, AUX, NUL, COM1 to COM9, LPT1 to LPT9, and COM or LPT followed by a superscript 1, 2 or 3
    /// (COM&#xB9;, COM&#xB2;, COM&#xB3;, LPT&#xB9;, LPT&#xB2; and LPT&#xB3;). Newer versions of Windows let programs create most of these names
    /// inside a directory, but File Explorer and many other programs still can't create or open such files, and other versions of Windows reserve them,
    /// so this flag refuses them regardless.</para>
    /// </summary>
    NoReservedDeviceNames = 1 << 8,

    /// <summary>
    /// <para>Disallows entry names with a leading space.</para>
    /// <para>Leading spaces can cause problems for many Windows applications and are not fully supported by File Explorer. They can be difficult to handle
    /// correctly in application code, e.g. trimming input from users/data needs to be handled with care and <see cref="System.IO"/> often doesn't play
    /// nice with them on Windows.</para>
    /// </summary>
    NoLeadingSpaces = 1 << 9,

    /// <summary>
    /// <para>Disallows entry names with a trailing space.</para>
    /// <para>Trailing spaces can cause problems for many Windows applications and are not supported by File Explorer. They can be difficult to handle
    /// correctly in application code, e.g. trimming input from users/data needs to be handled with care and <see cref="System.IO"/> often doesn't play
    /// nice with them on Windows.</para>
    /// </summary>
    NoTrailingSpaces = 1 << 10,

    /// <summary>
    /// <para>Disallows entry names with a trailing dot.</para>
    /// <para>Trailing dots can cause problems for many Windows applications, are not supported by File Explorer, and <see cref="System.IO"/> often doesn't
    /// play nice with them.</para>
    /// </summary>
    NoTrailingDots = 1 << 11,

    /// <summary>
    /// Disallows navigational path segments (e.g. <c>.</c> or <c>..</c>) and rooted relative paths (e.g. <c>/Some/Path</c> when using the <see
    /// cref="PathFormat.Windows"/> path format). Regular non-rooted relative paths are permitted.
    /// </summary>
    NoNavigation = 1 << 12,

    /// <summary>
    /// Disallows control characters in entry names. Control characters are characters with ASCII codes 1-31. This flag has no effect on the <see
    /// cref="PathFormat.Windows"/> path format (control characters are always disallowed in Windows paths).
    /// </summary>
    NoControlCharacters = 1 << 13,

    /// <summary>
    /// A combination of the <see cref="NoReservedDeviceNames"/>, <see cref="NoLeadingSpaces"/>, <see cref="NoTrailingSpaces"/>, <see cref="NoTrailingDots"/>
    /// and <see cref="NoControlCharacters"/> flags. This is the default parameter value set for all parsing operations if the parameter is not explicitly
    /// provided.
    /// </summary>
    NoUnfriendlyNames = NoReservedDeviceNames | NoLeadingSpaces | NoTrailingSpaces | NoTrailingDots | NoControlCharacters,

    /// <summary>
    /// <para>Effectively causes the <see cref="NoUnfriendlyNames"/> flags to be appended when using the <see cref="PathFormat.Windows"/> and <see
    /// cref="PathFormat.Universal"/> path formats.</para>
    /// <para>Unix-based file systems tend to handle "unfriendly" paths much better than Windows-based file systems, so you can use this flag if you only want
    /// to disallow unfriendly paths on Windows and universal paths.</para>
    /// </summary>
    PathFormatDependent = 1 << 31,
}
