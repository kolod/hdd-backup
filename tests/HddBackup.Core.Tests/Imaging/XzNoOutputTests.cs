using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using HddBackup.Core.Errors;
using HddBackup.Core.Imaging;
using HddBackup.Core.Progress;
using HddBackup.Core.Tests.Fakes;
using HddBackup.Core.Tests.Fixtures;
using Xunit;

namespace HddBackup.Core.Tests.Imaging
{
    /// <summary>xz is an input only (constitution Principle II, spec FR-002 and SC-004): nothing may create it or offer it as a result.</summary>
    public sealed class XzNoOutputTests
    {
        private static string Resources()
        {
            var dir = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
            while (dir != null && !File.Exists(Path.Combine(dir.FullName, "HddBackup.sln")))
            {
                dir = dir.Parent;
            }

            Assert.NotNull(dir);
            return Path.Combine(dir.FullName, "src", "HddBackup.App", "Resources");
        }

        [Fact]
        public void AnOutputNamedLikeAnXzImageIsRefusedByEveryOperationThatWritesAnImage()
        {
            string dir = TestPaths.NewTempDirectory();
            string source = Path.Combine(dir, "disk.img.xz");
            File.Copy(XzFixtures.Path("mixed-single"), source);
            string raw = Path.Combine(dir, "plain.img");
            File.WriteAllBytes(raw, new byte[1 << 20]);
            var access = new FakeDeviceAccess();
            string target = Path.Combine(dir, "result.img.xz");

            var convert = EngineHarness.Run(access, new OperationRequest { Kind = OperationKind.ConvertImage, ImagePath = source, OutputPath = target });
            var shrink = EngineHarness.Run(access, new OperationRequest { Kind = OperationKind.ShrinkImage, ImagePath = raw, ShrinkOutputPath = target });
            var backup = EngineHarness.Backup(access, access.Add(1, new MemoryBlockDevice(1 << 20, 512)), target);

            foreach (var result in new[] { convert, shrink, backup })
            {
                Assert.Equal(OperationState.Failed, result.State);
                Assert.Equal(ErrorCode.InvalidRequest, result.ErrorCode);
            }

            Assert.False(File.Exists(target));
            Assert.False(File.Exists(target + ".partial"));
            Assert.False(File.Exists(target + ".sha256"));
        }

        [Fact]
        public void TheDefaultNameOfAConversionFromXzHasNoXzInIt()
        {
            Assert.Equal("disk", ImageFileName.Stem("disk.img.xz"));
            Assert.Equal("disk.img", ImageFileName.WithExtension("disk.img.xz", gzip: false));
            Assert.Equal("disk.img.gz", ImageFileName.WithExtension("disk.img.xz", gzip: true));
            Assert.Equal("disk.img", ImageFileName.WithExtension("C:\\images\\disk.IMG.XZ", gzip: false).Substring("C:\\images\\".Length));
        }

        [Fact]
        public void NoFileDialogForAResultListsXzInAnyLanguage()
        {
            foreach (var file in new[] { "Strings.resx", "Strings.uk.resx", "Strings.de.resx", "Strings.fr.resx", "Strings.es.resx", "Strings.ja.resx" })
            {
                var table = XDocument.Load(Path.Combine(Resources(), file)).Root.Elements("data")
                    .ToDictionary(e => (string)e.Attribute("name"), e => (string)e.Element("value"));
                Assert.DoesNotContain("xz", table["Dialog_ImageFilter_Save"], StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain("xz", table["Dialog_ShrinkFilter"], StringComparison.OrdinalIgnoreCase);
                Assert.Contains("*.img.xz", table["Dialog_ImageFilter_Open"]);
            }
        }
    }
}
