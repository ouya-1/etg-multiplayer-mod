using System;
using System.Globalization;
using System.IO;
using System.Text;

public static class ShadowMatrixAudio
{
    // This game's 2017.4.27f1 Release AudioManager type tree (class 11), not a CLI override.
    // Order: 3 floats, 5 ints, 2 aligned strings, m_DisableAudio, m_VirtualizeEffects.
    public static bool ReadUnityDisabled(string globalManagers)
    {
        using (BinaryReader r = new BinaryReader(File.OpenRead(globalManagers)))
        {
            byte[] header = r.ReadBytes(20);
            if (header.Length != 20 || header[8] != 0 || header[9] != 0 || header[10] != 0 || header[11] != 17 || header[16] != 0)
                throw new InvalidDataException("Unsupported Unity serialized settings format.");
            long data = ((long)header[12] << 24) + (header[13] << 16) + (header[14] << 8) + header[15];
            string version = Encoding.ASCII.GetString(r.ReadBytes(12));
            if (version != "2017.4.27f1\0" || r.ReadInt32() != 19 || r.ReadBoolean())
                throw new InvalidDataException("Unexpected Unity engine/version/platform/type tree.");
            int[] types = new int[r.ReadInt32()];
            for (int i = 0; i < types.Length; ++i)
            {
                types[i] = r.ReadInt32();
                r.BaseStream.Position += 3 + (types[i] == 114 ? 32 : 16);
            }
            int count = r.ReadInt32();
            long start = -1; uint length = 0;
            for (int i = 0; i < count; ++i)
            {
                r.BaseStream.Position = (r.BaseStream.Position + 3) & ~3L;
                r.ReadInt64(); uint off = r.ReadUInt32(), size = r.ReadUInt32();
                if (types[r.ReadInt32()] != 11) continue;
                if (start != -1) throw new InvalidDataException("Ambiguous AudioManager.");
                start = data + off; length = size;
            }
            if (start < 0 || start + length > r.BaseStream.Length || length < 44) throw new InvalidDataException("Missing or truncated AudioManager.");
            r.BaseStream.Position = start + 32;
            for (int i = 0; i < 2; ++i)
            {
                int n = r.ReadInt32();
                if (n < 0 || n > length - 4) throw new InvalidDataException("Invalid AudioManager string.");
                r.BaseStream.Position = (r.BaseStream.Position + n + 3) & ~3L;
            }
            if (r.BaseStream.Position + 4 != start + length) throw new InvalidDataException("AudioManager layout mismatch.");
            byte disabled = r.ReadByte();
            if (disabled > 1) throw new InvalidDataException("Invalid m_DisableAudio.");
            return disabled == 1;
        }
    }

    public static bool Record(string output, string role, int pid, string stage, bool unityDisabled, float before, float after)
    {
        string marker = Path.Combine(output, "wwise-muted.txt");
        bool wwise = File.Exists(marker) && File.ReadAllText(marker) == "SetOutputVolume(0, 0) = AK_Success";
        bool ok = wwise && (unityDisabled || after == 0f);
        File.AppendAllText(Path.Combine(output, "mute-check.tsv"), String.Format(CultureInfo.InvariantCulture,
            "{0}\t{1}\t{2}\twwise={3}\tunityDisabled={4}\tlistenerBefore={5:R}\tlistenerAfter={6:R}\tpass={7}\n",
            role, pid, stage, wwise, unityDisabled, before, after, ok));
        return ok;
    }
}
