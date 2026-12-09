using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;

namespace GeoTagNinja.Avalonia.ViewModels;

/// <summary>
///     An observable list that can replace its whole content with one change notification. Re-ordering thousands of
///     rows one move at a time makes the grid redo its layout for each; one reset makes it do so once.
/// </summary>
/// <typeparam name="T">The item type.</typeparam>
public sealed class BulkObservableCollection<T> : ObservableCollection<T>
{
    /// <summary>Replaces the content with these items, raising a single Reset.</summary>
    public void ReplaceAll(IEnumerable<T> items)
    {
        List<T> copy = [.. items]; // items may be a view over this collection
        Items.Clear();
        foreach (T item in copy)
        {
            Items.Add(item: item);
        }

        OnPropertyChanged(e: new PropertyChangedEventArgs(propertyName: nameof(Count)));
        OnPropertyChanged(e: new PropertyChangedEventArgs(propertyName: "Item[]"));
        OnCollectionChanged(e: new NotifyCollectionChangedEventArgs(action: NotifyCollectionChangedAction.Reset));
    }
}
