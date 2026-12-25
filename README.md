# Shoebox

A fast photo viewer and library for Windows, in the spirit of Google's old Picasa.

- **Library:** watches your folders, groups photos by folder, month or day, with stars, albums, tags and a duplicate finder
- **Search:** file and folder names, dates, cameras, tags, and colors (`color:blue`)
- **Viewer:** smooth zoom and pan, filmstrip, info panel, slideshow
- **Editing:** one-click fix, crop, straighten, adjustments and effects. Your file is untouched until you save over it, and a backup is kept
- **Collage and export:** resize, convert, and strip location data

## Build

Needs 64-bit Windows 10 or 11 with .NET Framework 4.8. The compiler is already part of Windows.

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
```

This creates `Shoebox.exe` and the per-user installer `ShoeboxSetup.exe`. The builds are not code-signed, so Smart App Control blocks them when it is on.

## Test

`build.ps1 -Test` builds `build\ShoeboxTest.exe`. Run it with `--test <output folder> <photo folder>`, and set `SHOEBOX_DATA` and `SHOEBOX_OUT` to scratch folders first. The checks expect a specific set of sample photos, which is not included here.

Video, HEIC and camera RAW support depends on the codecs installed in Windows and has not been tested yet.
