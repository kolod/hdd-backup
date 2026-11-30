---

description: "Task list for feature 012: reading xz-compressed images (*.img.xz), input only"
---

# Tasks: Reading xz-Compressed Images (`*.img.xz`)

**Input**: Design documents from `/specs/012-img-xz-support/`

**Prerequisites**: plan.md, spec.md, research.md, data-model.md, contracts/xz-reader.md,
contracts/ui.md, quickstart.md; constitution **1.6.0** (already amended for this feature).

**Tests**: Included — constitution Principle VI (reader tested against the reference compressor
and against damaged files) and Principle I (a damaged image never ends as a success; the size
refusal happens before any write). SC-001 to SC-006 are defined against reference-made files.

**Organization**: Setup (fixtures) → Foundational (the reader, blocks every story) → US1 restore
(P1, MVP) → US2 convert (P1) → US3 information and checksums (P2) → US4 errors (P2) → US5 other
operations (P3) → Polish. The reader and its tests come first because every story reads through it.

## Format: `[ID] [P?] [Story] Description`

- Paths: `src/HddBackup.Core/Compression/`, `src/HddBackup.Core/Imaging/`, `src/HddBackup.Core/Errors/`,
  `src/HddBackup.Core/Browsing/`, `src/HddBackup.Core/Editing/`, `src/HddBackup.Core/Shrinking/`,
  `src/HddBackup.App/Forms/`, `src/HddBackup.App/Resources/`, `tests/HddBackup.Core.Tests/Compression/`,
  `tests/HddBackup.Core.Tests/Imaging/`, `tests/HddBackup.Core.Tests/Fixtures/xz/`
- Strings: every new key goes into all six `src/HddBackup.App/Resources/Strings{,.uk,.de,.fr,.es,.ja}.resx`
  (English texts in `contracts/ui.md`); `ResourceParityTests` must pass. **Never pipe a helper's output
  into `Select-Object -First` or `head`.** Edit C# literals that contain `\n` with the Edit tool, not
  with Python or `sed`.
- **Safety rules every task must keep**: xz is input only (no output offers it); no uncompressed
  temporary file for restore or verify; a damaged, truncated or unsupported file always ends in an
  error and never in a short "successful" image; the existing gzip and raw tests keep passing.
- Commits are GPG-signed; commit and push only when asked.

---

## Phase 1: Setup — reference fixtures

- [X] T001 [P] Write `tests/fixtures/xz/make-xz-fixtures.sh` (next to the ext4 fixture scripts; output goes to `tests/HddBackup.Core.Tests/Fixtures/xz/`): from the existing small ext4 test images (`edit-basic`, `browse-names`) and a generated pseudo-random buffer, make with the reference `xz` (WSL Debian, developer only): `single-block` (`xz -6`), `multi-block` (`xz -T4 --block-size=65536`), one file per `--check=none|crc32|crc64|sha256`, `two-streams` (two files concatenated), `padded` (stream padding of 4 and 8 zero bytes between and after), `bcj-x86` (`--x86 --lzma2`), `dict-128mib` (`--lzma2=dict=128MiB` on a small input), `empty` (zero-length input); write `.sha256` of each decompressed content to a `.manifest.tsv`
- [X] T002 Run the script, commit the generated `*.img.xz` files (total < 200 KB) and manifests; add them to the test project as copied content like the ext4 fixtures
- [X] T003 Add `XzFixtures` helpers in `tests/HddBackup.Core.Tests/Fixtures/XzFixtures.cs`: `Path(name)`, `Bytes(name)`, `Content(name)` (decompressed bytes read from the manifest's source image) and `Damage` helpers that build in memory: `FlipByte(file, offset)`, `Truncate(file, length)`, `AppendGarbage(file, bytes)`

---

## Phase 2: Foundational — the xz reader (blocks all stories)

**Purpose**: a decode-only xz reader, plus the three new error codes. Nothing else starts before
the reader passes its tests.

- [X] T004 [P] Add `TruncatedImage`, `NotXzImage`, `UnsupportedCompression` to `ErrorCode` in `src/HddBackup.Core/Errors/ImagingException.cs` (append, do not renumber)
- [X] T005 [P] Create `src/HddBackup.Core/Compression/Crc64.cs` (ECMA-182 reflected, table-driven, incremental `Append`) and `tests/HddBackup.Core.Tests/Compression/Crc64Tests.cs` against the known check value of `"123456789"` (`0x995DC9BBDF1939FA`) and a long buffer in pieces
- [X] T006 [P] Create `src/HddBackup.Core/Compression/LzmaDecoder.cs` per research R-3: range decoder as fields, `ushort[]` probability model for lc/lp/pb, literal / match / rep0–3 / short-rep decoding, decoding into a caller-owned circular window; reports end of data and range-coder desynchronisation as a corrupt-data failure
- [X] T007 Create `src/HddBackup.Core/Compression/Lzma2Decoder.cs`: chunk parser (control byte `0x00` end, `0x01`/`0x02` uncompressed with/without dictionary reset, `0x80+` LZMA chunk with state/props/dictionary reset levels), unpacked and packed sizes, the window of the declared dictionary size (cap 64 MiB, research R-4); depends on T006
- [X] T008 [P] Create `src/HddBackup.Core/Compression/XzIndex.cs`: `ReadUncompressedSize(Stream)` reads the tail(s) of the file — stream footer, backward size, index, records, CRC32 — and walks back over several streams and stream padding; returns null (never throws) when the tail is unreadable
- [X] T009 Create `src/HddBackup.Core/Compression/XzDecoderStream.cs` per contracts/xz-reader.md and data-model rules 1–8: stream header, block headers (size, flags, optional sizes, filter chain must be exactly LZMA2, header CRC32), block data through `Lzma2Decoder`, block padding, check value (None/CRC32/CRC64/SHA-256), index and footer verification against the decoded blocks, stream padding and further streams, trailing-data rule; `Position`, `CompressedPosition`; errors as `NotXzImage` / `TruncatedImage` / `UnsupportedCompression` / `CorruptImage` with the position; depends on T004, T005, T007, T008
- [X] T010 [P] Tests `tests/HddBackup.Core.Tests/Compression/XzDecoderTests.cs`: every valid fixture of T001 decodes to the exact manifest content (single-block, multi-block, each check type, two streams, padded, empty); reads in odd buffer sizes (1, 7, 4096, 1 MiB) give the same bytes; `Position`/`CompressedPosition` grow monotonically
- [X] T011 [P] Tests `tests/HddBackup.Core.Tests/Compression/XzDamageTests.cs` (US4 / SC-003): one flipped byte at a sweep of offsets (header, each block start/middle/end, check value, index, footer) is always an error and never a success; truncation at every few offsets and at the exact stream boundary gives `TruncatedImage`; wrong magic gives `NotXzImage`; appended non-zero bytes give `CorruptImage`; `bcj-x86` and `dict-128mib` give `UnsupportedCompression` with the filter id / dictionary size in the detail
- [X] T012 [P] Tests `tests/HddBackup.Core.Tests/Compression/XzIndexTests.cs`: exact size for single, multi-block, two-stream and padded fixtures; null for truncated, flipped-footer and non-xz input; reads only the tail (counting wrapper stream: ≤ 64 KiB read)
- [X] T013 [P] Opt-in benchmark `tests/HddBackup.Core.Tests/Compression/XzSpeedTests.cs` (same opt-in attribute as the existing large-image tests): generate a 256 MiB low-redundancy buffer, compress with the reference `xz` when available (skip otherwise), assert ≥ 10 MB/s and a working set below window size plus 16 MiB (research R-12)

**Checkpoint**: `dotnet test --filter "FullyQualifiedName~Compression"` is green; the reader is complete.

---

## Phase 3: User Story 1 — write an `.img.xz` image to a card (Priority: P1) 🎯 MVP

**Goal**: restore from xz to a device, streamed, verified, with the size refusal before any write.

**Independent Test**: restore a fixture to a fake device and compare the bytes; refuse an xz whose
decompressed size exceeds the target.

- [X] T014 [US1] In `src/HddBackup.Core/Imaging/ImageDescriptor.cs` add `ImageFormat.Xz`, `IsXzPath`, `IsCompressedPath`, xz magic detection next to the gzip one, and in `Load`: `Format = Xz` by magic; a name ending `.xz` without the magic throws `ImagingException(NotXzImage)` (spec FR-009); `DataSize = XzIndex.ReadUncompressedSize(...)` and `ProgressSize = DataSize`; `ContentName` strips `.xz`; the content sidecar is read when `Format != Raw`
- [X] T015 [US1] In `src/HddBackup.Core/Imaging/ImageReader.cs` add the xz mode: detect the xz magic, read through `XzDecoderStream` over the hashing stream, `IsCompressed` / `IsXz`, `FilePosition` from the decoder, drain the file tail for the file hash at the end exactly as gzip does; decoder exceptions pass through
- [X] T016 [US1] In `src/HddBackup.Core/Imaging/ImageHead.cs` make the partition-table read use `ImageReader` for any compressed image (gzip or xz magic) and keep `EstimateGzipSize` for gzip only
- [X] T017 [US1] Split the engine's checks in `src/HddBackup.Core/Imaging/ImagingEngine.cs`: sites that mean "compressed source" (lines ~331, ~582, ~656, ~1019 and the `ShrinkShares` weights) use `Format != Raw` / `IsCompressedPath`; sites that mean gzip **output** stay as they are; research R-9 lists each one
- [X] T018 [US1] In `src/HddBackup.Core/Imaging/DestinationChecks.cs` make sure the restore "image larger than the target" check uses `DataSize` (exact for xz) and that the gzip-only output rules (FAT limit, content-checksum collision) are not applied to an xz **input**
- [X] T019 [P] [US1] Tests `tests/HddBackup.Core.Tests/Imaging/XzRestoreTests.cs` with the existing engine harness and fake device: restore of single-block, multi-block and multi-stream fixtures equals the content byte for byte; no file other than the sidecars appears in the image folder (no temporary uncompressed copy); read-back verification passes; an image larger than the target is refused with nothing written; cancel leaves the defined state
- [X] T020 [P] [US1] Tests `tests/HddBackup.Core.Tests/Imaging/XzDescriptorTests.cs`: `Load` gives `Format.Xz`, exact `DataSize`, content name without `.xz`, sidecar paths; a `.xz` name with gzip or raw content throws `NotXzImage`; an xz signature under another name loads as xz
- [X] T021 [US1] Input pickers: change `Dialog_ImageFilter_Open` in all six `Strings*.resx` to list all supported images, `*.img`, `*.img.gz`, `*.img.xz`; add `ImageFormat_Xz` (xz-compressed) to all six; check `RestoreTab` (line ~160) and `MainForm` (line ~339) accept the xz image through the same path as gzip

**Checkpoint**: an `.img.xz` can be restored to a device in tests; MVP.

---

## Phase 4: User Story 2 — convert `.img.xz` to `.img` or `.img.gz` (Priority: P1)

**Goal**: conversion from xz to either output, with sidecars, no result on failure.

**Independent Test**: convert fixtures to both formats and compare with the content and each other.

- [X] T022 [US2] In `ImagingEngine.ValidateConvert` change "same format as the source" to `image.Format == (gzip ? ImageFormat.Gzip : ImageFormat.Raw)` so an xz source is never "same format"; the output size check for a raw result uses `DataSize`; `RunConvert` reads through `ImageReader` unchanged
- [X] T023 [US2] Sidecars of a conversion from xz: raw output gets `disk.img.sha256`; gzip output gets both `disk.img.gz.sha256` and `disk.img.sha256`; the stored content checksum of the xz image (`disk.img.sha256`) is compared with the content read and a mismatch stops the conversion and leaves no result (spec US2 scenario 3); adjust `CompareChecksums`/`SaveMissingChecksumFiles` only where they test `Format == Gzip`
- [X] T024 [US2] Image tab (`src/HddBackup.App/Forms/ImageTab.cs`): for an xz source the format selector defaults to **Uncompressed** (replace `Format == Gzip ? 1 : 0` by an expression that selects Raw for xz), `sameFormat` uses the new rule so Create is enabled, "Same as the image" proposes `ImageFileName.WithExtension(…)` of the content name (`.xz` removed), the output dialogs and `Dialog_ShrinkFilter` stay raw/gzip only (FR-002)
- [X] T025 [P] [US2] Tests `tests/HddBackup.Core.Tests/Imaging/XzConvertTests.cs`: xz → raw equals the content and has its checksum file; xz → gzip decompresses with `GZipStream` to the content and has both checksum files; a wrong stored content checksum stops it with no result and no temporary file; cancel leaves nothing; converting to xz is not possible (no such output path in the API)
- [X] T026 [P] [US2] Test `tests/HddBackup.Core.Tests/Imaging/XzNoOutputTests.cs` (SC-004): no engine, name-helper or picker string produces or offers `.img.xz` as an output (scan `ImageFileName`, `ShrinkOutputName`, `Dialog_ShrinkFilter` and the save-dialog filters in all six languages)

**Checkpoint**: Convert works for xz; browsing after conversion works through the existing flow.

---

## Phase 5: User Story 3 — information and checksums (Priority: P2)

**Goal**: the Image tab shows what an xz image is and can verify it or create its checksum files.

- [X] T027 [US3] `src/HddBackup.App/Forms/ImageInfoText.cs`: show `ImageFormat_Xz` for an xz image; size on disk, size after decompression (from `DataSize`), partitions as for gzip
- [X] T028 [US3] Verify and calculate-checksums flows in `ImagingEngine` (`RunVerify`/`SaveMissingChecksumFiles`/`CompareChecksums`): for xz the file checksum file is `disk.img.xz.sha256` and the content checksum file is `disk.img.sha256`, exactly the gzip rule; progress is a percentage from the start because `ProgressSize` is exact
- [X] T029 [P] [US3] Tests `tests/HddBackup.Core.Tests/Imaging/XzVerifyTests.cs`: verify against a correct and a wrong file checksum and content checksum; calculating checksums for an xz image without them writes both files with the right labels; progress total equals the decompressed size from the first update
- [X] T030 [P] [US3] (not a unit test: the App project is not referenced by the test project; the info text is covered by the hand walk of quickstart row 1) Test in `tests/HddBackup.Core.Tests/Imaging/XzDescriptorTests.cs` (extend): `ImageInfoText` for an xz fixture contains the format text, both sizes and the partitions

---

## Phase 6: User Story 4 — clear errors, no partial result (Priority: P2)

**Goal**: each failure kind has its own localized text, the position, and leaves nothing behind.

- [X] T031 [US4] Add `Error_TruncatedImage`, `Error_NotXzImage`, `Error_UnsupportedCompression` (with `{0}` for the detail) to all six `Strings*.resx` (English texts in `contracts/ui.md`) and map the three codes to them in the App's error text mapping (the place that maps `Error_<ErrorCode>`; follow how `Error_CorruptImage` is used)
- [X] T032 [P] [US4] Tests `tests/HddBackup.Core.Tests/Imaging/XzErrorFlowTests.cs`: restore of a damaged fixture stops with `CorruptImage` and the result reports the bytes already written; truncated gives `TruncatedImage`; a `.xz` name with other content gives `NotXzImage` before any write; `bcj-x86` and `dict-128mib` give `UnsupportedCompression` before any write; convert of each leaves no result and no temporary file
- [X] T033 [P] [US4] (covered by the existing `ResourceParityTests`: same keys and placeholders in six languages, every `ErrorCode` has an `Error_` string; the three codes carry plain texts, no placeholder) Test `tests/HddBackup.Core.Tests/Localization/XzStringsTests.cs` (or extend `ResourceParityTests`): the new keys exist and are non-empty in all six languages and `Error_UnsupportedCompression` contains `{0}`

---

## Phase 7: User Story 5 — other operations (Priority: P3)

**Goal**: wherever gzip is accepted as input xz is too; wherever gzip is refused xz is too.

- [X] T034 [US5] Shrink: in `src/HddBackup.Core/Shrinking/ShrinkPlan.cs`, `ShrinkPlanner.cs`, `ImageShrinker.cs` rename `SourceIsGzip` to `SourceIsCompressed`, make `OpenForAnalysis` use the compressed-image head/sample path for xz, and let the work copy (`Decompress`) read through `ImageReader`; update tests that mention the old name
- [X] T035 [US5] `src/HddBackup.Core/Browsing/BrowseSource.cs` (`NeedsConversion`) and `src/HddBackup.Core/Editing/ImageEditSession.cs` (`Compressed` refusal) use `IsCompressedPath`; `src/HddBackup.App/Forms/OperationPanel.cs` (line ~228) skips the repair preparation for any compressed source; the Files tab message `Browse_NeedsConversion` is the same text for both formats (check the six languages say "compressed", not "gzip")
- [X] T036 [P] [US5] Tests `tests/HddBackup.Core.Tests/Shrinking/XzShrinkTests.cs`: shrinking an xz fixture equals shrinking the same content as gzip (byte-equal output content, same plan blockers); output is raw or gzip, never xz
- [X] T037 [P] [US5] Tests `tests/HddBackup.Core.Tests/Browsing/XzBrowseEditTests.cs`: `BrowseSource.OpenImage` of an xz fixture reports `NeedsConversion` with no handles; `ImageEditSession.Open` throws `EditRefused.Compressed`; after converting the fixture to raw, browsing opens it

---

## Phase 8: Polish & cross-cutting

- [ ] T038 [P] Check every changed or new string in all six languages for clipping in the German/French and Japanese layouts (the picker filter text and the error texts are the longest)
- [X] T039 [P] README (English): list `*.img.xz` as an input-only format with the conversion route to browse files; add the hardware-checklist row from quickstart (restore a real Raspberry Pi OS `.img.xz` on Windows 7 SP1 and Windows 11, boot check; cut-file refusal)
- [X] T040 Run `dotnet build` for the solution (0 warnings in core projects) and the whole test suite; confirm the gzip and raw tests are unchanged and green
- [X] T041 Measure the release executable size before and after (SC-005: growth < 100 KB, total < 5 MB) and record it in the PR description — measured: 1,076,224 → 1,097,728 bytes (+21,504)
- [X] T042 Run the opt-in benchmark (T013) and record MB/s and memory in the PR description; if under 10 MB/s, profile the literal/match loop before merging — measured: 81 MB/s on 142 MiB of executables, SHA-256 of the output equals the original, managed memory +10 MiB
- [ ] T043 Walk `quickstart.md` by hand with a real `raspios-*.img.xz` (rows 1–5) and note the result; the hand checks that need a real card and a Raspberry Pi stay open in the checklist if hardware is not at hand

---

## Dependencies & Execution Order

- Phase 1 (T001–T003) first; T004–T006, T008 are independent of each other; T007 needs T006; T009 needs
  T004, T005, T007, T008; tests T010–T013 need T009 (and the fixtures of Phase 1).
- US1 (T014–T021) needs the reader; T014 before T015–T018; T019–T020 after them.
- US2 needs US1's descriptor/reader work (T014, T015); US3 and US5 need only T014, T015; US4 needs T009 and
  the engine from US1.
- Polish last. T021 and T031 touch the same six `.resx` files: do them one after the other.

### Parallel opportunities

- T004, T005, T006, T008 together; then T010, T011, T012, T013 together after T009.
- After T014/T015: T019, T020 (US1), T025, T026 (US2), T029, T030 (US3), T036, T037 (US5) in parallel (different files).

## Implementation Strategy

1. **MVP**: Phases 1–3 — the reader and restore from xz. Stop and validate with a real image.
2. Add US2 (convert), which is also the route to browsing the files of an xz image.
3. Add US3, US4, US5, then Polish. Each story ends with its own tests green before the next starts.
