using System;
using System.Collections.Generic;
using System.IO;

namespace GeoTagNinja.Helpers.Startup;

/// <summary>
///     What the command line asks for: a folder to open (<c>-f</c> / <c>--folder</c>, or a bare path as Windows' "Send
///     to" and "Open with" pass it) or a collection file to open instead (<c>-c</c> / <c>--collection</c>, a text file
///     with one image path per line, which is how Lightroom hands over a selection). Values can be written
///     <c>--folder=C:\x</c>, <c>--folder C:\x</c> or quoted; a trailing backslash is dropped. The two are mutually
///     exclusive, as in the WinForms app; the collection wins when both are given.
/// </summary>
internal sealed class StartupArguments
{
    /// <summary>The folder to open, or null (it exists).</summary>
    internal string Folder { get; private set; }

    /// <summary>The collection file to open, or null (it exists).</summary>
    internal string CollectionFile { get; private set; }

    /// <summary>True when the app should open a collection instead of a folder.</summary>
    internal bool IsCollection => CollectionFile != null;

    /// <summary>
    ///     Reads the command line. Anything unrecognised is ignored, and a folder or file that does not exist is dropped
    ///     (the app then starts in its usual folder).
    /// </summary>
    internal static StartupArguments Parse(IReadOnlyList<string> args)
    {
        StartupArguments result = new();
        string folder = null;
        string collection = null;
        for (int i = 0; args != null && i < args.Count; i++)
        {
            string arg = args[index: i] ?? string.Empty;
            if (TryOption(arg: arg, names: ["-c", "--collection"], args: args, index: ref i, value: out string c))
            {
                collection = c;
            }
            else if (TryOption(arg: arg, names: ["-f", "--folder"], args: args, index: ref i, value: out string f))
            {
                folder = f;
            }
            else if (!arg.StartsWith(value: "-", comparisonType: StringComparison.Ordinal) && folder == null)
            {
                folder = arg;
            }
        }

        collection = Clean(value: collection);
        if (collection != null && File.Exists(path: collection))
        {
            result.CollectionFile = collection;
            return result;
        }

        folder = Clean(value: folder)?.TrimEnd('\\', '/');
        if (!string.IsNullOrEmpty(value: folder) && Directory.Exists(path: folder))
        {
            result.Folder = folder;
        }
        else if (folder is { Length: 2 } && folder[index: 1] == ':' && Directory.Exists(path: folder + "\\"))
        {
            result.Folder = folder + "\\"; // "C:\" lost its backslash above
        }

        return result;
    }

    /// <summary>
    ///     The single line a second launch passes to the first one (see <c>SingleInstance</c>): the argument that
    ///     <see cref="Parse" /> reads back to the same request.
    /// </summary>
    internal string ToPipeLine()
    {
        return IsCollection ? $"--collection={CollectionFile}" : Folder ?? string.Empty;
    }

    private static bool TryOption(string arg,
                                  string[] names,
                                  IReadOnlyList<string> args,
                                  ref int index,
                                  out string value)
    {
        value = null;
        foreach (string name in names)
        {
            if (string.Equals(a: arg, b: name, comparisonType: StringComparison.OrdinalIgnoreCase))
            {
                value = index + 1 < args.Count ? args[index: ++index] : null;
                return true;
            }

            if (arg.StartsWith(value: name + "=", comparisonType: StringComparison.OrdinalIgnoreCase))
            {
                value = arg.Substring(startIndex: name.Length + 1);
                return true;
            }
        }

        return false;
    }

    /// <summary>Drops quotes and a leading "=" (<c>-f=C:\x</c>), which depend on how the caller quoted the argument.</summary>
    private static string Clean(string value)
    {
        if (string.IsNullOrWhiteSpace(value: value))
        {
            return null;
        }

        value = value.Replace(oldValue: "\"", newValue: string.Empty).TrimStart('=').Trim();
        return value.Length == 0 ? null : value;
    }
}
