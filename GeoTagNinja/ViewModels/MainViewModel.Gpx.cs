using GeoTagNinja.Helpers;
using GeoTagNinja.Helpers.Exif;
using GeoTagNinja.Helpers.Startup;
using GeoTagNinja.Model;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace GeoTagNinja.ViewModels;

/// <summary>The Import/Export GPX part of the main view model: carries out what the dialog asked for.</summary>
public sealed partial class MainViewModel
{
    /// <summary>
    ///     A fresh dialog model, knowing the folder the list shows (for "import from the current folder"). The saved import
    ///     defaults are read into the settings first (the dialog is the only place that needs them).
    /// </summary>
    internal async Task<GpxImportExportViewModel> NewGpxViewModelAsync()
    {
        await AppStartup.AppStartupApplyDefaults(settingTabPage: "tpg_ImportExport_Import", actuallyRunningAtStartup: false);
        return new GpxImportExportViewModel(currentFolder: IsCollectionMode ? null : FolderPath);
    }

    /// <summary>
    ///     Import: matches the track to the selected photos (the review and the question "apply?" come from
    ///     <see cref="Helpers.UI.UiServices.ConfirmTrackImport" />), then selects every file as WinForms did, so the result
    ///     can be saved. Export: writes the selected photos' positions as a GPX or KML track.
    /// </summary>
    internal async Task RunGpxRequestAsync(GpxDialogRequest request)
    {
        IsBusy = true;
        try
        {
            if (request.Export)
            {
                List<string> files = GetSelectedElements()
                                    .Where(predicate: element => element.Type == DirectoryElement.ElementType.File && File.Exists(path: element.FileNameWithPath))
                                    .Select(selector: element => element.FileNameWithPath)
                                    .ToList();

                // the format follows the extension of the chosen file: .kml -> KML track, anything else -> GPX
                if (KmlExportOptions.IsKmlPath(outFilePath: request.SaveTrackTo))
                {
                    KmlExportOptions.GenerateFMTFile(includeAltitude: request.IncludeAltitude, exportFileFMTTimeBasis: request.TimeStampType);
                }
                else
                {
                    GpxExportOptions.GenerateFMTFile(includeAltitude: request.IncludeAltitude, exportFileFMTTimeBasis: request.TimeStampType);
                }

                await WriteTrackDataToTrackFile.ExifWriteTrackDataToTrackFile(fileList: files, outFilePath: request.SaveTrackTo);
                return;
            }

            List<DateTime> overlayDates = [];
            TrackOverlaySetting overlay;
            if (!request.LoadTrackOntoMap)
            {
                overlay = TrackOverlaySetting.DoNotOverlay;
            }
            else if (!request.OverlaySelectedDatesOnly)
            {
                overlay = TrackOverlaySetting.OverlayForAllDates;
            }
            else
            {
                overlay = TrackOverlaySetting.OverlayForOverlappingDates;
                overlayDates = SelectedTakenDateRange();
            }

            await ReadTrackFile.ExifGetTrackSyncData(
                trackFileLocationType: request.TrackFileLocationType,
                trackFileLocationVal: request.TrackFileLocationVal,
                compareTZAgainst: request.CompareAgainst,
                TZVal: request.TimeZoneOffset,
                GeoMaxIntSecs: request.MaxInterpolationSeconds,
                GeoMaxExtSecs: request.MaxExtrapolationSeconds,
                doNotReverseGeoCode: request.DoNotReverseGeocode,
                getTrackDataOverlay: overlay,
                overlayDateList: overlayDates,
                timeShiftSeconds: request.TimeShiftSeconds);
            SelectAllFiles();
        }
        finally
        {
            // ExifTool's per-file "Processing: ..." text would otherwise stay in the status bar for good.
            StatusText = FilesStatus();
            IsBusy = false;
        }
    }

    /// <summary>
    ///     The first day and the last moment of the selected photos' taken dates (as the two-item list the track overlay
    ///     expects), or an empty list when none has a date.
    /// </summary>
    private List<DateTime> SelectedTakenDateRange()
    {
        DateTime min = DateTime.MaxValue;
        DateTime max = DateTime.MinValue;
        foreach (DirectoryElement element in GetSelectedElements())
        {
            DateTime? taken = element.GetAttributeValue<DateTime>(
                attribute: SourcesAndAttributes.ElementAttribute.TakenDate,
                version: element.GetMaxAttributeVersion(attribute: SourcesAndAttributes.ElementAttribute.TakenDate),
                notFoundValue: null);
            if (taken.HasValue)
            {
                min = taken.Value < min ? taken.Value.Date : min;
                max = taken.Value > max ? taken.Value : max;
            }
        }

        return max == DateTime.MinValue ? [] : [min, max];
    }
}
