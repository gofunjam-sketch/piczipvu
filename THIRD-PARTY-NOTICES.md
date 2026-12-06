# Third-Party Notices

PicZipVu itself is licensed under the terms in [`LICENSE`](LICENSE).
This file lists the third-party software that PicZipVu uses or redistributes, and the notices their licenses require.

> **Draft.** Versions below match `PicZipVu/PicZipVu.csproj`. Re-check this file whenever a package is added or upgraded.
> The in-app About dialog shows a shorter version of these notices (`MainWindow.GetOpenSourceLicenseNoticeText`); keep the two consistent.

---

## 1. Direct dependencies (NuGet)

### Magick.NET-Q8-AnyCPU 14.16.0

- License: Apache License 2.0 (`Apache-2.0`)
- Copyright: Copyright 2013-2026 Dirk Lemstra
- Source: https://github.com/dlemstra/Magick.NET
- Use: decoding and converting images (WebP, AVIF, and others), resizing, tag removal.

Licensed under the Apache License, Version 2.0 (the "License"); you may not use this software except in compliance with the License. You may obtain a copy of the License at http://www.apache.org/licenses/LICENSE-2.0. Unless required by applicable law or agreed to in writing, software distributed under the License is distributed on an "AS IS" BASIS, WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.

### SharpCompress 0.50.4

- License: MIT
- Copyright: Copyright (c) 2025 Adam Hathcock
- Source: https://github.com/adamhathcock/sharpcompress
- Use: reading ZIP, CBZ, RAR, CBR archives.

> **UnRAR restriction.** SharpCompress includes a port of the UnRAR library. It is used here only to read and extract archives.
> The UnRAR license forbids using it to develop a RAR-compatible compressor, so PicZipVu never creates or modifies RAR archives.

---

## 2. Components bundled inside Magick.NET

The native library shipped with Magick.NET (`Magick.Native`) is built from ImageMagick and the libraries below. They are redistributed with PicZipVu.

### ImageMagick 7.1.2-29

- License: ImageMagick License (https://imagemagick.org/license/), Apache-2.0 style
- Copyright: ImageMagick Studio LLC
- The license requires a copy of the license text and clear attribution to ImageMagick Studio LLC in any redistribution. The full text is in the `Notice.txt` file of the Magick.NET package (see section 4).

### Bundled libraries

All of these are compiled into the single native library `Magick.Native-Q8-x64.dll`; PicZipVu does not link to them directly.
Versions and license texts are from the Magick.NET 14.16.0 `Notice.txt`, which ships with the app (see section 4). Where a license is shown as a family name, the exact version is in `Notice.txt`.

| Library | Version | Purpose | License |
|---|---|---|---|
| libheif | 1.23.1 | HEIF/AVIF container | LGPL (3.0 text in Notice.txt) |
| libde265 | 1.1.1 | HEVC decoding | LGPL (3.0 text in Notice.txt) |
| liblqr | 0.4.2 | content-aware resize | LGPL-3.0 |
| libraw | 0.22.2 | camera RAW | LGPL-2.1 |
| glib | 2.64.3 | SVG/text rendering | LGPL-2.1 |
| gdk-pixbuf | 2.44.7 | SVG/text rendering | LGPL-2.1 |
| pango | 1.45.3 | text layout | LGPL-2.0 |
| librsvg | 2.40.20 | SVG | LGPL-2.0 |
| libcroco | 0.6.13 | CSS parsing | LGPL-2.0 |
| cairo | 1.18.4 | 2D graphics | MPL-1.1 (Notice.txt text) |
| aom | 3.14.1 | AV1 | BSD-2-Clause + AOMedia patent license |
| openh264 | 2.6.0 | H.264 | BSD-2-Clause |
| libjxl | 0.12.0 | JPEG XL | BSD-3-Clause |

The remaining libraries (brotli, bzip2, libffi, fontconfig, freetype, fribidi, harfbuzz, highway, imath, libjpeg-turbo, lcms, lzma, openexr, openjpeg, openjph, pixman, libpng, raqm, libtiff, libwebp, libxml2, libzip, zlib) are under permissive licenses; their texts are in `Notice.txt`.

**Source for the LGPL libraries.** They are built into `Magick.Native-Q8-x64.dll` by the Magick.Native project: https://github.com/dlemstra/Magick.Native.
PicZipVu's own source is public, so the DLL can be replaced by changing the Magick.NET package version and rebuilding.

---

## 3. Points to verify before a public or Store release

- **LGPL 3.0 and MSIX.** libheif, libde265 and liblqr are LGPL-3.0, which asks that users of consumer products can install a modified library. An MSIX package is signed and read-only, so the DLL cannot be swapped in place; users would have to rebuild from the public source and sideload. Whether this is enough is not settled here.
- **Patents.** PicZipVu lists only `.webp` and `.avif` as images, so HEVC (HEIC) is not used in normal operation. But Magick detects formats by content, and the HEVC decoder (libde265) is inside the DLL, so a renamed HEIC file can still decode. HEVC is covered by patent pools (e.g. Access Advance) in many countries, and the open-source license of libde265 does not include a patent license. AV1 (AVIF) is covered by the royalty-free AOMedia patent license, but third-party pools (e.g. Sisvel) and some claims exist. Patents are national rights, so exposure depends on the countries where the app is distributed.
- **Microsoft Store.** Check the Store's policy on bundled third-party notices and open-source licenses.

This file is a working draft, not legal advice.

---

## 4. Where the full license texts are

The Magick.NET NuGet package contains `Notice.txt` (about 400 KB) with the complete license texts of ImageMagick and every bundled library.
The build copies it, and this file, into the `licenses` folder next to `PicZipVu.exe` (and into the MSIX):

- `licenses\Magick.NET-Notice.txt`
- `licenses\THIRD-PARTY-NOTICES.md`

The Magick.NET version is set once in `PicZipVu.csproj` (`MagickNetVersion`); the notice path follows it.
