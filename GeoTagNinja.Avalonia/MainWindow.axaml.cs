using Avalonia.Controls;
using GeoTagNinja.Avalonia.Themes;
using System;

namespace GeoTagNinja.Avalonia;

public partial class MainWindow : Window
{
    private readonly ThemeService _themeService;

    public MainWindow() : this(themeService: null)
    {
    }

    public MainWindow(ThemeService themeService)
    {
        _themeService = themeService;
        InitializeComponent();

        if (_themeService == null)
        {
            return;
        }

        ThemePicker.ItemsSource = ThemeService.Themes;
        ThemePicker.DisplayMemberBinding = new global::Avalonia.Data.Binding(path: nameof(ThemeDefinition.DisplayName));
        ThemePicker.SelectedItem = _themeService.Current;
        ThemePicker.SelectionChanged += (_, _) =>
        {
            if (ThemePicker.SelectedItem is ThemeDefinition theme && theme != _themeService.Current)
            {
                _themeService.Apply(themeId: theme.Id);
            }
        };
    }
}
