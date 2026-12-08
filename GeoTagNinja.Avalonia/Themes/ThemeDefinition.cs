using Avalonia.Styling;

namespace GeoTagNinja.Avalonia.Themes;

/// <summary>
///     One selectable theme: which Avalonia theme variant it builds on, and optionally a resource dictionary that
///     overrides the semantic brushes of <c>Semantic.axaml</c> (see <see cref="ThemeService" />).
/// </summary>
/// <param name="Id">Stable id that is stored in the settings. Never change it once shipped.</param>
/// <param name="DisplayName">What the user sees in the theme picker.</param>
/// <param name="Variant">The base variant: <see cref="ThemeVariant.Default" /> follows Windows.</param>
/// <param name="OverrideDictionaryUri">
///     An <c>avares://</c> uri of a dictionary merged after <c>Semantic.axaml</c>, or null for the plain variant.
/// </param>
public sealed record ThemeDefinition(string Id, string DisplayName, ThemeVariant Variant, string OverrideDictionaryUri = null);
