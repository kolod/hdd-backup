#!/usr/bin/env bash
# Makes the committed xz fixtures of feature 012 with the reference `xz` (developer machines only, run from WSL or Linux):
#   tests/fixtures/xz/make-xz-fixtures.sh
# Output: tests/HddBackup.Core.Tests/Fixtures/xz/*.img.xz and manifest.tsv (name, decompressed size, SHA-256 of the content).
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"
root="$(cd "$here/../../.." && pwd)"
out="$root/tests/HddBackup.Core.Tests/Fixtures/xz"
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT
mkdir -p "$out"
rm -f "$out"/*.img.xz "$out/manifest.tsv"

# A: a sparse 32 MiB ext4 image (long runs of zeros) from an existing fixture.
gzip -dc "$root/tests/HddBackup.Core.Tests/Fixtures/ext4/browse-names.img.gz" > "$work/image.bin"
# B: 192 KiB of source text followed by 64 KiB of random bytes (literals, short and long matches).
find "$root/src/HddBackup.Core" -name '*.cs' | sort | xargs cat > "$work/source.txt" || true
head -c 196608 "$work/source.txt" > "$work/mixed.bin"
head -c 65536 /dev/urandom >> "$work/mixed.bin"
head -c 131072 "$work/mixed.bin" > "$work/mixed.part1"
tail -c +131073 "$work/mixed.bin" > "$work/mixed.part2"
head -c 16384 "$work/mixed.bin" > "$work/small.bin"
: > "$work/empty.bin"

: > "$out/manifest.tsv"
note() { printf '%s\t%s\t%s\n' "$1" "$(wc -c < "$2" | tr -d ' ')" "$(sha256sum "$2" | cut -d' ' -f1)" >> "$out/manifest.tsv"; }

xz -6 -c "$work/image.bin" > "$out/image-single.img.xz";                                  note image-single "$work/image.bin"
xz -6 -T4 --block-size=1048576 -c "$work/image.bin" > "$out/image-multi.img.xz";          note image-multi "$work/image.bin"
for c in none crc32 crc64 sha256; do
  xz -6 --check=$c -c "$work/image.bin" > "$out/image-check-$c.img.xz";                    note image-check-$c "$work/image.bin"
done
xz -6 -c "$work/mixed.bin" > "$out/mixed-single.img.xz";                                  note mixed-single "$work/mixed.bin"
xz -6 -T4 --block-size=32768 -c "$work/mixed.bin" > "$out/mixed-multi.img.xz";            note mixed-multi "$work/mixed.bin"
xz -6 -c "$work/mixed.part1" > "$work/p1.xz"; xz -6 -c "$work/mixed.part2" > "$work/p2.xz"
cat "$work/p1.xz" "$work/p2.xz" > "$out/mixed-two-streams.img.xz";                        note mixed-two-streams "$work/mixed.bin"
{ cat "$work/p1.xz"; head -c 4 /dev/zero; cat "$work/p2.xz"; head -c 8 /dev/zero; } > "$out/mixed-padded.img.xz"; note mixed-padded "$work/mixed.bin"
xz --x86 --lzma2=preset=6 -c "$work/small.bin" > "$out/small-bcj-x86.img.xz";             note small-bcj-x86 "$work/small.bin"
xz --lzma2=dict=128MiB -c "$work/small.bin" > "$out/small-dict-128mib.img.xz";            note small-dict-128mib "$work/small.bin"
# a Raspberry Pi like image (two partitions, ext4 last): the shrink, browse and edit paths read it
gzip -dc "$root/tests/HddBackup.Core.Tests/Fixtures/ext4/rpi-like-4k.img.gz" > "$work/rpi.bin"
xz -6 -T2 --block-size=4194304 -c "$work/rpi.bin" > "$out/rpi-like-4k.img.xz";             note rpi-like-4k "$work/rpi.bin"
xz -c "$work/empty.bin" > "$out/empty.img.xz";                                            note empty "$work/empty.bin"
ls -l "$out"
