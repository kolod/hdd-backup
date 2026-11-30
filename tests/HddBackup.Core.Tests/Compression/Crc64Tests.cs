using System.Text;
using HddBackup.Core.Compression;
using Xunit;

namespace HddBackup.Core.Tests.Compression
{
    public sealed class Crc64Tests
    {
        [Fact]
        public void TheCheckValueOfTheStandardTestStringMatches()
        {
            byte[] data = Encoding.ASCII.GetBytes("123456789");
            Assert.Equal(0x995DC9BBDF1939FAUL, Crc64.Compute(data, 0, data.Length));
        }

        [Fact]
        public void ACrcInPiecesEqualsOneInTheWhole()
        {
            var data = new byte[10000];
            new System.Random(5).NextBytes(data);
            ulong whole = Crc64.Compute(data, 0, data.Length);
            ulong crc = 0;
            for (int i = 0; i < data.Length; i += 777)
            {
                crc = Crc64.Append(crc, data, i, System.Math.Min(777, data.Length - i));
            }

            Assert.Equal(whole, crc);
        }

        [Fact]
        public void TheCrcOfNothingIsZero()
        {
            Assert.Equal(0UL, Crc64.Compute(new byte[0], 0, 0));
        }
    }
}
