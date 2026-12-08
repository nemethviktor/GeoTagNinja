using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using GeoTagNinja.Avalonia.Themes;

namespace GeoTagNinja.Avalonia;

public class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            ThemeService themeService = new(application: this, store: new FileThemePreferenceStore());
            themeService.ApplyStored();
            desktop.MainWindow = new MainWindow(themeService: themeService);
        }

        base.OnFrameworkInitializationCompleted();
    }
}
