using System;
using System.Linq;
using GeoTagNinja.Avalonia.Services;
using Avalonia;

namespace GeoTagNinja.Avalonia;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        // One copy at a time, as in the WinForms app: a later launch hands its folder to the first one and exits.
        if (!SingleInstance.TryBecomePrimary(folderArgument: args.FirstOrDefault()))
        {
            return;
        }

        try
        {
            BuildAvaloniaApp().StartWithClassicDesktopLifetime(args: args);
        }
        finally
        {
            SingleInstance.Release();
        }
    }

    public static AppBuilder BuildAvaloniaApp()
    {
        return AppBuilder.Configure<App>()
            .UsePlatformDetect();
    }
}
