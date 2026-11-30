using System.IO;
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
    /// <summary>Verifying an .img.xz image against its checksum files and creating them (feature 012, user story 3).</summary>
    public sealed class XzVerifyTests
    {
        private static string CopyOf(string fixture)
        {
            string path = Path.Combine(TestPaths.NewTempDirectory(), "disk.img.xz");
            File.Copy(XzFixtures.Path(fixture), path);
            return path;
        }

        private static OperationResult Verify(string path, bool save = false)
        {
            return EngineHarness.Run(new FakeDeviceAccess(), new OperationRequest { Kind = OperationKind.VerifyImage, ImagePath = path, SaveMissingChecksums = save });
        }

        private static string Sha256OfFile(string path) => EngineHarness.ShaOfFile(path);

        [Fact]
        public void BothChecksumFilesAreCheckedAgainstTheFileAndItsContent()
        {
            string path = CopyOf("mixed-multi");
            File.WriteAllText(ImageDescriptor.FileSidecarPath(path), Sha256OfFile(path) + " *disk.img.xz\n");
            File.WriteAllText(ImageDescriptor.ContentSidecarPath(path), XzFixtures.Expected("mixed-multi").Sha256 + " *disk.img\n");

            var result = Verify(path);

            Assert.Equal(OperationState.Completed, result.State);
            Assert.Equal(2, result.Verifications.Count);
            Assert.All(result.Verifications, v => Assert.Equal(VerificationStatus.Match, v.Status));
        }

        [Fact]
        public void AWrongContentChecksumIsAMismatch()
        {
            string path = CopyOf("mixed-multi");
            File.WriteAllText(ImageDescriptor.ContentSidecarPath(path), new string('a', 64) + " *disk.img\n");

            var result = Verify(path);

            Assert.Equal(OperationState.Failed, result.State);
            Assert.Equal(ErrorCode.ChecksumMismatch, result.ErrorCode);
            Assert.Contains(result.Verifications, v => v.Kind == ChecksumKind.Content && v.Status == VerificationStatus.Mismatch);
        }

        [Fact]
        public void AWrongFileChecksumIsAMismatch()
        {
            string path = CopyOf("mixed-multi");
            File.WriteAllText(ImageDescriptor.FileSidecarPath(path), new string('b', 64) + " *disk.img.xz\n");

            var result = Verify(path);

            Assert.Equal(OperationState.Failed, result.State);
            Assert.Contains(result.Verifications, v => v.Kind == ChecksumKind.File && v.Status == VerificationStatus.Mismatch);
        }

        [Fact]
        public void WithoutChecksumFilesBothAreCalculatedAndSavedWithTheRightLabels()
        {
            string path = CopyOf("mixed-multi");
            string dir = Path.GetDirectoryName(path);

            var result = Verify(path, save: true);

            Assert.Equal(OperationState.Completed, result.State);
            Assert.Equal(new[] { "disk.img.sha256", "disk.img.xz.sha256" }, Directory.GetFiles(dir, "*.sha256").Select(Path.GetFileName).OrderBy(n => n).ToArray());
            var file = ChecksumFile.Read(ImageDescriptor.FileSidecarPath(path), ChecksumKind.File);
            var content = ChecksumFile.Read(ImageDescriptor.ContentSidecarPath(path), ChecksumKind.Content);
            Assert.Equal(Sha256OfFile(path), file.Sha256);
            Assert.Equal("disk.img.xz", file.Label);
            Assert.Equal(XzFixtures.Expected("mixed-multi").Sha256, content.Sha256);
            Assert.Equal("disk.img", content.Label);
        }

        [Fact]
        public void ProgressIsAPercentageOfTheDecompressedSizeFromTheStart()
        {
            string path = CopyOf("image-multi");
            var image = ImageDescriptor.Load(path);

            Assert.Equal(33554432L, image.DataSize);
            Assert.Equal(image.DataSize, image.ProgressSize);
            Assert.Equal(OperationState.Completed, Verify(path).State);
        }

        [Fact]
        public void ADamagedFileFailsTheVerificationWithTheReadError()
        {
            string path = CopyOf("mixed-multi");
            File.WriteAllBytes(path, XzFixtures.FlipByte(File.ReadAllBytes(path), 70000));

            var result = Verify(path);

            Assert.Equal(OperationState.Failed, result.State);
            Assert.Equal(ErrorCode.CorruptImage, result.ErrorCode);
        }
    }
}
