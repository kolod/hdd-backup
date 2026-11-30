using System.IO;
using HddBackup.Core.Compression;
using HddBackup.Core.Tests.Fixtures;
using Xunit;

namespace HddBackup.Core.Tests.Compression
{
    public sealed class XzIndexTests
    {
        private sealed class CountingStream : MemoryStream
        {
            public long BytesRead;

            public CountingStream(byte[] data)
                : base(data)
            {
            }

            public override int Read(byte[] buffer, int offset, int count)
            {
                int n = base.Read(buffer, offset, count);
                BytesRead += n;
                return n;
            }
        }

        [Fact]
        public void TheSizeIsExactForEveryDecodableReferenceFile()
        {
            foreach (var name in XzFixtures.Decodable())
            {
                using (var stream = new MemoryStream(XzFixtures.Bytes(name)))
                {
                    Assert.Equal(XzFixtures.Expected(name).Size, XzIndex.ReadUncompressedSize(stream));
                }
            }
        }

        [Fact]
        public void TheSizeOfTwoStreamsAndOfPaddedStreamsIsTheSumOfThem()
        {
            using (var stream = new MemoryStream(XzFixtures.Bytes("mixed-two-streams")))
            {
                Assert.Equal(262144L, XzIndex.ReadUncompressedSize(stream));
            }

            using (var stream = new MemoryStream(XzFixtures.Bytes("mixed-padded")))
            {
                Assert.Equal(262144L, XzIndex.ReadUncompressedSize(stream));
            }
        }

        [Fact]
        public void ADamagedOrForeignTailGivesNullAndNeverThrows()
        {
            byte[] file = XzFixtures.Bytes("mixed-multi");
            foreach (var damaged in new[]
            {
                XzFixtures.Truncate(file, file.Length - 5),
                XzFixtures.FlipByte(file, file.Length - 1),
                XzFixtures.FlipByte(file, file.Length - 8),
                XzFixtures.FlipByte(file, file.Length - 30),
                new byte[10],
                new byte[4096],
                new byte[0]
            })
            {
                using (var stream = new MemoryStream(damaged))
                {
                    Assert.Null(XzIndex.ReadUncompressedSize(stream));
                }
            }
        }

        [Fact]
        public void OnlyTheTailOfTheFileIsRead()
        {
            using (var stream = new CountingStream(XzFixtures.Bytes("mixed-multi")))
            {
                Assert.Equal(262144L, XzIndex.ReadUncompressedSize(stream));
                Assert.True(stream.BytesRead < 64 * 1024, "read " + stream.BytesRead + " bytes");
            }
        }
    }
}
