using System.IO;
using System.Linq;
using HddBackup.Core.Errors;
using HddBackup.Core.Imaging;
using HddBackup.Core.Progress;
using HddBackup.Core.Tests.Fakes;
using HddBackup.Core.Tests.Fixtures;
using Xunit;

namespace HddBackup.Core.Tests.Imaging
{
    /// <summary>A damaged, cut or unsupported xz image gives its own error and leaves nothing behind (feature 012, user story 4).</summary>
    public sealed class XzErrorFlowTests
    {
        private static string Write(byte[] bytes)
        {
            string path = Path.Combine(TestPaths.NewTempDirectory(), "disk.img.xz");
            File.WriteAllBytes(path, bytes);
            return path;
        }

        private static OperationResult Restore(string path, MemoryBlockDevice target)
        {
            var access = new FakeDeviceAccess();
            return EngineHarness.Restore(access, access.Add(2, target), path, verify: true);
        }

        [Fact]
        public void AnImageWhoseIndexIsDamagedIsRefusedBeforeAnythingIsWritten()
        {
            byte[] file = XzFixtures.Bytes("mixed-multi");
            string path = Write(XzFixtures.FlipByte(file, file.Length - 20));
            var target = new MemoryBlockDevice(1 << 20, 512);

            var result = Restore(path, target);

            Assert.Equal(OperationState.Failed, result.State);
            Assert.Equal(ErrorCode.CorruptImage, result.ErrorCode);
            Assert.Equal(0, target.WriteCalls);
        }

        [Fact]
        public void ADamagedImageStopsTheRestoreAndSaysHowMuchWasWritten()
        {
            string path = Write(XzFixtures.FlipByte(XzFixtures.Bytes("mixed-multi"), 70000));
            var target = new MemoryBlockDevice(1 << 20, 512);

            var result = Restore(path, target);

            Assert.Equal(OperationState.Failed, result.State);
            Assert.Equal(ErrorCode.CorruptImage, result.ErrorCode);
            Assert.NotNull(result.ErrorOffset);
            Assert.False(result.ContentComplete, "a damaged image must never be reported as a complete restore");
        }

        [Fact]
        public void ACutImageIsReportedAsIncompleteBeforeAnythingIsWritten()
        {
            string path = Write(XzFixtures.Truncate(XzFixtures.Bytes("mixed-multi"), 60000));
            var target = new MemoryBlockDevice(1 << 20, 512);

            var result = Restore(path, target);

            Assert.Equal(OperationState.Failed, result.State);
            Assert.Equal(ErrorCode.TruncatedImage, result.ErrorCode);
            Assert.False(result.ContentComplete);
            Assert.Equal(0, target.WriteCalls); // the index at the end is read first: a cut file is refused before any write
        }

        [Fact]
        public void ANonXzFileWithAnXzNameIsRefusedBeforeAnythingIsWritten()
        {
            string path = Write(new byte[8192]);
            var target = new MemoryBlockDevice(1 << 20, 512);

            var result = Restore(path, target);

            Assert.Equal(OperationState.Failed, result.State);
            Assert.Equal(ErrorCode.NotXzImage, result.ErrorCode);
            Assert.Equal(0, target.WriteCalls);
        }

        [Theory]
        [InlineData("small-bcj-x86")]
        [InlineData("small-dict-128mib")]
        public void ASettingThatIsNotReadIsRefusedBeforeAnythingIsWritten(string fixture)
        {
            string path = Write(XzFixtures.Bytes(fixture));
            var target = new MemoryBlockDevice(1 << 20, 512);

            var result = Restore(path, target);

            Assert.Equal(OperationState.Failed, result.State);
            Assert.Equal(ErrorCode.UnsupportedCompression, result.ErrorCode);
            Assert.Equal(0, target.WriteCalls);
        }

        [Theory]
        [InlineData("small-bcj-x86", ErrorCode.UnsupportedCompression)]
        [InlineData("small-dict-128mib", ErrorCode.UnsupportedCompression)]
        public void AConversionOfAnUnsupportedImageLeavesNothing(string fixture, ErrorCode expected)
        {
            string path = Write(XzFixtures.Bytes(fixture));
            string outDir = TestPaths.NewTempDirectory();

            var result = EngineHarness.Run(
                new FakeDeviceAccess(),
                new HddBackup.Core.Imaging.OperationRequest
                {
                    Kind = HddBackup.Core.Imaging.OperationKind.ConvertImage,
                    ImagePath = path,
                    OutputPath = Path.Combine(outDir, "disk.img")
                });

            Assert.Equal(OperationState.Failed, result.State);
            Assert.Equal(expected, result.ErrorCode);
            Assert.Empty(Directory.GetFiles(outDir));
        }
    }
}
