# PicZipVu

**English** | [한국어](README.ko.md)

A Windows image viewer that browses images inside folders and ZIP files without extracting them.
Built with C# / WPF / .NET 8.0.

## Features

- **Folders and archives** — Open images from regular folders and ZIP files the same way. Press `[` / `]` to jump between sibling folders and archives. Reads ZIP/CBZ, and RAR/CBR read-only.
- **Keyboard-driven viewer** — Fit / Fit Height / Fit Width / Actual size, zoom, slideshow, full screen, two-page mode. Shortcuts are configurable.
- **Many formats** — WebP, AVIF and more via Magick.NET.
- **Metadata overlays** — Press `T` / `W` / `X` in the viewer to show PNG text chunks, WD14 tags and EXIF. Press `Tab` to show the file name and resolution.
- **File list tools** (right-click menu)
  - **Resize Image** — resize the selected images
  - **Convert Image** — convert to PNG or JPG
  - **Remove All Tags** — strip WD14 tags, PNG text and EXIF in one step (for removing the prompts embedded in AI-generated images)
  - Save in place (overwrite), to a sub-folder, or to another folder.
- **Workspaces** — save work spaces and settings.
- **Drag and drop** — drop a folder or file onto the window to open it.

## Requirements

- Windows 10 / 11 (x64)
- .NET 8.0 Runtime (unless using a self-contained build)

## Build

Requires Visual Studio 2022 or later, or the .NET 8 SDK.

```powershell
dotnet build PicZipVu.sln -c Release
dotnet test PicZipVu.Tests
```

`verify.bat` in the repository root runs the full build and the tests in one step.

### Local MSIX install

Run from an elevated (Administrator) PowerShell. It builds the MSIX, self-signs it, removes any existing install, and installs the new one.

```powershell
.\buildlocal.ps1
```

Because the existing package is removed first, the packaged app's settings may be deleted with it.

## Tech stack

- C# (.NET 8.0), WPF
- [Magick.NET](https://github.com/dlemstra/Magick.NET) (Q8, AnyCPU) — image decoding and conversion
- [SharpCompress](https://github.com/adamhathcock/sharpcompress) — archive reading
- MSTest — unit tests

## License

See [`LICENSE`](LICENSE) and the third-party notices in [`THIRD-PARTY-NOTICES.md`](THIRD-PARTY-NOTICES.md).
