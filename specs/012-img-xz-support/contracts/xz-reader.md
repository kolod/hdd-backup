# Contract: xz reader (internal API)

Internal to `HddBackup.Core` (visible to the test project). Nothing here is public API.

## `XzDecoderStream`

```text
XzDecoderStream(Stream compressed)         // compressed: readable; positions it consumes are forward only
  CanRead = true, CanSeek = false, CanWrite = false
  int Read(byte[] buffer, int offset, int count)
        returns the decompressed bytes; 0 only at the verified end of the last stream
  long Position                              // uncompressed bytes returned so far (get only)
  long CompressedPosition                    // bytes of `compressed` consumed so far
```

| Situation | Behaviour |
|-----------|-----------|
| Valid file | returns all bytes; at the end, the footer, the index and the stream padding have been verified |
| Input ends before the stream is complete | throws `ImagingException(TruncatedImage, …, Position)` |
| Stream header magic is not `FD 37 7A 58 5A 00` | throws `ImagingException(NotXzImage, …)` before any output |
| Any CRC/check/index mismatch, impossible LZMA data, non-zero bytes after the last stream | throws `ImagingException(CorruptImage, …, Position)` |
| Filter other than LZMA2, dictionary > 64 MiB, unknown check type, reserved flags | throws `ImagingException(UnsupportedCompression, <what>, …)` |

Every exception is thrown on the `Read` call that reaches the problem. Bytes are returned as they
are decoded; a block's integrity value is verified when the block is complete, so a damaged block is
reported at its end (as gzip's trailer check is today). Restore and convert finish only after the
last `Read` returned 0, so a damaged image never ends as a successful result; a restore that fails
reports how many bytes were already written (spec US4, scenario 5).

## `XzIndex`

```text
static long? ReadUncompressedSize(Stream file)   // file seekable
```

Returns the sum of the uncompressed sizes of all blocks of all streams, reading only the tail(s) of
the file. `null` when the footer, index or its CRC cannot be read (the caller falls back to
position-based progress). Never throws for a damaged tail.

## `ImageReader` (existing, extended)

```text
bool IsCompressed        // gzip or xz (the old IsGzip stays for the gzip-only member search)
bool IsXz
long FileLength, FilePosition, Position
int ReadFull(byte[] buffer, int offset, int count)
string FinishFileHash()  // SHA-256 of the whole file, once all data has been read
```

For xz: `FilePosition` is `CompressedPosition`; at the end the rest of the file is drained for the
hash exactly as for gzip. Decoder exceptions pass through unchanged.

## Format detection

| Helper | Rule |
|--------|------|
| `ImageDescriptor.IsGzipPath(path)` | name ends with `.gz` (unchanged; used for **output** decisions) |
| `ImageDescriptor.IsXzPath(path)` | name ends with `.xz` (case-insensitive) |
| `ImageDescriptor.IsCompressedPath(path)` | gzip or xz name; used for **input** decisions |
| `ImageDescriptor.Load(path).Format` | decided by content, as for gzip: `1F 8B` is gzip, `FD 37 7A 58 5A 00` is xz, else raw. When the name ends in `.xz` but the content is not xz, `Load` throws `ImagingException(NotXzImage)` (spec FR-009) |
