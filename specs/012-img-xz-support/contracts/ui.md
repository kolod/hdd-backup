# Contract: UI changes

No new screen, no new control. Only what an xz image changes in the existing ones.

## Pickers (input)

`Dialog_ImageFilter_Open` (Restore tab, Image tab, Files tab) is one entry, "Disk images", that now
matches `*.img;*.img.gz;*.img.xz;*.gz;*.xz`, plus "All files". The output dialogs
(`Dialog_ShrinkFilter`, the Backup tab's save dialog) are **unchanged**: raw and gzip only.

## Image tab

| Element | xz image selected |
|---------|-------------------|
| Image information | format line shows "xz-compressed" (`ImageFormat_Xz`); file size, size after decompression (exact when the index is readable), partitions, checksum state as for gzip |
| Format selector (Raw/Gzip) | defaults to **Uncompressed**: a conversion target different from the source; xz is not in the list |
| "Same as the image" | produces `disk.img` (the content name, `.xz` removed) next to the source; never an xz file |
| Create image | converts to the chosen format; sidecars `disk.img.sha256` (content) and for gzip output `disk.img.gz.sha256` as today |
| Verify / calculate checksums | file checksum file is `disk.img.xz.sha256`, content checksum file is `disk.img.sha256` |
| Shrink | accepted like for gzip; output raw or gzip |

## Restore tab

An xz image is accepted like a gzip one. The pre-check "image larger than the target" uses the exact
decompressed size from the index when present.

## Files tab

Selecting an xz image shows the existing "compressed images cannot be browsed, convert first"
message (same text for gzip and xz). Edit is refused with the existing "compressed" reason.

## Errors (new texts, six languages)

| Code | English text |
|------|--------------|
| `TruncatedImage` | The image file is incomplete: it ends before the compressed data does. Download it again. |
| `NotXzImage` | The file is not a valid xz file. |
| `UnsupportedCompression` | The compressed image uses a setting this program does not read (an unsupported filter, a very large dictionary or an unknown check type). The exact setting is in the details. |
| `CorruptImage` (existing) | unchanged text; the position is shown as for other read errors |

## New strings

`ImageFormat_Xz`, `Error_TruncatedImage`, `Error_NotXzImage`, `Error_UnsupportedCompression`, and the
changed `Dialog_ImageFilter_Open` (six languages each).
