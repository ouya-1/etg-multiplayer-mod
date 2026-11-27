using System;
using System.IO;
using System.IO.Compression;
using EtgMultiplayer;

public static class CheckpointDeflateTests
{
    private const int Upload = 256 * 1024, Restore = 1024 * 1024;

    private static void Check(bool condition, string name)
    {
        if (!condition) throw new Exception(name);
    }

    private static void Rejected(byte[] stored, int length, int maximum, string name)
    {
        byte[] result;
        Check(!CheckpointDeflate.TryExpand(stored, length, maximum, out result) && result == null, name);
    }

    private static void RoundTrip(byte[] source, int maximum)
    {
        byte[] stored = CheckpointDeflate.TryCompress(source, maximum), raw;
        Check(stored != null, "compress " + source.Length);
        Check(CheckpointDeflate.TryExpand(stored, source.Length, maximum, out raw), "expand " + source.Length);
        for (int i = 0; i < source.Length; i++) Check(source[i] == raw[i], "round trip content");
        Rejected(stored, source.Length + 1, maximum, "short output");
        Rejected(stored, source.Length - 1, maximum, "long output");
        if (maximum == Restore) Rejected(stored, source.Length, Upload, "restore size in upload");
        Console.WriteLine("raw={0} compressed={1} original wire={2} compressed wire={3}", source.Length, stored.Length,
            source.Length + ((source.Length + 895) / 896) * 104,
            stored.Length + ((stored.Length + 895) / 896) * 108);
    }

    private static byte[] Fixture(int length)
    {
        byte[] bytes = new byte[length];
        new Random(1901).NextBytes(bytes);
        for (int i = 0; i < length; i++) if (i % 256 >= 64) bytes[i] = 0;
        return bytes;
    }

    public static int Main()
    {
        Check(!CheckpointDeflate.ValidLengths(0, 256, Upload), "empty stored");
        Check(!CheckpointDeflate.ValidLengths(100, 255, Upload), "minimum raw");
        Check(CheckpointDeflate.ValidLengths(100, 256, Upload), "minimum raw inclusive");
        Check(CheckpointDeflate.ValidLengths(332, 396, Upload)
            && !CheckpointDeflate.ValidLengths(333, 396, Upload), "net savings exactly 12% and one byte short");
        Check(CheckpointDeflate.ValidLengths(896, 940, Upload)
            && !CheckpointDeflate.ValidLengths(897, 940, Upload), "saved fragment includes whole headers");
        Check(!CheckpointDeflate.ValidLengths(211, 256, Upload), "payload-only reduction is insufficient");
        Check(CheckpointDeflate.ValidLengths(64, 4096, Upload)
            && !CheckpointDeflate.ValidLengths(63, 4096, Upload), "maximum ratio inclusive");
        Check(!CheckpointDeflate.ValidLengths(100000000, int.MaxValue, Restore), "bound before allocation");
        Check(CheckpointDeflate.TryCompress(null, Upload) == null
            && CheckpointDeflate.TryCompress(new byte[255], Upload) == null, "null/short raw");
        Check(CheckpointDeflate.TryCompress(new byte[Upload + 1], Upload) == null
            && CheckpointDeflate.TryCompress(new byte[Restore + 1], Restore) == null, "raw above directional cap");
        Check(CheckpointDeflate.TryCompress(new byte[Upload], Upload) == null, "too compressible uses old format");
        byte[] noise = new byte[32768]; new Random(2).NextBytes(noise);
        Check(CheckpointDeflate.TryCompress(noise, Upload) == null, "incompressible raw");
        RoundTrip(Fixture(256), Upload);
        RoundTrip(Fixture(Upload), Upload);
        RoundTrip(Fixture(Restore), Restore);

        // A non-final stored block followed by a final compressed zero suffix. Place EOF
        // to either side of the installed Mono (4 KiB) and desktop CLR (8 KiB) input reads.
        var encodedZeros = new MemoryStream();
        using (var z = new DeflateStream(encodedZeros, CompressionMode.Compress, true))
            z.Write(new byte[4096], 0, 4096);
        byte[] suffix = encodedZeros.ToArray();
        foreach (int size in new[] { 800, 4095, 4096, 4097, 8191, 8192, 8193 })
        {
            int literals = size - suffix.Length - 5, length = literals + 4096;
            byte[] frame = new byte[size], source = Fixture(literals), restored;
            frame[1] = (byte)literals; frame[2] = (byte)(literals >> 8);
            frame[3] = (byte)~frame[1]; frame[4] = (byte)~frame[2];
            Array.Copy(source, 0, frame, 5, literals);
            Array.Copy(suffix, 0, frame, 5 + literals, suffix.Length);
            Check(CheckpointDeflate.TryExpand(frame, length, Upload, out restored), "stored + compressed: " + size);
            for (int i = 0; i < length; i++) Check(restored[i] == (i < literals ? source[i] : 0), "mixed blocks");
            var tail = new byte[size + 1]; Array.Copy(frame, tail, size);
            Rejected(tail, length, Upload, "trailing byte: " + size);
            var bad = (byte[])frame.Clone(); bad[4] ^= 1;
            Rejected(bad, length, Upload, "invalid stored block complement: " + size);
            for (int end = size == 800 ? 0 : size - 1; end < size; end++)
            {
                var cut = new byte[end]; Array.Copy(frame, cut, end);
                Rejected(cut, length, Upload, "truncated at " + end);
            }
        }
        // zlib raw fixed-Huffman stream over bytes 0..63 repeated eight times. Removing
        // its last byte still yields all 512 original bytes, but drops the end-of-block.
        const string hex = "6360646266616563e7e0e4e2e6e1e5e31710141216111513979094929691959357"
            + "50545256515553d7d0d4d2d6d1d5d33730343236313533b7b0b4b2b6b1b5b36718d53fa4f50300";
        byte[] fixedBlock = new byte[hex.Length / 2], fixedRaw;
        for (int i = 0; i < fixedBlock.Length; i++) fixedBlock[i] = Convert.ToByte(hex.Substring(2 * i, 2), 16);
        Check(CheckpointDeflate.TryExpand(fixedBlock, 512, Upload, out fixedRaw), "fixed Huffman end");
        for (int i = 0; i < fixedRaw.Length; i++) Check(fixedRaw[i] == i % 64, "fixed Huffman literals");
        Array.Resize(ref fixedBlock, fixedBlock.Length - 1);
        Rejected(fixedBlock, 512, Upload, "all original bytes, missing end-of-block");
        Console.WriteLine("Checkpoint deflate codec: PASS");
        return 0;
    }
}
