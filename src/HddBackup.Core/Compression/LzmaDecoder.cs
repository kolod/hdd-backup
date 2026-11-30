using System;
using System.Runtime.CompilerServices;

namespace HddBackup.Core.Compression
{
    /// <summary>
    /// LZMA decoder for the chunks of an LZMA2 stream. It decodes into a circular window (the dictionary) that the caller
    /// copies out of; a match that does not fit the requested count is finished by the next call. Written from the public
    /// LZMA specification (range coder, literal / match / repeated-match symbols, length and distance models).
    /// </summary>
    internal sealed class LzmaDecoder
    {
        private const int NumStates = 12;
        private const int PosStatesMax = 16;
        private const int MatchMinLen = 2;

        // Layout of the probability array.
        private const int IsMatch = 0;
        private const int IsRep = IsMatch + (NumStates * PosStatesMax);
        private const int IsRepG0 = IsRep + NumStates;
        private const int IsRepG1 = IsRepG0 + NumStates;
        private const int IsRepG2 = IsRepG1 + NumStates;
        private const int IsRep0Long = IsRepG2 + NumStates;
        private const int PosSlotBase = IsRep0Long + (NumStates * PosStatesMax);
        private const int SpecPos = PosSlotBase + (4 * 64);
        private const int AlignBase = SpecPos + 114;
        private const int LenCoder = AlignBase + 16;
        private const int LenCoderSize = 514;
        private const int RepLenCoder = LenCoder + LenCoderSize;
        private const int Literal = RepLenCoder + LenCoderSize;
        private const int MaxLiteralContexts = 1 << 4; // lc + lp <= 4 in LZMA2
        private const int TotalProbs = Literal + (0x300 * MaxLiteralContexts);

        private const ushort ProbInit = 1024;
        private const int ProbBits = 11;
        private const int MoveBits = 5;
        private const uint TopValue = 1u << 24;

        private readonly ushort[] _probs = new ushort[TotalProbs];
        private byte[] _window;
        private int _lc;
        private int _lp;
        private int _pbMask;
        private int _lpMask;
        private int _state;
        private uint _rep0;
        private uint _rep1;
        private uint _rep2;
        private uint _rep3;
        private int _remainLen;
        private long _processed;

        // range decoder
        private uint _range;
        private uint _code;
        private byte[] _in;
        private int _inPos;
        private int _inEnd;

        public byte[] Window => _window;

        public int WindowSize => _window.Length;

        /// <summary>Where the next decoded byte goes in <see cref="Window"/>.</summary>
        public int Position { get; set; }

        /// <summary>Gives the decoder a window of this size (reused when the size is the same).</summary>
        public void AllocateWindow(int size)
        {
            if (_window == null || _window.Length != size)
            {
                _window = new byte[size];
            }

            ResetDictionary();
        }

        public void ResetDictionary()
        {
            Position = 0;
            _processed = 0;
            _remainLen = 0;
        }

        public void ResetState()
        {
            _state = 0;
            _rep0 = _rep1 = _rep2 = _rep3 = 0;
            _remainLen = 0;
            int used = Literal + (0x300 << (_lc + _lp));
            for (int i = 0; i < used; i++)
            {
                _probs[i] = ProbInit;
            }
        }

        /// <summary>Sets lc/lp/pb from the LZMA2 properties byte.</summary>
        public void SetProperties(int properties)
        {
            if (properties >= 9 * 5 * 5)
            {
                throw XzFormatException.Corrupt("Invalid LZMA properties.");
            }

            int lc = properties % 9;
            properties /= 9;
            int lp = properties % 5;
            int pb = properties / 5;
            if (lc + lp > 4)
            {
                throw XzFormatException.Corrupt("Invalid LZMA properties (lc + lp is more than 4).");
            }

            _lc = lc;
            _lp = lp;
            _lpMask = (1 << lp) - 1;
            _pbMask = (1 << pb) - 1;
        }

        /// <summary>Starts the range decoder on the packed bytes of one chunk.</summary>
        public void InitRange(byte[] data, int length)
        {
            if (length < 5 || data[0] != 0)
            {
                throw XzFormatException.Corrupt("Invalid start of an LZMA chunk.");
            }

            _in = data;
            _inEnd = length;
            _code = ((uint)data[1] << 24) | ((uint)data[2] << 16) | ((uint)data[3] << 8) | data[4];
            _range = 0xFFFFFFFFu;
            _inPos = 5;
        }

        /// <summary>Checks that the chunk was used up exactly: all packed bytes read, the range coder at zero, no match half done.</summary>
        public void FinishChunk()
        {
            if (_inPos != _inEnd || _code != 0 || _remainLen != 0)
            {
                throw XzFormatException.Corrupt("An LZMA chunk does not end where it says.");
            }
        }

        /// <summary>Accounts for <paramref name="count"/> bytes that the caller wrote into the window (an uncompressed chunk).</summary>
        public void AppendUncompressed(int count)
        {
            Position += count;
            _processed += count;
        }

        /// <summary>Decodes exactly <paramref name="count"/> bytes into the window at <see cref="Position"/> (count never crosses the window end).</summary>
        public void Decode(int count)
        {
            var probs = _probs;
            var window = _window;
            int end = Position + count;
            if (_remainLen > 0)
            {
                int n = Math.Min(_remainLen, end - Position);
                CopyMatch(n);
                _remainLen -= n;
            }

            while (Position < end)
            {
                int posState = (int)_processed & _pbMask;
                int state = _state;
                if (Bit(probs, IsMatch + (state << 4) + posState) == 0)
                {
                    int previous = _processed == 0 ? 0 : window[(Position == 0 ? window.Length : Position) - 1];
                    int litState = (((int)_processed & _lpMask) << _lc) + (previous >> (8 - _lc));
                    int baseIndex = Literal + (0x300 * litState);
                    int symbol = 1;
                    if (state >= 7)
                    {
                        int matchByte = window[SourceIndex(_rep0)];
                        int offs = 0x100;
                        do
                        {
                            matchByte <<= 1;
                            int bit = matchByte & offs;
                            int b = Bit(probs, baseIndex + offs + bit + symbol);
                            symbol = (symbol << 1) | b;
                            offs &= b == 0 ? ~bit : bit;
                        }
                        while (symbol < 0x100);
                    }
                    else
                    {
                        do
                        {
                            symbol = (symbol << 1) | Bit(probs, baseIndex + symbol);
                        }
                        while (symbol < 0x100);
                    }

                    window[Position++] = (byte)symbol;
                    _processed++;
                    _state = state < 4 ? 0 : (state < 10 ? state - 3 : state - 6);
                    continue;
                }

                int len;
                if (Bit(probs, IsRep + state) == 0)
                {
                    _rep3 = _rep2;
                    _rep2 = _rep1;
                    _rep1 = _rep0;
                    len = DecodeLength(probs, LenCoder, posState);
                    _state = state < 7 ? 7 : 10;
                    uint distance = DecodeDistance(probs, len);
                    if (distance == 0xFFFFFFFFu)
                    {
                        throw XzFormatException.Corrupt("An LZMA end marker inside a chunk.");
                    }

                    _rep0 = distance;
                }
                else
                {
                    if (_processed == 0)
                    {
                        throw XzFormatException.Corrupt("A repeated match with nothing to repeat.");
                    }

                    if (Bit(probs, IsRepG0 + state) == 0)
                    {
                        if (Bit(probs, IsRep0Long + (state << 4) + posState) == 0)
                        {
                            CheckDistance(_rep0);
                            window[Position] = window[SourceIndex(_rep0)];
                            Position++;
                            _processed++;
                            _state = state < 7 ? 9 : 11;
                            continue;
                        }
                    }
                    else
                    {
                        uint distance;
                        if (Bit(probs, IsRepG1 + state) == 0)
                        {
                            distance = _rep1;
                        }
                        else
                        {
                            if (Bit(probs, IsRepG2 + state) == 0)
                            {
                                distance = _rep2;
                            }
                            else
                            {
                                distance = _rep3;
                                _rep3 = _rep2;
                            }

                            _rep2 = _rep1;
                        }

                        _rep1 = _rep0;
                        _rep0 = distance;
                    }

                    len = DecodeLength(probs, RepLenCoder, posState);
                    _state = state < 7 ? 8 : 11;
                }

                len += MatchMinLen;
                CheckDistance(_rep0);
                int take = Math.Min(len, end - Position);
                CopyMatch(take);
                _remainLen = len - take;
            }
        }

        private void CheckDistance(uint distance)
        {
            long available = Math.Min(_processed, _window.Length);
            if (distance >= available)
            {
                throw XzFormatException.Corrupt("A match reaches back before the start of the data.");
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private int SourceIndex(uint distance)
        {
            int source = Position - (int)distance - 1;
            if (source < 0)
            {
                source += _window.Length;
            }

            return source;
        }

        private void CopyMatch(int count)
        {
            var window = _window;
            int source = SourceIndex(_rep0);
            if ((long)_rep0 + 1 >= count && source + count <= window.Length)
            {
                Buffer.BlockCopy(window, source, window, Position, count);
                Position += count;
            }
            else
            {
                int size = window.Length;
                int position = Position;
                for (int i = 0; i < count; i++)
                {
                    window[position++] = window[source];
                    if (++source == size)
                    {
                        source = 0;
                    }
                }

                Position = position;
            }

            _processed += count;
        }

        private int DecodeLength(ushort[] probs, int coder, int posState)
        {
            if (Bit(probs, coder) == 0)
            {
                return BitTree(probs, coder + 2 + (posState << 3), 3);
            }

            if (Bit(probs, coder + 1) == 0)
            {
                return 8 + BitTree(probs, coder + 130 + (posState << 3), 3);
            }

            return 16 + BitTree(probs, coder + 258, 8);
        }

        private uint DecodeDistance(ushort[] probs, int len)
        {
            int lenState = len < 4 ? len : 3;
            int slot = BitTree(probs, PosSlotBase + (lenState << 6), 6);
            if (slot < 4)
            {
                return (uint)slot;
            }

            int directBits = (slot >> 1) - 1;
            uint distance = (uint)(2 | (slot & 1)) << directBits;
            if (slot < 14)
            {
                return distance + (uint)ReverseBitTree(probs, SpecPos + (int)distance - slot - 1, directBits);
            }

            distance += DirectBits(directBits - 4) << 4;
            return distance + (uint)ReverseBitTree(probs, AlignBase, 4);
        }

        private int BitTree(ushort[] probs, int baseIndex, int bits)
        {
            int m = 1;
            for (int i = 0; i < bits; i++)
            {
                m = (m << 1) + Bit(probs, baseIndex + m);
            }

            return m - (1 << bits);
        }

        private int ReverseBitTree(ushort[] probs, int baseIndex, int bits)
        {
            int m = 1;
            int symbol = 0;
            for (int i = 0; i < bits; i++)
            {
                int b = Bit(probs, baseIndex + m);
                m = (m << 1) + b;
                symbol |= b << i;
            }

            return symbol;
        }

        private uint DirectBits(int count)
        {
            uint result = 0;
            for (; count > 0; count--)
            {
                _range >>= 1;
                _code -= _range;
                uint t = 0u - (_code >> 31);
                _code += _range & t;
                result = (result << 1) + (t + 1);
                Normalize();
            }

            return result;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private int Bit(ushort[] probs, int index)
        {
            uint p = probs[index];
            uint bound = (_range >> ProbBits) * p;
            int bit;
            if (_code < bound)
            {
                _range = bound;
                probs[index] = (ushort)(p + ((2048 - p) >> MoveBits));
                bit = 0;
            }
            else
            {
                _range -= bound;
                _code -= bound;
                probs[index] = (ushort)(p - (p >> MoveBits));
                bit = 1;
            }

            if (_range < TopValue)
            {
                _range <<= 8;
                _code = (_code << 8) | NextByte();
            }

            return bit;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private void Normalize()
        {
            if (_range < TopValue)
            {
                _range <<= 8;
                _code = (_code << 8) | NextByte();
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private uint NextByte()
        {
            if (_inPos >= _inEnd)
            {
                throw XzFormatException.Corrupt("An LZMA chunk ends inside a symbol.");
            }

            return _in[_inPos++];
        }
    }
}
