using CommunityToolkit.Mvvm.ComponentModel;
using GeoTagNinja.Avalonia.Services;
using GeoTagNinja.Helpers;
using GeoTagNinja.Helpers.Data;
using GeoTagNinja.Helpers.Geo;
using GeoTagNinja.Helpers.UI;
using GeoTagNinja.Model;
using System;
using System.Collections.ObjectModel;
using System.Linq;

namespace GeoTagNinja.Avalonia.ViewModels;

/// <summary>
///     The favourite locations on the main window: the drop-down under the map with its Save, Load and Manage buttons,
///     and the automatic assignment of favourites to photos as they are read. The Manage Favourites dialog itself is
///     <see cref="FavouritesViewModel" />.
/// </summary>
public sealed partial class MainViewModel
{
    /// <summary>The names in the favourites drop-down, in alphabetical order.</summary>
    public ObservableCollection<string> FavouriteNames { get; } = [];

    /// <summary>What the drop-down shows or the user typed: the name a Save will use, the favourite a Load will take.</summary>
    [ObservableProperty]
    private string _favouriteText = "";

    /// <summary>True while the drop-down is being refilled, so the refill is not taken for the user picking something.</summary>
    private bool _reloadingFavourites;

    /// <summary>Refills the drop-down from the favourites, keeping whatever is typed in it.</summary>
    internal void ReloadFavourites()
    {
        _reloadingFavourites = true;
        try
        {
            string typed = FavouriteText;
            FavouriteNames.Clear();
            foreach (string name in HelperVariables.Favourites.Select(selector: favourite => favourite.FavouriteName)
                                                   .OrderBy(keySelector: name => name, comparer: StringComparer.CurrentCultureIgnoreCase))
            {
                FavouriteNames.Add(item: name);
            }

            FavouriteText = typed;
        }
        finally
        {
            _reloadingFavourites = false;
        }
    }

    /// <summary>The user picked a favourite in the drop-down: the map goes there.</summary>
    internal void OnFavouritePicked()
    {
        if (_reloadingFavourites)
        {
            return;
        }

        Favourite favourite = Favourites.GetFavouriteByName(favouriteName: FavouriteText);
        if (favourite == null)
        {
            return; // just typing
        }

        if (!FavouriteMatcher.TryGetPosition(favourite: favourite, latitude: out double latitude, longitude: out double longitude))
        {
            Inform(key: "mbx_FrmMainApp_InfoFavouriteNotValid", fallback: "This favourite has no usable position.", icon: UiMessageIcon.Information);
            return;
        }

        Map.ShowPosition(latitude: latitude, longitude: longitude);
    }

    /// <summary>
    ///     The Save button: the first selected file's position and place names become the favourite named in the box
    ///     (a favourite of that name is updated, keeping its radius, auto-assign, snap, time zone and keywords).
    /// </summary>
    internal void SaveFavourite()
    {
        string name = FavouriteText?.Trim() ?? "";
        if (name.Length == 0)
        {
            Inform(key: "mbx_FrmMainApp_InfoFavouriteNameCannotBeBlank", fallback: "The favourite's name cannot be blank.", icon: UiMessageIcon.Warning);
            return;
        }

        DirectoryElement photo = FirstSelectedFile();
        if (photo == null)
        {
            Inform(key: "mbx_FrmMainApp_WarningNoItemSelected", fallback: "Please select a file first.", icon: UiMessageIcon.Warning);
            return;
        }

        Favourite favourite = FavouriteEditing.SaveFromPhoto(directoryElement: photo, name: name, existing: Favourites.GetFavouriteByName(favouriteName: name));
        if (favourite == null)
        {
            Inform(key: "mbx_FrmManageFavourites_WarningNoCoordinates", fallback: "The selected file has no coordinates, so there is no position to save.", icon: UiMessageIcon.Warning);
            return;
        }

        try
        {
            FavouriteEditing.Commit(live: HelperVariables.Favourites,
                working: HelperVariables.Favourites.Where(predicate: f => !string.Equals(a: f.FavouriteName, b: name, comparisonType: StringComparison.OrdinalIgnoreCase)).Append(element: favourite).ToList(),
                persist: Favourites.DataWriteSQLiteClearAndUpdateFavourites);
        }
        catch (Exception ex)
        {
            Inform(message: ex.Message, icon: UiMessageIcon.Error);
            return;
        }

        ReloadFavourites();
        Inform(key: "mbx_FrmMainApp_InfoFavouriteSaved", fallback: "The favourite has been saved.", icon: UiMessageIcon.Information);
    }

    /// <summary>The Load button: the favourite's position and place names are staged on the selected files (saved with Save).</summary>
    internal void LoadFavourite()
    {
        Favourite favourite = Favourites.GetFavouriteByName(favouriteName: FavouriteText);
        if (favourite == null)
        {
            Inform(key: "mbx_FrmMainApp_InfoFavouriteNotValid", fallback: "There is no favourite with that name.", icon: UiMessageIcon.Information);
            return;
        }

        DirectoryElement[] files = GetSelectedElements()
                                  .Where(predicate: element => element.Type == DirectoryElement.ElementType.File)
                                  .ToArray();
        if (files.Length == 0)
        {
            Inform(key: "mbx_FrmMainApp_WarningNoItemSelected", fallback: "Please select a file first.", icon: UiMessageIcon.Warning);
            return;
        }

        foreach (DirectoryElement file in files)
        {
            if (FavouriteEditing.ApplyToElement(favourite: favourite, directoryElement: file))
            {
                RefreshRow(directoryElement: file);
            }
        }

        Map.ShowSelection(files: files);
    }

    /// <summary>The first selected file (not a folder), or null.</summary>
    internal DirectoryElement FirstSelectedFile()
    {
        return GetSelectedElements().FirstOrDefault(predicate: element => element is { Type: DirectoryElement.ElementType.File });
    }

    /// <summary>
    ///     Stages the details of the auto-assign favourite whose area a photo lies in (see
    ///     <see cref="FavouriteAutoAssign" />) as the photo's metadata arrives. UI thread only. Nothing is written to the
    ///     file: the values are ordinary pending edits.
    /// </summary>
    private static void AutoAssignFavourites(DirectoryElement directoryElement)
    {
        if (HelperVariables.Favourites.Any(predicate: favourite => favourite.AutoAssign))
        {
            _ = FavouriteAutoAssign.TryApply(directoryElement: directoryElement, favourites: HelperVariables.Favourites);
        }
    }

    private static void Inform(string key,
                               string fallback,
                               UiMessageIcon icon)
    {
        Inform(message: Message(key: key, fallback: fallback), icon: icon);
    }

    private static void Inform(string message,
                               UiMessageIcon icon)
    {
        UiServices.ShowMessageBox(message: message, icon: icon, buttons: UiMessageButtons.OK);
    }
}
