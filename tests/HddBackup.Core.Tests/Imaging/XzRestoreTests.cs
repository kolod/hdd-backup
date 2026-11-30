using System.IO;
using System.Linq;
using HddBackup.Core.Errors;
using HddBackup.Core.Progress;
using HddBackup.Core.Tests.Fakes;
using HddBackup.Core.Tests.Fixtures;
using Xunit;

namespace HddBackup.Core.Tests.Imaging
{
    /// <summary>Restoring an .img.xz image to a device (feature 012, user story 1).</summary>
    public sealed class XzRestoreTests
    {
        private static string CopyOf(string fixture)
        {
            string dir = TestPaths.NewTempDirectory();
            string path = Path.Combine(dir, fixture + ".img.xz");
            File.Copy(XzFixtures.Path(fixture), path);
            return path;
        }

        [Theory]
        [InlineData("mixed-single")]
        [InlineData("mixed-multi")]
        [InlineData("mixed-two-streams")]
        [InlineData("mixed-padded")]
        public void TheDeviceGetsExactlyTheDecompressedContent(string fixture)
        {
            string path = CopyOf(fixture);
            var access = new FakeDeviceAccess();
            var target = new MemoryBlockDevice(1 << 20, 512);
            target.Fill(0xEE);

            var result = EngineHarness.Restore(access, access.Add(2, target), path, verify: true);

            Assert.Equal(OperationState.Completed, result.State);
            var expected = XzFixtures.Expected(fixture);
            Assert.Equal(expected.Sha256, XzFixtures.Sha256Hex(target.Data.Take((int)expected.Size).ToArray()));
            Assert.True(result.ContentSha256 == expected.Sha256, "the content hash of the result differs");
            Assert.True(result.IsGzipImage, "a compressed image has two checksum files");
        }

        [Fact]
        public void ALargeSparseImageIsRestoredByteForByteWithVerification()
        {
            string path = CopyOf("image-multi");
            var access = new FakeDeviceAccess();
            var target = new MemoryBlockDevice(32L << 20, 512);
            target.Fill(0x11);

            var result = EngineHarness.Restore(access, access.Add(2, target), path, verify: true);

            Assert.Equal(OperationState.Completed, result.State);
            Assert.Equal(XzFixtures.Expected("image-multi").Sha256, XzFixtures.Sha256Hex(target.Data));
        }

        [Fact]
        public void NoUncompressedCopyIsWrittenNextToTheImage()
        {
            string path = CopyOf("mixed-multi");
            var access = new FakeDeviceAccess();
            var target = new MemoryBlockDevice(1 << 20, 512);

            var result = EngineHarness.Restore(access, access.Add(2, target), path, verify: true);

            Assert.Equal(OperationState.Completed, result.State);
            Assert.Equal(new[] { Path.GetFileName(path) }, Directory.GetFiles(Path.GetDirectoryName(path)).Select(Path.GetFileName).ToArray());
        }

        [Fact]
        public void AnImageLargerThanTheTargetIsRefusedBeforeAnythingIsWritten()
        {
            string path = CopyOf("mixed-single"); // 256 KiB after decompression
            var access = new FakeDeviceAccess();
            var target = new MemoryBlockDevice(128 * 1024, 512);

            var result = EngineHarness.Restore(access, access.Add(2, target), path, verify: true);

            Assert.Equal(OperationState.Failed, result.State);
            Assert.Equal(ErrorCode.SizeMismatch, result.ErrorCode);
            Assert.Equal(0, target.WriteCalls);
        }

        [Fact]
        public void ACancelledRestoreStopsInTheDefinedState()
        {
            string path = CopyOf("image-multi");
            var access = new FakeDeviceAccess();
            var target = new MemoryBlockDevice(32L << 20, 512);
            var cts = new System.Threading.CancellationTokenSource();
            cts.Cancel();

            var result = EngineHarness.Run(
                access,
                new HddBackup.Core.Imaging.OperationRequest
                {
                    Kind = HddBackup.Core.Imaging.OperationKind.RestoreDevice,
                    Device = access.Add(2, target),
                    ImagePath = path,
                    VerifyAfter = true
                },
                cts.Token);

            Assert.Equal(OperationState.Cancelled, result.State);
        }
    }
}
