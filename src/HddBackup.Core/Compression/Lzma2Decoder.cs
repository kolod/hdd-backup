using System;

namespace HddBackup.Core.Compression
{
    /// <summary>
    /// Reads the LZMA2 data of one xz block: a sequence of chunks, each either stored as is or LZMA-compressed, ending with a zero
    /// control byte. It owns the window and hands the decoded bytes to the caller; it throws <see cref="XzFormatException"/>.
    /// </summary>
    internal sealed class Lzma2Decoder
    {
        /// <summary>The largest dictionary the reader accepts (the strongest preset of the usual tool).</summary>
        public const long MaxDictionarySize = 64L * 1024 * 1024;

        private const int MaxPackedChunk = 65536;
        private readonly XzInput _input;
        private readonly LzmaDecoder _lzma = new LzmaDecoder();
        private readonly byte[] _chunk = new byte[MaxPackedChunk];
        private int _chunkLeft;
        private bool _chunkIsLzma;
        private int _needInitLevel;
        private bool _ended;

        public Lzma2Decoder(XzInput input)
        {
            _input = input;
        }

        /// <summary>Dictionary size from the LZMA2 filter's property byte.</summary>
        public static long DictionarySize(int property)
        {
            if (property > 40)
            {
                throw XzFormatException.Corrupt("Invalid LZMA2 dictionary size.");
            }

            if (property == 40)
            {
                return 0xFFFFFFFFL;
            }

            return (long)(2 | (property & 1)) << ((property / 2) + 11);
        }

        /// <summary>Begins the data of a block with a dictionary of this size.</summary>
        public void Start(long dictionarySize)
        {
            if (dictionarySize > MaxDictionarySize)
            {
                throw XzFormatException.Unsupported("dictionary of " + (dictionarySize >> 20) + " MiB (the limit is " + (MaxDictionarySize >> 20) + " MiB)");
            }

            _lzma.AllocateWindow((int)dictionarySize);
            _chunkLeft = 0;
            _chunkIsLzma = false;
            _needInitLevel = 0xE0;
            _ended = false;
        }

        /// <summary>Decoded bytes; 0 once the end marker of the block's data has been read.</summary>
        public int Read(byte[] buffer, int offset, int count)
        {
            int produced = 0;
            while (produced < count)
            {
                if (_chunkLeft == 0)
                {
                    if (_ended || !NextChunk())
                    {
                        break;
                    }
                }

                int n = Math.Min(Math.Min(count - produced, _chunkLeft), _lzma.WindowSize - _lzma.Position);
                int start = _lzma.Position;
                if (_chunkIsLzma)
                {
                    _lzma.Decode(n);
                }
                else
                {
                    _input.ReadExact(_lzma.Window, start, n);
                    _lzma.AppendUncompressed(n);
                }

                Buffer.BlockCopy(_lzma.Window, start, buffer, offset + produced, n);
                if (_lzma.Position == _lzma.WindowSize)
                {
                    _lzma.Position = 0;
                }

                produced += n;
                _chunkLeft -= n;
                if (_chunkLeft == 0 && _chunkIsLzma)
                {
                    _lzma.FinishChunk();
                }
            }

            return produced;
        }

        private bool NextChunk()
        {
            int control = _input.ReadByte();
            if (control == 0)
            {
                _ended = true;
                return false;
            }

            if (control >= 0x80)
            {
                if (control < _needInitLevel)
                {
                    throw XzFormatException.Corrupt("An LZMA2 chunk does not reset what it must.");
                }

                int unpacked = ((control & 0x1F) << 16) + ((_input.ReadByte() << 8) | _input.ReadByte()) + 1;
                int packed = ((_input.ReadByte() << 8) | _input.ReadByte()) + 1;
                int level = (control >> 5) & 3;
                if (level == 3)
                {
                    _lzma.ResetDictionary();
                }

                if (level >= 2)
                {
                    _lzma.SetProperties(_input.ReadByte());
                }

                if (level >= 1)
                {
                    _lzma.ResetState();
                }

                _needInitLevel = 0;
                _input.ReadExact(_chunk, 0, packed);
                _lzma.InitRange(_chunk, packed);
                _chunkLeft = unpacked;
                _chunkIsLzma = true;
                return true;
            }

            if (control == 1)
            {
                _lzma.ResetDictionary();
                _needInitLevel = 0xC0;
            }
            else if (control != 2 || _needInitLevel == 0xE0)
            {
                throw XzFormatException.Corrupt("An invalid LZMA2 chunk header.");
            }

            _chunkLeft = ((_input.ReadByte() << 8) | _input.ReadByte()) + 1;
            _chunkIsLzma = false;
            return true;
        }
    }
}
