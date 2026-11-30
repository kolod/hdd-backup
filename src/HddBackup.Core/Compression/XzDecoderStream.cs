using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using HddBackup.Core.Errors;
using HddBackup.Core.Partitioning;

namespace HddBackup.Core.Compression
{
    /// <summary>
    /// Forward-only, read-only stream over the decompressed content of an xz file (one or more streams, each with one or more blocks,
    /// LZMA2 only). Every integrity value in the file is verified: the stream and block headers, each block's check (none, CRC-32,
    /// CRC-64 or SHA-256), the index against the blocks decoded, and the footer. A damaged, cut or unsupported file ends in an
    /// <see cref="ImagingException"/> and never in a short successful read.
    /// </summary>
    internal sealed class XzDecoderStream : Stream
    {
        private static readonly byte[] Magic = { 0xFD, 0x37, 0x7A, 0x58, 0x5A, 0x00 };
        private static readonly byte[] FooterMagic = { 0x59, 0x5A };

        private enum Step
        {
            StreamHeader,
            BlockOrIndex,
            InBlock,
            Done
        }

        private readonly XzInput _input;
        private readonly Lzma2Decoder _lzma2;
        private readonly SHA256 _sha = SHA256.Create();
        private readonly List<KeyValuePair<long, long>> _blocks = new List<KeyValuePair<long, long>>();
        private Step _step = Step.StreamHeader;
        private bool _firstStream = true;
        private int _checkType;
        private int _streamFlags1;
        private long _blockStart;
        private long _blockHeaderSize;
        private long _blockUncompressed;
        private long _declaredCompressed = -1;
        private long _declaredUncompressed = -1;
        private uint _crc32;
        private ulong _crc64;

        public XzDecoderStream(Stream compressed)
        {
            _input = new XzInput(compressed);
            _lzma2 = new Lzma2Decoder(_input);
        }

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        /// <summary>Decompressed bytes returned so far.</summary>
        public override long Position
        {
            get { return DecodedBytes; }
            set { throw new NotSupportedException(); }
        }

        public long DecodedBytes { get; private set; }

        /// <summary>Compressed bytes taken from the input so far.</summary>
        public long CompressedPosition => _input.Consumed;

        public override int Read(byte[] buffer, int offset, int count)
        {
            if (buffer == null)
            {
                throw new ArgumentNullException(nameof(buffer));
            }

            int total = 0;
            try
            {
                while (total < count && _step != Step.Done)
                {
                    switch (_step)
                    {
                        case Step.StreamHeader:
                            ReadStreamHeader();
                            _step = Step.BlockOrIndex;
                            break;
                        case Step.BlockOrIndex:
                            StartBlockOrFinishStream();
                            break;
                        case Step.InBlock:
                            int n = _lzma2.Read(buffer, offset + total, count - total);
                            if (n > 0)
                            {
                                UpdateCheck(buffer, offset + total, n);
                                total += n;
                                DecodedBytes += n;
                                _blockUncompressed += n;
                            }
                            else
                            {
                                FinishBlock();
                                _step = Step.BlockOrIndex;
                            }

                            break;
                    }
                }
            }
            catch (XzFormatException ex)
            {
                throw ToImaging(ex);
            }

            return total;
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _sha.Dispose();
            }

            base.Dispose(disposing);
        }

        private ImagingException ToImaging(XzFormatException ex)
        {
            switch (ex.Failure)
            {
                case XzFailure.Truncated:
                    return new ImagingException(ErrorCode.TruncatedImage, ex.Message, DecodedBytes, ex);
                case XzFailure.NotXz:
                    return new ImagingException(ErrorCode.NotXzImage, ex.Message, null, ex);
                case XzFailure.Unsupported:
                    return new ImagingException(ErrorCode.UnsupportedCompression, ex.Message, DecodedBytes, ex);
                default:
                    return new ImagingException(ErrorCode.CorruptImage, "xz data error: " + ex.Message, DecodedBytes, ex);
            }
        }

        private void ReadStreamHeader()
        {
            var header = new byte[12];
            int got = 0;
            while (got < header.Length)
            {
                int b = _input.TryReadByte();
                if (b < 0)
                {
                    break;
                }

                header[got++] = (byte)b;
            }

            // The signature decides whether this is an xz file at all.
            int compare = Math.Min(got, Magic.Length);
            for (int i = 0; i < compare; i++)
            {
                if (header[i] != Magic[i])
                {
                    throw _firstStream
                        ? new XzFormatException(XzFailure.NotXz, "The file is not a valid xz file.")
                        : XzFormatException.Corrupt("There is data after the end of the xz stream.");
                }
            }

            if (got == 0 && _firstStream)
            {
                throw new XzFormatException(XzFailure.NotXz, "The file is empty.");
            }

            if (got < header.Length)
            {
                throw XzFormatException.Truncated();
            }

            if (header[6] != 0 || (header[7] & 0xF0) != 0)
            {
                throw XzFormatException.Unsupported("reserved stream flags");
            }

            if (BitConverter.ToUInt32(header, 8) != Crc32.Compute(header, 6, 2))
            {
                throw XzFormatException.Corrupt("The stream header checksum does not match.");
            }

            _checkType = header[7] & 0x0F;
            _streamFlags1 = header[7];
            if (CheckSize(_checkType) < 0)
            {
                throw XzFormatException.Unsupported("integrity check type " + _checkType);
            }

            _firstStream = false;
            _blocks.Clear();
        }

        private static int CheckSize(int type)
        {
            switch (type)
            {
                case 0: return 0;
                case 1: return 4;
                case 4: return 8;
                case 10: return 32;
                default: return -1;
            }
        }

        private void StartBlockOrFinishStream()
        {
            long start = _input.Consumed;
            int first = _input.ReadByte();
            if (first == 0)
            {
                FinishStream(start);
                return;
            }

            _blockStart = start;
            _blockHeaderSize = (first + 1) * 4L;
            var header = new byte[_blockHeaderSize];
            header[0] = (byte)first;
            _input.ReadExact(header, 1, header.Length - 1);
            if (BitConverter.ToUInt32(header, header.Length - 4) != Crc32.Compute(header, 0, header.Length - 4))
            {
                throw XzFormatException.Corrupt("A block header checksum does not match.");
            }

            int flags = header[1];
            if ((flags & 0x3C) != 0)
            {
                throw XzFormatException.Unsupported("reserved block flags");
            }

            int limit = header.Length - 4;
            int at = 2;
            _declaredCompressed = -1;
            _declaredUncompressed = -1;
            if ((flags & 0x40) != 0)
            {
                _declaredCompressed = (long)XzVli.Read(header, ref at, limit);
            }

            if ((flags & 0x80) != 0)
            {
                _declaredUncompressed = (long)XzVli.Read(header, ref at, limit);
            }

            int filters = (flags & 3) + 1;
            long dictionary = 0;
            for (int i = 0; i < filters; i++)
            {
                ulong id = XzVli.Read(header, ref at, limit);
                ulong propertySize = XzVli.Read(header, ref at, limit);
                if (id != 0x21 || i != filters - 1)
                {
                    throw XzFormatException.Unsupported("filter 0x" + id.ToString("X"));
                }

                if (propertySize != 1 || at >= limit)
                {
                    throw XzFormatException.Corrupt("The LZMA2 filter properties are invalid.");
                }

                dictionary = Lzma2Decoder.DictionarySize(header[at++]);
            }

            for (int i = at; i < limit; i++)
            {
                if (header[i] != 0)
                {
                    throw XzFormatException.Corrupt("A block header has non-zero padding.");
                }
            }

            _lzma2.Start(dictionary);
            _blockUncompressed = 0;
            _crc32 = 0;
            _crc64 = 0;
            if (_checkType == 10)
            {
                _sha.Initialize();
            }

            _step = Step.InBlock;
        }

        private void UpdateCheck(byte[] buffer, int offset, int count)
        {
            switch (_checkType)
            {
                case 1:
                    _crc32 = Crc32.Append(_crc32, buffer, offset, count);
                    break;
                case 4:
                    _crc64 = Crc64.Append(_crc64, buffer, offset, count);
                    break;
                case 10:
                    _sha.TransformBlock(buffer, offset, count, null, 0);
                    break;
            }
        }

        private void FinishBlock()
        {
            // the LZMA2 data of the block, up to and including its end marker
            long dataSize = _input.Consumed - _blockStart - _blockHeaderSize;
            for (long pad = (4 - (dataSize & 3)) & 3; pad > 0; pad--)
            {
                if (_input.ReadByte() != 0)
                {
                    throw XzFormatException.Corrupt("A block has non-zero padding.");
                }
            }

            int checkSize = CheckSize(_checkType);
            VerifyCheck(checkSize);
            if (_declaredCompressed >= 0 && _declaredCompressed != dataSize)
            {
                throw XzFormatException.Corrupt("A block's size does not match its header.");
            }

            if (_declaredUncompressed >= 0 && _declaredUncompressed != _blockUncompressed)
            {
                throw XzFormatException.Corrupt("A block's uncompressed size does not match its header.");
            }

            _blocks.Add(new KeyValuePair<long, long>(_blockHeaderSize + dataSize + checkSize, _blockUncompressed));
        }

        private void VerifyCheck(int checkSize)
        {
            if (checkSize == 0)
            {
                return;
            }

            var stored = new byte[checkSize];
            _input.ReadExact(stored, 0, checkSize);
            bool ok;
            switch (_checkType)
            {
                case 1:
                    ok = BitConverter.ToUInt32(stored, 0) == _crc32;
                    break;
                case 4:
                    ok = BitConverter.ToUInt64(stored, 0) == _crc64;
                    break;
                default:
                    _sha.TransformFinalBlock(new byte[0], 0, 0);
                    ok = BytesEqual(stored, _sha.Hash);
                    break;
            }

            if (!ok)
            {
                throw XzFormatException.Corrupt("A block's integrity check does not match its data.");
            }
        }

        private static bool BytesEqual(byte[] a, byte[] b)
        {
            if (a.Length != b.Length)
            {
                return false;
            }

            for (int i = 0; i < a.Length; i++)
            {
                if (a[i] != b[i])
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>Checks the index and the footer against the blocks decoded, then looks for another stream.</summary>
        private void FinishStream(long indexStart)
        {
            // the indicator byte (zero) was just read; it belongs to the index checksum
            _input.BeginCrc(Crc32.Append(0, new byte[] { 0 }, 0, 1));
            ulong records = _input.ReadVli();
            if (records != (ulong)_blocks.Count)
            {
                throw XzFormatException.Corrupt("The index does not list the blocks that were decoded.");
            }

            foreach (var block in _blocks)
            {
                ulong unpadded = _input.ReadVli();
                ulong size = _input.ReadVli();
                if (unpadded != (ulong)block.Key || size != (ulong)block.Value)
                {
                    throw XzFormatException.Corrupt("An index record does not match its block.");
                }
            }

            while (((_input.Consumed - indexStart) & 3) != 0)
            {
                if (_input.ReadByte() != 0)
                {
                    throw XzFormatException.Corrupt("The index has non-zero padding.");
                }
            }

            uint calculated = _input.EndCrc();
            if (_input.ReadU32() != calculated)
            {
                throw XzFormatException.Corrupt("The index checksum does not match.");
            }

            long indexSize = _input.Consumed - indexStart;
            var footer = new byte[12];
            _input.ReadExact(footer, 0, footer.Length);
            if (BitConverter.ToUInt32(footer, 0) != Crc32.Compute(footer, 4, 6))
            {
                throw XzFormatException.Corrupt("The stream footer checksum does not match.");
            }

            if (((long)BitConverter.ToUInt32(footer, 4) + 1) * 4 != indexSize)
            {
                throw XzFormatException.Corrupt("The stream footer does not match the index.");
            }

            if (footer[8] != 0 || footer[9] != _streamFlags1 || footer[10] != FooterMagic[0] || footer[11] != FooterMagic[1])
            {
                throw XzFormatException.Corrupt("The stream footer does not match the stream header.");
            }

            // stream padding: zero bytes, a multiple of four, then the end of the file or the next stream
            long paddingStart = _input.Consumed;
            while (_input.Peek() == 0)
            {
                _input.ReadByte();
            }

            if (((_input.Consumed - paddingStart) & 3) != 0)
            {
                throw XzFormatException.Corrupt("The padding after a stream is not a multiple of four bytes.");
            }

            _step = _input.Peek() < 0 ? Step.Done : Step.StreamHeader;
        }

        public override string ToString() => nameof(XzDecoderStream);
    }
}
