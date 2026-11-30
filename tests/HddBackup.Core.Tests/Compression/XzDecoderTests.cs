using System;
using System.IO;
using HddBackup.Core.Compression;
using HddBackup.Core.Tests.Fixtures;
using Xunit;

namespace HddBackup.Core.Tests.Compression
{
    public sealed class XzDecoderTests
    {
        public static System.Collections.Generic.IEnumerable<object[]> Names()
        {
            foreach (var name in XzFixtures.Decodable())
            {
                yield return new object[] { name };
            }
        }

        private static byte[] Decode(byte[] file, int bufferSize)
        {
            using (var xz = new XzDecoderStream(new MemoryStream(file)))
            using (var output = new MemoryStream())
            {
                var buffer = new byte[bufferSize];
                int n;
                long last = 0;
                while ((n = xz.Read(buffer, 0, buffer.Length)) > 0)
                {
                    output.Write(buffer, 0, n);
                    Assert.True(xz.Position >= last);
                    last = xz.Position;
                }

                Assert.Equal(output.Length, xz.Position);
                return output.ToArray();
            }
        }

        [Theory]
        [MemberData(nameof(Names))]
        public void EveryReferenceFileDecodesToTheContentTheToolSaw(string name)
        {
            byte[] content = Decode(XzFixtures.Bytes(name), 1 << 20);
            var expected = XzFixtures.Expected(name);
            Assert.Equal(expected.Size, content.Length);
            Assert.Equal(expected.Sha256, XzFixtures.Sha256Hex(content));
        }

        [Theory]
        [InlineData(1)]
        [InlineData(7)]
        [InlineData(4096)]
        public void TheBufferSizeDoesNotChangeTheContent(int bufferSize)
        {
            foreach (var name in new[] { "mixed-single", "mixed-multi", "mixed-two-streams", "mixed-padded", "image-check-sha256" })
            {
                if (name.StartsWith("image") && bufferSize < 4096)
                {
                    continue; // 32 MiB one byte at a time would only test patience
                }

                byte[] content = Decode(XzFixtures.Bytes(name), bufferSize);
                Assert.Equal(XzFixtures.Expected(name).Sha256, XzFixtures.Sha256Hex(content));
            }
        }

        [Fact]
        public void TheEndOfTheContentIsReportedOnlyAfterTheWholeFileWasChecked()
        {
            byte[] file = XzFixtures.Bytes("mixed-padded");
            using (var xz = new XzDecoderStream(new MemoryStream(file)))
            {
                var buffer = new byte[1 << 20];
                while (xz.Read(buffer, 0, buffer.Length) > 0)
                {
                }

                Assert.Equal(file.Length, xz.CompressedPosition);
            }
        }
    }
}
