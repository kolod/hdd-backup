# Quickstart: validating xz support

## Prerequisites

- `dotnet` SDK that builds `net48`; Windows.
- To regenerate fixtures (developer only): WSL Debian with `xz`, run
  `tests/HddBackup.Core.Tests/Fixtures/xz/make-xz-fixtures.sh`. The generated `.img.xz` files are
  committed, so tests do not need WSL.

## Automated

```powershell
dotnet test tests/HddBackup.Core.Tests -c Release --filter "FullyQualifiedName~Xz"
dotnet test tests/HddBackup.Core.Tests -c Release          # whole suite, nothing else may break
```

Expected: the xz tests pass: decoder against reference-made files (single block, many blocks, each
integrity type, two streams, padding), damaged/truncated/unsupported files (each case reports its
distinct error), restore to a fake device, convert to raw and to gzip, verify and checksum
creation, shrink from xz, the "browse needs conversion" and "edit refused" paths, the picker
filter strings in all six languages.

Opt-in benchmark (speed and memory): set the existing opt-in variable and run
`--filter "FullyQualifiedName~XzSpeed"`; expect at least 10 MB/s.

## By hand (checklist rows to add)

1. On the Image tab select a real `raspios-*.img.xz`: the information shows "xz-compressed", the
   decompressed size and the partitions within a second or two.
2. Convert it to `.img` and compare the SHA-256 of the result with `xz -dc file | sha256sum`.
3. Restore it to a spare SD card on Windows 11 and on Windows 7 SP1; boot a Raspberry Pi from it.
4. Cut the file in half and select it: restore refuses with "incomplete" and writes nothing.
5. Open the Files tab with the xz image: the "convert first" message appears; after converting,
   browsing works.
