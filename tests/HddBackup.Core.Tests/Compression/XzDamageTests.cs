using System;
using System.IO;
using HddBackup.Core.Compression;
using HddBackup.Core.Errors;
using HddBackup.Core.Tests.Fixtures;
using Xunit;

namespace HddBackup.Core.Tests.Compression
{
    /// <summary>A damaged, cut or unsupported xz file is always an error and never a short successful read (spec US4, SC-003).</summary>
    public sealed class XzDamageTests
    {
        private static ImagingException Fails(byte[] file)
        {
            try
            {
                using (var xz = new XzDecoderStream(new MemoryStream(file)))
                {
                    var buffer = new byte[1 << 20];
                    while (xz.Read(buffer, 0, buffer.Length) > 0)
                    {
                    }
                }
            }
            catch (ImagingException ex)
            {
                return ex;
            }

            return null;
        }

        private static string Decoded(byte[] file)
        {
            using (var xz = new XzDecoderStream(new MemoryStream(file)))
            using (var output = new MemoryStream())
            {
                xz.CopyTo(output);
                return XzFixtures.Sha256Hex(output.ToArray());
            }
        }

        [Theory]
        [InlineData("mixed-single")]
        [InlineData("mixed-multi")]
        [InlineData("image-check-sha256")]
        public void OneFlippedByteAnywhereIsAnError(string name)
        {
            byte[] file = XzFixtures.Bytes(name);
            int step = file.Length > 20000 ? 997 : 31;
            for (long i = 0; i < file.Length; i++)
            {
                // every byte of the start and the end, a sample of the middle
                if (i >= 80 && i < file.Length - 80 && i % step != 0)
                {
                    continue;
                }

                Assert.True(Fails(XzFixtures.FlipByte(file, i)) != null, name + ": a flipped byte at " + i + " was accepted");
            }
        }

        [Theory]
        [InlineData("mixed-single")]
        [InlineData("mixed-multi")]
        public void ACutFileIsReportedAsIncompleteAtEveryLength(string name)
        {
            byte[] file = XzFixtures.Bytes(name);
            for (long length = 1; length < file.Length; length += (length < 100 || length > file.Length - 100) ? 1 : 613)
            {
                var error = Fails(XzFixtures.Truncate(file, length));
                Assert.True(error != null, name + ": a file cut to " + length + " bytes was accepted");
                Assert.Equal(ErrorCode.TruncatedImage, error.Code);
            }
        }

        [Fact]
        public void AnEmptyFileAndWrongSignaturesAreNotXz()
        {
            Assert.Equal(ErrorCode.NotXzImage, Fails(new byte[0]).Code);
            Assert.Equal(ErrorCode.NotXzImage, Fails(new byte[] { 0x1F, 0x8B, 8, 0, 0, 0, 0, 0, 0, 3, 1, 2, 3, 4, 5, 6, 7, 8 }).Code);
            Assert.Equal(ErrorCode.NotXzImage, Fails(new byte[100]).Code);
            byte[] raw = new byte[4096];
            new Random(3).NextBytes(raw);
            Assert.Equal(ErrorCode.NotXzImage, Fails(raw).Code);
            byte[] file = XzFixtures.FlipByte(XzFixtures.Bytes("mixed-single"), 3);
            Assert.Equal(ErrorCode.NotXzImage, Fails(file).Code);
        }

        [Fact]
        public void DataAfterTheLastStreamIsAnErrorButZeroPaddingIsNot()
        {
            byte[] file = XzFixtures.Bytes("mixed-single");
            string expected = XzFixtures.Expected("mixed-single").Sha256;
            Assert.Equal(expected, Decoded(XzFixtures.Append(file, 0, 0, 0, 0)));
            Assert.Equal(expected, Decoded(XzFixtures.Append(file, new byte[16])));
            Assert.Equal(ErrorCode.CorruptImage, Fails(XzFixtures.Append(file, 0, 0, 0)).Code);
            Assert.Equal(ErrorCode.CorruptImage, Fails(XzFixtures.Append(file, 1, 2, 3, 4)).Code);
            Assert.Equal(ErrorCode.CorruptImage, Fails(XzFixtures.Append(file, 0, 0, 0, 0, 7)).Code);
        }

        [Fact]
        public void ASettingThatIsNotReadIsRefusedWithWhatItIs()
        {
            var bcj = Fails(XzFixtures.Bytes("small-bcj-x86"));
            Assert.Equal(ErrorCode.UnsupportedCompression, bcj.Code);
            Assert.Contains("filter", bcj.Detail);

            var dictionary = Fails(XzFixtures.Bytes("small-dict-128mib"));
            Assert.Equal(ErrorCode.UnsupportedCompression, dictionary.Code);
            Assert.Contains("128 MiB", dictionary.Detail);
        }

        [Fact]
        public void AnErrorInTheDataNamesAPosition()
        {
            byte[] file = XzFixtures.Bytes("mixed-single");
            var error = Fails(XzFixtures.FlipByte(file, file.Length / 2));
            Assert.NotNull(error);
            Assert.NotNull(error.Offset);
        }

        [Fact]
        public void ADamagedEndIsNeverReportedAsDone()
        {
            byte[] file = XzFixtures.Bytes("mixed-multi");
            Assert.NotNull(Fails(XzFixtures.FlipByte(file, file.Length - 20)));
        }
    }
}
