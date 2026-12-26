using System;
using System.IO;
using System.IO.Compression;
namespace EtgMultiplayer
{
    internal static class CheckpointDeflate
    {
        internal const int HeaderBytes = 104, CompressedHeaderBytes = HeaderBytes + 4, ChunkBytes = 896;
        private const int MinimumRawBytes = 256, MaximumRatio = 64;

        private static long WireCost(long length, int header)
        {
            return length + ((length - 1) / ChunkBytes + 1) * header;
        }

        internal static bool ValidLengths(int storedLength, int rawLength, int maximum)
        {
            if (storedLength <= 0 || rawLength < MinimumRawBytes || rawLength > maximum
                || storedLength >= rawLength || rawLength > (long)storedLength * MaximumRatio) return false;
            return WireCost(storedLength, CompressedHeaderBytes) * 100 <= WireCost(rawLength, HeaderBytes) * 88;
        }

        private sealed class TrialOutput : MemoryStream
        {
            internal long budget;
            internal bool exceeded;

            public override void Write(byte[] buffer, int offset, int count)
            {
                if (exceeded) return;
                long length = Position + count;
                if (WireCost(length, CompressedHeaderBytes) > budget)
                {
                    exceeded = true;
                    return;
                }
                if (length > Capacity) Capacity = (int)Math.Min(budget, Math.Max(length, Capacity * 2L));
                base.Write(buffer, offset, count);
            }
        }

        [ThreadStatic] private static TrialOutput trial;

        internal static byte[] TryCompress(byte[] raw, int maximum)
        {
            if (raw == null || raw.Length < MinimumRawBytes || raw.Length > maximum) return null;
            TrialOutput output = trial ?? (trial = new TrialOutput());
            output.SetLength(0);
            output.exceeded = false;
            output.budget = WireCost(raw.Length, HeaderBytes) * 88 / 100;
            using (var deflate = new DeflateStream(output, CompressionMode.Compress, true))
                deflate.Write(raw, 0, raw.Length);
            return !output.exceeded && ValidLengths((int)output.Length, raw.Length, maximum) ? output.ToArray() : null;
        }

        // Hold the last byte back until the inflater requests more input. An end before it is
        // trailing data; a request after it is truncation, even if all raw bytes already exist.
        private sealed class FrameInput : MemoryStream
        {
            private int refill;
            internal bool PastEnd;
            internal FrameInput(byte[] bytes) : base(bytes, false) { }
            public override int Read(byte[] buffer, int offset, int count)
            {
                // Game Mono's native callback fills ONE request by calling Stream.Read again
                // with its exact remainder. End this short fill without supplying another byte.
                if (refill != 0 && count == refill) { refill = 0; return 0; }
                long left = Length - Position;
                if (left == 0) { PastEnd = true; return 0; }
                int read = base.Read(buffer, offset, (int)Math.Min(count, left == 1 ? 1 : left - 1));
                refill = count - read;
                return read;
            }
        }

        internal static bool TryExpand(byte[] stored, int rawLength, int maximum, out byte[] raw)
        {
            raw = null;
            if (stored == null || !ValidLengths(stored.Length, rawLength, maximum)) return false;
            using (var input = new FrameInput(stored))
            using (var deflate = new DeflateStream(input, CompressionMode.Decompress))
            {
                try
                {
                    byte[] result = new byte[rawLength];
                    for (int pos = 0; pos < result.Length; )
                    {
                        int read = deflate.Read(result, pos, result.Length - pos);
                        if (read == 0) return false;
                        pos += read;
                    }
                    if (deflate.Read(result, 0, 1) != 0 || input.PastEnd || input.Position != input.Length) return false;
                    raw = result;
                    return true;
                }
                catch (InvalidDataException) { return false; }
                catch (IOException) { return false; }
            }
        }
    }
}
