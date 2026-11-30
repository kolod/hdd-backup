# Manual hardware checklist

Native device code (enumeration, locking, raw I/O, flushing, eject) cannot be unit-tested
with in-memory devices. Run this checklist before every release on **Windows 7 SP1** (with
.NET Framework 4.8 installed) and on **Windows 11**, as required by constitution Principle VI.

Use only expendable media. Record the results in `docs/release-notes.md`.

## Equipment

- USB flash drive A (≥ 4 GB) with at least two partitions (for example FAT32 + NTFS).
- SD or microSD card B in a USB card reader, and if available in a built-in reader.
- A second medium C that is the same size as or larger than A.
- A USB stick D that holds `HddBackup.exe` and nothing else important.
- Reference tools: `certutil`, 7-Zip, and Win32 Disk Imager (for the throughput comparison).

## Steps

| # | Step | Expected result | Win7 | Win11 |
|---|------|-----------------|------|-------|
| 1 | Run `HddBackup.exe` from stick D | UAC prompt, main window opens, no installer, no files created except `HddBackup.ini` when a setting changes | ☐ | ☐ |
| 2 | Look at the device lists | Only A, B, C, D appear; internal disks never appear; D is missing from the Restore list; a write-protected SD card shows "write-protected" | ☐ | ☐ |
| 3 | Insert and remove a stick while the window is open | Lists refresh within about 1 s; a removed device is deselected | ☐ | ☐ |
| 4 | Full backup of card B to `b.img.gz` | Phase, bar, bytes, current/average speed, elapsed and remaining time update every second; remaining time stabilizes after about 10 s | ☐ | ☐ |
| 5 | When step 4 shows 100% | Green "safe to remove" banner and SHA-256 with a Copy button; the card disappears from Explorer (ejected) | ☐ | ☐ |
| 6 | Check the checksums | `certutil -hashfile b.img.gz SHA256` equals `b.img.gz.sha256`; extract with 7-Zip, then `certutil -hashfile b.img SHA256` equals `b.img.sha256` | ☐ | ☐ |
| 7 | Restore `b.img.gz` to medium C with verify on; **pull C out the moment 100% appears** | No error; after reinserting C, a new raw backup `c.img` has the same SHA-256 as `b.img.sha256` (only the first `b.img` size bytes if C is larger) | ☐ | ☐ |
| 8 | Restore while a file on C is open in Explorer or Notepad | Either the lock succeeds (Explorer releases) or "device is in use" appears **before** anything is written | ☐ | ☐ |
| 9 | Pull C out halfway through a restore | Red banner "device was disconnected" with a byte position; the app stays responsive | ☐ | ☐ |
| 10 | Cancel a backup halfway | Amber banner; no `.img`, `.partial` or `.sha256` file is left behind | ☐ | ☐ |
| 11 | Cancel a restore halfway | Confirmation that warns about incomplete data; afterwards "can be removed" and "incomplete data" | ☐ | ☐ |
| 12 | Back up partition 2 of A, then restore it into partition 2 of C (same layout) | `.partition.json` exists; partition 1 on C is unchanged (hash its volume before and after) | ☐ | ☐ |
| 13 | Set the lock switch on card B and try to restore to it | Refused before writing: "write-protected" | ☐ | ☐ |
| 14 | Try to save an image onto the device being backed up | Refused: "cannot be saved on the device being backed up" | ☐ | ☐ |
| 15 | Switch through all six languages on both tabs, the confirmation dialog, and a result banner | Every text is translated; nothing is clipped (check German and Japanese especially) | ☐ | ☐ |
| 16 | Throughput: raw backup of A, then the same with Win32 Disk Imager | HddBackup takes at most 1.11× as long (≥ 90% of the reference speed, SC-003) | ☐ | ☐ |
| 17 | Checksum overhead: `.img` backup of A vs. the same read without hashing (Win32 Disk Imager "Read Only Allocated" off) | Duration difference ≤ 5% (SC-009) | ☐ | ☐ |
| 18 | Run the program from a write-protected stick | Program works; settings are kept for the session only, no error | ☐ | ☐ |

## Shrinking ext4 images (feature 002)

Equipment: a Raspberry Pi with a 16 GB Raspberry Pi OS card E (booted at least once, shut down
properly) and an 8 GB card F. Back up E to `pi.img.gz` first (step 4).

| # | Step | Expected result | Win7 | Win11 |
|---|------|-----------------|------|-------|
| 19 | Restore tab → `pi.img.gz` → select F (the warning "will be shrunk to fit before writing" appears under the image description) → **Write to device…** | Offer dialog: image size, card size, used data, result size, output path; the original is named as unchanged | ☐ | ☐ |
| 20 | **Shrink and write** → confirm the write dialog | "Step 1 of 2" shrink phases, then "Step 2 of 2" write; final banner names the saved smaller image and "safe to remove". Time the shrink step: ≤ 15 min on an SSD (SC-004) | ☐ | ☐ |
| 21 | Boot the Pi from F | Boots to the desktop/login; `sudo apt update` works; `df -h /` shows the smaller root; `sudo touch /forcefsck` + reboot shows no fsck errors | ☐ | ☐ |
| 22 | Check `pi_shrunk_*.img` from step 20 | `certutil -hashfile` equals its `.sha256`; `pi.img.gz` and its sidecars are unchanged (hash before/after) | ☐ | ☐ |
| 23 | Pull card E out of the Pi without shutting down, back it up again, then open that backup on the **Image** tab | Shrink analysis shows "journal needs recovery" (or "not cleanly unmounted") with advice; **Create smaller image** is unavailable | ☐ | ☐ |
| 24 | **Image** tab → Smallest possible, output format Compressed → **Create smaller image** | Result ≤ used data + 10 % (or + 256 MB) (SC-005); writing it to F and booting works as in step 21 | ☐ | ☐ |
| 25 | Cancel a shrink halfway | Amber banner "no image file was created"; no `.partial` or `.work` file left next to the output | ☐ | ☐ |
| 26 | Shrink with too little free space on the output drive | Refused at the start with "not enough free space"; nothing left behind | ☐ | ☐ |
| 27 | **Image** tab → `pi.img.gz` → Size of a device → card F → **Create image** | `pi_shrunk_<size>G.img` fits F; nothing is written to F (its volumes stay mounted, contents unchanged) | ☐ | ☐ |
| 28 | **Image** tab → `pi.img.gz` → Same as the image, Uncompressed → **Create image**, then write the `pi.img` to F | `pi.img` and `pi.img.sha256` saved, `certutil -hashfile pi.img SHA256` equals the sidecar; the Pi boots from F | ☐ | ☐ |
| 29 | Copy an image without checksum files to a USB stick, **Image** tab → **Calculate checksums** | Checksum files saved next to it on the stick; the button then reads **Verify image** | ☐ | ☐ |
| 30 | Run the Pi from card E, write a file (`sync` not run), pull the power; back up E to `pi-dirty.img` | **Image** tab: "File system: … needs repair — the journal needs recovery" (and/or orphan inodes, not cleanly unmounted) | ☐ | ☐ |
| 31 | **Image** tab → Same as the image + **Repair the file system** → **Create image**, then write `pi-dirty_repaired.img` to E | Result names the repaired image and what was repaired; the Pi boots; `sudo fsck -fn` on the root partition from another Linux machine reports no problems | ☐ | ☐ |
| 32 | Back up the Pi card E to `pi.img` (uncompressed). **Files** tab → Image file → `pi.img` | The ext4 partition is selected, state "Clean", the tree of `/` shows within 5 s, the status line counts files and directories; the FAT boot partition is not offered | ☐ | ☐ |
| 33 | **Files** tab → expand `etc`, click `fstab`, then a binary such as `usr/bin/ls`, then a symbolic link | Header with size, permissions, owner, time; text for `fstab`; hex dump for the binary (**Hex** shows the same bytes); the link shows its target and no content | ☐ | ☐ |
| 34 | **Files** tab → select `home/pi` → **Extract…** to a folder on a NTFS drive, then repeat to the same folder | First run shows progress and a result; files equal the card (`certutil -hashfile` on a few); the second run asks about the existing files (Replace / Skip existing / Cancel); Cancel changes nothing | ☐ | ☐ |
| 35 | **Files** tab → **Extract…** a large directory, press **Cancel** halfway | Stops within a few seconds; no `.hddbackup-part-*` file and no truncated file is left | ☐ | ☐ |
| 36 | **Files** tab → **Extract…** `usr` to a nearly full drive; and a file of 4 GiB or more to a FAT32 stick | Refused before writing with the needed and free sizes; the large file is listed as failed (FAT32 limit) in **Details…** | ☐ | ☐ |
| 37 | **Files** tab → choose the folder of the opened `.img` and extract a file named like the image; and a folder on a volume of the browsed card | Both are refused ("the destination cannot be the image or a volume of the device being browsed") | ☐ | ☐ |
| 38 | **Files** tab → Device → card E in the USB reader (no image). Compare the SHA-256 of the card's image before and after the session | Same tree as step 32; no confirmation dialog; the volumes of the card stay mounted; the hashes are equal | ☐ | ☐ |
| 39 | **Files** tab → Device → card E; pull the card out while browsing | The tree is cleared with "device removed"; nothing crashes; an extraction in progress stops with the cause | ☐ | ☐ |
| 40 | **Files** tab → open `pi-dirty.img` from step 30 | Warning "Not cleanly unmounted … repair the image on the Image tab first"; counts read "About …"; files are browsable; the image's SHA-256 is unchanged | ☐ | ☐ |
| 41 | **Files** tab → a `.img.gz` image | Hint to convert it on the **Image** tab; nothing is created | ☐ | ☐ |
| 42 | **Files** tab on Windows 7 SP1: a directory with about 10 000 entries, and a text file of 1 MiB or more | The directory expands in under 2 s; the viewer shows the first 1 MiB completely with the "Showing the first … of …" note (research R-10) | ☐ | ☐ |
| 43 | **Files** tab → Device → card E in the USB reader (no image) → **Tools ▾** → **SSH check…** and **Startup and scheduled tasks…**; compare the card's SHA-256 before and after | Same results as for the card's image (SSH verdict and the startup list); no confirmation dialog; the card's volumes stay mounted; the hashes are equal (feature 009, SC-005) | ☐ | ☐ |
| 44 | **Tools ▾** on a 16–32 GiB image (or card) over USB 2.0 | Both tools answer within 5 s (SC-003); **Cancel** during "Analysing…" stops them at once and the tab stays usable | ☐ | ☐ |
| 45 | Windows 7 SP1 and Windows 11: **Tools** scenarios 1–8 of `specs/009-image-diagnostic-tools/quickstart.md` (menu, SSH wizard pages, the result for a key-only card and a Raspberry Pi card, startup list filter and search, **Copy** pasted into Notepad, **Save as…** twice to the same name asks before replacing) | All pass; the text of every control fits in your language (switch the language with a window open) | ☐ | ☐ |
| 46 | **Files** tab → Device → card E (FAT boot + ext4, FAT volume mounted) → **Edit** → confirm → change a text file, create a folder and a file, rename and delete one; afterwards compare the SHA-256 of the **boot partition range** before and after | Every change is visible at once; the FAT range hash is equal; no volume was dismounted; Linux `e2fsck -fn` on the ext4 partition reports no errors (feature 010, SC-009) | ☐ | ☐ |
| 47 | Step 46 with a write-protected card, and with a non-removable USB disk | Edit is refused with the reason; nothing is written | ☐ | ☐ |
| 48 | Edit a file on a card and pull the card out during the write; put it back and run `e2fsck -fn` on Linux | The file is entirely old or entirely new; at worst "unattached/free blocks" messages, no damaged files (SC-010) | ☐ | ☐ |
| 49 | **Files** tab → a real Raspberry Pi OS image (SSH enabled, no key of yours) → **Edit** → **Tools ▾** → **SSH check…** → **Add a key…** with your public key → **Save**; write the image to a card, boot the Pi, `ssh pi@host` with the matching private key | You can log in with the key; the wizard's verdict after the repair read "SSH should work: pi — a key"; the `.sha256` file was updated (feature 011, SC-001) | ☐ | ☐ |
| 50 | Step 49 on the physical card itself (Device mode, **Edit** → confirm) | The key works after booting; the FAT boot partition's hash is unchanged; no volume was dismounted | ☐ | ☐ |
| 51 | Break an image on purpose (`sudo systemctl disable ssh`, `AllowUsers other`, `usermod -s /usr/sbin/nologin pi`, `chmod 777 ~pi`), then use **Fix…** for each reason and boot it | After each **Fix…** the wizard turns to "SSH should work"; the Pi boots and accepts the login; `e2fsck -fn` of the saved image is clean (SC-002) | ☐ | ☐ |
| 52 | Windows 7 SP1 and Windows 11: the **Fix…**, **Add a key…** (with **Load…** of a `.pub` file) and **Undo** dialogs in all six languages, at 100 % and 150 % DPI | Nothing is clipped; a private key pasted into the box is refused and the box is cleared; **Undo** removes exactly one repair | ☐ | ☐ |
| 53 | **Image** tab → a real `raspios-*.img.xz` (feature 012) | The information shows "Compressed (xz)", the size after decompression and the partitions within 2 s; **Calculate checksums** saves `….img.xz.sha256` and `….img.sha256` | ☐ | ☐ |
| 54 | **Image** tab → Same as the image, Uncompressed → **Create image**; compare `certutil -hashfile` of the result with `xz -dc file \| sha256sum` on Linux | The two hashes are equal; the source `.img.xz` is unchanged; no `.img.xz` is offered as a result anywhere | ☐ | ☐ |
| 55 | Windows 7 SP1 and Windows 11: **Restore** tab → the `.img.xz` straight to a spare SD card, read-back verification on; boot a Raspberry Pi from it | Written without a separate unpacking step, verification passes, the Pi boots; the card's hash equals the hash of the decompressed image | ☐ | ☐ |
| 56 | Cut the `.img.xz` in half (or stop a download) and flip one byte in another copy; select each on the **Restore** tab | The cut file is refused as incomplete and the damaged one as damaged, in both cases before the card is touched when the end of the file shows it; the card's hash is unchanged | ☐ | ☐ |
| 57 | **Files** tab → the `.img.xz` | Hint to convert it on the **Image** tab; after converting to `.img` the ext4 partition can be browsed | ☐ | ☐ |
