using System.IO;
using System.Linq;
using HddBackup.Core.Browsing;
using HddBackup.Core.Editing;
using HddBackup.Core.Imaging;
using HddBackup.Core.Progress;
using HddBackup.Core.Tests.Fakes;
using HddBackup.Core.Tests.Fixtures;
using HddBackup.Core.Tests.Imaging;
using Xunit;

namespace HddBackup.Core.Tests.Browsing
{
    /// <summary>The Files tab does not open a compressed image, xz as little as gzip; converting first is the way (feature 012, user story 5).</summary>
    public sealed class XzBrowseEditTests
    {
        private static string CopyXz(string fixture)
        {
            string path = Path.Combine(TestPaths.NewTempDirectory(), fixture + ".img.xz");
            File.Copy(XzFixtures.Path(fixture), path);
            return path;
        }

        [Fact]
        public void AnXzImageIsNotOpenedAndTheProblemIsTheSameAsForGzip()
        {
            string gzip = Path.Combine(TestPaths.NewTempDirectory(), "rpi-like-4k.img.gz");
            File.Copy(FixtureImages.CompressedPath("rpi-like-4k"), gzip);

            using (var fromXz = BrowseSource.OpenImage(CopyXz("rpi-like-4k")))
            using (var fromGzip = BrowseSource.OpenImage(gzip))
            {
                Assert.Equal(BrowseProblem.NeedsConversion, fromGzip.Problem);
                Assert.Equal(fromGzip.Problem, fromXz.Problem);
                Assert.Empty(fromXz.Browsable);
            }
        }

        [Fact]
        public void EditingAnXzImageIsRefusedAsCompressed()
        {
            var error = Assert.Throws<EditRefusedException>(() => ImageEditSession.Open(CopyXz("rpi-like-4k")));
            Assert.Equal(EditRefused.Compressed, error.Reason);
        }

        [Fact]
        public void AfterConvertingToRawTheImageCanBeBrowsed()
        {
            string source = CopyXz("rpi-like-4k");
            string output = Path.Combine(Path.GetDirectoryName(source), "rpi-like-4k.img");

            var result = EngineHarness.Run(
                new FakeDeviceAccess(),
                new OperationRequest { Kind = OperationKind.ConvertImage, ImagePath = source, OutputPath = output });

            Assert.Equal(OperationState.Completed, result.State);
            using (var browse = BrowseSource.OpenImage(output))
            {
                Assert.Equal(BrowseProblem.None, browse.Problem);
                Assert.NotEmpty(browse.Browsable);
            }
        }
    }
}
