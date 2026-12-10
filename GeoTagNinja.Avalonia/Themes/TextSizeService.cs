using Avalonia;
using GeoTagNinja.Helpers.UI;
using System;

namespace GeoTagNinja.Avalonia.Themes;

/// <summary>
///     Applies the chosen text size (Small, Medium, Large; see <see cref="TextSizeScale" />). It writes the
///     <c>FontSize.*</c> and <c>Metric.*</c> keys into the application resources, and every style and view reads them as
///     <c>DynamicResource</c>, so a change shows at once in every open window and any new text that uses those keys
///     follows too. Windows display scaling is applied by Avalonia on top, so it is respected without any code here.
///     <para>
///         Keys: <c>FontSize.Body</c>, <c>FontSize.Heading</c>, <c>FontSize.SubHeading</c>, <c>FontSize.Tab</c>,
///         <c>Metric.RowHeight</c>, <c>Metric.ControlHeight</c>, <c>Metric.TabHeight</c>, <c>Metric.DialogTabHeight</c>, <c>Metric.IconGlyph</c>.
///         The defaults (Medium) are also declared in <c>App.axaml</c> so the designer works.
///     </para>
/// </summary>
public sealed class TextSizeService
{
    private readonly Application _application;
    private readonly ITextSizePreferenceStore _store;

    public TextSizeService(Application application,
                           ITextSizePreferenceStore store)
    {
        _application = application;
        _store = store;
        Instance = this;
    }

    /// <summary>The running service, so a dialog can reach it without every window passing it on.</summary>
    public static TextSizeService Instance { get; private set; }

    /// <summary>The step that is applied right now.</summary>
    public TextSizeStep Current { get; private set; } = TextSizeScale.Find(id: TextSizeScale.DefaultId);

    /// <summary>Raised after a size was applied.</summary>
    public event EventHandler Changed;

    /// <summary>Applies the stored size (or Medium). Call once, after the settings database has been opened (the Medium defaults in App.axaml apply until then).</summary>
    public void ApplyStored()
    {
        Apply(id: _store.Load(), save: false);
    }

    /// <summary>Applies a size by id and stores the choice. An unknown id falls back to Medium.</summary>
    public void Apply(string id,
                      bool save = true)
    {
        TextSizeStep step = TextSizeScale.Find(id: id);
        TextSizes sizes = TextSizeScale.SizesFor(step: step);

        Set(key: "FontSize.Body", value: sizes.Body);
        Set(key: "FontSize.Heading", value: sizes.Heading);
        Set(key: "FontSize.SubHeading", value: sizes.SubHeading);
        Set(key: "FontSize.Tab", value: sizes.Tab);
        Set(key: "Metric.RowHeight", value: sizes.RowHeight);
        Set(key: "Metric.ControlHeight", value: sizes.ControlHeight);
        Set(key: "Metric.TabHeight", value: sizes.TabHeight);
        Set(key: "Metric.DialogTabHeight", value: sizes.DialogTabHeight);
        Set(key: "Metric.IconGlyph", value: sizes.IconGlyph);
        // The theme's own controls read this key for their text.
        Set(key: "ControlContentThemeFontSize", value: sizes.Body);

        Current = step;
        if (save)
        {
            _store.Save(id: step.Id);
        }

        Changed?.Invoke(sender: this, e: EventArgs.Empty);
    }

    private void Set(string key,
                     double value)
    {
        _application.Resources[key] = value;
    }
}

/// <summary>Where the chosen text size id is kept.</summary>
public interface ITextSizePreferenceStore
{
    /// <summary>The stored id, or null when nothing was stored yet.</summary>
    string Load();

    void Save(string id);
}
