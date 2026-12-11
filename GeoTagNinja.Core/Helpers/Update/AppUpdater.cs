using GeoTagNinja.Helpers.Startup;
using Newtonsoft.Json.Linq;
using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;

namespace GeoTagNinja.Helpers.Update;

/// <summary>A newer GeoTagNinja that the last online check found (the contents of <c>updateJsonData.json</c>).</summary>
internal sealed class UpdateOffer
{
    internal UpdateOffer(Version version,
                         Uri downloadUrl)
    {
        Version = version;
        DownloadUrl = downloadUrl;
    }

    /// <summary>The offered version (the build is what counts).</summary>
    internal Version Version { get; }

    /// <summary>Where the installer (<c>GeoTagNinja_Setup.msi</c>) is downloaded from.</summary>
    internal Uri DownloadUrl { get; }
}

/// <summary>
///     The self-update without WinForms (it replaces AutoUpdater.NET): reads the manifest the online check wrote,
///     decides whether it is newer than the running build, downloads the installer and starts it. No UI in here; the
///     question to the user and the progress window belong to the app.
/// </summary>
/// <remarks>
///     <see cref="APIVersionCheckers" /> writes <c>updateJsonData.json</c> (<c>version</c>, <c>url</c>, <c>changelog</c>)
///     after asking GitHub for the latest release. Only the build number is compared, as everywhere else in the
///     update code. The download must be HTTPS and, once down, must look like an MSI before it is run.
/// </remarks>
internal static class AppUpdater
{
    /// <summary>The first bytes of every OLE compound file, which is what an MSI is.</summary>
    private static readonly byte[] OleSignature = [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1];

    /// <summary>The version of the running app (the entry assembly, whose version the installer stamps).</summary>
    internal static Version InstalledVersion =>
        (Assembly.GetEntryAssembly() ?? Assembly.GetExecutingAssembly()).GetName().Version ?? new Version(major: 0, minor: 0);

    /// <summary>The manifest file in the user data folder.</summary>
    internal static string ManifestPath => Path.Combine(path1: HelperVariables.UserDataFolderPath, path2: "updateJsonData.json");

    /// <summary>
    ///     Reads a manifest. Null when it is not usable (not JSON, no version, no HTTPS download address).
    /// </summary>
    internal static UpdateOffer ParseOffer(string json)
    {
        try
        {
            JObject root = JObject.Parse(json: json);
            if (!Version.TryParse(input: (string)root["version"], result: out Version version) ||
                !Uri.TryCreate(uriString: (string)root["url"], uriKind: UriKind.Absolute, result: out Uri url) ||
                url.Scheme != Uri.UriSchemeHttps)
            {
                return null;
            }

            return new UpdateOffer(version: version, downloadUrl: url);
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>Whether an offered build is newer than the installed one.</summary>
    internal static bool IsNewer(int installedBuild,
                                 int offeredBuild)
    {
        return offeredBuild > installedBuild;
    }

    /// <summary>
    ///     The pending offer if the manifest holds a build newer than the running one; null if not, or if there is no
    ///     (usable) manifest.
    /// </summary>
    internal static UpdateOffer ReadPendingOffer()
    {
        try
        {
            if (!File.Exists(path: ManifestPath))
            {
                return null;
            }

            UpdateOffer offer = ParseOffer(json: File.ReadAllText(path: ManifestPath));
            return offer != null && IsNewer(installedBuild: InstalledVersion.Build, offeredBuild: offer.Version.Build)
                ? offer
                : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>True when the file starts like an MSI (so an HTML error page saved under that name is not run).</summary>
    internal static bool LooksLikeMsi(string path)
    {
        try
        {
            byte[] head = new byte[OleSignature.Length];
            using FileStream stream = File.OpenRead(path: path);
            return stream.Read(buffer: head, offset: 0, count: head.Length) == head.Length &&
                   head.AsSpan().SequenceEqual(other: OleSignature);
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>
    ///     Downloads the installer to the temp folder and checks it. Returns the path; throws when the download fails
    ///     or what came down is not an MSI (the partial file is removed).
    /// </summary>
    /// <param name="offer">The release to fetch.</param>
    /// <param name="progress">Fraction done (0 to 1); not reported when the size is unknown.</param>
    /// <param name="cancellationToken">Cancels the download.</param>
    internal static async Task<string> DownloadAsync(UpdateOffer offer,
                                                     IProgress<double> progress,
                                                     CancellationToken cancellationToken)
    {
        string path = Path.Combine(path1: Path.GetTempPath(),
            path2: $"GeoTagNinja_Setup_{offer.Version.Build.ToString(provider: CultureInfo.InvariantCulture)}.msi");
        try
        {
            using HttpClient client = new() { Timeout = TimeSpan.FromMinutes(value: 10) };
            using HttpResponseMessage response = await client.GetAsync(requestUri: offer.DownloadUrl,
                completionOption: HttpCompletionOption.ResponseHeadersRead, cancellationToken: cancellationToken);
            _ = response.EnsureSuccessStatusCode();
            long? total = response.Content.Headers.ContentLength;
            await using Stream source = await response.Content.ReadAsStreamAsync(cancellationToken: cancellationToken);
            await using (FileStream target = new(path: path, mode: FileMode.Create, access: FileAccess.Write))
            {
                byte[] buffer = new byte[81920];
                long done = 0;
                int read;
                while ((read = await source.ReadAsync(buffer: buffer, cancellationToken: cancellationToken)) > 0)
                {
                    await target.WriteAsync(buffer: buffer.AsMemory(start: 0, length: read), cancellationToken: cancellationToken);
                    done += read;
                    if (total is > 0)
                    {
                        progress?.Report(value: (double)done / total.Value);
                    }
                }
            }

            if (!LooksLikeMsi(path: path))
            {
                throw new InvalidDataException(message: "The downloaded file is not a Windows installer.");
            }

            return path;
        }
        catch
        {
            TryDelete(path: path);
            throw;
        }
    }

    /// <summary>Starts the downloaded installer (it asks the user what it needs, and replaces this install).</summary>
    internal static void StartInstaller(string msiPath)
    {
        _ = Process.Start(startInfo: new ProcessStartInfo { FileName = msiPath, UseShellExecute = true });
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path: path);
        }
        catch
        {
            // nothing: it is in the temp folder
        }
    }
}
