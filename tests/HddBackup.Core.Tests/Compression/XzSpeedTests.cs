using System;
using System.Diagnostics;
using System.IO;
using HddBackup.Core.Compression;
using Xunit;
using Xunit.Abstractions;

namespace HddBackup.Core.Tests.Compression
{
    /// <summary>
    /// Speed and memory of the decoder on a real, large xz file (research R-12). Opt-in: set HDDBACKUP_XZ_SPEED_FILE to the path of
    /// an .xz file of at least a few hundred MiB (for example a Raspberry Pi OS image, or `cat /usr/bin/* | head -c 256M | xz -6`).
    /// </summary>
    public sealed class XzSpeedTests
    {
        private const string Variable = "HDDBACKUP_XZ_SPEED_FILE";
        private readonly ITestOutputHelper _output;

        public XzSpeedTests(ITestOutputHelper output)
        {
            _output = output;
        }

        [OptInFact(Variable)]
        public void DecodingIsFastEnoughAndDoesNotGrowTheMemory()
        {
            string path = Environment.GetEnvironmentVariable(Variable);
            long before = GC.GetTotalMemory(true);
            var watch = Stopwatch.StartNew();
            long total = 0;
            long peak = 0;
            string expectedHash = Environment.GetEnvironmentVariable("HDDBACKUP_XZ_SPEED_SHA256");
            var hash = expectedHash == null ? null : System.Security.Cryptography.IncrementalHash.CreateHash(System.Security.Cryptography.HashAlgorithmName.SHA256);
            using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20))
            using (var xz = new XzDecoderStream(file))
            {
                var buffer = new byte[1 << 20];
                int n;
                int round = 0;
                while ((n = xz.Read(buffer, 0, buffer.Length)) > 0)
                {
                    total += n;
                    hash?.AppendData(buffer, 0, n);
                    if (++round % 64 == 0)
                    {
                        peak = Math.Max(peak, GC.GetTotalMemory(false) - before);
                    }
                }
            }

            watch.Stop();
            if (hash != null)
            {
                Assert.Equal(expectedHash, BitConverter.ToString(hash.GetHashAndReset()).Replace("-", string.Empty).ToLowerInvariant());
            }

            double mbPerSecond = total / (1024.0 * 1024.0) / watch.Elapsed.TotalSeconds;
            _output.WriteLine("decoded " + (total >> 20) + " MiB in " + watch.Elapsed.TotalSeconds.ToString("F1") + " s = " + mbPerSecond.ToString("F1") + " MB/s; managed memory above start at most " + (peak >> 20) + " MiB");
            Assert.True(mbPerSecond >= 10, "decoding speed was " + mbPerSecond.ToString("F1") + " MB/s");
            Assert.True(peak < (Lzma2Decoder.MaxDictionarySize + (16L << 20)), "memory grew by " + (peak >> 20) + " MiB");
        }
    }
}
