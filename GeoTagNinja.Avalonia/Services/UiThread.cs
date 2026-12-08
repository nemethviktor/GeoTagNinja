using Avalonia.Threading;
using System;
using System.Threading.Tasks;

namespace GeoTagNinja.Avalonia.Services;

/// <summary>
///     Small helpers for code that may run on any thread but has to talk to the UI thread, and may need the answer
///     straight away (the Core code was written for WinForms, where a message box simply blocks the caller).
/// </summary>
internal static class UiThread
{
    /// <summary>
    ///     Runs an async UI action (for example showing a dialog) on the UI thread and waits for its result.
    ///     From a worker thread this blocks that thread. From the UI thread itself it keeps the UI alive by running a
    ///     nested message loop until the action finishes, which is how a modal dialog can be "synchronous" there.
    /// </summary>
    /// <param name="action">The action to run; it is started on the UI thread.</param>
    /// <typeparam name="T">What the action returns.</typeparam>
    internal static T RunAndWait<T>(Func<Task<T>> action)
    {
        if (!Dispatcher.UIThread.CheckAccess())
        {
            return Dispatcher.UIThread.InvokeAsync(action).GetAwaiter().GetResult();
        }

        Task<T> task = action();
        DispatcherFrame frame = new();
        _ = task.ContinueWith(
            continuationAction: _ => frame.Continue = false,
            scheduler: TaskScheduler.Default);
        if (!task.IsCompleted)
        {
            Dispatcher.UIThread.PushFrame(frame: frame);
        }

        return task.GetAwaiter().GetResult();
    }

    /// <summary>
    ///     Completes once everything already queued with <see cref="Post" /> has run. Core reports found files from a
    ///     worker thread, so after the scan returns some of those rows may still be waiting in the queue.
    /// </summary>
    internal static Task FlushAsync()
    {
        return Dispatcher.UIThread.InvokeAsync(callback: () => { }, priority: DispatcherPriority.Background).GetTask();
    }

    /// <summary>
    ///     Queues an action on the UI thread without waiting (or runs it at once when already there).
    /// </summary>
    internal static void Post(Action action)
    {
        if (Dispatcher.UIThread.CheckAccess())
        {
            action();
        }
        else
        {
            Dispatcher.UIThread.Post(action: action);
        }
    }
}
