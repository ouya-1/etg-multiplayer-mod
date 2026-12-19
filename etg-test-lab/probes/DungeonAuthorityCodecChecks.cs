using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using EtgMultiplayer;
using HarmonyLib;
using UnityEngine;

public static class DungeonAuthorityCodecChecks
{
    private static object Get(object obj, string name) { return AccessTools.Field(obj.GetType(), name).GetValue(obj); }
    private static void Set(object obj, string name, object value) { AccessTools.Field(obj.GetType(), name).SetValue(obj, value); }
    private static byte[] Changed(byte[] source, int offset, int value)
    {
        byte[] changed = (byte[])source.Clone();
        Array.Copy(BitConverter.GetBytes(value), 0, changed, offset, 4);
        return changed;
    }

    public static void Run(EtgMultiplayerPlugin mod, bool host, Action<bool, string> check)
    {
        object floor = Get(mod, "currentFloorDescriptor");
        uint epoch = (uint)Get(floor, "epoch");
        int generation = (int)Get(floor, "generation"), seed = (int)Get(floor, "seed");
        string scene = (string)Get(floor, "scene");
        byte[] layout = host ? (byte[])Get(mod, "hostDungeonLayout")
            : Convert.FromBase64String(((Dictionary<string, string>)Get(mod, "clientGenAuthority"))["DL:1"]);
        string reason;
        UnityEngine.Random.State random = UnityEngine.Random.state;
        check(DungeonLayoutCodec.ValidatePayload(layout, epoch, generation, seed, scene, out reason),
            "codec validates complete native output: " + reason);
        check(!DungeonLayoutCodec.ValidatePayload(layout, epoch + 1, generation, seed, scene, out reason),
            "codec rejects stale session");
        check(!DungeonLayoutCodec.ValidatePayload(layout, epoch, generation + 1, seed, scene, out reason),
            "codec rejects wrong floor");
        check(!DungeonLayoutCodec.ValidatePayload(layout, epoch, generation, seed + 1, scene, out reason),
            "codec rejects wrong seed");
        check(!DungeonLayoutCodec.ValidatePayload(layout, epoch, generation, seed, scene + "_wrong", out reason),
            "codec rejects wrong scene");
        int truncations = 0;
        for (int size = 0; size < layout.Length; size += Math.Max(1, layout.Length / 64))
        {
            byte[] truncated = new byte[size];
            Array.Copy(layout, truncated, size);
            if (DungeonLayoutCodec.ValidatePayload(truncated, epoch, generation, seed, scene, out reason))
                throw new InvalidOperationException("Accepted truncated layout at " + size);
            truncations++;
        }
        check(truncations >= 64, "codec rejects sampled truncations throughout payload");
        byte[] trailing = new byte[layout.Length + 1];
        Array.Copy(layout, trailing, layout.Length);
        check(!DungeonLayoutCodec.ValidatePayload(trailing, epoch, generation, seed, scene, out reason),
            "codec rejects trailing bytes");
        int grid;
        using (BinaryReader r = new BinaryReader(new MemoryStream(layout)))
        {
            r.BaseStream.Position = 16;
            int length = r.ReadInt32(); r.BaseStream.Position += length;
            length = r.ReadInt32(); r.BaseStream.Position += length;
            grid = (int)r.BaseStream.Position;
        }
        int width = BitConverter.ToInt32(layout, grid), height = BitConverter.ToInt32(layout, grid + 4);
        int prototypes = grid + 8 + width * ((height + 7) / 8);
        check(!DungeonLayoutCodec.ValidatePayload(Changed(layout, grid, int.MaxValue), epoch, generation, seed, scene, out reason),
            "codec rejects grid allocation overflow");
        check(!DungeonLayoutCodec.ValidatePayload(Changed(layout, prototypes, int.MaxValue), epoch, generation, seed, scene, out reason),
            "codec rejects prototype allocation overflow");
        check(!DungeonLayoutCodec.ValidatePayload(Changed(layout, layout.Length - 4, int.MaxValue), epoch, generation, seed, scene, out reason),
            "codec rejects dangling exit-room reference");
        bool rejected = false;
        try { DungeonLayoutCodec.Decode(trailing, epoch, generation, seed, scene, false); }
        catch (InvalidDataException) { rejected = true; }
        check(rejected && random.Equals(UnityEngine.Random.state), "invalid decode has no random-state side effects");
        if (!host) Reassembly(mod, generation, epoch, check);
    }

    private static byte[] Packet(byte[] bytes, byte[] digest, int offset, int floor, uint epoch)
    {
        int count = Math.Min(1100, bytes.Length - offset);
        byte[] packet = new byte[56 + count];
        uint magic = (uint)AccessTools.Field(typeof(EtgMultiplayerPlugin), "Magic").GetRawConstantValue();
        Array.Copy(BitConverter.GetBytes(magic), 0, packet, 0, 4);
        packet[4] = 0xAE;
        packet[7] = (byte)AccessTools.Field(typeof(EtgMultiplayerPlugin), "ProtocolRevision").GetRawConstantValue();
        Array.Copy(BitConverter.GetBytes(floor), 0, packet, 8, 4);
        Array.Copy(BitConverter.GetBytes(epoch), 0, packet, 12, 4);
        Array.Copy(BitConverter.GetBytes(bytes.Length), 0, packet, 16, 4);
        Array.Copy(BitConverter.GetBytes(offset), 0, packet, 20, 4);
        Array.Copy(digest, 0, packet, 24, 32);
        Array.Copy(bytes, offset, packet, 56, count);
        return packet;
    }

    private static void Reassembly(EtgMultiplayerPlugin mod, int floor, uint epoch, Action<bool, string> check)
    {
        string[] names = { "clientGenAuthBytes", "clientGenAuthDigest", "clientGenAuthChunks",
            "clientGenAuthReceived", "clientGenAuthFloor", "clientGenAuthEpoch", "clientGenAuthComplete",
            "clientGenAuthFirstChunkAt", "clientGenAuthorityFloor", "clientGenAuthorityEpoch",
            "genAuthorityMissLogged", "pendingFoyerRestart" };
        Dictionary<string, object> saved = new Dictionary<string, object>();
        foreach (string name in names) saved[name] = Get(mod, name);
        Dictionary<string, string> table = (Dictionary<string, string>)Get(mod, "clientGenAuthority");
        Dictionary<string, string> original = new Dictionary<string, string>(table);
        byte[] bytes = (byte[])saved["clientGenAuthBytes"];
        byte[] digest;
        using (SHA256 sha = SHA256.Create()) digest = sha.ComputeHash(bytes);
        MethodInfo receive = AccessTools.Method(typeof(EtgMultiplayerPlugin), "HandleGenAuthorityChunk");
        MethodInfo ready = AccessTools.Method(typeof(EtgMultiplayerPlugin), "ClientGenAuthorityReadyForFloor");
        Action<byte[]> deliver = delegate(byte[] packet) { receive.Invoke(mod, new object[] { packet }); };
        Action reset = delegate {
            Set(mod, "clientGenAuthBytes", null);
            Set(mod, "clientGenAuthComplete", false);
            table.Clear();
        };
        try
        {
            reset();
            int last = ((bytes.Length - 1) / 1100) * 1100;
            deliver(Packet(bytes, digest, last, floor, epoch + 1));
            deliver(Packet(bytes, digest, last, floor + 1, epoch));
            check(Get(mod, "clientGenAuthBytes") == null, "reassembly rejects stale session and floor");
            for (int offset = last; offset > 0; offset -= 1100)
            {
                byte[] packet = Packet(bytes, digest, offset, floor, epoch);
                deliver(packet); deliver(packet);
            }
            check(!(bool)ready.Invoke(mod, new object[] { floor }), "missing chunk cannot authorize local generation");
            deliver(Packet(bytes, digest, 0, floor, epoch));
            check((bool)ready.Invoke(mod, new object[] { floor })
                && DungeonLayoutCodec.EqualBytes(bytes, (byte[])Get(mod, "clientGenAuthBytes")),
                "reassembly accepts reverse-order chunks and duplicates exactly once");
            reset();
            for (int offset = 0; offset <= last; offset += 1100)
            {
                byte[] packet = Packet(bytes, digest, offset, floor, epoch);
                if (offset == 0) packet[56] ^= 1;
                deliver(packet);
            }
            check(!(bool)Get(mod, "clientGenAuthComplete") && (int)Get(mod, "clientGenAuthReceived") == 0,
                "digest mismatch clears receipt bitmap for retry");
            for (int offset = last; offset >= 0; offset -= 1100)
                deliver(Packet(bytes, digest, offset, floor, epoch));
            check((bool)ready.Invoke(mod, new object[] { floor }), "valid retransmission recovers corrupted transfer");
        }
        finally
        {
            foreach (KeyValuePair<string, object> entry in saved) Set(mod, entry.Key, entry.Value);
            table.Clear();
            foreach (KeyValuePair<string, string> entry in original) table.Add(entry.Key, entry.Value);
        }
    }
}
