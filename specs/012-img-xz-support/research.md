# Research: Reading xz-Compressed Images

Decisions that the plan rests on. Each has the alternatives that were rejected.

## R-1. Own decoder, no library

**Decision**: write a decode-only xz reader in the project (`HddBackup.Core/Compression`): container
parser (stream header, block headers, index, footer), LZMA2 chunk parser, LZMA decoder, CRC-64.
CRC-32 reuses `Partitioning/Crc32`, SHA-256 is the BCL's.

**Why**: the BCL has no xz or LZMA (only `GZipStream`/`DeflateStream`). Constitution Principle III
avoids third-party runtime dependencies, and the constitution's own wording forces a plan
justification for any exception.

**Rejected**: embedding a managed library (SharpCompress, XZ.NET): a package dependency, 300 KB+ of
code for a decode-only need, its own license notices in a single exe. P/Invoke `liblzma`: not on
Windows, native DLL breaks "one exe". Shelling out to `xz.exe`: not available on target machines.
Decompressing through the Windows Subsystem for Linux: not on Windows 7.

**Size**: ~900 lines (container 350, LZMA 450, CRC-64 30). Executable growth well under the
100 KB of SC-005.

**Source of truth for the format**: the xz file format specification (container) and the LZMA
specification (public domain). The code is written from the specifications, not copied from
GPL code.

## R-2. Forward-only stream, one choke point

**Decision**: `XzDecoderStream : Stream` is read-only and forward-only. `ImageReader` (the only
class every operation uses to read a compressed image) gets an xz mode next to its gzip mode. All of
restore, convert, verify, checksum calculation, and shrink work copy therefore get xz without each
growing its own code path.

**Why**: a survey of the repository shows the gzip dependence is in 12 places (listed in R-9) but
the *reading* of compressed data is in one: `ImageReader` (also used by `ImageHead.ReadTable` and
`ShrinkPlanner.GzipSampleDevice`). The sidecar checksums and "file hash" work off `HashingStream`
underneath, which an xz stream can sit on as it does for gzip.

**Rejected**: a random-access device over the xz file (decode on demand by block). Not needed:
every consumer reads front to back, and random access would need block-index seeking and caching.

## R-3. LZMA decoder shape and speed

**Decision**: classic LZMA decoding with the probability model in one `ushort[]`, the range decoder
as fields of the decoder class (not a struct passed by value), literal/match/rep decoding in one
method with local copies of hot fields, and the dictionary as a circular `byte[]` that is also the
source of output (the decoder fills it and `Read` copies out of it).

**Why**: managed LZMA decoding is dominated by the per-bit work; avoiding virtual calls and
allocations per symbol gives 25–60 MB/s on a current PC, enough for SC-002 (4 GiB under 10 minutes
needs about 7 MB/s). A benchmark test (opt-in, like the existing large-image tests) records the
speed so a regression shows.

**Rejected**: unsafe code and pointers (kept out: the project builds without `AllowUnsafeBlocks`
and the speed need is low).

## R-4. Dictionary limit and memory

**Decision**: accept dictionary sizes up to 64 MiB (`xz -9`, the largest preset). Larger →
`UnsupportedCompression` with the size in the detail. The window is allocated at the block's
declared dictionary size, but not larger than the block's declared uncompressed size when the
header has it.

**Why**: the images in common distribution use presets up to `-9e`. In a 32-bit process a 64 MiB
array is safe; 1.5 GiB (the format's maximum) is not.

**Rejected**: no limit (risks `OutOfMemoryException` in a 32-bit process, a crash instead of a clear
message); a lower limit such as 16 MiB (would refuse `xz -9` images).

## R-5. Filters

**Decision**: a block's filter chain must be exactly LZMA2 (id `0x21`). Any other chain (branch
converters, delta) → `UnsupportedCompression` naming the filter id. Reserved block-header flags and
unknown check types → `UnsupportedCompression`.

**Why**: disk images are not executables; the usual tools never add a BCJ filter to them.
Supporting it would add code with no user.

## R-6. Integrity checks

**Decision**: check types `None (0)`, `CRC32 (1)`, `CRC64 (4)`, `SHA-256 (10)` are verified per
block. Block-header CRC32, index CRC32, footer CRC32, and the footer/header flag agreement are
verified. The index records (unpadded size and uncompressed size per block) are compared with what
was decoded. Any mismatch → `CorruptImage` at the uncompressed position.

**Why**: Principle I forbids a damaged image reaching a card unnoticed. `xz` stores these values
anyway; checking them is the only way to know a download is whole before writing.

## R-7. Multi-block, multi-stream, padding

**Decision**: a file is a sequence of streams; stream padding (zero bytes, a multiple of 4) between
and after streams is skipped; anything else after the last stream is `CorruptImage`. Blocks are
decoded in order; a new block starts with fresh LZMA2 state (LZMA2 chunks reset the dictionary at
the first chunk of a block). Parallel compression (`xz -T`) writes many independent blocks and is the
common case for Raspberry Pi images.

## R-8. Exact uncompressed size from the index

**Decision**: `XzIndex.ReadUncompressedSize(Stream)` reads only the end of the file: the stream
footer, then the index, summing the records; for several streams it walks backwards stream by
stream. `ImageDescriptor.DataSize` and `ProgressSize` of an xz image are this exact value; when the
tail cannot be read the value is null (progress is then by file position, as gzip does without an
estimate).

**Why**: gzip stores the size only modulo 4 GiB, so for gzip the program estimates; xz stores it
exactly, so restore can refuse an image larger than the card before writing (FR-003) and progress
starts at a true percentage (FR-008).

## R-9. Where the code changes (survey result)

Compressed-input sites move from "is gzip" to "is compressed (gzip or xz)". Output sites stay gzip.

| Site | Today | Change |
|------|-------|--------|
| `ImageDescriptor` | `ImageFormat {Raw, Gzip}`, `IsGzipPath`, `HasGzipMagic`, `ContentName` strips `.gz`, sidecar rule `Format==Gzip` | add `ImageFormat.Xz`, `IsXzPath`, `IsCompressedPath`, magic detect, `ContentName` strips `.xz`, DataSize/ProgressSize from the index, content sidecar when `Format != Raw` |
| `ImageReader` | gzip mode with trailer search | xz mode over `XzDecoderStream`; `IsCompressed` |
| `ImageHead.ReadTable` | gzip magic → `ImageReader` head | compressed magic (either) |
| `ImagingEngine` lines 331, 582 (`IsGzipImage` of a *source*) | `Format == Gzip` | `Format != Raw` for "compressed source"; output flag stays gzip |
| `ImagingEngine` 656, 1019 (checksum save/compare) | `Format == Gzip` | `Format != Raw` |
| `ImagingEngine.ValidateConvert` 692 | `gzip == (Format == Gzip)` is "same format" | "same format" is `Format == (gzip ? Gzip : Raw)`; an xz source is never the same |
| `ImagingEngine.ShrinkShares` 880 | gzip source weights | compressed source |
| `ShrinkPlanner.OpenForAnalysis`, `SourceIsGzip` | gzip sample device | compressed source (`SourceIsCompressed`) |
| `ImageShrinker` 89 | work copy when `SourceIsGzip` | when `SourceIsCompressed` (copy is made by `ImageReader`) |
| `BrowseSource.OpenImage` 51 | gzip → `NeedsConversion` | compressed → `NeedsConversion` |
| `ImageEditSession.Open` 177 | gzip → `Compressed` refusal | compressed → refusal |
| `DestinationChecks` 69, 94 | `gzip` of the **output/ImagePath** | restore size check uses `DataSize`; output checks stay gzip-only |
| `OperationPanel` 228 | skip repair for gzip | skip for compressed |
| UI: `ImageInfoText`, `ImageTab` 306, 500, 541, `RestoreTab` 160, `FilesTab` 454, `MainForm` 339 | gzip/raw only | show `ImageFormat_Xz`; default conversion target of an xz source is **uncompressed**; input pickers list `*.img.xz`; output pickers unchanged |

## R-10. Errors

**Decision**: add `ErrorCode.TruncatedImage`, `ErrorCode.NotXzImage` and
`ErrorCode.UnsupportedCompression`; damaged data and failed integrity values use the existing
`CorruptImage`. All carry the uncompressed position (or file position for header problems). The UI
maps each to a localized text (6 languages).

**Why**: FR-006 requires three distinct user-visible outcomes (corrupt, incomplete, not xz) plus
unsupported (FR-007). Today gzip truncation also reports `CorruptImage`; xz is improved without
changing gzip messages.

## R-11. Test fixtures

**Decision**: small `.img.xz` fixtures produced by the reference `xz` (developer machines only, as
for the ext4 fixtures; WSL Debian has `xz` 5.8.1) in `tests/.../Fixtures/xz/` with a script
`make-xz-fixtures.sh`: the existing small ext4 test images re-compressed with `xz -6`, `xz -T4
--block-size` (many blocks), each `--check`, two streams concatenated, padded, plus an `--x86` filter
file and a `--lzma2=dict=128MiB` file for the refusal tests. Damaged/truncated variants are made in
test code from the bytes of a good fixture (flip one byte, cut at N), not stored.

**Why**: a reader written from a specification must be proven against the reference compressor;
independent generation is what keeps it honest (Principle VI, same idea as the `e2fsck` oracle).

## R-12. Performance and memory evidence

**Decision**: an opt-in benchmark test decompresses a generated 256 MiB, low-redundancy buffer and
asserts ≥ 10 MB/s (headroom over the 7 MB/s need) and that peak working set stays under the window
size plus a few MiB.

## R-13. Documentation and checklist

**Decision**: README states `*.img.xz` as input-only; the hardware checklist gets one row: restore a
real Raspberry Pi OS `.img.xz` to a card on Windows 7 SP1 and Windows 11, boot check.
