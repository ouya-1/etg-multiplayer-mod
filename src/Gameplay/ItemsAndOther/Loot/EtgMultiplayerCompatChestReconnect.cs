using System;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Text;
using Dungeonator;
using UnityEngine;

namespace EtgMultiplayer
{
    public static partial class CompatApi
    {
        internal static readonly CompatChestReconnectVisualRegistry ChestReconnectVisuals =
            new CompatChestReconnectVisualRegistry();

        /// <summary>Register a local custom chest shell for late-join/reconnect silent restoration
        /// using the PR22 stable key format (namespace:name).</summary>
        public static bool RegisterChestReconnectVisual(string key, Chest shellPrefab,
            string closedAnimName = null, string openAnimName = null)
        {
            return ChestReconnectVisuals.Register(key, shellPrefab, closedAnimName, openAnimName);
        }

        /// <summary>Record a host custom chest instance for floor/room-scoped late-join/reconnect
        /// snapshot delivery using the PR22 visual key and host-committed open/closed state.</summary>
        public static bool TrackHostChestForReconnect(Chest hostChest, string key)
        {
            EtgMultiplayerPlugin plugin = EtgMultiplayerPlugin.Instance;
            return plugin != null && plugin.TrackHostCompatChestForReconnect(hostChest, key);
        }
    }

    internal sealed class CompatChestReconnectShellDef
    {
        internal readonly string Key;
        internal readonly Chest ShellPrefab;
        internal readonly string ClosedAnimName;
        internal readonly string OpenAnimName;
        internal readonly bool ClosedAnimIsSpawnFallback;

        internal CompatChestReconnectShellDef(string key, Chest shellPrefab,
            string closedAnimName, string openAnimName, bool closedAnimIsSpawnFallback = false)
        {
            Key = key;
            ShellPrefab = shellPrefab;
            ClosedAnimName = closedAnimName ?? string.Empty;
            OpenAnimName = openAnimName ?? string.Empty;
            ClosedAnimIsSpawnFallback = closedAnimIsSpawnFallback;
        }
    }

    internal sealed class CompatChestReconnectVisualRegistry
    {
        internal const int MaxKeyBytes = CompatPickupCatalog.MaxKeyBytes;
        private readonly Dictionary<string, CompatChestReconnectShellDef> byKey =
            new Dictionary<string, CompatChestReconnectShellDef>(StringComparer.Ordinal);
        private readonly Dictionary<Chest, string> byPrefab = new Dictionary<Chest, string>();

        internal static bool IsValidKey(string key)
        {
            if (key == null || key.Length < 3 || key.Length > MaxKeyBytes) return false;
            if (key.StartsWith("journal:", StringComparison.Ordinal)) return false;
            int colon = -1;
            for (int i = 0; i < key.Length; ++i)
            {
                char c = key[i];
                if (c == ':' && colon < 0) colon = i;
                else if (!IsKeyBodyChar(c)) return false;
            }
            return colon > 0 && colon < key.Length - 1;
        }

        internal static bool IsValidKeyBytes(byte[] data, int offset, int length)
        {
            if (data == null || length < 3 || length > MaxKeyBytes
                || offset < 0 || offset > data.Length - length) return false;
            if (length >= 8
                && data[offset] == (byte)'j' && data[offset + 1] == (byte)'o'
                && data[offset + 2] == (byte)'u' && data[offset + 3] == (byte)'r'
                && data[offset + 4] == (byte)'n' && data[offset + 5] == (byte)'a'
                && data[offset + 6] == (byte)'l' && data[offset + 7] == (byte)':') return false;
            int colon = -1;
            for (int i = 0; i < length; ++i)
            {
                byte b = data[offset + i];
                if (b == (byte)':' && colon < 0) colon = i;
                else if (!IsKeyBodyByte(b)) return false;
            }
            return colon > 0 && colon < length - 1;
        }

        private static bool IsKeyBodyChar(char c)
        {
            return (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z')
                || (c >= '0' && c <= '9') || c == '.' || c == '-' || c == '_';
        }

        private static bool IsKeyBodyByte(byte b)
        {
            return (b >= (byte)'a' && b <= (byte)'z') || (b >= (byte)'A' && b <= (byte)'Z')
                || (b >= (byte)'0' && b <= (byte)'9') || b == (byte)'.' || b == (byte)'-' || b == (byte)'_';
        }

        internal bool Register(string key, Chest shellPrefab, string closedAnimName, string openAnimName)
        {
            if (!IsValidKey(key) || shellPrefab == null) return false;
            bool closedIsSpawnFallback = string.IsNullOrEmpty(closedAnimName);
            string resolvedClosed = closedIsSpawnFallback
                ? (shellPrefab.spawnAnimName ?? string.Empty)
                : closedAnimName;
            string resolvedOpen = string.IsNullOrEmpty(openAnimName)
                ? (shellPrefab.openAnimName ?? string.Empty)
                : openAnimName;
            CompatChestReconnectShellDef prior;
            if (byKey.TryGetValue(key, out prior))
            {
                return prior.ShellPrefab == shellPrefab
                    && string.Equals(prior.ClosedAnimName, resolvedClosed, StringComparison.Ordinal)
                    && string.Equals(prior.OpenAnimName, resolvedOpen, StringComparison.Ordinal)
                    && prior.ClosedAnimIsSpawnFallback == closedIsSpawnFallback;
            }
            string existingKey;
            if (byPrefab.TryGetValue(shellPrefab, out existingKey)) return false;
            byKey.Add(key, new CompatChestReconnectShellDef(key, shellPrefab, resolvedClosed, resolvedOpen, closedIsSpawnFallback));
            byPrefab.Add(shellPrefab, key);
            return true;
        }

        internal bool TryResolve(string key, out CompatChestReconnectShellDef def)
        {
            def = null;
            if (key == null) return false;
            CompatChestReconnectShellDef found;
            if (!byKey.TryGetValue(key, out found) || found.ShellPrefab == null) return false;
            def = found;
            return true;
        }

        internal void Clear()
        {
            byKey.Clear();
            byPrefab.Clear();
        }
    }

    internal struct CompatChestReconnectSnapshot
    {
        internal uint SessionEpoch;
        internal int FloorGeneration;
        internal int RoomKey;
        internal int ChestId;
        internal uint Revision;
        internal float X;
        internal float Y;
        internal bool IsOpen;
        internal int KeyOffset;
        internal int KeyLength;
    }

    internal static class CompatChestReconnectWire
    {
        // Distinct 0x7D EnvironmentKind (PR22 uses 22; PR23 uses 23). Never touches 0x38-0x3A or 0xC5.
        internal const byte EnvironmentKind = 23;
        internal const byte StatusSnapshot = 1;
        internal const byte FlagOpen = 1;
        internal const int Header = 48;
        internal const int MaxKeyBytes = CompatChestReconnectVisualRegistry.MaxKeyBytes;

        [StructLayout(LayoutKind.Explicit)]
        private struct WireWord
        {
            [FieldOffset(0)] public int Int;
            [FieldOffset(0)] public uint UInt;
            [FieldOffset(0)] public float Float;
            [FieldOffset(0)] private byte b0;
            [FieldOffset(1)] private byte b1;
            [FieldOffset(2)] private byte b2;
            [FieldOffset(3)] private byte b3;

            public void Write(byte[] packet, int offset)
            {
                packet[offset] = b0;
                packet[offset + 1] = b1;
                packet[offset + 2] = b2;
                packet[offset + 3] = b3;
            }
        }

        internal static byte[] Build(uint sessionEpoch, int floorGeneration, int roomKey,
            int chestId, uint revision, float x, float y, bool isOpen,
            string key, byte protocolRevision)
        {
            if (sessionEpoch == 0 || floorGeneration <= 0 || roomKey == 0
                || chestId <= 0 || revision == 0 || !Finite(x) || !Finite(y)
                || !CompatChestReconnectVisualRegistry.IsValidKey(key)) return null;
            int keyLen = key.Length;
            byte[] packet = new byte[Header + keyLen];
            new WireWord { UInt = unchecked((uint)WireProtocol.Magic) }.Write(packet, 0);
            packet[4] = 0x7D;
            packet[5] = 0;
            packet[6] = 0;
            packet[7] = protocolRevision;
            new WireWord { Int = chestId }.Write(packet, 8);
            new WireWord { UInt = revision }.Write(packet, 12);
            new WireWord { Float = x }.Write(packet, 16);
            new WireWord { Float = y }.Write(packet, 20);
            packet[24] = StatusSnapshot;
            packet[25] = EnvironmentKind;
            packet[26] = (byte)keyLen;
            packet[27] = isOpen ? FlagOpen : (byte)0;
            new WireWord { UInt = sessionEpoch }.Write(packet, 28);
            new WireWord { Int = floorGeneration }.Write(packet, 32);
            new WireWord { Int = roomKey }.Write(packet, 36);
            for (int i = 0; i < keyLen; ++i) packet[Header + i] = (byte)key[i];
            return packet;
        }

        internal static bool TryDecodeHeader(byte[] packet, byte protocolRevision,
            out CompatChestReconnectSnapshot snapshot)
        {
            snapshot = default(CompatChestReconnectSnapshot);
            if (packet == null || packet.Length < Header + 3) return false;
            if (BitConverter.ToUInt32(packet, 0) != WireProtocol.Magic
                || packet[4] != 0x7D || packet[5] != 0 || packet[6] != 0 || packet[7] != protocolRevision
                || packet[24] != StatusSnapshot || packet[25] != EnvironmentKind) return false;
            int keyLen = packet[26];
            if (keyLen < 3 || keyLen > MaxKeyBytes || packet.Length != Header + keyLen) return false;
            if ((packet[27] & ~FlagOpen) != 0) return false;
            for (int i = 40; i < Header; ++i)
                if (packet[i] != 0) return false;
            int chestId = BitConverter.ToInt32(packet, 8);
            uint revision = BitConverter.ToUInt32(packet, 12);
            float x = BitConverter.ToSingle(packet, 16);
            float y = BitConverter.ToSingle(packet, 20);
            uint epoch = BitConverter.ToUInt32(packet, 28);
            int floorGen = BitConverter.ToInt32(packet, 32);
            int roomKey = BitConverter.ToInt32(packet, 36);
            if (epoch == 0 || floorGen <= 0 || roomKey == 0
                || chestId <= 0 || revision == 0 || !Finite(x) || !Finite(y)) return false;
            if (!CompatChestReconnectVisualRegistry.IsValidKeyBytes(packet, Header, keyLen)) return false;
            snapshot.SessionEpoch = epoch;
            snapshot.FloorGeneration = floorGen;
            snapshot.RoomKey = roomKey;
            snapshot.ChestId = chestId;
            snapshot.Revision = revision;
            snapshot.X = x;
            snapshot.Y = y;
            snapshot.IsOpen = (packet[27] & FlagOpen) != 0;
            snapshot.KeyOffset = Header;
            snapshot.KeyLength = keyLen;
            return true;
        }

        internal static string DecodeKey(byte[] packet, CompatChestReconnectSnapshot snapshot)
        {
            return Encoding.ASCII.GetString(packet, snapshot.KeyOffset, snapshot.KeyLength);
        }

        private static bool Finite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }
    }

    internal static class CompatChestReconnectApplier
    {
        // Silent static terminal state restoration for late-join/reconnect.
        // Never calls Chest.Open, DetermineContents, SpewContentsOntoGround, spriteAnimator.Play,
        // or mutates PR08 personal claim ledgers.
        internal static bool ApplySilentTerminalState(Chest target, RoomHandler room,
            CompatChestReconnectShellDef def, bool isOpen, out bool usedCustomShell)
        {
            usedCustomShell = false;
            if (target == null) return false;
            if (target.IsBroken) return true;
            isOpen |= target.IsOpen;
            if (def != null && def.ShellPrefab != null)
            {
                Chest shell = def.ShellPrefab;
                if (!isOpen && target.sprite != null && shell.sprite != null && shell.sprite.Collection != null)
                    target.sprite.SetSprite(shell.sprite.Collection, shell.sprite.spriteId);
                if (target.spriteAnimator != null && shell.spriteAnimator != null && shell.spriteAnimator.Library != null)
                    target.spriteAnimator.Library = shell.spriteAnimator.Library;
                if (target.ShadowSprite != null && shell.ShadowSprite != null && shell.ShadowSprite.Collection != null)
                    target.ShadowSprite.SetSprite(shell.ShadowSprite.Collection, shell.ShadowSprite.spriteId);
                if (!string.IsNullOrEmpty(def.OpenAnimName)) target.openAnimName = def.OpenAnimName;
                if (!string.IsNullOrEmpty(def.ClosedAnimName)) target.spawnAnimName = def.ClosedAnimName;
                usedCustomShell = true;
            }

            if (target.spriteAnimator != null) target.spriteAnimator.Stop();

            if (isOpen)
            {
                target.pickedUp = true;
                target.IsOpen = true;
                if (target.IsLocked) target.IsLocked = false;
                if (target.LockAnimator != null && target.LockAnimator.gameObject != target.gameObject)
                    target.LockAnimator.gameObject.SetActive(false);
                if (room != null && room.IsRegistered(target)) room.DeregisterInteractable(target);
                string openAnim = (def != null && !string.IsNullOrEmpty(def.OpenAnimName))
                    ? def.OpenAnimName
                    : target.openAnimName;
                return ApplyStaticClipFrame(target, openAnim, true);
            }
            else
            {
                bool hasDefClosed = def != null && !string.IsNullOrEmpty(def.ClosedAnimName);
                string closedAnim = hasDefClosed ? def.ClosedAnimName : target.spawnAnimName;
                bool useLastFrame = !hasDefClosed || def.ClosedAnimIsSpawnFallback;
                return ApplyStaticClipFrame(target, closedAnim, useLastFrame);
            }
        }

        private static bool ApplyStaticClipFrame(Chest target, string clipName, bool useLastFrame)
        {
            if (target.spriteAnimator == null || string.IsNullOrEmpty(clipName)) return false;
            return ApplyStaticFrame(target, target.spriteAnimator.GetClipByName(clipName), useLastFrame);
        }

        internal static bool ApplyStaticFrame(Chest target, tk2dSpriteAnimationClip clip, bool useLastFrame)
        {
            if (target.sprite == null || clip == null || clip.frames == null || clip.frames.Length == 0) return false;
            tk2dSpriteAnimationFrame frame = clip.frames[useLastFrame ? clip.frames.Length - 1 : 0];
            if (frame == null || frame.spriteId < 0) return false;
            tk2dSpriteCollectionData collection = frame.spriteCollection ?? target.sprite.Collection;
            if (collection == null) return false;
            if (target.sprite.Collection != collection || target.sprite.spriteId != frame.spriteId)
                target.sprite.SetSprite(collection, frame.spriteId);
            return target.sprite.Collection == collection && target.sprite.spriteId == frame.spriteId;
        }
    }

    internal static class ChestReconnectSnapshotFlow
    {
        internal sealed class HostChestReconnectRecord
        {
            public uint SessionEpoch;
            public int FloorGeneration;
            public int RoomKey;
            public int ChestId;
            public Chest Chest;
            public string Key;
            public uint Revision;
            public float X;
            public float Y;
            public bool IsOpen;
            public byte[] CachedPacket;
        }

        internal sealed class ClientChestReconnectState
        {
            public uint SessionEpoch;
            public int FloorGeneration;
            public int RoomKey;
            public int ChestId;
            public uint Revision;
            public float X;
            public float Y;
            public bool IsOpen;
            public string Key;
            public bool Applied;
            public bool UsedCustomShell;
        }

        internal interface IPort
        {
            Dictionary<int, HostChestReconnectRecord> Hosts { get; }
            Dictionary<Chest, int> InstanceIds { get; }
            Dictionary<int, ClientChestReconnectState> Clients { get; }
            Dictionary<PeerHandle, float> Bursts { get; }
            float ClientRetry { get; set; }
            float HostRetry { get; set; }
            bool IsClient { get; }
            bool Hosting { get; }
            bool SessionStarted { get; }
            uint Epoch { get; }
            int HostFloor { get; }
            int ClientFloor { get; }
            int RoomKey(RoomHandler room);
            void FreezeId(Chest chest);
            int ChestId(Chest chest);
            bool HasFinitePosition(Vector3 position);
            void Send(byte[] packet, PeerHandle target);
            Chest FindChest(int id, float x, float y);
            bool IsCoopChest(int id);
            EtgMultiplayerPlugin.ChestEnd CurrentEnd(Chest chest, int id);
            EtgMultiplayerPlugin.ChestTerminalView View(Chest chest);
            bool TrackOpened(Chest chest);
        }

        internal static bool TrackHost(IPort port, Chest chest, string key)
        {
            if (chest == null || port.IsClient || port.Epoch == 0 || port.HostFloor <= 0) return false;
            if (!CompatChestReconnectVisualRegistry.IsValidKey(key)) return false;
            RoomHandler room = chest.transform != null ? chest.transform.position.GetAbsoluteRoom() : null;
            if (room == null || room.area == null) return false;
            int roomKey = port.RoomKey(room);
            if (roomKey == 0) return false;
            port.FreezeId(chest);
            int id = port.ChestId(chest);
            if (id <= 0) return false;
            Vector3 pos = chest.transform.position;
            if (!port.HasFinitePosition(pos)) return false;

            HostChestReconnectRecord record;
            if (!port.Hosts.TryGetValue(id, out record))
            {
                record = new HostChestReconnectRecord { ChestId = id };
                port.Hosts[id] = record;
            }
            record.SessionEpoch = port.Epoch;
            record.FloorGeneration = port.HostFloor;
            record.RoomKey = roomKey;
            record.Chest = chest;
            record.Key = key;
            record.X = pos.x;
            record.Y = pos.y;
            record.IsOpen = chest.IsOpen;
            record.Revision++;
            if (record.Revision == 0) record.Revision = 1;
            record.CachedPacket = CompatChestReconnectWire.Build(
                record.SessionEpoch, record.FloorGeneration, record.RoomKey,
                record.ChestId, record.Revision, record.X, record.Y, record.IsOpen,
                record.Key, WireProtocol.Revision);
            if (record.CachedPacket == null) return false;
            port.InstanceIds[chest] = id;
            return true;
        }

        internal static bool NotifyOpenChanged(IPort port, int chestId, bool isOpen)
        {
            if (port.IsClient || port.Hosts.Count == 0 || chestId <= 0) return false;
            HostChestReconnectRecord record;
            if (!port.Hosts.TryGetValue(chestId, out record)) return false;
            if (record.SessionEpoch != port.Epoch || record.FloorGeneration != port.HostFloor) return false;
            if (record.IsOpen == isOpen && record.CachedPacket != null) return true;
            record.IsOpen = isOpen;
            record.Revision++;
            if (record.Revision == 0) record.Revision = 1;
            record.CachedPacket = CompatChestReconnectWire.Build(
                record.SessionEpoch, record.FloorGeneration, record.RoomKey,
                record.ChestId, record.Revision, record.X, record.Y, record.IsOpen,
                record.Key, WireProtocol.Revision);
            return record.CachedPacket != null;
        }

        internal static void ReplayTo(IPort port, PeerHandle target)
        {
            if (port.IsClient || !port.Hosting || !port.SessionStarted || port.Hosts.Count == 0) return;
            SendToPeer(port, target);
            port.Bursts[target] = 5f;
        }

        private static void SendToPeer(IPort port, PeerHandle target)
        {
            foreach (KeyValuePair<int, HostChestReconnectRecord> entry in port.Hosts)
            {
                HostChestReconnectRecord record = entry.Value;
                if (record.SessionEpoch != port.Epoch || record.FloorGeneration != port.HostFloor) continue;
                if (record.CachedPacket != null) port.Send(record.CachedPacket, target);
            }
        }

        internal static void Tick(IPort port, float dt)
        {
            if (port.IsClient)
            {
                if (port.Clients.Count == 0) return;
                port.ClientRetry -= dt;
                if (port.ClientRetry > 0f) return;
                port.ClientRetry = 0.5f;
                foreach (ClientChestReconnectState state in port.Clients.Values)
                {
                    if (!state.Applied && state.SessionEpoch == port.Epoch && state.FloorGeneration == port.ClientFloor)
                        TryApply(port, state);
                }
                return;
            }
            if (!port.Hosting || port.Bursts.Count == 0) return;
            port.HostRetry -= dt;
            if (port.HostRetry > 0f) return;
            port.HostRetry = 1f;
            List<PeerHandle> keys = new List<PeerHandle>(port.Bursts.Keys);
            for (int i = 0; i < keys.Count; i++)
            {
                PeerHandle target = keys[i];
                float remaining = port.Bursts[target] - 1f;
                if (remaining <= 0f || port.Hosts.Count == 0)
                {
                    port.Bursts.Remove(target);
                    continue;
                }
                port.Bursts[target] = remaining;
                SendToPeer(port, target);
            }
        }

        internal static bool Receive(IPort port, byte[] packet)
        {
            if (!port.IsClient) return false;
            CompatChestReconnectSnapshot msg;
            if (!CompatChestReconnectWire.TryDecodeHeader(packet, WireProtocol.Revision, out msg)) return false;
            if (port.Epoch == 0 || port.ClientFloor <= 0
                || msg.SessionEpoch != port.Epoch || msg.FloorGeneration != port.ClientFloor) return false;

            ClientChestReconnectState state;
            if (port.Clients.TryGetValue(msg.ChestId, out state))
            {
                if (state.SessionEpoch == msg.SessionEpoch
                    && state.FloorGeneration == msg.FloorGeneration
                    && unchecked((int)(msg.Revision - state.Revision)) <= 0)
                {
                    if (!state.Applied) TryApply(port, state);
                    return true;
                }
            }
            else
            {
                state = new ClientChestReconnectState { ChestId = msg.ChestId };
                port.Clients[msg.ChestId] = state;
            }

            bool alreadyOpen = state.SessionEpoch == msg.SessionEpoch
                && state.FloorGeneration == msg.FloorGeneration && state.IsOpen;
            state.SessionEpoch = msg.SessionEpoch;
            state.FloorGeneration = msg.FloorGeneration;
            state.RoomKey = msg.RoomKey;
            state.Revision = msg.Revision;
            state.X = msg.X;
            state.Y = msg.Y;
            state.IsOpen = alreadyOpen || msg.IsOpen;
            state.Key = CompatChestReconnectWire.DecodeKey(packet, msg);
            state.Applied = false;
            state.UsedCustomShell = false;
            return TryApply(port, state);
        }

        private static bool TryApply(IPort port, ClientChestReconnectState state)
        {
            if (state == null) return false;
            Chest chest = port.FindChest(state.ChestId, state.X, state.Y);
            if (chest == null || chest.transform == null) return false;
            if (port.ChestId(chest) != state.ChestId) return false;
            RoomHandler room = chest.transform.position.GetAbsoluteRoom();
            if (room == null || room.area == null || port.RoomKey(room) != state.RoomKey)
                return false;
            if (port.IsCoopChest(state.ChestId))
                return false;

            EtgMultiplayerPlugin.ChestEnd end = port.CurrentEnd(chest, state.ChestId);
            if (end >= EtgMultiplayerPlugin.ChestEnd.Broken || (!state.IsOpen
                && (end == EtgMultiplayerPlugin.ChestEnd.Opened || port.View(chest).visualOpen)))
            {
                // The stronger environment event owns the art, including while
                // a deferred break or retirement is waiting for native replay.
                state.Applied = true;
                return true;
            }
            CompatChestReconnectShellDef def;
            CompatApi.ChestReconnectVisuals.TryResolve(state.Key, out def);
            port.View(chest); // retain break art before changing the library
            bool usedCustomShell;
            bool applied = CompatChestReconnectApplier.ApplySilentTerminalState(
                chest, room, def, state.IsOpen, out usedCustomShell);
            if (state.IsOpen)
                applied = port.TrackOpened(chest);
            if (!applied) return false;
            state.Applied = true;
            state.UsedCustomShell = usedCustomShell;
            return true;
        }

        internal static void Clear(IPort port)
        {
            port.Hosts.Clear();
            port.InstanceIds.Clear();
            port.Clients.Clear();
            port.Bursts.Clear();
            port.ClientRetry = 0f;
            port.HostRetry = 0f;
        }
    }
}
