using System;
using System.IO;
using System.Linq;
using HddBackup.Core.Devices;
using HddBackup.Core.Ext4;
using HddBackup.Core.Tests.Fixtures;
using Xunit;

namespace HddBackup.Core.Tests.Ext4
{
    /// <summary>
    /// The root block of an indexed directory has an unused field in its dx_tail; on some cards it holds bytes that look
    /// like a directory entry tail. The kernel and e2fsck still treat the block as an index root (its ".." entry runs to
    /// the end of the block), and so must the reader: no "block checksum mismatch" on such a directory.
    /// </summary>
    public sealed class HtreeRootChecksumTests : IDisposable
    {
        private readonly TempDirs _temp = new TempDirs();

        public void Dispose() => _temp.Dispose();

        private string MakeIndexRootLookingLikeATail(string fixture)
        {
            string image = Path.Combine(_temp.New(), fixture + ".img");
            File.Copy(FixtureImages.RawPath(fixture), image);
            long blockOffset;
            byte[] block;
            using (var device = FileBlockDevice.OpenRead(image))
            using (var window = new PartitionView(device, 0, device.Size))
            using (var reader = new Ext4Reader(window))
            {
                Assert.True(reader.Superblock.HasMetadataCsum, "the fixture needs metadata_csum");
                var folder = reader.ReadDirectory(reader.ReadInode(Ext4CopyPlan.RootInode))
                    .Where(e => !e.IsDot && !e.IsDotDot && e.NameText != "lost+found")
                    .Select(e => reader.ReadInode(e.Inode)).First(d => d.IsDirectory);
                var first = reader.MapFile(folder).First();
                blockOffset = first.Physical * reader.BlockSize;
                int bs = reader.BlockSize;
                block = new byte[bs];
                // "." (12 bytes), ".." running to the end of the block, then an index root; the last 12 bytes look like a tail
                // whose checksum is not the entry checksum
                BitConverter.GetBytes((uint)(folder.Number)).CopyTo(block, 0);
                BitConverter.GetBytes((ushort)(12)).CopyTo(block, 4);
                block[6] = 1;
                block[7] = 2;
                block[8] = (byte)'.';
                BitConverter.GetBytes((uint)(Ext4CopyPlan.RootInode)).CopyTo(block, 12);
                BitConverter.GetBytes((ushort)(bs - 12)).CopyTo(block, 16);
                block[18] = 2;
                block[19] = 2;
                block[20] = (byte)'.';
                block[21] = (byte)'.';
                BitConverter.GetBytes((ushort)(12)).CopyTo(block, bs - 8);
                block[bs - 5] = 0xDE;
                BitConverter.GetBytes((uint)(0x12345678)).CopyTo(block, bs - 4);
            }

            using (var stream = new FileStream(image, FileMode.Open, FileAccess.Write, FileShare.None))
            {
                stream.Position = blockOffset;
                stream.Write(block, 0, block.Length);
            }

            return image;
        }

        [Fact]
        public void AnIndexRootWhoseDxTailLooksLikeAnEntryTailIsNotACorruptDirectory()
        {
            string image = MakeIndexRootLookingLikeATail("browse-names");
            using (var device = FileBlockDevice.OpenRead(image))
            using (var window = new PartitionView(device, 0, device.Size))
            using (var reader = new Ext4Reader(window))
            {
                var folder = reader.ReadDirectory(reader.ReadInode(Ext4CopyPlan.RootInode))
                    .Where(e => !e.IsDot && !e.IsDotDot && e.NameText != "lost+found")
                    .Select(e => reader.ReadInode(e.Inode)).First(d => d.IsDirectory);
                var entries = reader.ReadDirectory(folder);
                Assert.Contains(entries, e => e.IsDot);
                Assert.Contains(entries, e => e.IsDotDot);
            }
        }

        [Fact]
        public void ALeafBlockWithAWrongChecksumIsStillRefused()
        {
            string image = Path.Combine(_temp.New(), "leaf.img");
            File.Copy(FixtureImages.RawPath("browse-names"), image);
            long checksumOffset;
            using (var device = FileBlockDevice.OpenRead(image))
            using (var window = new PartitionView(device, 0, device.Size))
            using (var reader = new Ext4Reader(window))
            {
                var folder = reader.ReadDirectory(reader.ReadInode(Ext4CopyPlan.RootInode))
                    .Where(e => !e.IsDot && !e.IsDotDot && e.NameText != "lost+found")
                    .Select(e => reader.ReadInode(e.Inode)).First(d => d.IsDirectory);
                checksumOffset = (reader.MapFile(folder).First().Physical * reader.BlockSize) + reader.BlockSize - 4;
            }

            using (var stream = new FileStream(image, FileMode.Open, FileAccess.Write, FileShare.None))
            {
                stream.Position = checksumOffset;
                stream.Write(new byte[] { 1, 2, 3, 4 }, 0, 4);
            }

            using (var device = FileBlockDevice.OpenRead(image))
            using (var window = new PartitionView(device, 0, device.Size))
            using (var reader = new Ext4Reader(window))
            {
                var folder = reader.ReadDirectory(reader.ReadInode(Ext4CopyPlan.RootInode))
                    .Where(e => !e.IsDot && !e.IsDotDot && e.NameText != "lost+found")
                    .Select(e => reader.ReadInode(e.Inode)).First(d => d.IsDirectory);
                Assert.Throws<Ext4FormatException>(() => reader.ReadDirectory(folder));
            }
        }
    }
}
