# Implementation Plan: Reading xz-Compressed Images (`*.img.xz`)

**Branch**: `012-img-xz-support` | **Date**: 2026-11-30 | **Spec**: [spec.md](spec.md)

**Input**: Feature specification from `/specs/012-img-xz-support/spec.md`

## Summary

Add `*.img.xz` as an **input-only** image format. The program reads xz exactly where it reads gzip
today (restore, information, checksums, conversion to raw or gzip, shrink) and never writes it.
Reading is done by a new decode-only xz reader in `HddBackup.Core/Compression` (container parser,
LZMA2/LZMA decoder, CRC-64), written in-house because the .NET Framework has no xz and the
constitution avoids third-party dependencies. All compressed reading already goes through
`ImageReader`, so the reader plugs in there; the 12 places that ask "is it gzip?" are split into
"compressed input" (now gzip or xz) and "gzip output" (unchanged). The xz index gives the exact
decompressed size, which makes the pre-restore size check and the progress bar exact. The
constitution was amended first (1.6.0) to allow xz as an input.

## Technical Context

**Language/Version**: C# 7.3, .NET Framework 4.8

**Primary Dependencies**: BCL only (`System.Security.Cryptography.SHA256` for the SHA-256 check type);
the project's `Partitioning/Crc32` for CRC-32; no new packages, no native code

**Storage**: nothing new. Sidecar names follow gzip: `disk.img.xz.sha256` (file),
`disk.img.sha256` (content)

**Testing**: xUnit; fixtures made by the reference `xz` (developer-only WSL step, committed output);
damaged/truncated variants generated in test code; restore/convert/verify/shrink through the existing
engine harness and fake devices; an opt-in speed/memory benchmark

**Target Platform**: Windows 7 SP1 – Windows 11, x86/x64 (32-bit process must work)

**Project Type**: desktop app (single WinForms executable; Core compiled in)

**Performance Goals**: ≥ 10 MB/s decompression (4 GiB in under 10 minutes needs ~7 MB/s), expected
25–60 MB/s; opening an xz image to show its information ≤ 2 s (reads the file's tail and the first
MiB)

**Constraints**: no uncompressed temporary file for restore or verify; dictionary ≤ 64 MiB (larger
refused with its size); executable growth < 100 KB (SC-005), total stays under 5 MB; a damaged,
truncated or unsupported file always ends in an error, never in a short "successful" image

**Scale/Scope**: ~900 new lines in 5 internal classes, ~120 changed lines in 12 existing places,
~5 new/changed strings × 6 languages, ~15 fixtures (2.4 MB in total, of which 2 MB is one Raspberry Pi like image), ~60 tests

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

Checked against constitution **1.6.0** (amended 2026-11-30 for this feature, before this plan).

| # | Principle | Pre-design | Post-design |
|---|-----------|------------|-------------|
| I | Data Safety First | ✅ restore rules unchanged: removable targets only, confirmation, lock/dismount, size refusal | ✅ the exact decompressed size from the index feeds the existing "image larger than target" refusal before any write (R-8); an integrity or truncation error stops the restore and reports the bytes written (contracts/xz-reader.md); no new write path, nothing is written for xz except by the existing restore/convert/shrink outputs |
| II | Faithful Imaging | ✅ amended: xz is input-only; outputs stay raw and gzip | ✅ restore streams the decompressed content to the device with no temporary file; every integrity value is verified (R-6); sidecar checksum names follow gzip |
| III | Portable & Compact | ✅ no third-party package, no native library | ✅ decoder is ~900 lines of own code; the executable stays one file and under 5 MB; no files outside the user-chosen paths |
| IV | Windows 7 – 11 | ✅ BCL only | ✅ no new Win32 API; works in a 32-bit process (64 MiB window cap, R-4) |
| V | English-First, Localized UI | ✅ | ✅ new texts (xz format name, three errors, picker filter) exist in all six languages; code and docs in English |
| VI | Test-Verified Disk I/O | ✅ | ✅ reader tested against reference-compressor output (single/many blocks, all checks, multi-stream, padding) and against damaged/truncated/unsupported files; round trip restore → compare; the Principle I rules touched (size refusal, no partial success) have tests |
| VII | Simplicity | ✅ amended: reading xz is the one exception to "other compression formats" | ✅ decode-only, LZMA2-only, no options, no new screen; the Files tab still does not open compressed images |

No violations; Complexity Tracking is empty.

## Project Structure

### Documentation (this feature)

```text
specs/012-img-xz-support/
├── plan.md              # This file
├── research.md          # Phase 0: decisions R-1 … R-13
├── data-model.md        # Phase 1: the xz layout read, internal types, validation rules
├── quickstart.md        # Phase 1: how to validate (automated and by hand)
├── contracts/
│   ├── xz-reader.md     # XzDecoderStream, XzIndex, ImageReader changes, format detection
│   └── ui.md            # what changes on the Image, Restore and Files tabs; new texts
├── checklists/
│   └── requirements.md  # spec quality checklist
└── tasks.md             # Phase 2 (/speckit-tasks)
```

### Source Code (repository root)

```text
src/HddBackup.Core/
├── Compression/                      # NEW
│   ├── XzDecoderStream.cs            # container parser, block loop, integrity checks, Stream API
│   ├── XzIndex.cs                    # exact uncompressed size from the file's tail
│   ├── Lzma2Decoder.cs               # chunk parser and window
│   ├── LzmaDecoder.cs                # range decoder and LZMA model
│   └── Crc64.cs                      # ECMA-182 (reflected)
├── Errors/ImagingException.cs        # + TruncatedImage, NotXzImage, UnsupportedCompression
├── Imaging/
│   ├── ImageDescriptor.cs            # + ImageFormat.Xz, IsXzPath, IsCompressedPath, magic, DataSize from index
│   ├── ImageReader.cs                # xz mode
│   ├── ImageHead.cs                  # head read for any compressed image
│   ├── ImagingEngine.cs              # "compressed source" vs "gzip output" (5 sites)
│   └── DestinationChecks.cs          # restore size check uses DataSize
├── Browsing/BrowseSource.cs          # compressed (either) → NeedsConversion
├── Editing/ImageEditSession.cs       # compressed (either) → Compressed refusal
└── Shrinking/
    ├── ShrinkPlan.cs, ShrinkPlanner.cs, ImageShrinker.cs   # SourceIsGzip → SourceIsCompressed

src/HddBackup.App/
├── Forms/ImageInfoText.cs, ImageTab.cs, RestoreTab.cs, FilesTab.cs, OperationPanel.cs, MainForm.cs   # see contracts/ui.md
└── Resources/Strings*.resx           # 6 files: ImageFormat_Xz, 3 errors, Dialog_ImageFilter_Open

tests/HddBackup.Core.Tests/
├── Compression/                      # NEW: decoder, index, CRC-64, damaged-file tests, speed (opt-in)
├── Imaging/Xz*Tests.cs               # NEW: restore, descriptor, convert, verify, error flow, no-output
├── Shrinking/…                       # + shrink from xz
└── Fixtures/xz/                      # NEW: the generated *.img.xz files and manifest.tsv (script: tests/fixtures/xz/make-xz-fixtures.sh)
```

**Structure Decision**: the existing single-solution layout; the reader is a new `Compression`
folder in Core (UI-independent, per Principle VI), consumed through `ImageReader`.

## Complexity Tracking

> Fill ONLY if Constitution Check has violations that must be justified

None. (The one constitution change, accepting xz as an input, was made as an amendment before
planning, not as a deviation.)
