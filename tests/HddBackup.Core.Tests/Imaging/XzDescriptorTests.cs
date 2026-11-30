using System.IO;
using HddBackup.Core.Errors;
using HddBackup.Core.Imaging;
using HddBackup.Core.Tests.Fixtures;
using Xunit;

namespace HddBackup.Core.Tests.Imaging
{
    /// <summary>What the program knows about an .img.xz file before it reads it all (feature 012).</summary>
    public sealed class XzDescriptorTests
    {
        private static string CopyAs(string fixture, string fileName)
        {
            string dir = TestPaths.NewTempDirectory();
            string path = Path.Combine(dir, fileName);
            File.Copy(XzFixtures.Path(fixture), path);
            return path;
        }

        [Fact]
        public void AnXzImageHasTheXzFormatAndItsExactDecompressedSize()
        {
            string path = CopyAs("image-single", "disk.img.xz");

            var image = ImageDescriptor.Load(path);

            Assert.Equal(ImageFormat.Xz, image.Format);
            Assert.Equal(33554432L, image.DataSize);
            Assert.Equal(33554432L, image.ProgressSize);
            Assert.Equal(new FileInfo(path).Length, image.FileSize);
        }

        [Fact]
        public void TheSizeOfStreamsOneAfterAnotherIsTheSum()
        {
            Assert.Equal(262144L, ImageDescriptor.Load(CopyAs("mixed-two-streams", "a.img.xz")).DataSize);
            Assert.Equal(262144L, ImageDescriptor.Load(CopyAs("mixed-padded", "b.img.xz")).DataSize);
        }

        [Fact]
        public void TheChecksumFilesFollowTheGzipRule()
        {
            string path = CopyAs("mixed-single", "disk.img.xz");

            Assert.Equal(path + ".sha256", ImageDescriptor.FileSidecarPath(path));
            Assert.Equal(Path.Combine(Path.GetDirectoryName(path), "disk.img.sha256"), ImageDescriptor.ContentSidecarPath(path));
            Assert.Equal("disk.img", ImageDescriptor.ContentFileName(path));
        }

        [Fact]
        public void TheStoredContentChecksumIsReadFromTheContentFile()
        {
            string path = CopyAs("mixed-single", "disk.img.xz");
            string expected = XzFixtures.Expected("mixed-single").Sha256;
            File.WriteAllText(ImageDescriptor.ContentSidecarPath(path), expected + " *disk.img\n");

            var image = ImageDescriptor.Load(path);

            Assert.NotNull(image.ContentChecksum);
            Assert.Equal(expected, image.ContentChecksum.Sha256);
        }

        [Fact]
        public void ANameThatSaysXzOverOtherContentIsNotAValidXzFile()
        {
            string dir = TestPaths.NewTempDirectory();
            string notXz = Path.Combine(dir, "fake.img.xz");
            File.WriteAllBytes(notXz, new byte[4096]);
            var error = Assert.Throws<ImagingException>(() => ImageDescriptor.Load(notXz));
            Assert.Equal(ErrorCode.NotXzImage, error.Code);

            string gzipUnderXzName = Path.Combine(dir, "gz.img.xz");
            File.Copy(FixtureImages.CompressedPath("edit-basic"), gzipUnderXzName);
            Assert.Equal(ErrorCode.NotXzImage, Assert.Throws<ImagingException>(() => ImageDescriptor.Load(gzipUnderXzName)).Code);
        }

        [Fact]
        public void ACutFileAndAFileWithADamagedIndexAreRefusedWhenTheyAreOpened()
        {
            byte[] file = XzFixtures.Bytes("mixed-multi");
            string dir = TestPaths.NewTempDirectory();
            string cut = Path.Combine(dir, "cut.img.xz");
            File.WriteAllBytes(cut, XzFixtures.Truncate(file, file.Length / 2));
            string damaged = Path.Combine(dir, "damaged.img.xz");
            File.WriteAllBytes(damaged, XzFixtures.FlipByte(file, file.Length - 20));

            Assert.Equal(ErrorCode.TruncatedImage, Assert.Throws<ImagingException>(() => ImageDescriptor.Load(cut)).Code);
            Assert.Equal(ErrorCode.CorruptImage, Assert.Throws<ImagingException>(() => ImageDescriptor.Load(damaged)).Code);
        }

        [Fact]
        public void TheSignatureDecidesWhenTheNameDoesNotSayXz()
        {
            var image = ImageDescriptor.Load(CopyAs("mixed-single", "download.bin"));

            Assert.Equal(ImageFormat.Xz, image.Format);
            Assert.Equal(262144L, image.DataSize);
        }

        [Fact]
        public void TheNameHelpersTellInputsFromOutputs()
        {
            Assert.True(ImageDescriptor.IsXzPath("a.IMG.XZ"));
            Assert.False(ImageDescriptor.IsGzipPath("a.img.xz"));
            Assert.True(ImageDescriptor.IsCompressedPath("a.img.xz"));
            Assert.True(ImageDescriptor.IsCompressedPath("a.img.gz"));
            Assert.False(ImageDescriptor.IsCompressedPath("a.img"));
        }
    }
}
