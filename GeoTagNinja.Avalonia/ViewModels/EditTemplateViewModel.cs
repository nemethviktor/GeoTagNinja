using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GeoTagNinja.Avalonia.Services;
using GeoTagNinja.Helpers.Data;
using GeoTagNinja.Helpers.Exif;
using GeoTagNinja.Helpers.UI;
using GeoTagNinja.Model;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace GeoTagNinja.Avalonia.ViewModels;

/// <summary>What the template dialog asks for besides the ticks.</summary>
public enum TemplateNameMode
{
    /// <summary>No name: the values come from an image.</summary>
    None,

    /// <summary>A name to save under, typed or picked from the existing templates.</summary>
    Save,

    /// <summary>An existing template to load, picked from a list.</summary>
    Load
}

/// <summary>One line of the template dialog: a group of values with a tick.</summary>
public sealed partial class TemplateItemViewModel : ObservableObject
{
    internal TemplateItemViewModel(TemplateGroup group,
                                   string text,
                                   bool isChecked)
    {
        Group = group;
        Text = text;
        _isChecked = isChecked;
    }

    internal TemplateGroup Group { get; }

    /// <summary>"Caption: preview of the value".</summary>
    public string Text { get; }

    /// <summary>Whether the group is used.</summary>
    [ObservableProperty]
    private bool _isChecked;
}

/// <summary>
///     The small dialog behind the Edit dialog's "Save as Template", "Load from Template" and "Load from Image":
///     optionally a template name, and what the template or image holds with a tick against each item to use. It only
///     collects choices; the caller saves or applies them.
/// </summary>
public sealed partial class EditTemplateViewModel : ObservableObject
{
    private readonly TemplateNameMode _mode;
    private IReadOnlyDictionary<SourcesAndAttributes.ElementAttribute, string> _values;

    internal EditTemplateViewModel(TemplateNameMode mode,
                                   string title,
                                   IReadOnlyDictionary<SourcesAndAttributes.ElementAttribute, string> values)
    {
        _mode = mode;
        _values = values;
        Title = title;
        foreach (string name in EditTemplates.Names())
        {
            Names.Add(item: name);
        }

        if (mode == TemplateNameMode.Load)
        {
            if (Names.Count > 0)
            {
                TemplateName = Names[0];
            }
            else
            {
                FillItems();
            }
        }
        else
        {
            FillItems();
        }
    }

    public string Title { get; }

    public bool ShowName => _mode != TemplateNameMode.None;

    public bool IsSaveMode => _mode == TemplateNameMode.Save;

    public bool IsLoadMode => _mode == TemplateNameMode.Load;

    public string NameCaption { get; } = Caption(key: "lbl_TemplateName", fallback: "Template:");

    public string IncludeCaption { get; } = Caption(key: "lbl_TemplateInclude", fallback: "Use these:");

    public string DeleteCaption { get; } = Caption(key: "btn_TemplateDelete", fallback: "Delete");

    public string OkCaption { get; } = Caption(key: "btn_Generic_OK", fallback: "OK");

    public string CancelCaption { get; } = Caption(key: "btn_Generic_Cancel", fallback: "Cancel");

    /// <summary>The templates that exist.</summary>
    public ObservableCollection<string> Names { get; } = [];

    /// <summary>The name chosen or typed (empty when no name is asked for).</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(DeleteCommand))]
    private string _templateName = string.Empty;

    /// <summary>The items on offer.</summary>
    public ObservableCollection<TemplateItemViewModel> Items { get; } = [];

    /// <summary>The values the dialog is showing: those of the picked template, or the ones it was given.</summary>
    internal IReadOnlyDictionary<SourcesAndAttributes.ElementAttribute, string> Values => _values;

    /// <summary>The groups that are ticked.</summary>
    internal List<TemplateGroup> TickedGroups => Items.Where(predicate: item => item.IsChecked).Select(selector: item => item.Group).ToList();

    /// <summary>True when OK means something: something is ticked (or, saving, there is a name to save under).</summary>
    public bool CanOk => Items.Any(predicate: item => item.IsChecked) && (_mode != TemplateNameMode.Save || TemplateName.Trim().Length > 0);

    partial void OnTemplateNameChanged(string value)
    {
        if (_mode == TemplateNameMode.Load)
        {
            _values = EditTemplateGroups.FromNamed(named: EditTemplates.Read(templateName: value ?? string.Empty));
            FillItems();
        }

        OnPropertyChanged(propertyName: nameof(CanOk));
    }

    private void FillItems()
    {
        foreach (TemplateItemViewModel old in Items)
        {
            old.PropertyChanged -= OnItemChanged;
        }

        Items.Clear();
        foreach (TemplateGroup group in EditTemplateGroups.GroupsWithValues(values: _values))
        {
            string caption = Caption(key: group.Key, fallback: group.English);
            TemplateItemViewModel item = new(group: group, text: $"{caption}: {EditTemplateGroups.Preview(group: group, values: _values)}", isChecked: group.CheckedByDefault);
            item.PropertyChanged += OnItemChanged;
            Items.Add(item: item);
        }

        OnPropertyChanged(propertyName: nameof(CanOk));
    }

    private void OnItemChanged(object sender,
                               System.ComponentModel.PropertyChangedEventArgs e)
    {
        OnPropertyChanged(propertyName: nameof(CanOk));
    }

    private bool CanDelete()
    {
        return _mode == TemplateNameMode.Load && !string.IsNullOrEmpty(value: TemplateName);
    }

    /// <summary>Deletes the chosen template after asking.</summary>
    [RelayCommand(CanExecute = nameof(CanDelete))]
    private void Delete()
    {
        string name = TemplateName;
        if (UiServices.ShowMessageBoxWithResult(message: string.Format(format: Message(key: "mbx_FrmEditTemplateDialog_QuestionDeleteTemplate", fallback: "Delete the template '{0}'?"), arg0: name),
                buttons: UiMessageButtons.YesNo, icon: UiMessageIcon.Question) != UiDialogResult.Yes)
        {
            return;
        }

        EditTemplates.Delete(templateName: name);
        Names.Remove(item: name);
        TemplateName = Names.Count > 0 ? Names[0] : string.Empty;
        if (Names.Count == 0)
        {
            _values = new Dictionary<SourcesAndAttributes.ElementAttribute, string>();
            FillItems();
        }
    }

    /// <summary>
    ///     OK: checks the choice (saving over an existing template asks first).
    /// </summary>
    /// <returns>True when the dialog may close with the choice.</returns>
    internal bool TryAccept()
    {
        if (!CanOk)
        {
            return false;
        }

        if (_mode == TemplateNameMode.Save && Names.Contains(value: TemplateName.Trim(), comparer: StringComparer.OrdinalIgnoreCase))
        {
            return UiServices.ShowMessageBoxWithResult(message: string.Format(format: Message(key: "mbx_FrmEditTemplateDialog_QuestionOverwriteTemplate", fallback: "A template called '{0}' already exists. Replace it?"), arg0: TemplateName.Trim()),
                       buttons: UiMessageButtons.YesNo, icon: UiMessageIcon.Question) == UiDialogResult.Yes;
        }

        return true;
    }

    private static string Caption(string key,
                                  string fallback)
    {
        return EditFieldViewModel.LocalisedOr(controlName: key, type: key.StartsWith(value: "btn_", comparisonType: StringComparison.Ordinal) ? HelperControlAndMessageBoxHandling.FakeControlTypes.Button : HelperControlAndMessageBoxHandling.FakeControlTypes.Label, fallback: fallback);
    }

    private static string Message(string key,
                                  string fallback)
    {
        string text = HelperControlAndMessageBoxHandling.ReturnControlText(controlName: key, fakeControlType: HelperControlAndMessageBoxHandling.FakeControlTypes.MessageBox);
        return string.IsNullOrWhiteSpace(value: text) || text == key ? fallback : text;
    }
}
