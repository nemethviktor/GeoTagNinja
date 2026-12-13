# Tag audit

What each metadata tag GeoTagNinja reads or writes is, according to the standards and to what ExifTool actually does, and where
the app deviated. Checked with **ExifTool 13.68** (the newest at the time; the bundled one is older) on throwaway copies of a
JPEG, using the app's own flags (`-charset utf8 ... -charset iptc=utf8`, `-ignoreMinorErrors`, arguments from an UTF-8 argument
file, print conversion on, `CoordFormat=%+.6f`). Sources: the ExifTool tag tables (exiftool.org/TagNames: GPS, IPTC, XMP, EXIF),
EXIF 2.31/2.32 (CIPA DC-008), IPTC-IIM 4.2, the IPTC Photo Metadata Standard 2025.1.

Where the attributes and their tags are mapped: `GeoTagNinja.Core/Model/SourcesAndAttributes.cs` (`InAttributes` are read, in order
of preference; `OutAttributes` are written). Calculated attributes (`Coordinates`, `DestCoordinates`, the date shifts,
`RemoveAllGPS`, `GUID`, `Folder`) have no tag of their own and are checked through the tags they produce.

## Result in one list

Fixed:

1. **IPTC text was stored double-encoded and untagged.** With the app's flags, non-ASCII IPTC text ("Zürich") was written as the
   bytes of "ZÃ¼rich" with no `IPTC:CodedCharacterSet`, so no other program could read it. Now `-IPTC:CodedCharacterSet=UTF8` is
   written with IPTC text (`IptcWriteRules`). Adding the tag to a file the app wrote before also repairs it (ExifTool re-reads
   the old text with the legacy Latin-1 reading, which is exactly what the double-encoded bytes are).
2. **IPTC fields were longer than the standard allows.** `-ignoreMinorErrors` makes ExifTool write over-long IPTC values instead
   of truncating them (City 40 characters, Category "Landscape" were stored whole). IPTC text is now cut to the IIM byte limit
   (City 32, Category 3, Caption 2000, ...), at a character boundary; XMP keeps the full text.
3. **Altitude** (see the changelog): the Ref was ignored on read, not written for XMP, and a bare `Ref=1` is read by ExifTool as
   "above". Also the signed value was written once more at the end of the write loop (ExifTool drops the sign, so the file was
   right, but it is now the magnitude only).
4. **OffsetTime went to the wrong EXIF tags.** `OffsetTime` is the offset of `ModifyDate`, which is not written; the offset of
   `CreateDate` (DateTimeDigitized) is `OffsetTimeDigitized`. It is now written to `OffsetTimeOriginal` and `OffsetTimeDigitized`
   (a real Nikon file has +09:00 / +09:00 / +00:00 in the three, so they differ in practice).
5. **Image direction box** allowed 360; EXIF says 0.00 to 359.99.

Listed, not changed (debatable):

- `Rating`: `EXIF:Rating` (Microsoft tag 0x4746) is written without `RatingPercent`; Windows may show the old value. XMP:Rating is right.
- `LensSpec` reads three different things (`XMP:LensInfo` is the spec, `EXIF:LensModel` the name, `Composite:Lens` a computed
  text) in that order, so the same field means different things per file; a Nikon NEF has none of the three (its lens is in
  `MakerNotes:Lens`).
- `GPSHPositioningError` is held as text; EXIF defines it as a rational (metres). Round trip is fine.
- `GPSSpeedRef`: ExifTool does not accept the letters `K`/`M`/`N` (it wants `km/h`, `mph`, `knots`). The app only passes through
  the text it read, so it is unaffected.
- XMP dates are written without a time zone (valid XMP; the offset lives in the EXIF offset tags).

## Per group

| Group | Attributes | Verdict | Evidence |
| --- | --- | --- | --- |
| Tag names | all 98 written and 122 read tags | OK | every written tag name accepted by ExifTool 13.68; read names resolve |
| Coordinates | GPSLatitude/Longitude (+Ref, Dest*) | OK | EXIF is unsigned magnitude + Ref (`South`/`West` text works); XMP and Composite are signed; 6 decimals survive; the reader takes the sign from the Ref (`T2M_GPSLatLong`) |
| Altitude | GPSAltitude, GPSAltitudeRef | fixed | see above; EXIF `rational64u` + Ref `int8u`; Ref text must be `Above/Below Sea Level` |
| Direction | GPSImgDirection(+Ref) | OK, form range fixed | Ref `T`/`M` accepted; XMP Ref is written by the same code path |
| Other GPS | GPSSpeed(+Ref), GPSDOP, GPSHPositioningError | OK | round trip fine (EXIF and XMP) |
| Dates | TakenDate, CreateDate | OK | `YYYY:mm:dd HH:MM:SS` accepted by EXIF and XMP; the XMP date has no zone |
| Offsets | OffsetTime | fixed | see 4 |
| Place names | City, State, Country, CountryCode, Sublocation | fixed (1, 2) | IPTC and XMP-photoshop/iptcCore both written; `CountryCode` as a three-letter code is valid in both (IPTC: "two or three letter code") |
| Text | ObjectName, Caption, Headline, Instructions, Category, Byline, BylineTitle, Credit, Source, CaptionWriter, Copyright | fixed (1, 2) | EXIF/IPTC/XMP all round-trip; lang-alt XMP (Title, Description, Rights) reads back as plain text |
| Artist, SourceURL | | OK | `EXIF:Artist` + `XMP-tiff:Artist`; `XMP-xmpRights:WebStatement` |
| Keywords | IPTCKeywords, SupplementalCategories, XMLSubjects | fixed (2) | repeated assignments give a list; IPTC items cut to 64 / 32 bytes |
| Creator contact | CreatorAddress ... CreatorURL | OK (names only) | all eight `XMP-iptcCore` flattened names are accepted; not round-tripped value by value |
| Rating | Rating | debatable | see list |
| Camera (read only) | Make, Model, ExposureTime, FNumber, FocalLength, 35 mm, ISO, Lens | OK, Lens debatable | read on a real NEF and JPEG; values parse (`72.0 mm`, `1/100`) |
| Video | QuickTime Keys/UserData GPSCoordinates, XMP text | OK | checked on an ffmpeg-made MP4: `lat, lon, alt` with negative values is accepted by both atoms and ExifTool reads it back as an unsigned altitude plus `Composite:GPSAltitudeRef` (so the Ref-aware altitude read gets the sign right for videos too); removal clears both atoms; XMP title/city/rating/keywords round-trip with non-ASCII text |

## Re-running the check

Download ExifTool from SourceForge (`exiftool-<ver>_64.zip`; the exiftool.org link 404s), write a value with the app's flags from an
argument file (not the command line: on Windows the command line mangles non-ASCII text), read it back with `-a -s -G1`, and for
IPTC compare the raw bytes with `-b ... | od -c`. Expected UTF-8 "ü" is `303 274`; `303 203 302 274` is the double-encoding.
