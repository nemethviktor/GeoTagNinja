using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using SkiaSharp;
using System;
using System.IO;

namespace GeoTagNinja.Avalonia.Services;

/// <summary>
///     Hands Core's SkiaSharp pictures to Avalonia (the counterpart of WinForms' <c>SkiaBridge</c>).
/// </summary>
internal static class SkiaAvalonia
{
    /// <summary>
    ///     Copies a SkiaSharp bitmap into a new Avalonia bitmap that owns its pixels. The source is not disposed.
    /// </summary>
    /// <param name="source">Any colour type; it is redrawn as premultiplied BGRA, which is what Avalonia wants.</param>
    internal static Bitmap ToBitmap(SKBitmap source)
    {
        SKImageInfo info = new(width: source.Width, height: source.Height, colorType: SKColorType.Bgra8888, alphaType: SKAlphaType.Premul);
        using SKBitmap converted = new(info: info);
        using (SKCanvas canvas = new(bitmap: converted))
        {
            using SKImage image = SKImage.FromBitmap(bitmap: source);
            canvas.DrawImage(image: image, x: 0, y: 0, sampling: new SKSamplingOptions(), paint: null);
        }

        WriteableBitmap target = new(size: new PixelSize(width: info.Width, height: info.Height), dpi: new Vector(x: 96, y: 96),
            format: PixelFormat.Bgra8888, alphaFormat: AlphaFormat.Premul);
        using ILockedFramebuffer buffer = target.Lock();
        IntPtr sourcePointer = converted.GetPixels();
        int rowBytes = info.Width * 4;
        byte[] line = new byte[rowBytes];
        for (int row = 0; row < info.Height; row++)
        {
            System.Runtime.InteropServices.Marshal.Copy(source: IntPtr.Add(pointer: sourcePointer, offset: row * converted.RowBytes),
                destination: line, startIndex: 0, length: rowBytes);
            System.Runtime.InteropServices.Marshal.Copy(source: line, startIndex: 0,
                destination: IntPtr.Add(pointer: buffer.Address, offset: row * buffer.RowBytes), length: rowBytes);
        }

        return target;
    }

    /// <summary>
    ///     Decodes JPEG bytes (the thumbnail cache's format; orientation is already applied in them) into a bitmap.
    /// </summary>
    internal static Bitmap FromJpeg(byte[] jpeg)
    {
        using MemoryStream stream = new(buffer: jpeg);
        return new Bitmap(stream: stream);
    }
}
