using Avalonia.Media.Imaging;
using GeoTagNinja.Model;
using NLog;
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;

namespace GeoTagNinja.Avalonia.Services;

/// <summary>
///     The Windows shell's small icon for a list entry (the file type's icon, the folder icon, a drive's icon), as the
///     WinForms file list shows next to each name. Icons are asked for by <i>type</i> (extension) without touching the
///     file, and remembered, so a folder of 600 photos costs a handful of lookups. UI thread only.
/// </summary>
internal static class ShellIcons
{
    private static readonly Logger Log = LogManager.GetCurrentClassLogger();

    private const uint SHGFI_ICON = 0x100;
    private const uint SHGFI_SMALLICON = 0x1;
    private const uint SHGFI_USEFILEATTRIBUTES = 0x10;
    private const uint FILE_ATTRIBUTE_DIRECTORY = 0x10;
    private const uint FILE_ATTRIBUTE_NORMAL = 0x80;

    /// <summary>Icons already fetched, by file type ("." + extension), "&lt;folder&gt;" or a full path (drives).</summary>
    private static readonly Dictionary<string, Bitmap> Cache = [];

    /// <summary>The icon for a list entry, or null when the shell has none.</summary>
    internal static Bitmap For(DirectoryElement element)
    {
        string key;
        string path = element.FileNameWithPath;
        uint attributes = 0;
        uint flags = SHGFI_ICON | SHGFI_SMALLICON;
        switch (element.Type)
        {
            case DirectoryElement.ElementType.File:
                key = "." + (element.Extension ?? string.Empty).TrimStart('.').ToLowerInvariant();
                path = "file" + key;
                attributes = FILE_ATTRIBUTE_NORMAL;
                flags |= SHGFI_USEFILEATTRIBUTES;
                break;
            case DirectoryElement.ElementType.SubDirectory:
            case DirectoryElement.ElementType.ParentDirectory:
                key = "<folder>";
                path = "folder";
                attributes = FILE_ATTRIBUTE_DIRECTORY;
                flags |= SHGFI_USEFILEATTRIBUTES;
                break;
            default:
                key = path ?? string.Empty; // drives: each has its own icon
                break;
        }

        if (Cache.TryGetValue(key: key, value: out Bitmap cached))
        {
            return cached;
        }

        Bitmap bitmap = null;
        try
        {
            SHFILEINFO info = new();
            _ = SHGetFileInfo(pszPath: path, dwFileAttributes: attributes, psfi: ref info,
                cbFileInfo: (uint)Marshal.SizeOf(structure: info), uFlags: flags);
            if (info.hIcon != IntPtr.Zero)
            {
                try
                {
                    using System.Drawing.Icon icon = System.Drawing.Icon.FromHandle(handle: info.hIcon);
                    using System.Drawing.Bitmap drawn = icon.ToBitmap();
                    using MemoryStream stream = new();
                    drawn.Save(stream: stream, format: System.Drawing.Imaging.ImageFormat.Png);
                    stream.Position = 0;
                    bitmap = new Bitmap(stream: stream);
                }
                finally
                {
                    _ = DestroyIcon(hIcon: info.hIcon);
                }
            }
        }
        catch (Exception ex)
        {
            Log.Warn(exception: ex, message: $"No shell icon for '{key}'");
        }

        Cache[key: key] = bitmap;
        return bitmap;
    }

    [StructLayout(layoutKind: LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SHFILEINFO
    {
        public IntPtr hIcon;
        public int iIcon;
        public uint dwAttributes;

        [MarshalAs(unmanagedType: UnmanagedType.ByValTStr, SizeConst = 260)]
        public string szDisplayName;

        [MarshalAs(unmanagedType: UnmanagedType.ByValTStr, SizeConst = 80)]
        public string szTypeName;
    }

    [DllImport(dllName: "shell32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SHGetFileInfo(string pszPath,
                                               uint dwFileAttributes,
                                               ref SHFILEINFO psfi,
                                               uint cbFileInfo,
                                               uint uFlags);

    [DllImport(dllName: "user32.dll")]
    private static extern bool DestroyIcon(IntPtr hIcon);
}
