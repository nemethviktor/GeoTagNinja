using System.Linq;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using GeoTagNinja.Avalonia.Services;
using GeoTagNinja.Avalonia.Themes;
using GeoTagNinja.Avalonia.ViewModels;
using GeoTagNinja.Helpers.UI;
using GeoTagNinja.Avalonia.Startup;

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

            // Logging first: the shared start-up steps log from their first line.
            AvaloniaStartup.ConfigureLogging();

            MainViewModel viewModel = new();
            UiServices.Host = new AvaloniaUiHost(mainViewModel: viewModel);

            MainWindow window = new(viewModel: viewModel, themeService: themeService);
            desktop.MainWindow = window;

            // The window is shown first and the (slower) start-up runs behind it, so the app never looks hung.
            string folderArgument = desktop.Args?.FirstOrDefault();
            window.Opened += (_,
                              _) => _ = window.StartAsync(folderToLaunchIn: folderArgument);

            // A second launch passes its folder here: bring the window to the front and open it.
            SingleInstance.StartServer(onMessage: folder => UiThread.Post(action: () => window.BringToFrontAndOpen(folder: folder)));
        }

        base.OnFrameworkInitializationCompleted();
    }
}
