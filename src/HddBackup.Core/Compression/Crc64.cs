namespace HddBackup.Core.Compression
{
    /// <summary>CRC-64 (ECMA-182, reflected: the CRC64 integrity check of the xz format).</summary>
    internal static class Crc64
    {
        private const ulong Polynomial = 0xC96C5795D7870F42UL;
        private static readonly ulong[] Table = BuildTable();

        public static ulong Compute(byte[] data, int offset, int count) => Append(0, data, offset, count);

        /// <summary>Continues a CRC computed over preceding data (pass 0 to start).</summary>
        public static ulong Append(ulong crc, byte[] data, int offset, int count)
        {
            ulong c = ~crc;
            int end = offset + count;
            for (int i = offset; i < end; i++)
            {
                c = Table[(int)((c ^ data[i]) & 0xFF)] ^ (c >> 8);
            }

            return ~c;
        }

        private static ulong[] BuildTable()
        {
            var table = new ulong[256];
            for (int i = 0; i < 256; i++)
            {
                ulong c = (ulong)i;
                for (int k = 0; k < 8; k++)
                {
                    c = (c & 1) != 0 ? (c >> 1) ^ Polynomial : c >> 1;
                }

                table[i] = c;
            }

            return table;
        }
    }
}
