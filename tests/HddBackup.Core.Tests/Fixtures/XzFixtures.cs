using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;

namespace HddBackup.Core.Tests.Fixtures
{
    /// <summary>The committed xz fixtures (made by the reference xz tool, see tests/fixtures/xz/make-xz-fixtures.sh).</summary>
    public static class XzFixtures
    {
        public sealed class Entry
        {
            public string Name;
            public long Size;
            public string Sha256;
        }

        private static readonly Lazy<Dictionary<string, Entry>> Manifest = new Lazy<Dictionary<string, Entry>>(ReadManifest);

        public static string Directory => System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Fixtures", "xz");

        public static string Path(string name) => System.IO.Path.Combine(Directory, name + ".img.xz");

        public static byte[] Bytes(string name) => File.ReadAllBytes(Path(name));

        /// <summary>Size and SHA-256 of the decompressed content, as the reference tool saw it.</summary>
        public static Entry Expected(string name) => Manifest.Value[name];

        public static IEnumerable<string> All() => Manifest.Value.Keys;

        /// <summary>The fixtures that must decode (everything except the ones that use an unsupported setting).</summary>
        public static IEnumerable<string> Decodable() => All().Where(n => n != "small-bcj-x86" && n != "small-dict-128mib");

        public static string Sha256Hex(byte[] data)
        {
            using (var sha = SHA256.Create())
            {
                return BitConverter.ToString(sha.ComputeHash(data)).Replace("-", string.Empty).ToLowerInvariant();
            }
        }

        public static byte[] FlipByte(byte[] file, long offset)
        {
            var copy = (byte[])file.Clone();
            copy[offset] ^= 0x5A;
            return copy;
        }

        public static byte[] Truncate(byte[] file, long length)
        {
            var copy = new byte[length];
            Buffer.BlockCopy(file, 0, copy, 0, (int)length);
            return copy;
        }

        public static byte[] Append(byte[] file, params byte[] extra)
        {
            var copy = new byte[file.Length + extra.Length];
            Buffer.BlockCopy(file, 0, copy, 0, file.Length);
            Buffer.BlockCopy(extra, 0, copy, file.Length, extra.Length);
            return copy;
        }

        private static Dictionary<string, Entry> ReadManifest()
        {
            var result = new Dictionary<string, Entry>();
            foreach (var line in File.ReadAllLines(System.IO.Path.Combine(Directory, "manifest.tsv")))
            {
                var parts = line.Split('\t');
                if (parts.Length == 3)
                {
                    result[parts[0]] = new Entry { Name = parts[0], Size = long.Parse(parts[1]), Sha256 = parts[2] };
                }
            }

            return result;
        }
    }
}
