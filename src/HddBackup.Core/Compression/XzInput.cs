using System;
using System.IO;
using HddBackup.Core.Partitioning;

namespace HddBackup.Core.Compression
{
    internal enum XzFailure
    {
        /// <summary>Data or an integrity value is wrong.</summary>
        Corrupt,

        /// <summary>The input ends before the data does.</summary>
        Truncated,

        /// <summary>A setting the reader does not read (filter, dictionary size, check type).</summary>
        Unsupported,

        /// <summary>The file does not start with the xz signature.</summary>
        NotXz
    }

    /// <summary>Thrown by the lower layers of the xz reader; <see cref="XzDecoderStream"/> turns it into an <c>ImagingException</c> with the position.</summary>
    internal sealed class XzFormatException : Exception
    {
        public XzFormatException(XzFailure failure, string message)
            : base(message)
        {
            Failure = failure;
        }

        public XzFailure Failure { get; }

        public static XzFormatException Corrupt(string message) => new XzFormatException(XzFailure.Corrupt, message);

        public static XzFormatException Truncated() => new XzFormatException(XzFailure.Truncated, "The file ends before the compressed data does.");

        public static XzFormatException Unsupported(string message) => new XzFormatException(XzFailure.Unsupported, message);
    }

    /// <summary>Buffered, forward-only byte source over the compressed file; counts what it hands out and can add up a CRC-32 of it.</summary>
    internal sealed class XzInput
    {
        private const int BufferSize = 64 * 1024;
        private readonly Stream _stream;
        private readonly byte[] _buffer = new byte[BufferSize];
        private int _pos;
        private int _len;
        private bool _crcOn;
        private uint _crc;

        public XzInput(Stream stream)
        {
            _stream = stream;
        }

        /// <summary>Bytes handed out so far.</summary>
        public long Consumed { get; private set; }

        /// <summary>Starts adding up a CRC-32 of the bytes handed out from now on, continuing from <paramref name="seed"/> (0 to start).</summary>
        public void BeginCrc(uint seed = 0)
        {
            _crc = seed;
            _crcOn = true;
        }

        public uint EndCrc()
        {
            _crcOn = false;
            return _crc;
        }

        /// <summary>The next byte without taking it, or -1 at the end of the file.</summary>
        public int Peek()
        {
            if (_pos == _len && !Fill())
            {
                return -1;
            }

            return _buffer[_pos];
        }

        /// <summary>The next byte, or -1 at the end of the file.</summary>
        public int TryReadByte()
        {
            if (_pos == _len && !Fill())
            {
                return -1;
            }

            byte value = _buffer[_pos++];
            Consumed++;
            if (_crcOn)
            {
                _crc = Crc32.Append(_crc, new[] { value }, 0, 1);
            }

            return value;
        }

        public byte ReadByte()
        {
            int value = TryReadByte();
            if (value < 0)
            {
                throw XzFormatException.Truncated();
            }

            return (byte)value;
        }

        public void ReadExact(byte[] destination, int offset, int count)
        {
            int done = 0;
            while (done < count)
            {
                if (_pos == _len && !Fill())
                {
                    throw XzFormatException.Truncated();
                }

                int n = Math.Min(count - done, _len - _pos);
                Buffer.BlockCopy(_buffer, _pos, destination, offset + done, n);
                if (_crcOn)
                {
                    _crc = Crc32.Append(_crc, _buffer, _pos, n);
                }

                _pos += n;
                done += n;
                Consumed += n;
            }
        }

        public uint ReadU32()
        {
            var b = new byte[4];
            ReadExact(b, 0, 4);
            return BitConverter.ToUInt32(b, 0); // little-endian, as Windows on x86/x64
        }

        /// <summary>A multibyte integer of the xz format (7 bits per byte, little-endian, at most 9 bytes, no padding bytes).</summary>
        public ulong ReadVli()
        {
            return XzVli.Read(ReadByte);
        }

        private bool Fill()
        {
            _pos = 0;
            _len = _stream.Read(_buffer, 0, _buffer.Length);
            return _len > 0;
        }
    }

    internal static class XzVli
    {
        public static ulong Read(Func<byte> next)
        {
            ulong value = 0;
            for (int i = 0; i < 9; i++)
            {
                byte b = next();
                value |= (ulong)(b & 0x7F) << (7 * i);
                if ((b & 0x80) == 0)
                {
                    if (b == 0 && i > 0)
                    {
                        throw XzFormatException.Corrupt("A number in the xz data is not in its shortest form.");
                    }

                    return value;
                }
            }

            throw XzFormatException.Corrupt("A number in the xz data is too long.");
        }

        public static ulong Read(byte[] data, ref int index, int limit)
        {
            int i = index;
            ulong value = Read(() =>
            {
                if (i >= limit)
                {
                    throw XzFormatException.Corrupt("A number in the xz data runs past its field.");
                }

                return data[i++];
            });
            index = i;
            return value;
        }
    }
}
