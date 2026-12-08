using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Styling;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace GeoTagNinja.Avalonia.Themes;

/// <summary>
///     Registry of the themes and the one place that applies them. Replaces the WinForms <c>ThemeHelper</c>.
///     <para>
///         To add a theme: (1) optionally add a <c>Themes/&lt;Name&gt;.axaml</c> dictionary that redefines some of the
///         <c>Brush.*</c> keys under <c>ThemeDictionaries</c> for its base variant, (2) add one
///         <see cref="ThemeDefinition" /> line to <see cref="Themes" />. Nothing else changes.
///     </para>
/// </summary>
public sealed class ThemeService
{
    /// <summary>The id used when nothing is stored, or the stored id is no longer registered.</summary>
    public const string DefaultThemeId = "system";

    private readonly Application _application;
    private readonly IThemePreferenceStore _store;
    private ResourceInclude _currentOverride;

    public ThemeService(Application application, IThemePreferenceStore store)
    {
        _application = application;
        _store = store;
    }

    /// <summary>All selectable themes, in picker order.</summary>
    public static IReadOnlyList<ThemeDefinition> Themes { get; } =
    [
        new ThemeDefinition(Id: DefaultThemeId, DisplayName: "Follow Windows", Variant: ThemeVariant.Default),
        new ThemeDefinition(Id: "light", DisplayName: "Light", Variant: ThemeVariant.Light),
        new ThemeDefinition(Id: "dark", DisplayName: "Dark", Variant: ThemeVariant.Dark)
    ];

    /// <summary>The theme that is applied right now.</summary>
    public ThemeDefinition Current { get; private set; } = Themes[0];

    /// <summary>Raised after a theme was applied.</summary>
    public event EventHandler ThemeChanged;

    /// <summary>Applies the stored theme (or the default). Call once at start-up.</summary>
    public void ApplyStored()
    {
        Apply(themeId: _store.Load());
    }

    /// <summary>Applies a theme by id and stores the choice. An unknown id falls back to the default.</summary>
    public void Apply(string themeId)
    {
        ThemeDefinition theme = Themes.FirstOrDefault(predicate: t => t.Id == themeId) ?? Themes[0];

        IList<IResourceProvider> merged = _application.Resources.MergedDictionaries;
        if (_currentOverride != null)
        {
            _ = merged.Remove(item: _currentOverride);
            _currentOverride = null;
        }

        if (theme.OverrideDictionaryUri != null)
        {
            _currentOverride = new ResourceInclude(baseUri: null) { Source = new Uri(uriString: theme.OverrideDictionaryUri) };
            merged.Add(item: _currentOverride);
        }

        _application.RequestedThemeVariant = theme.Variant;
        Current = theme;
        _store.Save(themeId: theme.Id);
        ThemeChanged?.Invoke(sender: this, e: EventArgs.Empty);
    }
}

/// <summary>Where the chosen theme id is kept.</summary>
public interface IThemePreferenceStore
{
    /// <summary>The stored id, or null when nothing was stored yet.</summary>
    string Load();

    void Save(string themeId);
}

/// <summary>
///     Keeps the theme id in a one-line text file in <c>%APPDATA%\GeoTagNinja</c>. Temporary: it moves into the shared
///     SQLite settings once the Avalonia start-up opens that database.
/// </summary>
public sealed class FileThemePreferenceStore : IThemePreferenceStore
{
    private static string FilePath => Path.Combine(
        path1: Environment.GetFolderPath(folder: Environment.SpecialFolder.ApplicationData),
        path2: "GeoTagNinja",
        path3: "avalonia-theme.txt");

    public string Load()
    {
        try
        {
            return File.Exists(path: FilePath) ? File.ReadAllText(path: FilePath).Trim() : null;
        }
        catch (IOException)
        {
            return null;
        }
    }

    public void Save(string themeId)
    {
        try
        {
            _ = Directory.CreateDirectory(path: Path.GetDirectoryName(path: FilePath));
            File.WriteAllText(path: FilePath, contents: themeId);
        }
        catch (IOException)
        {
            // A theme that isn't remembered is not worth an error box.
        }
    }
}
