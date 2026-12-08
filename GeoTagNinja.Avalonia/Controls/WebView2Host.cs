using Avalonia.Controls;
using Avalonia.Platform;
using Avalonia.Threading;
using Microsoft.Web.WebView2.Core;
using NLog;
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace GeoTagNinja.Avalonia.Controls;

/// <summary>
///     Shows a WebView2 (the Edge browser engine) inside an Avalonia window. Avalonia has no free web view of its own
///     (its WebView is an Accelerate component), so this hosts Microsoft's WebView2 directly: a
///     <see cref="NativeControlHost" /> gives us a real child window, and the WebView2 controller is created inside it.
/// </summary>
/// <remarks>
///     A native window is drawn by Windows on top of Avalonia's own drawing, so nothing Avalonia draws (a menu, a
///     tooltip) can overlap this control; keep it where no popup needs to reach. Windows only.
/// </remarks>
public sealed class WebView2Host : NativeControlHost
{
    private static readonly Logger Log = LogManager.GetCurrentClassLogger();

    private IntPtr _hwnd;
    private CoreWebView2Controller _controller;
    private string _pendingHtml;

    /// <summary>Raised once the browser is ready (before the first page loads); the argument is its core object.</summary>
    public event Action<CoreWebView2> CoreReady;

    /// <summary>Raised when the page posts a message (<c>window.chrome.webview.postMessage</c>), as JSON.</summary>
    public event Action<string> WebMessageReceived;

    /// <summary>Raised when a page has finished loading.</summary>
    public event Action NavigationCompleted;

    /// <summary>Raised when the browser could not be started (for example the WebView2 runtime is not installed).</summary>
    public event Action<Exception> InitialisationFailed;

    /// <summary>The browser's core object, or null until <see cref="CoreReady" />.</summary>
    public CoreWebView2 Core => _controller?.CoreWebView2;

    /// <summary>
    ///     Loads a page from a string. May be called before the browser is ready: the page is then shown as soon as it is.
    /// </summary>
    public void NavigateToString(string html)
    {
        if (Core == null)
        {
            _pendingHtml = html;
            return;
        }

        Core.NavigateToString(htmlContent: html);
    }

    /// <summary>Runs JavaScript in the page without waiting for the result. Ignored until the browser is ready.</summary>
    public void ExecuteScript(string script)
    {
        _ = Core?.ExecuteScriptAsync(javaScript: script);
    }

    /// <summary>Creates the native child window that will contain the browser, and starts the browser inside it.</summary>
    protected override IPlatformHandle CreateNativeControlCore(IPlatformHandle parent)
    {
        _hwnd = NativeMethods.CreateWindowEx(exStyle: 0, className: "Static", windowName: string.Empty,
            style: NativeMethods.WsChild | NativeMethods.WsVisible | NativeMethods.WsClipChildren | NativeMethods.WsClipSiblings,
            x: 0, y: 0, width: 1, height: 1, parent: parent.Handle, menu: IntPtr.Zero, instance: IntPtr.Zero, param: IntPtr.Zero);
        _ = StartBrowserAsync();
        return new PlatformHandle(handle: _hwnd, descriptor: "HWND");
    }

    /// <summary>Closes the browser and destroys the child window.</summary>
    protected override void DestroyNativeControlCore(IPlatformHandle control)
    {
        _controller?.Close();
        _controller = null;
        _ = NativeMethods.DestroyWindow(hwnd: control.Handle);
        _hwnd = IntPtr.Zero;
    }

    /// <summary>Keeps the browser the size of the child window when the control is resized.</summary>
    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e: e);
        // Avalonia resizes the child window as part of its own layout pass; fit the browser to it just after.
        Dispatcher.UIThread.Post(action: FitBrowserToWindow, priority: DispatcherPriority.Background);
    }

    /// <summary>
    ///     Starts WebView2 in the child window. Its data folder is ours (not the shared temp folder the WinForms app
    ///     uses), so both apps can run at the same time without fighting over one browser profile.
    /// </summary>
    private async Task StartBrowserAsync()
    {
        try
        {
            string dataFolder = Path.Combine(
                path1: Environment.GetFolderPath(folder: Environment.SpecialFolder.LocalApplicationData),
                path2: "GeoTagNinja", path3: "WebView2-Avalonia");
            CoreWebView2Environment environment = await CoreWebView2Environment.CreateAsync(
                browserExecutableFolder: null, userDataFolder: dataFolder,
                options: new CoreWebView2EnvironmentOptions(additionalBrowserArguments: null, language: "en"));
            _controller = await environment.CreateCoreWebView2ControllerAsync(ParentWindow: _hwnd);

            // Dark theme: no white flash before the page has painted.
            bool dark = global::Avalonia.Application.Current?.ActualThemeVariant == global::Avalonia.Styling.ThemeVariant.Dark;
            _controller.DefaultBackgroundColor = dark ? System.Drawing.Color.FromArgb(alpha: 255, red: 32, green: 32, blue: 32) : System.Drawing.Color.White;

            _controller.CoreWebView2.Settings.IsWebMessageEnabled = true;
            _controller.CoreWebView2.WebMessageReceived += (_,
                                                           e) => WebMessageReceived?.Invoke(obj: e.WebMessageAsJson);
            _controller.CoreWebView2.NavigationCompleted += (_,
                                                            _) => NavigationCompleted?.Invoke();
            _controller.IsVisible = true;
            FitBrowserToWindow();
            CoreReady?.Invoke(obj: _controller.CoreWebView2);

            if (_pendingHtml != null)
            {
                _controller.CoreWebView2.NavigateToString(htmlContent: _pendingHtml);
                _pendingHtml = null;
            }
        }
        catch (Exception ex)
        {
            Log.Error(exception: ex, message: "WebView2 could not be started");
            InitialisationFailed?.Invoke(obj: ex);
        }
    }

    /// <summary>Sets the browser to cover the whole child window (in device pixels).</summary>
    private void FitBrowserToWindow()
    {
        if (_controller == null || _hwnd == IntPtr.Zero || !NativeMethods.GetClientRect(hwnd: _hwnd, rect: out NativeMethods.Rect rect))
        {
            return;
        }

        _controller.Bounds = new System.Drawing.Rectangle(x: 0, y: 0, width: rect.Right - rect.Left, height: rect.Bottom - rect.Top);
    }

    /// <summary>The few Windows calls needed to make a child window.</summary>
    private static class NativeMethods
    {
        internal const uint WsChild = 0x40000000;
        internal const uint WsVisible = 0x10000000;
        internal const uint WsClipSiblings = 0x04000000;
        internal const uint WsClipChildren = 0x02000000;

        [StructLayout(layoutKind: LayoutKind.Sequential)]
        internal struct Rect
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [DllImport(dllName: "user32.dll", EntryPoint = "CreateWindowExW", CharSet = CharSet.Unicode, SetLastError = true)]
        internal static extern IntPtr CreateWindowEx(int exStyle, string className, string windowName, uint style, int x, int y,
                                                     int width, int height, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);

        [DllImport(dllName: "user32.dll", SetLastError = true)]
        [return: MarshalAs(unmanagedType: UnmanagedType.Bool)]
        internal static extern bool DestroyWindow(IntPtr hwnd);

        [DllImport(dllName: "user32.dll")]
        [return: MarshalAs(unmanagedType: UnmanagedType.Bool)]
        internal static extern bool GetClientRect(IntPtr hwnd, out Rect rect);
    }
}
