using Avalonia.Controls;
using Avalonia.Platform.Storage;
using GeoTagNinja.Helpers.Exif;
using GeoTagNinja.Helpers.Data;
using GeoTagNinja.Helpers.UI;
using GeoTagNinja.Avalonia.Services;
using System.Threading.Tasks;
using Avalonia.VisualTree;
using GeoTagNinja.Model;
using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using GeoTagNinja.Avalonia.ViewModels;

namespace GeoTagNinja.Avalonia.Views;

/// <summary>
///     The "Edit file data" dialog: tabs of fields for the selected files, edited one file at a time. All logic is in
///     <see cref="EditFileViewModel" />; this class only wires the buttons. Closing any other way than OK counts as Cancel.
/// </summary>
public partial class EditFileDataWindow : Window
{
    private readonly EditFileViewModel _viewModel;
    private bool _committed;

    public EditFileDataWindow()
    {
        InitializeComponent();
        HelpWindow.Attach(window: this, topicId: "edit-files");
    }

    internal EditFileDataWindow(EditFileViewModel viewModel) : this()
    {
        _viewModel = viewModel;
        DataContext = viewModel;
        string title = HelperControlAndMessageBoxHandling.ReturnControlText(
            controlName: "FrmEditFileData", fakeControlType: HelperControlAndMessageBoxHandling.FakeControlTypes.Form);
        Title = string.IsNullOrWhiteSpace(value: title) ? "Edit file data" : title;
        // Ctrl+V anywhere: a latitude/longitude pair on the clipboard fills both boxes (anything else pastes as usual).
        AddHandler(routedEvent: KeyDownEvent, handler: OnWindowKeyDown, routes: RoutingStrategies.Tunnel);
        // Wait cursor while a web lookup runs.
        viewModel.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(EditFileViewModel.IsBusy))
            {
                Cursor = viewModel.IsBusy ? new global::Avalonia.Input.Cursor(cursorType: global::Avalonia.Input.StandardCursorType.Wait) : global::Avalonia.Input.Cursor.Default;
            }
        };
        Closing += (_, _) =>
        {
            if (!_committed)
            {
                _viewModel.Cancel(); // the window was closed (Esc, close button): drop the edits
            }
        };
    }

    private void OnOkClick(object sender,
                           RoutedEventArgs e)
    {
        if (_viewModel.Commit())
        {
            _committed = true;
            Close();
        }
    }

    private void OnCancelClick(object sender,
                               RoutedEventArgs e)
    {
        Close();
    }

    private void OnNextClick(object sender,
                             RoutedEventArgs e)
    {
        _viewModel.SelectNext();
    }

    /// <summary>
    ///     Enter is OK, except where it means something else: in a number box, a date or time picker, an editable
    ///     drop-down, a button, a list or a several-line text box it is for that control (WinForms switched its accept
    ///     button off there).
    /// </summary>
    private void OkOnEnter(KeyEventArgs e)
    {
        if (e.Key != Key.Enter || e.KeyModifiers != KeyModifiers.None || e.Handled)
        {
            return;
        }

        if (TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is global::Avalonia.Visual visual &&
            (visual.FindAncestorOfType<NumericUpDown>(includeSelf: true) != null ||
             visual.FindAncestorOfType<CalendarDatePicker>(includeSelf: true) != null ||
             visual.FindAncestorOfType<TimePicker>(includeSelf: true) != null ||
             visual.FindAncestorOfType<ComboBox>(includeSelf: true) is { IsEditable: true } or { IsDropDownOpen: true } ||
             visual.FindAncestorOfType<ComboBoxItem>(includeSelf: true) != null ||
             visual.FindAncestorOfType<Button>(includeSelf: true) != null ||
             visual.FindAncestorOfType<ListBox>(includeSelf: true) != null ||
             visual.FindAncestorOfType<TextBox>(includeSelf: true) is { AcceptsReturn: true }))
        {
            return;
        }

        e.Handled = true;
        OnOkClick(sender: this, e: new RoutedEventArgs());
    }

    private async void OnWindowKeyDown(object sender,
                                       KeyEventArgs e)
    {
        OkOnEnter(e: e);
        if (e.Key == Key.V && e.KeyModifiers == KeyModifiers.Control && Clipboard != null)
        {
            string text = await ClipboardExtensions.TryGetTextAsync(clipboard: Clipboard);
            _ = _viewModel?.PasteCoordinates(clipboardText: text);
        }
    }

    /// <summary>The selection of the file list changed: the view model needs all selected files (Remove geo data acts on them).</summary>
    private void OnFilesSelectionChanged(object sender,
                                         SelectionChangedEventArgs e)
    {
        if (sender is ListBox list && _viewModel != null)
        {
            _viewModel.SetSelectedIndices(indices: list.Selection.SelectedIndexes);
        }
    }

    private void OnSexagesimalLostFocus(object sender,
                                        RoutedEventArgs e)
    {
        (sender as Control)?.DataContext.AsField()?.CommitSexagesimal();
    }

    private void OnSexagesimalKeyDown(object sender,
                                      KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            (sender as Control)?.DataContext.AsField()?.CommitSexagesimal();
        }
    }

    /// <summary>
    ///     Leaving a location field re-matches the place-name keywords to the new location (not on every keystroke, so a
    ///     half-typed name is never taken for a keyword).
    /// </summary>
    private void OnTabLostFocus(object sender,
                                RoutedEventArgs e)
    {
        if (e.Source is Control { DataContext: EditFieldViewModel field } && EditFileViewModel.IsLocationField(field: field))
        {
            _viewModel.SyncKeywords();
        }
    }

    /// <summary>"Paste What": picks values of the file shown to copy onto the other files being edited.</summary>
    private async void OnPasteWhatClick(object sender,
                                        RoutedEventArgs e)
    {
        if (_viewModel.CurrentFile == null)
        {
            return;
        }

        PasteWhatViewModel model = _viewModel.NewPasteWhat();
        if (await new PasteWhatWindow(viewModel: model).ShowDialog<bool>(owner: this))
        {
            _viewModel.PasteWhat(choice: model);
        }
    }

    /// <summary>"Load from Template": picks a saved template and its groups, and puts them on the file shown.</summary>
    private async void OnLoadFromTemplateClick(object sender,
                                               RoutedEventArgs e)
    {
        if (_viewModel.CurrentFile == null)
        {
            return;
        }

        EditTemplateViewModel model = new(mode: TemplateNameMode.Load, title: EditFileViewModel.ButtonTitle(key: "btn_LoadFromTemplate"),
            values: new System.Collections.Generic.Dictionary<GeoTagNinja.Model.SourcesAndAttributes.ElementAttribute, string>());
        if (await new EditTemplateWindow(viewModel: model).ShowDialog<bool>(owner: this))
        {
            _viewModel.ApplyTemplateValues(values: model.Values, groups: model.TickedGroups);
        }
    }

    /// <summary>"Load from Image": reads another file and puts chosen values of it on the file shown.</summary>
    private async void OnLoadFromImageClick(object sender,
                                            RoutedEventArgs e)
    {
        if (_viewModel.CurrentFile == null)
        {
            return;
        }

        string title = EditFileViewModel.ButtonTitle(key: "btn_LoadFromImage");
        System.Collections.Generic.IReadOnlyList<IStorageFile> picked = await StorageProvider.OpenFilePickerAsync(
            options: new FilePickerOpenOptions { Title = title, AllowMultiple = false });
        string path = picked.Count > 0 ? picked[0].TryGetLocalPath() : null;
        if (path == null)
        {
            return;
        }

        System.Collections.Generic.Dictionary<GeoTagNinja.Model.SourcesAndAttributes.ElementAttribute, string> values;
        try
        {
            values = await Task.Run(function: () => EditTemplateGroups.ReadFromImage(path: path));
        }
        catch (System.Exception ex)
        {
            NLog.LogManager.GetCurrentClassLogger().Error(exception: ex, message: $"Load from Image failed for '{path}'");
            values = [];
        }

        if (values.Count == 0)
        {
            UiServices.ShowMessageBox(message: HelperControlAndMessageBoxHandling.ReturnControlText(controlName: "mbx_FrmEditFileData_InfoImageHasNothingToLoad", fakeControlType: HelperControlAndMessageBoxHandling.FakeControlTypes.MessageBox) is { Length: > 0 } text && text != "mbx_FrmEditFileData_InfoImageHasNothingToLoad"
                ? text
                : "That file has nothing this form can load.", icon: UiMessageIcon.Information);
            return;
        }

        EditTemplateViewModel model = new(mode: TemplateNameMode.None, title: System.IO.Path.GetFileName(path: path), values: values);
        if (await new EditTemplateWindow(viewModel: model).ShowDialog<bool>(owner: this))
        {
            _viewModel.ApplyTemplateValues(values: values, groups: model.TickedGroups);
        }
    }

    /// <summary>"Save as Template": stores chosen values of the file shown under a name.</summary>
    private async void OnSaveAsTemplateClick(object sender,
                                             RoutedEventArgs e)
    {
        if (_viewModel.CurrentFile == null)
        {
            return;
        }

        System.Collections.Generic.Dictionary<GeoTagNinja.Model.SourcesAndAttributes.ElementAttribute, string> values = _viewModel.CurrentValues();
        EditTemplateViewModel model = new(mode: TemplateNameMode.Save, title: EditFileViewModel.ButtonTitle(key: "btn_SaveAsTemplate"), values: values);
        if (!await new EditTemplateWindow(viewModel: model).ShowDialog<bool>(owner: this))
        {
            return;
        }

        if (!EditTemplates.Write(templateName: model.TemplateName.Trim(),
                values: EditTemplateGroups.ToNamed(values: EditTemplateGroups.Chosen(values: values, groups: model.TickedGroups))))
        {
            UiServices.ShowMessageBox(message: EditFieldViewModel.LocalisedOr(controlName: "mbx_FrmEditFileData_ErrorTemplateNotSaved", type: HelperControlAndMessageBoxHandling.FakeControlTypes.MessageBox, fallback: "The template could not be saved."), icon: UiMessageIcon.Error);
        }
    }

    /// <summary>Enter in a list's entry box adds the item to the list instead of pressing OK.</summary>
    private void OnListEntryKeyDown(object sender,
                                    KeyEventArgs e)
    {
        if (e.Key == Key.Enter && sender is ComboBox { DataContext: EditFieldViewModel field } combo)
        {
            field.AddEntry(text: combo.Text ?? string.Empty);
            combo.Text = string.Empty;
            e.Handled = true;
        }
    }

    /// <summary>Delete in a list removes the selected items.</summary>
    private void OnListKeyDown(object sender,
                               KeyEventArgs e)
    {
        if (e.Key == Key.Delete && sender is ListBox { DataContext: EditFieldViewModel field } list)
        {
            field.RemoveItems(toRemove: list.SelectedItems?.OfType<string>().ToList() ?? []);
            e.Handled = true;
        }
    }

    /// <summary>The "..." button of a field: shows its menu (insert from, copy to, recent values).</summary>
    private void OnMoreClick(object sender,
                             RoutedEventArgs e)
    {
        if (sender is Button { DataContext: EditFieldViewModel field } button && DataContext is EditFileViewModel owner)
        {
            ShowFieldMenu(owner: owner, field: field, anchor: button);
        }
    }

    /// <summary>The text selected in the box (or the items selected in the list) next to a "..." button.</summary>
    private static string SelectedTextNear(Control button)
    {
        global::Avalonia.Visual container = button.GetVisualParent();
        if (container == null)
        {
            return string.Empty;
        }

        // a list field keeps its list in the panel above the entry row
        global::Avalonia.Visual panel = container.GetVisualParent() ?? container;
        ListBox list = panel.GetVisualDescendants().OfType<ListBox>().FirstOrDefault();
        if (list != null)
        {
            return string.Join(separator: ", ", values: list.SelectedItems?.OfType<string>() ?? []);
        }

        return container.GetVisualDescendants().OfType<TextBox>().Select(selector: box => box.SelectedText).FirstOrDefault(predicate: text => !string.IsNullOrEmpty(value: text)) ?? string.Empty;
    }

    private static string MenuText(string key,
                                   string fallback)
    {
        return EditFieldViewModel.LocalisedOr(controlName: key, type: HelperControlAndMessageBoxHandling.FakeControlTypes.Label, fallback: fallback);
    }

    /// <summary>
    ///     Builds the menu of a free-text field like the WinForms one: Insert from, Copy to, Copy Selection to Categories or
    ///     Keywords, the most recently used values and Forget a Remembered Item.
    /// </summary>
    private static void ShowFieldMenu(EditFileViewModel owner,
                                      EditFieldViewModel field,
                                      Control anchor)
    {
        string current = owner.ValueOf(field: field);
        string selection = SelectedTextNear(button: anchor);
        MenuFlyout menu = new();

        MenuItem insertFrom = new() { Header = MenuText(key: "tmi_FieldMenu_InsertFrom", fallback: "Insert from") };
        MenuItem copyTo = new() { Header = MenuText(key: "tmi_FieldMenu_CopyTo", fallback: "Copy to") };
        foreach (EditFieldViewModel other in owner.MenuFields.Where(predicate: candidate => candidate != field))
        {
            EditFieldViewModel target = other;
            string caption = owner.MenuCaption(field: target);
            string otherValue = owner.ValueOf(field: target);
            MenuItem insert = new() { Header = caption, IsEnabled = otherValue.Length > 0 };
            insert.Click += (_, _) => owner.SetFieldValue(field: field, text: otherValue);
            insertFrom.Items.Add(insert);
            MenuItem copy = new() { Header = caption, IsEnabled = current.Length > 0 };
            copy.Click += (_, _) => owner.SetFieldValue(field: target, text: current);
            copyTo.Items.Add(copy);
        }

        menu.Items.Add(insertFrom);
        menu.Items.Add(new Separator());
        menu.Items.Add(copyTo);

        foreach ((SourcesAndAttributes.ElementAttribute attribute, string key, string english) in new[]
                 {
                     (SourcesAndAttributes.ElementAttribute.SupplementalCategories, "tmi_FieldMenu_CopySelectionToCategories", "Copy Selection to Categories"),
                     (SourcesAndAttributes.ElementAttribute.IPTCKeywords, "tmi_FieldMenu_CopySelectionToKeywords", "Copy Selection to Keywords")
                 })
        {
            EditFieldViewModel target = owner.FieldOf(attribute: attribute);
            MenuItem item = new() { Header = MenuText(key: key, fallback: english), IsEnabled = target != null && !string.IsNullOrWhiteSpace(value: selection) };
            item.Click += (_, _) => owner.SetFieldValue(field: target, text: selection);
            menu.Items.Add(item);
        }

        menu.Items.Add(new Separator());
        MenuItem recent = new() { Header = MenuText(key: "tmi_FieldMenu_MostRecentlyUsed", fallback: "Most Recently Used Items") };
        MenuItem forget = new() { Header = MenuText(key: "tmi_FieldMenu_ForgetRemembered", fallback: "Forget a Remembered Item") };
        string attributeName = SourcesAndAttributes.GetElementAttributesName(attributeToFind: field.Definition.Attribute);
        foreach (string value in FieldHistory.Read(attributeName: attributeName))
        {
            string captured = value;
            string shown = captured.Length > 60 ? captured[..57] + "..." : captured;
            MenuItem use = new() { Header = shown };
            use.Click += (_, _) => owner.SetFieldValue(field: field, text: captured);
            recent.Items.Add(use);
            MenuItem remove = new() { Header = shown };
            remove.Click += (_, _) =>
            {
                FieldHistory.Forget(attributeName: attributeName, value: captured);
                field.RefreshHistory();
            };
            forget.Items.Add(remove);
        }

        recent.IsEnabled = recent.Items.Count > 0;
        forget.IsEnabled = forget.Items.Count > 0;
        menu.Items.Add(recent);
        menu.Items.Add(forget);
        menu.ShowAt(anchor);
    }
}

file static class EditFieldContext
{
    internal static EditFieldViewModel AsField(this object context)
    {
        return context as EditFieldViewModel;
    }
}
