using GeoTagNinja.Avalonia.ViewModels;
using GeoTagNinja.Helpers.UI;

namespace GeoTagNinja.Avalonia.Themes;

/// <summary>
///     The localised names of the themes and text sizes shown in the pickers. The records carry English names (the
///     fallback); the language files hold <c>lbl_Theme_{id}</c> and <c>lbl_TextSize_{id}</c>.
/// </summary>
internal static class LocalisedChoiceNames
{
    /// <summary>The name of a theme in the app's language.</summary>
    internal static string Theme(ThemeDefinition theme)
    {
        return EditFieldViewModel.LocalisedOr(controlName: $"lbl_Theme_{theme.Id}", type: HelperControlAndMessageBoxHandling.FakeControlTypes.Label, fallback: theme.DisplayName);
    }

    /// <summary>The name of a text size in the app's language.</summary>
    internal static string TextSize(TextSizeStep step)
    {
        return EditFieldViewModel.LocalisedOr(controlName: $"lbl_TextSize_{step.Id}", type: HelperControlAndMessageBoxHandling.FakeControlTypes.Label, fallback: step.DisplayName);
    }
}
