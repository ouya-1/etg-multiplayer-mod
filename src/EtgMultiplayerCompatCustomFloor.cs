using System;
using System.Collections.Generic;
using System.Text;

namespace EtgMultiplayer
{
    public static partial class CompatApi
    {
        internal static readonly CompatCustomFloorCatalog CustomFloors = new CompatCustomFloorCatalog();

        /// <summary>Register a custom floor destination on the game thread during content loading.
        /// Maps a stable external destination key (namespace:name) to this installation's local scene name.</summary>
        public static bool RegisterCustomFloor(string key, string localSceneName)
        {
            return CustomFloors.Register(key, localSceneName);
        }

        /// <summary>Look up the stable destination key registered for a local custom floor scene.</summary>
        public static bool TryGetCustomFloorKey(string localSceneName, out string key)
        {
            return CustomFloors.TryGetKey(localSceneName, out key);
        }

        /// <summary>Resolve a stable destination key to this installation's registered local scene name.
        /// Returns false without guessing or falling back when the destination is not registered locally.</summary>
        public static bool TryResolveCustomFloorScene(string key, out string localSceneName)
        {
            return CustomFloors.TryResolveKey(key, out localSceneName);
        }
    }

    internal enum CompatCustomFloorRejectReason : byte
    {
        None = 0,
        MalformedPacket = 1,
        InvalidFlagsOrRoute = 2,
        InvalidDestinationKey = 3,
        UnregisteredDestination = 4
    }

    // Local 1-to-1 registry between stable external floor destination keys (namespace:name)
    // and this installation's local Unity/GameLevelDefinition scene name.
    // UnityEngine-free so offline CLR tests compile the exact shipped source.
    internal sealed class CompatCustomFloorCatalog
    {
        internal const int MinKeyBytes = 3;
        internal const int MaxKeyBytes = 128;
        internal const int MaxSceneBytes = 96;

        private readonly Dictionary<string, string> byKey = new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly Dictionary<string, string> byScene = new Dictionary<string, string>(StringComparer.Ordinal);

        internal static bool IsValidKey(string key)
        {
            if (key == null || key.Length < MinKeyBytes || key.Length > MaxKeyBytes) return false;
            int colon = -1;
            for (int i = 0; i < key.Length; ++i)
            {
                char c = key[i];
                if (c == ':' && colon < 0)
                {
                    colon = i;
                }
                else if (IsKeyChar(c))
                {
                    if (c == '.' && i > 0 && key[i - 1] == '.') return false;
                }
                else
                {
                    return false;
                }
            }
            return colon > 0 && colon < key.Length - 1;
        }

        internal static bool IsValidKeyBytes(byte[] data, int offset, int length)
        {
            if (data == null || length < MinKeyBytes || length > MaxKeyBytes
                || offset < 0 || offset > data.Length - length) return false;
            int colon = -1;
            byte prev = 0;
            for (int i = 0; i < length; ++i)
            {
                byte b = data[offset + i];
                if (b == (byte)':' && colon < 0)
                {
                    colon = i;
                }
                else if (IsKeyByte(b))
                {
                    if (b == (byte)'.' && i > 0 && prev == (byte)'.') return false;
                }
                else
                {
                    return false;
                }
                prev = b;
            }
            return colon > 0 && colon < length - 1;
        }

        internal static bool IsValidLocalScene(string scene)
        {
            if (scene == null || scene.Length < 1 || scene.Length > MaxSceneBytes) return false;
            for (int i = 0; i < scene.Length; ++i)
            {
                char c = scene[i];
                if (!IsKeyChar(c)) return false;
                if (c == '.' && i > 0 && scene[i - 1] == '.') return false;
            }
            return true;
        }

        private static bool IsKeyChar(char c)
        {
            return (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z')
                || (c >= '0' && c <= '9') || c == '.' || c == '-' || c == '_';
        }

        private static bool IsKeyByte(byte b)
        {
            return (b >= (byte)'a' && b <= (byte)'z') || (b >= (byte)'A' && b <= (byte)'Z')
                || (b >= (byte)'0' && b <= (byte)'9') || b == (byte)'.' || b == (byte)'-' || b == (byte)'_';
        }

        internal bool Register(string key, string localSceneName)
        {
            if (!IsValidKey(key) || !IsValidLocalScene(localSceneName)) return false;
            string priorScene;
            if (byKey.TryGetValue(key, out priorScene))
                return string.Equals(priorScene, localSceneName, StringComparison.Ordinal);
            if (byScene.ContainsKey(localSceneName)) return false;
            byKey.Add(key, localSceneName);
            byScene.Add(localSceneName, key);
            return true;
        }

        internal bool TryGetKey(string localSceneName, out string key)
        {
            key = null;
            if (string.IsNullOrEmpty(localSceneName)) return false;
            return byScene.TryGetValue(localSceneName, out key);
        }

        internal bool TryResolveKey(string key, out string localSceneName)
        {
            localSceneName = null;
            if (!IsValidKey(key)) return false;
            return byKey.TryGetValue(key, out localSceneName);
        }

        // Only a destination key already registered locally resolves; never guesses or falls back.
        internal bool TryResolveField(byte[] data, int offset, int length,
            out string localSceneName, out string resolvedKey)
        {
            localSceneName = null;
            resolvedKey = null;
            if (!IsValidKeyBytes(data, offset, length)) return false;
            string key = Encoding.ASCII.GetString(data, offset, length);
            string found;
            if (!byKey.TryGetValue(key, out found)) return false;
            localSceneName = found;
            resolvedKey = key;
            return true;
        }
    }

    // Wire selection/resolution helpers for MsgFloorDescriptor (0x0B).
    // Vanilla floors keep bit 2 of packet[24] clear and use the original scene-name layout.
    // Custom floors set FlagCustomDestination (0x04) in packet[24] and transmit the stable
    // ASCII destination key; clients must resolve that exact key locally or reject outright.
    internal static class CompatCustomFloorWire
    {
        internal const int HeaderBytes = 28;
        internal const byte MsgFloorDescriptor = 0x0B;
        internal const byte FlagRestart = 1;
        internal const byte FlagRainbow = 2;
        internal const byte FlagCustomDestination = 4;
        internal const byte FlagNoFriendlyGoopDamage = 8;
        internal const byte ValidVanillaFlagsMask = FlagRestart | FlagRainbow | FlagNoFriendlyGoopDamage;
        internal const byte ValidFlagsMask = ValidVanillaFlagsMask | FlagCustomDestination;
        internal const int VanillaMaxSceneBytes = 96;
        internal const string ResourcefulRatScene = "ss_resourcefulrat";
        internal const int RatSolutionBytes = 6;

        internal static bool TrySelectHostWireDestination(
            string localScene, string customFloorKey,
            byte bossRushMode, byte pastMode, byte arkReset, byte shortcutFloor,
            out string wireDestination, out bool isCustomDestination)
        {
            wireDestination = null;
            isCustomDestination = false;
            if (customFloorKey != null)
            {
                if (!CompatCustomFloorCatalog.IsValidKey(customFloorKey)) return false;
                if (bossRushMode != 0 || pastMode != 0 || arkReset != 0 || shortcutFloor != 0) return false;
                wireDestination = customFloorKey;
                isCustomDestination = true;
                return true;
            }
            if (string.IsNullOrEmpty(localScene) || localScene.Length > VanillaMaxSceneBytes) return false;
            wireDestination = localScene;
            return true;
        }

        internal static bool IsCompletePacket(byte[] data)
        {
            if (data == null || data.Length < HeaderBytes) return false;
            byte flags = data[24];
            if ((flags & FlagCustomDestination) != 0)
            {
                if ((flags & ~ValidFlagsMask) != 0) return false;
                int keyLen = data[6];
                if (keyLen < CompatCustomFloorCatalog.MinKeyBytes
                    || keyLen > CompatCustomFloorCatalog.MaxKeyBytes) return false;
                if (data.Length != HeaderBytes + keyLen) return false;
                return CompatCustomFloorCatalog.IsValidKeyBytes(data, HeaderBytes, keyLen);
            }
            if ((flags & ~ValidVanillaFlagsMask) != 0) return false;
            int sceneLen = data[6];
            if (sceneLen == 0 || sceneLen > VanillaMaxSceneBytes || data.Length < HeaderBytes + sceneLen) return false;
            bool rat = MatchesAsciiLiteral(data, HeaderBytes, sceneLen, ResourcefulRatScene);
            return data.Length == HeaderBytes + sceneLen + (rat ? RatSolutionBytes : 0);
        }

        internal static bool TryResolveClientWireDestination(
            byte[] packet, CompatCustomFloorCatalog catalog,
            out string localScene, out string customKey,
            out bool isCustomDestination, out CompatCustomFloorRejectReason rejectReason)
        {
            localScene = null;
            customKey = null;
            isCustomDestination = false;
            rejectReason = CompatCustomFloorRejectReason.MalformedPacket;
            if (!IsCompletePacket(packet)) return false;
            byte flags = packet[24];
            isCustomDestination = (flags & FlagCustomDestination) != 0;
            if (!isCustomDestination)
            {
                string scene = Encoding.ASCII.GetString(packet, HeaderBytes, packet[6]);
                for (int i = 0; i < scene.Length; ++i)
                {
                    char c = scene[i];
                    if (!(char.IsLetterOrDigit(c) || c == '_'))
                    {
                        rejectReason = CompatCustomFloorRejectReason.InvalidDestinationKey;
                        return false;
                    }
                }
                localScene = scene;
                rejectReason = CompatCustomFloorRejectReason.None;
                return true;
            }
            if (packet[7] != 0 || packet[27] != 0)
            {
                rejectReason = CompatCustomFloorRejectReason.InvalidFlagsOrRoute;
                return false;
            }
            int keyLen = packet[6];
            if (!CompatCustomFloorCatalog.IsValidKeyBytes(packet, HeaderBytes, keyLen))
            {
                rejectReason = CompatCustomFloorRejectReason.InvalidDestinationKey;
                return false;
            }
            if (catalog == null || !catalog.TryResolveField(packet, HeaderBytes, keyLen, out localScene, out customKey))
            {
                localScene = null;
                customKey = Encoding.ASCII.GetString(packet, HeaderBytes, keyLen);
                rejectReason = CompatCustomFloorRejectReason.UnregisteredDestination;
                return false;
            }
            rejectReason = CompatCustomFloorRejectReason.None;
            return true;
        }

        private static bool MatchesAsciiLiteral(byte[] data, int offset, int length, string literal)
        {
            if (length != literal.Length) return false;
            for (int i = 0; i < length; ++i)
                if (data[offset + i] != (byte)literal[i]) return false;
            return true;
        }
    }
}
