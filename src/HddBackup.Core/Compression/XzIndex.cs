using System;
using System.IO;
using HddBackup.Core.Partitioning;

namespace HddBackup.Core.Compression
{
    /// <summary>Finds the size an xz file has after decompression from its index, reading only the tail(s) of the file.</summary>
    internal static class XzIndex
    {
        private static readonly byte[] HeaderMagic = { 0xFD, 0x37, 0x7A, 0x58, 0x5A, 0x00 };
        private const int StreamHeaderSize = 12;
        private const int StreamFooterSize = 12;

        /// <summary>
        /// The sum of the uncompressed sizes of all blocks of all streams, or null when the footer or the index of a stream cannot be
        /// read (never throws for a damaged tail). Stream padding between and after streams is skipped.
        /// </summary>
        public static long? ReadUncompressedSize(Stream file)
        {
            try
            {
                long end = file.Length;
                long total = 0;
                while (true)
                {
                    end = SkipPaddingBack(file, end);
                    if (end < StreamHeaderSize + StreamFooterSize)
                    {
                        return null;
                    }

                    var footer = ReadAt(file, end - StreamFooterSize, StreamFooterSize);
                    if (footer[10] != (byte)'Y' || footer[11] != (byte)'Z' || BitConverter.ToUInt32(footer, 0) != Crc32.Compute(footer, 4, 6))
                    {
                        return null;
                    }

                    long indexSize = ((long)BitConverter.ToUInt32(footer, 4) + 1) * 4;
                    long indexStart = end - StreamFooterSize - indexSize;
                    if (indexStart < StreamHeaderSize || indexSize < 8 || indexSize > int.MaxValue)
                    {
                        return null;
                    }

                    var index = ReadAt(file, indexStart, (int)indexSize);
                    if (index[0] != 0 || BitConverter.ToUInt32(index, index.Length - 4) != Crc32.Compute(index, 0, index.Length - 4))
                    {
                        return null;
                    }

                    int at = 1;
                    int limit = index.Length - 4;
                    ulong records = XzVli.Read(index, ref at, limit);
                    long uncompressed = 0;
                    long blockBytes = 0;
                    for (ulong i = 0; i < records; i++)
                    {
                        ulong unpadded = XzVli.Read(index, ref at, limit);
                        ulong size = XzVli.Read(index, ref at, limit);
                        if (unpadded > long.MaxValue / 2 || size > long.MaxValue / 2)
                        {
                            return null;
                        }

                        blockBytes += ((long)unpadded + 3) / 4 * 4;
                        uncompressed += (long)size;
                    }

                    long streamStart = indexStart - blockBytes - StreamHeaderSize;
                    if (streamStart < 0)
                    {
                        return null;
                    }

                    var header = ReadAt(file, streamStart, StreamHeaderSize);
                    for (int i = 0; i < HeaderMagic.Length; i++)
                    {
                        if (header[i] != HeaderMagic[i])
                        {
                            return null;
                        }
                    }

                    total += uncompressed;
                    if (streamStart == 0)
                    {
                        return total;
                    }

                    end = streamStart;
                }
            }
            catch (Exception ex) when (ex is IOException || ex is XzFormatException || ex is OverflowException || ex is ArgumentException || ex is NotSupportedException)
            {
                return null;
            }
        }

        /// <summary>
        /// True when the file ends with the xz stream footer signature (after any stream padding). A file cut anywhere does not,
        /// so this tells a cut download from a damaged one when the index cannot be read.
        /// </summary>
        public static bool EndsWithFooter(Stream file)
        {
            try
            {
                long end = SkipPaddingBack(file, file.Length);
                if (end < StreamFooterSize)
                {
                    return false;
                }

                var tail = ReadAt(file, end - 2, 2);
                return tail[0] == (byte)'Y' && tail[1] == (byte)'Z';
            }
            catch (IOException)
            {
                return false;
            }
        }

        /// <summary>Moves the end back over zero bytes (stream padding is a multiple of 4).</summary>
        private static long SkipPaddingBack(Stream file, long end)
        {
            while (end >= 4)
            {
                var four = ReadAt(file, end - 4, 4);
                if (four[0] != 0 || four[1] != 0 || four[2] != 0 || four[3] != 0)
                {
                    break;
                }

                end -= 4;
            }

            return end;
        }

        private static byte[] ReadAt(Stream file, long position, int count)
        {
            file.Position = position;
            var buffer = new byte[count];
            int done = 0;
            while (done < count)
            {
                int n = file.Read(buffer, done, count - done);
                if (n <= 0)
                {
                    throw new IOException("Unexpected end of file.");
                }

                done += n;
            }

            return buffer;
        }
    }
}
