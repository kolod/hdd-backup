# Feature Specification: Reading xz-Compressed Images (`*.img.xz`)

**Feature Branch**: `012-img-xz-support`

**Created**: 2026-11-30

**Status**: Draft

**Input**: User description: "Add support for `*.img.xz` images, read-only (no creating them). The program
must open xz-compressed images (for example Raspberry Pi OS images) the same way `*.img.gz` images are
already supported: restoring to an SD card or USB drive, information about the image, checksum
verification, converting `*.img.xz` to `*.img` or `*.img.gz`. The program does not create `*.img.xz` and
must not offer it. Editing the content of a compressed image stays unavailable, as for `*.img.gz`. No
third-party dependencies (own xz/LZMA2 decoder in the project code, as the constitution requires), works on
Windows 7 SP1 and newer, in one exe."

## Clarifications

### Session 2026-11-30

- Q1: Read only, or also write `*.img.xz`? → A: Read only. An xz image can be chosen as an input; it is
  never a result of backup, conversion, shrinking or any other operation, and no screen offers it as an
  output format.
- Q2: Is browsing the files of an xz image part of this feature? → A: It behaves exactly as for `*.img.gz`
  today: the Files tab does not open a compressed image and tells the user to convert it to `.img` first on
  the Image tab (feature 008). Because conversion from xz is part of this feature, that route works for xz
  too. Editing is refused for compressed images (feature 010) and stays refused.
- Q3: Does this need a constitution amendment? → A: Yes. Principle II fixes the image formats as exactly raw
  and gzip, Principle VII puts other compression formats out of scope, and the Technology section names
  `GZipStream` as the only compression. The amendment (MINOR) is part of this feature's plan: xz is added as
  an **input-only** format, read by own code, with no change to the output formats.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Write an `.img.xz` image to a card or USB drive (Priority: P1)

A user downloads a Raspberry Pi OS image, which is distributed as `raspios.img.xz`. They open the **Restore**
tab, choose the file, choose the SD card, confirm, and the image is written to the card without first
unpacking it to a large temporary file.

**Why this priority**: this is the way almost every ready-made Raspberry Pi image is delivered, and the
reason users ask for xz. Without it they must unpack the image with another tool first.

**Independent Test**: write a compressed fixture image to a fake device and compare the device content with
the original uncompressed bytes; run it also on a multi-block fixture made with parallel compression.

**Acceptance Scenarios**:

1. **Given** an `.img.xz` image and a removable target, **When** the user restores it, **Then** the target
   contains exactly the decompressed bytes, and no uncompressed copy of the image is written to disk.
2. **Given** the same restore with read-back verification switched on, **When** it finishes, **Then** the
   verification compares the target with the decompressed content and reports a match or the first
   difference, as for gzip images.
3. **Given** an `.img.xz` whose decompressed size is larger than the target, **When** the user tries to
   restore it, **Then** the restore is refused before any byte is written, as for other images.
4. **Given** a restore of an xz image is running, **When** the user cancels, **Then** it stops in the same
   defined state as for other images.
5. **Given** the file picker on the Restore tab, **When** it opens, **Then** `*.img.xz` files can be chosen
   alongside `*.img` and `*.img.gz`.

---

### User Story 2 - Convert an `.img.xz` image to `.img` or `.img.gz` (Priority: P1)

A user has `raspios.img.xz` and needs a plain image (to browse or edit its files, or for a tool that cannot
read xz) or a gzip image. On the **Image** tab they select the xz image, choose **Uncompressed** or
**Compressed**, and press **Create image**. The result is saved with its checksum file; the original is not
changed.

**Why this priority**: it is the route to browsing the files of an xz image (and to anything else that needs
a raw image), and it mirrors the existing gzip conversion.

**Independent Test**: convert a compressed fixture to both formats and compare the results with the known
uncompressed content and with each other; check the checksum files.

**Acceptance Scenarios**:

1. **Given** an `.img.xz` image, **When** the user converts it to uncompressed, **Then** the result is
   identical to the decompressed content and a checksum file for it is saved next to it.
2. **Given** an `.img.xz` image, **When** the user converts it to compressed, **Then** the result is a
   `.img.gz` image with both checksum files, and it decompresses with standard tools to the same bytes.
3. **Given** the xz image has a checksum file of its content, **When** it is converted, **Then** the content
   read is checked against it and a mismatch stops the conversion with an error and leaves no result file.
4. **Given** an `.img.xz` image is selected, **When** the user looks at the output choices, **Then** only
   uncompressed and gzip are offered, and **Same as the image** does not produce an xz file.
5. **Given** a conversion is running, **When** the user cancels it, **Then** no result file and no
   temporary file remain.

---

### User Story 3 - See what an xz image is and check its integrity (Priority: P2)

A user selects an `.img.xz` image on the **Image** tab and sees the same information as for other images:
its kind (whole device or partition) and partitions, the file size and the size after decompression, and
the checksum state. They can verify it against a checksum file or create the checksum files for an image
that has none.

**Why this priority**: it lets the user trust a download before writing it to a card, but the restore and
the conversion do not depend on it.

**Independent Test**: select a compressed fixture and compare the shown sizes and partitions with the known
values; verify it against a correct and a wrong checksum file.

**Acceptance Scenarios**:

1. **Given** an `.img.xz` image, **When** it is selected, **Then** the screen shows that it is compressed,
   the size of the file, the size after decompression and its partitions, as for gzip images.
2. **Given** the decompressed size is stored in the file, **When** progress is shown, **Then** it is shown as
   a percentage from the start, not as an unknown amount.
3. **Given** a checksum file for the compressed file (`disk.img.xz.sha256`) or for its content
   (`disk.img.sha256`) next to the image, **When** the user verifies the image, **Then** it is checked
   against the matching one, exactly as for gzip images.
4. **Given** an image without checksum files, **When** the user asks for them, **Then** both are calculated
   and saved next to it.

---

### User Story 4 - A damaged or unsupported xz file gives a clear error and no partial result (Priority: P2)

A user selects a file that is truncated, was damaged in transfer, is not really xz data, or uses a feature
the program does not read. The program says which of these it is, where in the file it was found, and
leaves no half-written result.

**Why this priority**: large downloads are often damaged or cut, and writing a damaged image to a card
silently is the failure Principle I exists to prevent.

**Independent Test**: feed fixtures that are truncated, have one flipped byte, have a wrong signature, and
use an unsupported setting; check the error and that nothing remains on disk or on the target.

**Acceptance Scenarios**:

1. **Given** an xz file in which data or an integrity value is damaged, **When** it is read, **Then** the
   operation stops with a "corrupt image" error that gives the position, and nothing is reported as
   success.
2. **Given** a truncated xz file, **When** it is read, **Then** the operation stops with an error that says
   the file is incomplete, instead of ending quietly with a short image.
3. **Given** a file named `.img.xz` that is not xz data, **When** it is selected, **Then** the program says
   it is not a valid xz file.
4. **Given** an xz file that uses a setting the program does not read (for example a very large dictionary
   or a filter other than the one used by image tools), **When** it is selected, **Then** the program says
   what is not supported and does not start any write.
5. **Given** any of these errors during a restore, **When** the error stops it, **Then** the report states
   how many bytes were already written to the target, as for other read errors.

---

### User Story 5 - Other operations accept an xz image as input wherever gzip is accepted (Priority: P3)

A user shrinks, or otherwise processes, an image that is `.img.xz`. Every operation that takes an
`.img.gz` image as input also takes an `.img.xz` image; the result is never xz.

**Why this priority**: completes the "same as gzip" promise for the less common paths; the P1 stories
already cover the main need.

**Independent Test**: shrink a compressed fixture and compare the shrunk image with the one made from the
same content as raw and as gzip.

**Acceptance Scenarios**:

1. **Given** an `.img.xz` image with an ext4 partition that can be shrunk, **When** the user shrinks it,
   **Then** the result is the same as shrinking the equivalent `.img.gz`, saved as raw or gzip.
2. **Given** the Files tab, **When** the user selects an `.img.xz` image, **Then** it is not opened and the
   message asks the user to convert it to `.img` first, exactly as for `.img.gz` (with the same wording
   for both).
3. **Given** the Files tab and an xz image, **When** the user looks for **Edit**, **Then** it is refused
   with the reason that compressed images cannot be edited, as for gzip.

---

### Edge Cases

- An xz file made by parallel compression (many independent blocks) and one made in a single block both
  work; so do files with several streams one after another and zero padding between or after streams.
- Integrity values inside the file (none, CRC32, CRC64 or SHA-256, as the compressor chose) are checked
  whenever present; a file without any is still read.
- The decompressed size can be known from the file's index without reading all of it; when the index is
  missing or damaged the program reports it rather than guessing.
- A file with a name ending in `.xz` but another content (gzip, raw) is refused as "not a valid xz file".
  A file with the xz signature under another name is read as xz, because the content decides, as it does
  for gzip today.
- The file is on a slow or removable drive and is read once, front to back, with no temporary file larger
  than a few megabytes.
- A very large dictionary would need more memory than the program may use; the file is refused with the
  required size in the message, before anything is written.
- The decompressed content is not a disk image (for example a compressed text file named `.img.xz`): the
  same "not a recognised image" handling as for other formats applies.
- Windows 7 SP1 and a 32-bit process: the reader must work in the memory a 32-bit process has.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: The program MUST read xz-compressed images (`*.img.xz`) as an input wherever it reads
  `*.img.gz` images as input: restore to a device, information about the image, checksum verification and
  creation, conversion, and shrinking.
- **FR-002**: The program MUST NOT create xz images, and no screen, file picker, format choice or default
  name MAY offer `.img.xz` as an output.
- **FR-003**: A restore from an xz image MUST stream the decompressed bytes straight to the target with no
  uncompressed copy on disk, MUST support the same read-back verification as for other images, and MUST
  refuse before the first write when the decompressed size exceeds the target.
- **FR-004**: Converting an xz image MUST produce an uncompressed `.img` or a gzip `.img.gz` with the same
  checksum files as any other conversion; the source MUST NOT be changed; a failure or cancellation MUST
  leave no result and no temporary file.
- **FR-005**: The program MUST read xz files made by the usual tools, with one or many blocks, one or
  several streams, and any of the integrity types (none, CRC32, CRC64, SHA-256), and MUST verify every
  integrity value that is present. Zero padding between and after streams MUST be accepted.
- **FR-006**: A damaged, truncated or invalid xz file MUST stop the operation with a distinct error (corrupt,
  incomplete, not an xz file) and the position of the problem. A damaged image MUST NOT be silently
  accepted, and a read that ends early MUST NOT end as a successful short image.
- **FR-007**: A file that uses a setting the program does not read MUST be refused with the reason
  (unsupported filter, or a dictionary larger than the program allows, with its size) before any write.
- **FR-008**: Progress for an xz image MUST be shown against the decompressed size taken from the file when
  it is stored there.
- **FR-009**: The xz image MUST be identified by its name ending in `.img.xz` (case-insensitive) for the
  user and by its signature for reading; a mismatch MUST give the "not a valid xz file" error.
- **FR-010**: Checksum files for an xz image MUST follow the gzip rule: `disk.img.xz.sha256` for the file
  and `disk.img.sha256` for its content.
- **FR-011**: The Files tab MUST NOT open a compressed image of either kind; for xz it MUST show the same
  "convert to `.img` first" message as for gzip, and editing MUST stay refused for compressed images.
- **FR-012**: The reader MUST be part of the project's own code, with no third-party package and no native
  library, work on Windows 7 SP1 and newer in the single executable, and work in a 32-bit process.
- **FR-013**: All new user-visible text (file filters, errors, messages) MUST come from the resource tables
  and exist for all six languages.
- **FR-014**: The constitution MUST be amended before this feature ships, to allow xz as an input-only
  format read by own code (Principles II and VII and the Technology section), with no change to the output
  formats.

### Key Entities

- **xz image**: a file named `*.img.xz` whose content is an uncompressed disk or partition image, read
  front to back; it has a size on disk and (when stored) a size after decompression.
- **Compressed-image source**: any input image that is not raw (gzip or xz); the operations that accept it
  work on its decompressed stream and never write it.
- **Integrity value**: a check stored in the xz file for each block (and for the stream index) that the
  reader compares with what it decoded.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: A user can write a downloaded `.img.xz` image to a card with no separate unpacking step, and
  the card content equals the decompressed image byte for byte in 100% of the test images (single-block,
  multi-block, multi-stream, each integrity type).
- **SC-002**: Converting a 4 GiB (decompressed) xz image to `.img` completes in under 10 minutes on an
  ordinary desktop PC, with no temporary file larger than 16 MiB.
- **SC-003**: Every one of the damaged-file test cases (one flipped byte in data, in an integrity value, in
  the index, a truncation at any point, a wrong signature) is reported as an error; none ends as a
  successful operation.
- **SC-004**: No test shows `.img.xz` as an output choice, a default output name, or a created file.
- **SC-005**: The size of the executable grows by less than 100 KB, and it runs unchanged on Windows 7 SP1
  and Windows 11.
- **SC-006**: Every screen and message that changes for xz exists in English, Ukrainian, German, French,
  Spanish and Japanese.

## Assumptions

- The images users have are produced by the common `xz` tool and by Raspberry Pi Imager's image build, with
  the LZMA2 filter only; other filters (for example the branch converters for executables) are not needed
  for disk images and are refused with a clear message.
- The largest dictionary the program accepts is 64 MiB, the size used by the strongest preset of the usual
  tool and by the images in common distribution; larger values are refused with their size.
- The existing rules for gzip stay unchanged: sidecar checksum file names, "convert first" for the Files
  tab, no editing of compressed images, outputs only raw and gzip.
- Compression of images is out of scope: no speed or size options for xz exist.
- `.xz` files that are not disk images (for example `.tar.xz`) are not handled; only names ending in
  `.img.xz` are offered by the pickers (a file with another name can still be typed or dropped in, as for
  gzip, and is judged by its content).
- Depends on features 001 (imaging), 005 (conversion and checksums), 008 (browse message) and 010 (editing
  refusal); changes none of their rules except by adding the input format.
