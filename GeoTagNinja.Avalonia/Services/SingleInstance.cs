using System;
using System.IO;
using System.IO.Pipes;
using System.Threading;
using System.Threading.Tasks;

namespace GeoTagNinja.Avalonia.Services;

/// <summary>
///     Keeps GeoTagNinja to one running copy, as the WinForms app does (a named mutex), and lets a second launch hand its
///     folder argument to the first (a named pipe) before it exits, so the first window comes to the front and opens that
///     folder (WinForms showed a stray message box instead). The names differ from the WinForms app's, so the two
///     apps do not trip over each other's pipe.
/// </summary>
internal static class SingleInstance
{
    private const string MutexName = "GeoTagNinja.Avalonia.SingleInstance";
    private const string PipeName = "GeoTagNinjaAvaloniaSingleInstance";

    private static Mutex _mutex;
    private static readonly CancellationTokenSource Stop = new();

    /// <summary>
    ///     Claims the right to run. Returns true for the first instance; for a later one it passes
    ///     <paramref name="folderArgument" /> to the first (empty when there is none) and returns false, and the caller exits.
    /// </summary>
    internal static bool TryBecomePrimary(string folderArgument)
    {
        try
        {
            _mutex = new Mutex(initiallyOwned: false, name: MutexName);
            if (_mutex.WaitOne(millisecondsTimeout: 1000))
            {
                return true;
            }
        }
        catch (AbandonedMutexException)
        {
            return true; // the previous owner was killed: ownership is ours now
        }

        Notify(folderArgument: folderArgument);
        return false;
    }

    /// <summary>Starts listening for later launches. <paramref name="onMessage" /> gets the folder they passed (may be empty), on a worker thread.</summary>
    internal static void StartServer(Action<string> onMessage)
    {
        _ = Task.Run(function: async () =>
        {
            while (!Stop.IsCancellationRequested)
            {
                try
                {
                    await using NamedPipeServerStream server = new(pipeName: PipeName, direction: PipeDirection.In, maxNumberOfServerInstances: 1,
                        transmissionMode: PipeTransmissionMode.Byte, options: PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                    await server.WaitForConnectionAsync(cancellationToken: Stop.Token);
                    using StreamReader reader = new(stream: server);
                    onMessage(obj: await reader.ReadLineAsync(cancellationToken: Stop.Token) ?? string.Empty);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
                catch (IOException)
                {
                    // a client went away mid-message: wait for the next
                }
            }
        });
    }

    /// <summary>Stops listening and gives up the right to run (called when the app exits).</summary>
    internal static void Release()
    {
        Stop.Cancel();
        try
        {
            _mutex?.ReleaseMutex();
        }
        catch (ApplicationException)
        {
            // not owned by this thread (exit from another thread): the OS frees it with the process
        }
    }

    private static void Notify(string folderArgument)
    {
        try
        {
            using NamedPipeClientStream client = new(serverName: ".", pipeName: PipeName, direction: PipeDirection.Out, options: PipeOptions.CurrentUserOnly);
            client.Connect(timeout: 5000);
            using StreamWriter writer = new(stream: client);
            writer.WriteLine(value: folderArgument ?? string.Empty);
            writer.Flush();
        }
        catch (Exception)
        {
            // the first instance is gone or still starting: nothing more a second copy can do
        }
    }
}
