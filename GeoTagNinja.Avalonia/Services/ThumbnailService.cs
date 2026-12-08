using GeoTagNinja.Helpers.Exif;
using GeoTagNinja.Helpers.UI;
using GeoTagNinja.Model;
using System;
using System.Collections.Generic;
using System.Threading;

namespace GeoTagNinja.Avalonia.Services;

/// <summary>
///     Makes the thumbnails of the open folder in the background, using Core's <see cref="ThumbnailWorker" /> (a few
///     threads, visible files first) and <see cref="ThumbnailProvider" /> (disk cache, then generation). One run per
///     folder: <see cref="Restart" /> drops the previous folder's queue. It only produces the pictures into Core's
///     cache; the rows pick them up from there, so nothing here holds a bitmap.
/// </summary>
internal sealed class ThumbnailService
{
    private CancellationTokenSource _cts;
    private ThumbnailWorker _worker;

    /// <summary>The cache size in use (128 or 256 px long edge), chosen from the tile size shown.</summary>
    internal int Bucket { get; private set; } = ThumbnailProvider.SmallBucket;

    /// <summary>True while a worker exists, i.e. thumbnails are being produced for the open folder.</summary>
    internal bool IsRunning => _worker != null;

    /// <summary>
    ///     Stops the current run and starts a fresh one.
    /// </summary>
    /// <param name="displaySize">The tile picture size on screen; decides the cache size.</param>
    /// <param name="onReady">
    ///     Called on a worker thread when a file's thumbnail is in the cache, so the view can show it.
    /// </param>
    internal void Restart(int displaySize,
                          Action<DirectoryElement> onReady)
    {
        Stop();
        int bucket = ThumbnailProvider.BucketFor(displaySize: displaySize);
        Bucket = bucket;
        _cts = new CancellationTokenSource();
        _worker = new ThumbnailWorker(
            process: element =>
            {
                if (ThumbnailProvider.Ensure(directoryElement: element, bucket: bucket))
                {
                    onReady(obj: element);
                }
            },
            ct: _cts.Token,
            workerCount: ThumbnailWorker.DefaultWorkerCount);
    }

    /// <summary>Stops all thumbnail work (folder closed, or the thumbnail view hidden).</summary>
    internal void Stop()
    {
        _cts?.Cancel();
        _cts = null;
        _worker = null;
    }

    /// <summary>Queues a file (folders are ignored). Does nothing when not running.</summary>
    internal void Queue(DirectoryElement element)
    {
        if (element.Type == DirectoryElement.ElementType.File)
        {
            _worker?.Enqueue(directoryElement: element);
        }
    }

    /// <summary>Makes these files the next to be done (what is on screen), in the order given.</summary>
    internal void Prioritise(IEnumerable<DirectoryElement> elements)
    {
        _worker?.Prioritise(elements: elements);
    }

    /// <summary>
    ///     Asks for one file again (its picture was edited), even though it was done before.
    /// </summary>
    internal void Requeue(DirectoryElement element)
    {
        _worker?.Enqueue(directoryElement: element, allowRepeat: true);
    }
}
