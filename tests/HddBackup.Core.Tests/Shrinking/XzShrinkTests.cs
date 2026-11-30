using System;
using System.IO;
using System.Linq;
using System.Threading;
using HddBackup.Core.Errors;
using HddBackup.Core.Imaging;
using HddBackup.Core.Progress;
using HddBackup.Core.Shrinking;
using HddBackup.Core.Tests.Fakes;
using HddBackup.Core.Tests.Fixtures;
using HddBackup.Core.Tests.Imaging;
using Xunit;

namespace HddBackup.Core.Tests.Shrinking
{
    /// <summary>An .img.xz image is an input of the shrink like an .img.gz one; the result is never xz (feature 012, user story 5).</summary>
    public sealed class XzShrinkTests : IDisposable
    {
        private readonly TempDirs _temp = new TempDirs();

        public void Dispose() => _temp.Dispose();

        private string CopyXz()
        {
            string path = Path.Combine(_temp.New(), "rpi-like-4k.img.xz");
            File.Copy(XzFixtures.Path("rpi-like-4k"), path);
            return path;
        }

        [Fact]
        public void TheAnalysisOfAnXzImageEqualsTheAnalysisOfTheSameContentAsGzip()
        {
            var xz = ShrinkPlanner.Analyze(CopyXz(), CancellationToken.None);
            var gzip = ShrinkPlanner.Analyze(FixtureImages.CompressedPath("rpi-like-4k"), CancellationToken.None);

            Assert.True(xz.SourceIsCompressed);
            Assert.True(xz.IsShrinkable, string.Join("; ", xz.Blockers));
            Assert.Equal(gzip.SourceImageBytes, xz.SourceImageBytes);
            Assert.Equal(gzip.MinimumImageBytes, xz.MinimumImageBytes);
            Assert.Equal(gzip.UsedDataBytes, xz.UsedDataBytes);
            Assert.Equal(gzip.Partitions.Count, xz.Partitions.Count);
            Assert.Equal(gzip.Blockers.Count, xz.Blockers.Count);
        }

        [Fact]
        public void TheRequiredDeviceSizeOfAnXzImageIsKnown()
        {
            Assert.Equal(new FileInfo(FixtureImages.RawPath("rpi-like-4k")).Length, ShrinkPlanner.RequiredDeviceBytes(CopyXz()));
        }

        [Fact]
        public void ShrinkingAnXzImageGivesTheSameImageAsShrinkingTheGzipOne()
        {
            string xzSource = CopyXz();
            string gzipSource = Path.Combine(_temp.New(), "rpi-like-4k.img.gz");
            File.Copy(FixtureImages.CompressedPath("rpi-like-4k"), gzipSource);
            string xzOut = Path.Combine(_temp.New(), "from-xz.img");
            string gzipOut = Path.Combine(_temp.New(), "from-gz.img");

            var fromXz = ImageShrinkerTests.Shrink(xzSource, xzOut);
            var fromGzip = ImageShrinkerTests.Shrink(gzipSource, gzipOut);

            Assert.Equal(OperationState.Completed, fromXz.State);
            Assert.Equal(OperationState.Completed, fromGzip.State);
            Assert.Equal(EngineHarness.ShaOfFile(gzipOut), EngineHarness.ShaOfFile(xzOut));
            Assert.Equal(new[] { "from-xz.img", "from-xz.img.sha256" }.OrderBy(n => n), Directory.GetFiles(Path.GetDirectoryName(xzOut)).Select(Path.GetFileName).OrderBy(n => n));
        }

        [Fact]
        public void TheShrunkResultOfAnXzImageCanBeGzipButNeverXz()
        {
            string source = CopyXz();
            string gzipOut = Path.Combine(_temp.New(), "small.img.gz");

            Assert.Equal(OperationState.Completed, ImageShrinkerTests.Shrink(source, gzipOut).State);
            Assert.True(File.Exists(gzipOut));

            string xzOut = Path.Combine(_temp.New(), "small.img.xz");
            var refused = ImageShrinkerTests.Shrink(source, xzOut);
            Assert.Equal(OperationState.Failed, refused.State);
            Assert.Equal(ErrorCode.InvalidRequest, refused.ErrorCode);
            Assert.False(File.Exists(xzOut));
        }

        [Fact]
        public void TheWorkCopyOfADamagedXzSourceIsRemovedWhenTheShrinkFails()
        {
            string source = CopyXz();
            File.WriteAllBytes(source, XzFixtures.FlipByte(File.ReadAllBytes(source), 1_000_000));
            string outDir = _temp.New();

            var result = ImageShrinkerTests.Shrink(source, Path.Combine(outDir, "small.img"));

            Assert.Equal(OperationState.Failed, result.State);
            Assert.Empty(Directory.GetFiles(outDir));
        }
    }
}
