using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using GeoTagNinja.Helpers.UI;
using System;
using System.Runtime.InteropServices;

namespace GeoTagNinja.Avalonia.Services;

/// <summary>
///     The progress bar on the main window's taskbar button (what the WinForms app does through the Windows API Code
///     Pack), through Windows' ITaskbarList3. Safe to call from any thread; it does nothing when the taskbar is not
///     available.
/// </summary>
internal static class TaskbarProgress
{
    [ComImport]
    [Guid("ea1afb91-9e28-4b86-90e9-9e9f8a5eefaf")]
    [InterfaceType(interfaceType: ComInterfaceType.InterfaceIsIUnknown)]
    private interface ITaskbarList3
    {
        // ITaskbarList
        [PreserveSig] int HrInit();
        [PreserveSig] int AddTab(IntPtr hwnd);
        [PreserveSig] int DeleteTab(IntPtr hwnd);
        [PreserveSig] int ActivateTab(IntPtr hwnd);
        [PreserveSig] int SetActiveAlt(IntPtr hwnd);

        // ITaskbarList2
        [PreserveSig] int MarkFullscreenWindow(IntPtr hwnd, [MarshalAs(UnmanagedType.Bool)] bool fullscreen);

        // ITaskbarList3 (only as far as the progress calls)
        [PreserveSig] int SetProgressValue(IntPtr hwnd, ulong completed, ulong total);
        [PreserveSig] int SetProgressState(IntPtr hwnd, int flags);
    }

    private static readonly Guid ClsidTaskbarList = new(g: "56FDF344-FD6D-11d0-958A-006097C9A090");

    private const int NoProgressFlag = 0;
    private const int IndeterminateFlag = 1;
    private const int NormalFlag = 2;
    private const int ErrorFlag = 4;
    private const int PausedFlag = 8;

    private static ITaskbarList3 _list;
    private static bool _unavailable;

    /// <summary>Sets the state of the indicator (none, marquee, normal, red, yellow).</summary>
    internal static void SetState(UiTaskbarProgress state)
    {
        int flag = state switch
        {
            UiTaskbarProgress.Indeterminate => IndeterminateFlag,
            UiTaskbarProgress.Normal => NormalFlag,
            UiTaskbarProgress.Error => ErrorFlag,
            UiTaskbarProgress.Paused => PausedFlag,
            _ => NoProgressFlag
        };
        Run(call: (list, hwnd) => list.SetProgressState(hwnd: hwnd, flags: flag));
    }

    /// <summary>Shows "completed of total" as a filled bar (also switches it to the normal state).</summary>
    internal static void SetValue(long completed,
                                  long total)
    {
        Run(call: (list, hwnd) =>
        {
            _ = list.SetProgressState(hwnd: hwnd, flags: NormalFlag);
            return list.SetProgressValue(hwnd: hwnd, completed: (ulong)Math.Max(val1: 0, val2: completed), total: (ulong)Math.Max(val1: 1, val2: total));
        });
    }

    private static void Run(Func<ITaskbarList3, IntPtr, int> call)
    {
        if (_unavailable)
        {
            return;
        }

        // The taskbar object belongs to the UI thread.
        Dispatcher.UIThread.Post(action: () =>
        {
            try
            {
                IntPtr hwnd = (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow
                                                                                                                  ?.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
                if (hwnd == IntPtr.Zero)
                {
                    return;
                }

                if (_list == null)
                {
                    _list = (ITaskbarList3)Activator.CreateInstance(type: Type.GetTypeFromCLSID(clsid: ClsidTaskbarList));
                    _ = _list.HrInit();
                }

                _ = call(arg1: _list, arg2: hwnd);
            }
            catch (Exception ex) when (ex is COMException or InvalidCastException or PlatformNotSupportedException or ArgumentNullException)
            {
                _unavailable = true; // no taskbar (a server edition, say): don't try again
            }
        });
    }
}
