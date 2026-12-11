using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Styling;
using System;

namespace GeoTagNinja.Services;

/// <summary>
///     Windows ask for the Mica backdrop with a transparent background. Mica only exists on Windows 11; on Windows 10 there
///     is no backdrop at all, and a transparent background then shows whatever lies behind the window (the wallpaper, in a
///     blurred form earlier builds asked for as a second choice). So wherever the platform did not give the window Mica, it
///     gets the theme's solid surface colour instead.
/// </summary>
internal static class WindowBackdrop
{
    /// <summary>Hooks every window of the application; call once at start-up.</summary>
    internal static void Register()
    {
        Control.LoadedEvent.AddClassHandler<Window>(handler: (window,
                                                               _) =>
        {
            Apply(window: window);
            // the platform reports the backdrop it gave the window a moment after opening it
            window.PropertyChanged += (_,
                                       e) =>
            {
                if (e.Property == Window.ActualTransparencyLevelProperty)
                {
                    Apply(window: window);
                }
            };
        });
    }

    private static void Apply(Window window)
    {
        if (window.ActualTransparencyLevel == WindowTransparencyLevel.Mica)
        {
            window.Background = Brushes.Transparent;
        }
        else
        {
            window.Bind(property: Window.BackgroundProperty, source: window.GetResourceObservable(key: "Brush.Surface"));
        }
    }
}
