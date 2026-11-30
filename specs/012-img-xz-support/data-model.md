# Data Model: Reading xz-Compressed Images

Nothing is stored by this feature: no new file format, no settings. The entities below are in-memory
types and the on-disk layout the reader interprets.

## The xz file as read (input)

```text
file        = stream { stream-padding stream } [ stream-padding ]
stream      = stream-header  block*  index  stream-footer
stream-header (12 B) = magic FD 37 7A 58 5A 00 | flags (2 B: check type) | CRC32
block       = block-header  compressed-data  block-padding  check
block-header = size byte | flags | [compressed size] [uncompressed size] | filter(s) | padding | CRC32
index       = 0x00 | record count | { unpadded size, uncompressed size }* | padding | CRC32
stream-footer (12 B) = CRC32 | backward size | flags (2 B) | magic 59 5A
stream-padding = zero bytes, multiple of 4
```

Only the LZMA2 filter (id `0x21`, one property byte = dictionary size) is accepted; check types
None / CRC32 / CRC64 / SHA-256.

## Types

| Type | Kind | Fields / role |
|------|------|---------------|
| `ImageFormat.Xz` | enum member (new) | an input image read by `XzDecoderStream`; never an output |
| `XzCheckType` | enum (internal) | `None=0, Crc32=1, Crc64=4, Sha256=10` |
| `XzBlockHeader` | class (internal) | header size, check type, optional compressed/uncompressed size, dictionary size (from the LZMA2 property), parsed once per block |
| `XzIndexRecord` | struct (internal) | `UnpaddedSize`, `UncompressedSize` of one block; compared with the decoded blocks |
| `XzIndex` | static (internal) | `ReadUncompressedSize(Stream)`: sums the index records of every stream by reading only the end(s) of the file; null when unreadable |
| `Lzma2Decoder` | class (internal) | chunk parser: control byte (`0x00` end, `0x01/0x02` uncompressed with/without dictionary reset, `0x80+` LZMA chunk with reset level), unpacked/packed size, props; owns the window |
| `LzmaDecoder` | class (internal) | probability model `ushort[]`, range decoder, state, reps; decodes into the window |
| `XzDecoderStream` | `Stream` (internal) | forward-only, read-only; parses blocks in order, verifies every integrity value, exposes `Position` (uncompressed) and the file position consumed |
| `Crc64` | static (internal) | ECMA-182 reflected, for the CRC64 check type |
| `ErrorCode.TruncatedImage`, `NotXzImage`, `UnsupportedCompression` | enum members (new) | see research R-10 |
| `ImageDescriptor` | existing | `Format` may be `Xz`; `DataSize` = exact size from the index (null if unreadable); `ProgressSize = DataSize`; `ContentChecksum` read from `disk.img.sha256` as for gzip |
| `ShrinkPlan.SourceIsGzip` | existing, renamed | `SourceIsCompressed` |

## Validation rules (enforced by `XzDecoderStream`)

1. Stream header: magic, flags with the reserved bits zero, CRC32 → else `NotXzImage` (magic) or
   `CorruptImage` (CRC32).
2. Block header: size byte `0x00` means the index follows; otherwise header size = (byte+1)*4, CRC32
   must match, reserved flag bits zero, ≤ 4 filters of which the last must be LZMA2 → else
   `UnsupportedCompression` (filter, flags) or `CorruptImage` (CRC32).
3. LZMA2 property: dictionary size ≤ 64 MiB → else `UnsupportedCompression` with the size.
4. Data: LZMA2 chunks until the end marker; a chunk that overruns the declared size, a match
   distance beyond the window, or a range-coder desynchronisation → `CorruptImage` at the current
   uncompressed position. Input ending inside a stream → `TruncatedImage`.
5. After each block: padding to 4 bytes (zero), then the check value compared → `CorruptImage`.
6. Index: records equal the blocks decoded (count, unpadded size, uncompressed size), padding zero,
   CRC32 → else `CorruptImage`.
7. Footer: CRC32, backward size matches the index length, flags equal the header's, magic `YZ`.
8. After the last stream only zero padding (multiple of 4) is allowed → else `CorruptImage`.

## State of a read

`Position` (uncompressed bytes returned) only grows; `FilePosition` (compressed bytes consumed)
drives progress when `DataSize` is unknown. A thrown `ImagingException` ends the read; the caller
(restore, convert, shrink) already cleans up partial output.
