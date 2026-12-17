using System;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace EtgMultiplayer
{
    public static partial class CompatApi
    {
        internal static readonly CompatCustomChestVisualCatalog CustomChestVisuals =
            new CompatCustomChestVisualCatalog();

        /// <summary>Register a local custom chest visual shell by stable key (namespace:name).
        /// Visual-only: opening authority, loot rolls, personal ownership and dedup stay on existing paths.</summary>
        public interface ICustomChestAdapter
        {
            bool Matches(Chest chest);
            bool CanClientOpen(Chest chest, PlayerController opener);
        }

        internal static readonly List<ICustomChestAdapter> CustomChestAdapters =
            new List<ICustomChestAdapter>();

        public static void RegisterCustomChestAdapter(ICustomChestAdapter adapter)
        {
            if (adapter != null && !CustomChestAdapters.Contains(adapter))
                CustomChestAdapters.Add(adapter);
        }

        public static bool RegisterCustomChestVisual(string key, Chest shellPrefab,
            string closedAnimName = null, string openAnimName = null)
        {
            return CustomChestVisuals.Register(key, shellPrefab, closedAnimName, openAnimName);
        }

        /// <summary>Bind a host chest instance to a locally registered custom chest visual key.</summary>
        public static bool BindCustomChestVisual(Chest hostChest, string key)
        {
            EtgMultiplayerPlugin plugin = EtgMultiplayerPlugin.Instance;
            return plugin != null && plugin.BindHostCustomChestVisual(hostChest, key);
        }

        /// <summary>Notify a visual-only open/closed state change on a bound host custom chest.</summary>
        public static bool SetCustomChestOpenState(Chest hostChest, bool isOpen)
        {
            EtgMultiplayerPlugin plugin = EtgMultiplayerPlugin.Instance;
            return plugin != null && plugin.SetHostCustomChestOpenState(hostChest, isOpen);
        }

        /// <summary>Look up the registered custom visual key for a bound host chest or registered shell prefab.</summary>
        public static bool TryGetCustomChestVisualKey(Chest chest, out string key)
        {
            key = null;
            if (chest == null) return false;
            EtgMultiplayerPlugin plugin = EtgMultiplayerPlugin.Instance;
            if (plugin != null && plugin.TryGetBoundCustomChestVisualKey(chest, out key)) return true;
            return CustomChestVisuals.TryGetKeyForPrefab(chest, out key);
        }
    }

    internal static class CompatCustomChestAdapters
    {
        internal static bool AllowsClientOpen(Chest chest, PlayerController opener)
        {
            List<CompatApi.ICustomChestAdapter> adapters = CompatApi.CustomChestAdapters;
            for (int i = 0; i < adapters.Count; i++)
            {
                CompatApi.ICustomChestAdapter adapter = adapters[i];
                if (adapter != null && adapter.Matches(chest))
                {
                    if (!adapter.CanClientOpen(chest, opener)) return false;
                }
            }
            return true;
        }
    }

    internal sealed class CompatCustomChestVisualDef
    {
        internal readonly string Key;
        internal readonly Chest ShellPrefab;
        internal readonly string ClosedAnimName;
        internal readonly string OpenAnimName;

        internal CompatCustomChestVisualDef(string key, Chest shellPrefab, string closedAnimName, string openAnimName)
        {
            Key = key;
            ShellPrefab = shellPrefab;
            ClosedAnimName = closedAnimName ?? string.Empty;
            OpenAnimName = openAnimName ?? string.Empty;
        }
    }

    internal sealed class CompatCustomChestVisualCatalog
    {
        internal const int MaxKeyBytes = CompatPickupCatalog.MaxKeyBytes;
        private readonly Dictionary<string, CompatCustomChestVisualDef> byKey =
            new Dictionary<string, CompatCustomChestVisualDef>(StringComparer.Ordinal);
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
            string resolvedClosed = string.IsNullOrEmpty(closedAnimName)
                ? (shellPrefab.spawnAnimName ?? string.Empty)
                : closedAnimName;
            string resolvedOpen = string.IsNullOrEmpty(openAnimName)
                ? (shellPrefab.openAnimName ?? string.Empty)
                : openAnimName;
            CompatCustomChestVisualDef prior;
            if (byKey.TryGetValue(key, out prior))
            {
                return prior.ShellPrefab == shellPrefab
                    && string.Equals(prior.ClosedAnimName, resolvedClosed, StringComparison.Ordinal)
                    && string.Equals(prior.OpenAnimName, resolvedOpen, StringComparison.Ordinal);
            }
            string existingKey;
            if (byPrefab.TryGetValue(shellPrefab, out existingKey)) return false;
            byKey.Add(key, new CompatCustomChestVisualDef(key, shellPrefab, resolvedClosed, resolvedOpen));
            byPrefab.Add(shellPrefab, key);
            return true;
        }

        internal bool TryResolve(string key, out CompatCustomChestVisualDef def)
        {
            def = null;
            if (key == null) return false;
            CompatCustomChestVisualDef found;
            if (!byKey.TryGetValue(key, out found) || found.ShellPrefab == null) return false;
            def = found;
            return true;
        }

        internal bool TryGetKeyForPrefab(Chest prefab, out string key)
        {
            key = null;
            return prefab != null && byPrefab.TryGetValue(prefab, out key);
        }

        internal void Clear()
        {
            byKey.Clear();
            byPrefab.Clear();
        }
    }

    internal struct CompatCustomChestMessage
    {
        internal int ChestId;
        internal uint Revision;
        internal float X;
        internal float Y;
        internal bool IsOpen;
        internal int KeyOffset;
        internal int KeyLength;
    }

    internal static class CompatCustomChestWire
    {
        internal const byte EnvironmentKind = 22;
        internal const byte StatusVisual = 1;
        internal const byte FlagOpen = 1;
        internal const int Header = 40;
        internal const int MaxKeyBytes = CompatCustomChestVisualCatalog.MaxKeyBytes;

        [StructLayout(LayoutKind.Explicit)]
        private struct CustomChestBytes
        {
            [FieldOffset(0)] internal uint U;
            [FieldOffset(0)] internal int I;
            [FieldOffset(0)] internal float F;
            [FieldOffset(0)] private byte b0;
            [FieldOffset(1)] private byte b1;
            [FieldOffset(2)] private byte b2;
            [FieldOffset(3)] private byte b3;

            internal void Write4(byte[] packet, int offset)
            {
                packet[offset] = b0;
                packet[offset + 1] = b1;
                packet[offset + 2] = b2;
                packet[offset + 3] = b3;
            }
        }

        internal static byte[] Build(int chestId, uint revision, float x, float y, bool isOpen,
            string key, byte protocolRevision)
        {
            if (chestId <= 0 || revision == 0 || !Finite(x) || !Finite(y)
                || !CompatCustomChestVisualCatalog.IsValidKey(key)) return null;
            int keyLen = key.Length;
            byte[] packet = new byte[Header + keyLen];
            new CustomChestBytes { U = WireProtocol.Magic }.Write4(packet, 0);
            packet[4] = 0x7D;
            packet[5] = 0;
            packet[6] = 0;
            packet[7] = protocolRevision;
            new CustomChestBytes { I = chestId }.Write4(packet, 8);
            new CustomChestBytes { U = revision }.Write4(packet, 12);
            new CustomChestBytes { F = x }.Write4(packet, 16);
            new CustomChestBytes { F = y }.Write4(packet, 20);
            packet[24] = StatusVisual;
            packet[25] = EnvironmentKind;
            packet[26] = (byte)keyLen;
            packet[27] = isOpen ? FlagOpen : (byte)0;
            for (int i = 0; i < keyLen; ++i) packet[Header + i] = (byte)key[i];
            return packet;
        }

        internal static bool TryDecodeHeader(byte[] packet, byte protocolRevision, out CompatCustomChestMessage msg)
        {
            msg = default(CompatCustomChestMessage);
            if (packet == null || packet.Length < Header + 3) return false;
            if (BitConverter.ToUInt32(packet, 0) != WireProtocol.Magic
                || packet[4] != 0x7D || packet[5] != 0 || packet[6] != 0 || packet[7] != protocolRevision
                || packet[24] != StatusVisual || packet[25] != EnvironmentKind) return false;
            int keyLen = packet[26];
            if (keyLen < 3 || keyLen > MaxKeyBytes || packet.Length != Header + keyLen) return false;
            if ((packet[27] & ~FlagOpen) != 0) return false;
            for (int i = 28; i < Header; ++i)
                if (packet[i] != 0) return false;
            int chestId = BitConverter.ToInt32(packet, 8);
            uint revision = BitConverter.ToUInt32(packet, 12);
            float x = BitConverter.ToSingle(packet, 16);
            float y = BitConverter.ToSingle(packet, 20);
            if (chestId <= 0 || revision == 0 || !Finite(x) || !Finite(y)) return false;
            if (!CompatCustomChestVisualCatalog.IsValidKeyBytes(packet, Header, keyLen)) return false;
            msg.ChestId = chestId;
            msg.Revision = revision;
            msg.X = x;
            msg.Y = y;
            msg.IsOpen = (packet[27] & FlagOpen) != 0;
            msg.KeyOffset = Header;
            msg.KeyLength = keyLen;
            return true;
        }

        internal static string DecodeKey(byte[] packet, CompatCustomChestMessage msg)
        {
            return Encoding.ASCII.GetString(packet, msg.KeyOffset, msg.KeyLength);
        }

        private static bool Finite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }
    }

    internal static class CompatCustomChestVisualApplier
    {
        // Visual-only shell and open/closed presentation swap.
        // Never calls Chest.Open, DetermineContents, SpewContentsOntoGround or touches loot/ownership.
        internal static bool ApplyShellVisual(Chest target, CompatCustomChestVisualDef def,
            bool isOpen, bool playStateAnim, out string resolvedOpenAnim)
        {
            resolvedOpenAnim = null;
            if (target == null || target.IsBroken || def == null || def.ShellPrefab == null) return false;
            isOpen |= target.IsOpen;
            Chest shell = def.ShellPrefab;
            if (!isOpen && target.sprite != null && shell.sprite != null && shell.sprite.Collection != null)
                target.sprite.SetSprite(shell.sprite.Collection, shell.sprite.spriteId);
            if (target.spriteAnimator != null && shell.spriteAnimator != null && shell.spriteAnimator.Library != null)
                target.spriteAnimator.Library = shell.spriteAnimator.Library;
            if (target.ShadowSprite != null && shell.ShadowSprite != null && shell.ShadowSprite.Collection != null)
                target.ShadowSprite.SetSprite(shell.ShadowSprite.Collection, shell.ShadowSprite.spriteId);
            if (!string.IsNullOrEmpty(def.OpenAnimName)) target.openAnimName = def.OpenAnimName;
            if (!string.IsNullOrEmpty(def.ClosedAnimName)) target.spawnAnimName = def.ClosedAnimName;
            resolvedOpenAnim = !string.IsNullOrEmpty(def.OpenAnimName) ? def.OpenAnimName : target.openAnimName;
            if (playStateAnim && target.spriteAnimator != null)
            {
                if (isOpen)
                {
                    if (!string.IsNullOrEmpty(resolvedOpenAnim)) target.spriteAnimator.Play(resolvedOpenAnim);
                }
                else if (!string.IsNullOrEmpty(def.ClosedAnimName))
                {
                    target.spriteAnimator.Play(def.ClosedAnimName);
                }
            }
            return true;
        }
    }

    public partial class EtgMultiplayerPlugin
    {
        private sealed class HostCustomChestBinding
        {
            public int ChestId;
            public Chest Chest;
            public string Key;
            public uint Revision;
            public float X;
            public float Y;
            public bool IsOpen;
            public byte[] CachedPacket;
            public float LastPublished;
        }

        private sealed class ClientCustomChestState
        {
            public int ChestId;
            public uint Revision;
            public float X;
            public float Y;
            public bool IsOpen;
            public string Key;
            public CompatCustomChestVisualDef Resolved;
            public bool ShellApplied;
            public bool LastAppliedOpen;
        }

        private sealed class CustomChestState
        {
            public readonly Dictionary<int, HostCustomChestBinding> hostCustomChestBindings =
                new Dictionary<int, HostCustomChestBinding>();
            public readonly Dictionary<Chest, int> hostCustomChestIdByInstance =
                new Dictionary<Chest, int>();
            public readonly Dictionary<int, ClientCustomChestState> clientCustomChestStates =
                new Dictionary<int, ClientCustomChestState>();
        }

        private readonly CustomChestState customChestState = new CustomChestState();

        internal bool BindHostCustomChestVisual(Chest chest, string key)
        {
            if (chest == null || IsClient) return false;
            CompatCustomChestVisualDef def;
            if (!CompatApi.CustomChestVisuals.TryResolve(key, out def)) return false;
            FreezeEnvironmentId(EnvironmentChest, chest);
            int id = EnvironmentId(EnvironmentChest, chest);
            if (id <= 0) return false;
            Vector3 pos = chest.transform.position;
            if (!IsFinite(pos.x) || !IsFinite(pos.y)) return false;
            HostCustomChestBinding binding;
            if (!customChestState.hostCustomChestBindings.TryGetValue(id, out binding))
            {
                binding = new HostCustomChestBinding { ChestId = id };
                customChestState.hostCustomChestBindings[id] = binding;
            }
            binding.Chest = chest;
            binding.Key = def.Key;
            binding.X = pos.x;
            binding.Y = pos.y;
            binding.IsOpen = chest.IsOpen;
            binding.Revision++;
            if (binding.Revision == 0) binding.Revision = 1;
            binding.CachedPacket = CompatCustomChestWire.Build(
                binding.ChestId, binding.Revision, binding.X, binding.Y, binding.IsOpen, binding.Key, ProtocolRevision);
            if (binding.CachedPacket == null) return false;
            customChestState.hostCustomChestIdByInstance[chest] = id;
            if (sessionStarted && TransportReady)
            {
                BroadcastWorldPacket(binding.CachedPacket);
                binding.LastPublished = Time.unscaledTime;
            }
            return true;
        }

        internal bool SetHostCustomChestOpenState(Chest chest, bool isOpen)
        {
            if (chest == null || IsClient || customChestState.hostCustomChestBindings.Count == 0) return false;
            int id;
            if (!customChestState.hostCustomChestIdByInstance.TryGetValue(chest, out id))
                id = EnvironmentId(EnvironmentChest, chest);
            return id > 0 && NotifyCustomChestOpenChanged(id, isOpen);
        }

        internal bool NotifyCustomChestOpenChanged(int chestId, bool isOpen)
        {
            if (IsClient || customChestState.hostCustomChestBindings.Count == 0 || chestId <= 0) return false;
            HostCustomChestBinding binding;
            if (!customChestState.hostCustomChestBindings.TryGetValue(chestId, out binding)) return false;
            if (binding.IsOpen == isOpen && binding.CachedPacket != null) return true;
            binding.IsOpen = isOpen;
            binding.Revision++;
            if (binding.Revision == 0) binding.Revision = 1;
            binding.CachedPacket = CompatCustomChestWire.Build(
                binding.ChestId, binding.Revision, binding.X, binding.Y, binding.IsOpen, binding.Key, ProtocolRevision);
            if (binding.CachedPacket == null) return false;
            if (sessionStarted && TransportReady)
            {
                BroadcastWorldPacket(binding.CachedPacket);
                binding.LastPublished = Time.unscaledTime;
            }
            return true;
        }

        internal bool TryGetBoundCustomChestVisualKey(Chest chest, out string key)
        {
            key = null;
            if (chest == null) return false;
            int id;
            HostCustomChestBinding binding;
            if (customChestState.hostCustomChestIdByInstance.TryGetValue(chest, out id)
                && customChestState.hostCustomChestBindings.TryGetValue(id, out binding))
            {
                key = binding.Key;
                return true;
            }
            return false;
        }

        private void RepublishCustomChestVisuals()
        {
            if (customChestState.hostCustomChestBindings.Count == 0 || IsClient || !sessionStarted || !TransportReady) return;
            float now = Time.unscaledTime;
            foreach (KeyValuePair<int, HostCustomChestBinding> entry in customChestState.hostCustomChestBindings)
            {
                HostCustomChestBinding binding = entry.Value;
                if (binding.CachedPacket != null && now - binding.LastPublished > 0.75f)
                {
                    BroadcastWorldPacket(binding.CachedPacket);
                    binding.LastPublished = now;
                }
            }
        }

        internal bool HandleCustomChestVisualState(byte[] packet)
        {
            if (!IsClient) return false;
            CompatCustomChestMessage msg;
            if (!CompatCustomChestWire.TryDecodeHeader(packet, ProtocolRevision, out msg)) return false;
            ClientCustomChestState state;
            if (customChestState.clientCustomChestStates.TryGetValue(msg.ChestId, out state))
            {
                if (unchecked((int)(msg.Revision - state.Revision)) <= 0)
                {
                    if (!state.ShellApplied && state.Resolved != null)
                        TryApplyClientCustomChestState(state);
                    return true;
                }
            }
            else
            {
                state = new ClientCustomChestState { ChestId = msg.ChestId };
                customChestState.clientCustomChestStates[msg.ChestId] = state;
            }
            state.Revision = msg.Revision;
            state.X = msg.X;
            state.Y = msg.Y;
            state.IsOpen |= msg.IsOpen;
            state.Key = CompatCustomChestWire.DecodeKey(packet, msg);
            CompatCustomChestVisualDef resolved;
            CompatApi.CustomChestVisuals.TryResolve(state.Key, out resolved);
            state.Resolved = resolved;
            state.ShellApplied = false;
            TryApplyClientCustomChestState(state);
            return true;
        }

        private bool TryApplyClientCustomChestState(ClientCustomChestState state)
        {
            if (state == null) return false;
            CompatCustomChestVisualDef def;
            if (!CompatApi.CustomChestVisuals.TryResolve(state.Key, out def))
            {
                state.Resolved = null;
                state.ShellApplied = false;
                return false;
            }
            state.Resolved = def;
            Chest chest = FindTruthChest(state.ChestId)
                ?? FindChestCarrySource(state.ChestId, new Vector2(state.X, state.Y));
            if (chest == null) return false;
            EnvironmentState envState;
            if (environmentState.environmentStates.TryGetValue(state.ChestId, out envState) && envState.coopChest)
                return false;
            ChestEnd end = CurrentChestEnd(chest, state.ChestId);
            if (end >= ChestEnd.Broken || (!state.IsOpen && end == ChestEnd.Opened))
            {
                state.ShellApplied = true;
                return true;
            }
            ChestTerminalView view = ChestView(chest);
            string resolvedOpenAnim;
            if (!CompatCustomChestVisualApplier.ApplyShellVisual(chest, def, state.IsOpen,
                view.end == ChestEnd.Live, out resolvedOpenAnim)) return false;
            view.visualOpen |= state.IsOpen;
            if (view.end == ChestEnd.Opened && !TrackChestEnd(chest, ChestEnd.Opened, resolvedOpenAnim, false))
                return false;
            state.ShellApplied = true;
            state.LastAppliedOpen = state.IsOpen;
            return true;
        }

        internal bool TryApplyCustomChestOpenVisual(int chestId, Chest chest, out string openAnimName)
        {
            openAnimName = null;
            if (customChestState.clientCustomChestStates.Count == 0 || chest == null || chestId <= 0) return false;
            ClientCustomChestState state;
            if (!customChestState.clientCustomChestStates.TryGetValue(chestId, out state)) return false;
            CompatCustomChestVisualDef def;
            if (!CompatApi.CustomChestVisuals.TryResolve(state.Key, out def))
            {
                state.Resolved = null;
                state.ShellApplied = false;
                return false;
            }
            state.Resolved = def;
            if (CurrentChestEnd(chest, chestId) >= ChestEnd.Broken) return false;
            ChestView(chest);
            string resolvedOpenAnim;
            if (!CompatCustomChestVisualApplier.ApplyShellVisual(chest, def, true, false, out resolvedOpenAnim))
                return false;
            state.IsOpen = true;
            state.ShellApplied = true;
            state.LastAppliedOpen = true;
            openAnimName = resolvedOpenAnim;
            return !string.IsNullOrEmpty(openAnimName);
        }

        internal void ClearCustomChestVisuals()
        {
            customChestState.hostCustomChestBindings.Clear();
            customChestState.hostCustomChestIdByInstance.Clear();
            customChestState.clientCustomChestStates.Clear();
        }
    }
}
