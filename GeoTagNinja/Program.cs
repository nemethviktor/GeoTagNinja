using System;
using GeoTagNinja.Helpers.Startup;
using GeoTagNinja.Services;
using Avalonia;

namespace GeoTagNinja;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        // One copy at a time, as in the WinForms app: a later launch hands its folder (or collection) to the first one and exits.
        if (!SingleInstance.TryBecomePrimary(request: StartupArguments.Parse(args: args).ToPipeLine()))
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
