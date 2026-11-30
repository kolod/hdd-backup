using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using HddBackup.Core.Errors;
using HddBackup.Core.Formats;
using HddBackup.Core.Imaging;
using HddBackup.Core.Progress;
using HddBackup.Core.Tests.Fakes;
using HddBackup.Core.Tests.Fixtures;
using Xunit;

namespace HddBackup.Core.Tests.Imaging
{
    /// <summary>Converting an .img.xz image to .img or .img.gz (feature 012, user story 2).</summary>
    public sealed class XzConvertTests
    {
        private static string CopyOf(string fixture, out string directory)
        {
            directory = TestPaths.NewTempDirectory();
            string path = Path.Combine(directory, "disk.img.xz");
            File.Copy(XzFixtures.Path(fixture), path);
            return path;
        }

        private static OperationResult Convert(string source, string output, CompressionChoice compression = CompressionChoice.Optimal)
        {
            return EngineHarness.Run(new FakeDeviceAccess(), new OperationRequest
            {
                Kind = OperationKind.ConvertImage,
                ImagePath = source,
                OutputPath = output,
                Compression = compression,
                EjectAfter = false
            });
        }

        [Theory]
        [InlineData("mixed-single")]
        [InlineData("mixed-multi")]
        [InlineData("mixed-two-streams")]
        public void XzToRawEqualsTheContentAndHasItsChecksumFile(string fixture)
        {
            string source = CopyOf(fixture, out string dir);
            string output = Path.Combine(dir, "disk.img");
            var expected = XzFixtures.Expected(fixture);

            var result = Convert(source, output);

            Assert.Equal(OperationState.Completed, result.State);
            Assert.Equal(expected.Sha256, XzFixtures.Sha256Hex(File.ReadAllBytes(output)));
            var sidecar = ChecksumFile.Read(ImageDescriptor.FileSidecarPath(output), ChecksumKind.File);
            Assert.Equal(expected.Sha256, sidecar.Sha256);
        }

        [Fact]
        public void XzToGzipDecompressesWithStandardToolsToTheSameBytesAndHasBothChecksumFiles()
        {
            string source = CopyOf("mixed-multi", out string dir);
            string output = Path.Combine(TestPaths.NewTempDirectory(), "disk.img.gz");

            var result = Convert(source, output);

            Assert.Equal(OperationState.Completed, result.State);
            byte[] content;
            using (var gzip = new GZipStream(File.OpenRead(output), CompressionMode.Decompress))
            using (var ms = new MemoryStream())
            {
                gzip.CopyTo(ms);
                content = ms.ToArray();
            }

            Assert.Equal(XzFixtures.Expected("mixed-multi").Sha256, XzFixtures.Sha256Hex(content));
            Assert.True(File.Exists(ImageDescriptor.FileSidecarPath(output)));
            Assert.True(File.Exists(ImageDescriptor.ContentSidecarPath(output)));
        }

        [Fact]
        public void TheSourceIsNotChanged()
        {
            string source = CopyOf("mixed-multi", out string dir);
            string before = EngineHarness.ShaOfFile(source);
            DateTimeStamp(source, out long ticks);

            Assert.Equal(OperationState.Completed, Convert(source, Path.Combine(dir, "disk.img")).State);

            Assert.Equal(before, EngineHarness.ShaOfFile(source));
            DateTimeStamp(source, out long after);
            Assert.Equal(ticks, after);
        }

        private static void DateTimeStamp(string path, out long ticks)
        {
            ticks = File.GetLastWriteTimeUtc(path).Ticks;
        }

        [Fact]
        public void AWrongStoredContentChecksumStopsTheConversionAndLeavesNoResult()
        {
            string source = CopyOf("mixed-multi", out string dir);
            File.WriteAllText(ImageDescriptor.ContentSidecarPath(source), new string('0', 64) + " *disk.img\n");
            string output = Path.Combine(TestPaths.NewTempDirectory(), "disk.img");

            var result = Convert(source, output);

            Assert.Equal(OperationState.Failed, result.State);
            Assert.Equal(ErrorCode.ChecksumMismatch, result.ErrorCode);
            Assert.False(File.Exists(output));
            Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(output)));
        }

        [Fact]
        public void ADamagedSourceLeavesNoResultAndNoTemporaryFile()
        {
            string source = CopyOf("mixed-multi", out string dir);
            File.WriteAllBytes(source, XzFixtures.FlipByte(File.ReadAllBytes(source), 50000));
            string outDir = TestPaths.NewTempDirectory();

            var result = Convert(source, Path.Combine(outDir, "disk.img"));

            Assert.Equal(OperationState.Failed, result.State);
            Assert.Equal(ErrorCode.CorruptImage, result.ErrorCode);
            Assert.Empty(Directory.GetFiles(outDir));
        }

        [Fact]
        public void ACutSourceIsReportedAsIncomplete()
        {
            string source = CopyOf("mixed-multi", out string dir);
            File.WriteAllBytes(source, XzFixtures.Truncate(File.ReadAllBytes(source), 50000));
            string outDir = TestPaths.NewTempDirectory();

            var result = Convert(source, Path.Combine(outDir, "disk.img"));

            Assert.Equal(OperationState.Failed, result.State);
            Assert.Equal(ErrorCode.TruncatedImage, result.ErrorCode);
            Assert.Empty(Directory.GetFiles(outDir));
        }

        [Fact]
        public void AnXzSourceIsNeverTheSameFormatAsTheOutput()
        {
            string source = CopyOf("mixed-single", out string dir);

            Assert.Equal(OperationState.Completed, Convert(source, Path.Combine(dir, "a.img")).State);
            Assert.Equal(OperationState.Completed, Convert(source, Path.Combine(dir, "b.img.gz")).State);
        }

        [Fact]
        public void ConvertingToXzIsNotPossible()
        {
            string source = CopyOf("mixed-single", out string dir);

            var result = Convert(source, Path.Combine(dir, "disk2.img.xz"));

            Assert.Equal(OperationState.Failed, result.State);
            Assert.Equal(ErrorCode.InvalidRequest, result.ErrorCode);
            Assert.False(File.Exists(Path.Combine(dir, "disk2.img.xz")));
        }
    }
}
