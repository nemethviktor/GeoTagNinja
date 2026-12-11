using System;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using GeoTagNinja.Services;
using GeoTagNinja.Themes;
using GeoTagNinja.ViewModels;
using GeoTagNinja.Helpers.UI;
using GeoTagNinja.Startup;

namespace GeoTagNinja;

public class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
        WindowBackdrop.Register();
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            // The stored theme and text size live in the settings database, which is only open after start-up: until then
            // the defaults of App.axaml apply, and both are applied below, before the main window is shown.
            ThemeService themeService = new(application: this, store: new SqlitePreferenceStore(settingId: "avaloniaTheme", legacyFileName: "avalonia-theme.txt"));
            TextSizeService textSizeService = new(application: this, store: new SqlitePreferenceStore(settingId: "avaloniaTextSize", legacyFileName: "avalonia-textsize.txt"));

            // Logging first: the shared start-up steps log from their first line.
            StartupRunner.ConfigureLogging();

            MainViewModel viewModel = new();
            UiServices.Host = new UiHost(mainViewModel: viewModel);

            MainWindow window = new(viewModel: viewModel, themeService: themeService);

            // The splash screen is the first window, and the shared start-up runs behind it. The main window is created
            // (so a second launch can already reach it) but only shown once start-up is done and the splash has been up
            // for its minimum time. Until then nothing may close the app, hence the explicit shutdown mode.
            Views.SplashWindow splash = new();
            desktop.ShutdownMode = global::Avalonia.Controls.ShutdownMode.OnExplicitShutdown;
            desktop.MainWindow = splash;
            global::GeoTagNinja.Helpers.Startup.StartupArguments launch = global::GeoTagNinja.Helpers.Startup.StartupArguments.Parse(args: desktop.Args);
            splash.Opened += async (_,
                                    _) =>
            {
                Exception startupError = null;
                try
                {
                    await Task.Run(function: () => StartupRunner.RunAsync(progress: splash.SetProgress));
                }
                catch (Exception ex)
                {
                    startupError = ex;
                }

                if (startupError == null)
                {
                    themeService.ApplyStored();
                    textSizeService.ApplyStored();
                }

                await splash.WaitMinimumAsync();
                desktop.MainWindow = window;
                desktop.ShutdownMode = global::Avalonia.Controls.ShutdownMode.OnMainWindowClose;
                window.Show();
                splash.Close();
                await window.StartAsync(launch: launch, startupError: startupError);
            };

            // A second launch passes its folder or collection here: bring the window to the front and open it.
            SingleInstance.StartServer(onMessage: request => UiThread.Post(action: () => window.BringToFrontAndOpen(request: request)));
        }

        base.OnFrameworkInitializationCompleted();
    }
}
