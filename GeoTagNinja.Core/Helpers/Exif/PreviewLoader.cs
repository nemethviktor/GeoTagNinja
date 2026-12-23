using GeoTagNinja.Helpers.Data;
using GeoTagNinja.Helpers.FileSystem;
using GeoTagNinja.Model;
using ImageMagick;
using SkiaSharp;
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace GeoTagNinja.Helpers.Exif;

/// <summary>
///     Produces the large preview picture of a file as an upright SkiaSharp bitmap, with no UI types involved, so any
///     front end can show it. Plain images are decoded directly, RAW files give up an embedded JPEG (LibRaw), HEIC,
///     WebP, JPEG XL and the like go through Magick, videos give one frame; failing that, the running ExifTool is asked for an
///     embedded preview, and Magick gets a last try. Slow-to-produce kinds are kept in <see cref="PreviewCache" />.
/// </summary>
/// <remarks>
///     The WinForms app has its own copy of this logic (it paints System.Drawing images); it can move over to this
///     one when the WinForms code is retired.
/// </remarks>
internal static class PreviewLoader
{
    /// <summary>
    ///     The long edge wanted from an embedded RAW JPEG. Plenty for a preview pane, and the full-size embedded JPEG
    ///     (36 MP on some cameras) is several times slower to decode and uses 100+ MB of bitmap.
    /// </summary>
    private const int PreviewMinLongEdge = 1600;

    /// <summary>Limits concurrent decodes: more than a couple at once only slows each of them down.</summary>
    private static readonly SemaphoreSlim DecodeGate = new(initialCount: 2);

    /// <summary>
    ///     Loads the preview of a file off the calling thread.
    /// </summary>
    /// <param name="directoryElement">The file to preview (anything that is not a file gives null).</param>
    /// <param name="ct">
    ///     Cancels the request (the user selected something else). A request cancelled while waiting for a decode slot
    ///     never starts.
    /// </param>
    /// <returns>The upright bitmap, which the caller owns and must dispose, or null when no preview could be made.</returns>
    internal static async Task<SKBitmap> LoadAsync(DirectoryElement directoryElement,
                                                   CancellationToken ct)
    {
        if (directoryElement.Type != DirectoryElement.ElementType.File)
        {
            return null;
        }

        string fileNameWithPath = directoryElement.FileNameWithPath;
        string extension = directoryElement.Extension.TrimStart('.').ToLowerInvariant();

        await DecodeGate.WaitAsync(cancellationToken: ct);
        SKBitmap result;
        try
        {
            result = await Task.Run(function: () => LoadInMemory(fileNameWithPath: fileNameWithPath, extension: extension),
                cancellationToken: ct);
        }
        finally
        {
            _ = DecodeGate.Release();
        }

        result ??= await Task.Run(function: () => LoadViaExifTool(fileNameWithPath: fileNameWithPath), cancellationToken: ct);
        if (result != null)
        {
            return result;
        }

        // nothing embedded either: let Magick decode the whole picture (slow for a large RAW)
        await DecodeGate.WaitAsync(cancellationToken: ct);
        try
        {
            return await Task.Run(function: () => LoadViaMagick(fileNameWithPath: fileNameWithPath, extension: extension),
                cancellationToken: ct);
        }
        finally
        {
            _ = DecodeGate.Release();
        }
    }

    /// <summary>
    ///     The fallback for files with no usable embedded picture. Skipped for videos, and for the formats that went to
    ///     Magick in the first place.
    /// </summary>
    private static SKBitmap LoadViaMagick(string fileNameWithPath,
                                          string extension)
    {
        if (SupportedFileExtensions.IsVideoFile(fileNameOrExtension: extension) ||
            ThumbnailGenerator.IsMagickOnlyFormat(extension: extension))
        {
            return null;
        }

        PreviewEntry entry = ReadMagickAsJpeg(fileNameWithPath: fileNameWithPath);
        if (entry == null)
        {
            return null;
        }

        PreviewCache.Add(fileNameWithPath: fileNameWithPath, entry: entry);
        return RawPreview.DecodeOriented(jpeg: entry.Jpeg, exifOrientation: entry.ExifOrientation);
    }

    /// <summary>
    ///     The in-process route (no external process). Runs on a worker thread.
    /// </summary>
    /// <returns>The bitmap (caller owns it), or null if nothing in-process could read the file.</returns>
    private static SKBitmap LoadInMemory(string fileNameWithPath,
                                         string extension)
    {
        try
        {
            if (SupportedFileExtensions.IsVideoFile(fileNameOrExtension: extension))
            {
                return VideoFrameProvider.TryCreate(videoPath: fileNameWithPath, size: PreviewMinLongEdge);
            }

            if (ThumbnailGenerator.IsGdiPlusFormat(extension: extension))
            {
                // FileShare.ReadWrite: the file may be open elsewhere (a sync client, the editor).
                using FileStream stream = new(path: fileNameWithPath, mode: FileMode.Open, access: FileAccess.Read,
                    share: FileShare.ReadWrite);
                SKBitmap plain = ImageOps.DecodeOriented(stream: stream);
                if (plain != null)
                {
                    return plain;
                }

                // TIFF is the one common format Skia can't read: Magick can.
                PreviewEntry viaMagick = ReadMagickAsJpeg(fileNameWithPath: fileNameWithPath);
                return viaMagick == null ? null : RawPreview.DecodeOriented(jpeg: viaMagick.Jpeg, exifOrientation: viaMagick.ExifOrientation);
            }

            PreviewEntry entry = PreviewCache.TryGet(fileNameWithPath: fileNameWithPath);
            if (entry == null)
            {
                entry = ThumbnailGenerator.IsMagickOnlyFormat(extension: extension)
                    ? ReadMagickAsJpeg(fileNameWithPath: fileNameWithPath)
                    : RawPreview.TryReadEmbeddedJpeg(fileNameWithPath: fileNameWithPath, minLongEdge: PreviewMinLongEdge);

                if (entry != null)
                {
                    PreviewCache.Add(fileNameWithPath: fileNameWithPath, entry: entry);
                }
            }

            return entry == null
                ? null
                : RawPreview.DecodeOriented(jpeg: entry.Jpeg, exifOrientation: entry.ExifOrientation);
        }
        catch
        {
            // "no preview" is the answer; the caller falls back or shows a message.
            return null;
        }
    }

    /// <summary>
    ///     HEIC, WebP, JPEG XL, TIFF and the other Magick formats: decoded with Magick, orientation applied, handed back as JPEG bytes so the result can be
    ///     cached cheaply. The orientation is already baked in, hence 0.
    /// </summary>
    private static PreviewEntry ReadMagickAsJpeg(string fileNameWithPath)
    {
        try
        {
            using MagickImage image = new(fileName: fileNameWithPath);
            image.AutoOrient();
            ThumbnailGenerator.ToDisplayColours(image: image);
            image.Quality = 92;
            return new PreviewEntry(jpeg: image.ToByteArray(format: MagickFormat.Jpeg), exifOrientation: 0);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    ///     Last resort for files nothing above could read: asks the already-running ExifTool for an embedded preview (no
    ///     new process is started).
    /// </summary>
    private static SKBitmap LoadViaExifTool(string fileNameWithPath)
    {
        ExifTool exifTool = HelperVariables.DirectoryElements.ExifTool;
        if (exifTool == null ||
            !exifTool.TryGetEmbeddedPreview(filename: fileNameWithPath, jpeg: out byte[] jpeg, exifOrientation: out int exifOrientation))
        {
            return null;
        }

        try
        {
            return RawPreview.DecodeOriented(jpeg: jpeg, exifOrientation: exifOrientation);
        }
        catch
        {
            return null;
        }
    }
}
