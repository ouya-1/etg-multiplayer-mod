using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        public bool _destroyed;
        public static bool operator ==(Object a, Object b)
        {
            bool aNull = object.ReferenceEquals(a, null) || a._destroyed;
            bool bNull = object.ReferenceEquals(b, null) || b._destroyed;
            if (aNull && bNull) return true;
            if (aNull || bNull) return false;
            return object.ReferenceEquals(a, b);
        }
        public static bool operator !=(Object a, Object b) { return !(a == b); }
        public override bool Equals(object obj) { return object.ReferenceEquals(this, obj); }
        public override int GetHashCode() { return System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(this); }
    }

    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
    }

    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
    }

    public class Transform : Object
    {
        public Vector3 position;
    }

    public class Component : Object
    {
        public Transform transform = new Transform();
    }

    public static class Time
    {
        public static float unscaledTime;
    }
}

public class tk2dSpriteCollectionData : UnityEngine.Object
{
    public string name;
    public tk2dSpriteCollectionData(string name) { this.name = name; }
}

public class tk2dSpriteAnimation : UnityEngine.Object
{
    public string name;
    public tk2dSpriteAnimation(string name) { this.name = name; }
}

public class tk2dBaseSprite : UnityEngine.Object
{
    public tk2dSpriteCollectionData Collection;
    public int spriteId;
    public int SetSpriteCalls;

    public void SetSprite(tk2dSpriteCollectionData newCollection, int newSpriteId)
    {
        Collection = newCollection;
        spriteId = newSpriteId;
        SetSpriteCalls++;
    }
}

public class tk2dSprite : tk2dBaseSprite { }

public class tk2dSpriteAnimator : UnityEngine.Object
{
    public tk2dSpriteAnimation Library;
    public string LastPlayedClip;
    public int PlayCount;

    public void Play(string name)
    {
        LastPlayedClip = name;
        PlayCount++;
    }
}

public class Chest : Component
{
    public tk2dBaseSprite sprite = new tk2dBaseSprite();
    public tk2dSpriteAnimator spriteAnimator = new tk2dSpriteAnimator();
    public tk2dSprite ShadowSprite = new tk2dSprite();
    public string spawnAnimName = "vanilla_idle";
    public string openAnimName = "vanilla_open";
    public bool IsOpen;
    public bool pickedUp;
    public int EnvId;

    // Authority / loot / ownership / dedup fields that PR22 must NEVER mutate or roll.
    public string LootTableTag = "tier_A_guns";
    public int PersonalOwnerSlot = 2;
    public int ClaimedDedupToken = 7711;
    public int LootRollCount;
    public int DuplicateDropCount;

    public void DetermineContents()
    {
        LootRollCount++;
    }

    public void SpewContentsOntoGround()
    {
        DuplicateDropCount++;
    }
}

namespace EtgMultiplayer
{
    internal static class WireProtocol
    {
        internal const uint Magic = 0x4554474Du;
    }

    public partial class EtgMultiplayerPlugin
    {
        internal static EtgMultiplayerPlugin Instance;
        internal const byte EnvironmentChest = 5;
        internal const byte ProtocolRevision = 255;

        internal bool IsClient;
        internal bool sessionStarted = true;
        internal bool TransportReady = true;

        internal sealed class EnvironmentState
        {
            public bool coopChest;
        }

        internal readonly Dictionary<int, EnvironmentState> environmentStates =
            new Dictionary<int, EnvironmentState>();
        internal readonly Dictionary<int, Chest> worldChests = new Dictionary<int, Chest>();
        internal readonly List<byte[]> sentPackets = new List<byte[]>();

        private static bool IsFinite(float v) { return !float.IsNaN(v) && !float.IsInfinity(v); }
        private void FreezeEnvironmentId(byte kind, Component c) { }
        private static int EnvironmentId(byte kind, Component c)
        {
            Chest ch = c as Chest;
            return ch != null ? ch.EnvId : -1;
        }
        private void BroadcastWorldPacket(byte[] packet)
        {
            sentPackets.Add(packet);
        }
        private Chest FindTruthChest(int id)
        {
            Chest c;
            return worldChests.TryGetValue(id, out c) ? c : null;
        }
        private Chest FindChestCarrySource(int id, Vector2 pos)
        {
            Chest c;
            return worldChests.TryGetValue(id, out c) ? c : null;
        }

#if BASELINE_NO_PR22
        // Represents f74ec9da baseline behavior where PR22 custom chest visual support does not exist.
        internal bool BindHostCustomChestVisual(Chest chest, string key) { return false; }
        internal bool SetHostCustomChestOpenState(Chest chest, bool isOpen) { return false; }
        internal bool NotifyCustomChestOpenChanged(int chestId, bool isOpen) { return false; }
        internal bool TryGetBoundCustomChestVisualKey(Chest chest, out string key) { key = null; return false; }
        internal void RepublishCustomChestVisuals() { }
        internal bool HandleCustomChestVisualState(byte[] packet) { return false; }
        internal bool TryApplyCustomChestOpenVisual(int chestId, Chest chest, out string openAnimName) { openAnimName = null; return false; }
        internal void ClearCustomChestVisuals() { }
#endif
    }

#if BASELINE_NO_PR22
    public static partial class CompatApi
    {
        public static bool RegisterCustomChestVisual(string key, Chest shellPrefab,
            string closedAnimName = null, string openAnimName = null) { return false; }
        public static bool BindCustomChestVisual(Chest hostChest, string key) { return false; }
        public static bool SetCustomChestOpenState(Chest hostChest, bool isOpen) { return false; }
        public static bool TryGetCustomChestVisualKey(Chest chest, out string key) { key = null; return false; }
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
        internal const int MaxKeyBytes = 128;
        internal static byte[] Build(int chestId, uint revision, float x, float y, bool isOpen, string key, byte protocolRevision) { return null; }
        internal static bool TryDecodeHeader(byte[] packet, byte protocolRevision, out CompatCustomChestMessage msg)
        {
            msg = default(CompatCustomChestMessage);
            return false;
        }
        internal static string DecodeKey(byte[] packet, CompatCustomChestMessage msg) { return null; }
    }
#endif

    internal static class CompatCustomChestTests
    {
        private static int checks;
        private static int failures;

        private static void Check(bool pass, string name)
        {
            checks++;
            if (!pass)
            {
                failures++;
                Console.WriteLine("FAIL " + name);
            }
        }

        private static Chest MakeChest(int envId, string colName, int spriteId, string libName,
            string shadowCol, int shadowId, string closedAnim, string openAnim, float x, float y)
        {
            Chest c = new Chest();
            c.EnvId = envId;
            c.transform.position = new Vector3(x, y, 0f);
            c.sprite.Collection = new tk2dSpriteCollectionData(colName);
            c.sprite.spriteId = spriteId;
            c.spriteAnimator.Library = new tk2dSpriteAnimation(libName);
            c.ShadowSprite.Collection = new tk2dSpriteCollectionData(shadowCol);
            c.ShadowSprite.spriteId = shadowId;
            c.spawnAnimName = closedAnim;
            c.openAnimName = openAnim;
            return c;
        }

        private static void RejectWire(byte[] packet, string name)
        {
            CompatCustomChestMessage msg;
            Check(!CompatCustomChestWire.TryDecodeHeader(packet, EtgMultiplayerPlugin.ProtocolRevision, out msg), name);
        }

        private static int Main()
        {
            // 1. Positive controls: registration, idempotency, defaults
            Chest crystalPrefab = MakeChest(0, "crystal_col", 42, "crystal_lib", "crystal_shadow", 7,
                "crystal_idle", "crystal_open", 0f, 0f);
            Chest obsidianPrefab = MakeChest(0, "obsidian_col", 88, "obsidian_lib", "obsidian_shadow", 9,
                "obsidian_idle", "obsidian_open", 0f, 0f);

            Check(CompatApi.RegisterCustomChestVisual("test.mod:crystal_chest", crystalPrefab, "crystal_idle", "crystal_open"),
                "register-crystal-visual");
            Check(CompatApi.RegisterCustomChestVisual("test.mod:crystal_chest", crystalPrefab, "crystal_idle", "crystal_open"),
                "register-crystal-idempotent");
            Check(CompatApi.RegisterCustomChestVisual("test.mod:obsidian_chest", obsidianPrefab),
                "register-obsidian-default-anims");

            string lookedUpKey;
            Check(CompatApi.TryGetCustomChestVisualKey(crystalPrefab, out lookedUpKey) && lookedUpKey == "test.mod:crystal_chest",
                "lookup-prefab-key");

            // 2. Negative controls: invalid keys, boundary length, conflicts, null/destroyed prefab
            string[] badKeys = new string[] {
                null, "", "a", "a:", ":b", "a:b:c", "a:b c", "a:b/c", "a:b\0", "x:\u00e9", "x:?", "journal:chest"
            };
            for (int i = 0; i < badKeys.Length; i++)
                Check(!CompatApi.RegisterCustomChestVisual(badKeys[i], MakeChest(0, "bad", 1, "bad", "bad", 1, "i", "o", 0f, 0f)),
                    "reject-invalid-key-" + i);

            string maxKey = "m:" + new string('z', CompatCustomChestWire.MaxKeyBytes - 2);
            Chest maxPrefab = MakeChest(0, "max_col", 5, "max_lib", "max_sh", 1, "m_i", "m_o", 0f, 0f);
            Check(CompatApi.RegisterCustomChestVisual(maxKey, maxPrefab), "register-max-length-key");
            Check(!CompatApi.RegisterCustomChestVisual(maxKey + "z", MakeChest(0, "ov", 1, "ov", "ov", 1, "i", "o", 0f, 0f)),
                "reject-overlong-key");

            Chest otherPrefab = MakeChest(0, "other_col", 11, "other_lib", "other_sh", 2, "o_i", "o_o", 0f, 0f);
            Check(!CompatApi.RegisterCustomChestVisual("test.mod:crystal_chest", otherPrefab, "crystal_idle", "crystal_open"),
                "reject-conflict-same-key-diff-prefab");
            Check(!CompatApi.RegisterCustomChestVisual("test.mod:crystal_chest", crystalPrefab, "crystal_idle", "other_open"),
                "reject-conflict-same-key-diff-anim");
            Check(!CompatApi.RegisterCustomChestVisual("test.mod:crystal_alias", crystalPrefab, "crystal_idle", "crystal_open"),
                "reject-conflict-same-prefab-diff-key");
            Check(!CompatApi.RegisterCustomChestVisual("test.mod:null_shell", null), "reject-null-prefab");

            Chest destroyedPrefab = MakeChest(0, "dead_col", 3, "dead_lib", "dead_sh", 1, "d_i", "d_o", 0f, 0f);
            destroyedPrefab._destroyed = true;
            Check(!CompatApi.RegisterCustomChestVisual("test.mod:dead_shell", destroyedPrefab), "reject-destroyed-prefab");

            // 3. Host binding, wire encode/decode, client shell + open/close presentation
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin { IsClient = false };
            EtgMultiplayerPlugin client = new EtgMultiplayerPlugin { IsClient = true };
            EtgMultiplayerPlugin.Instance = host;

            Chest hostChest = MakeChest(50123, "vanilla_col", 1, "vanilla_lib", "vanilla_sh", 1,
                "vanilla_idle", "vanilla_open", 12.5f, 34.25f);
            Chest clientChest = MakeChest(50123, "vanilla_col", 1, "vanilla_lib", "vanilla_sh", 1,
                "vanilla_idle", "vanilla_open", 12.5f, 34.25f);
            client.worldChests[50123] = clientChest;

            Time.unscaledTime = 10f;
            Check(CompatApi.BindCustomChestVisual(hostChest, "test.mod:crystal_chest"), "host-bind-custom-chest");
            Check(CompatApi.TryGetCustomChestVisualKey(hostChest, out lookedUpKey) && lookedUpKey == "test.mod:crystal_chest",
                "lookup-bound-host-chest-key");
            Check(host.sentPackets.Count == 1, "host-published-bind-packet");

            byte[] bindPacket = host.sentPackets.Count > 0 ? host.sentPackets[0] : null;
            CompatCustomChestMessage decoded;
            Check(CompatCustomChestWire.TryDecodeHeader(bindPacket, EtgMultiplayerPlugin.ProtocolRevision, out decoded)
                && decoded.ChestId == 50123 && decoded.Revision == 1 && !decoded.IsOpen
                && Math.Abs(decoded.X - 12.5f) < 0.001f && Math.Abs(decoded.Y - 34.25f) < 0.001f
                && CompatCustomChestWire.DecodeKey(bindPacket, decoded) == "test.mod:crystal_chest",
                "wire-decode-bind-packet");

            // Client applies closed custom shell
            EtgMultiplayerPlugin.Instance = client;
            Check(client.HandleCustomChestVisualState(bindPacket), "client-handle-bind-packet");
            Check(clientChest.sprite.Collection.name == "crystal_col" && clientChest.sprite.spriteId == 42,
                "client-shell-sprite-swapped");
            Check(clientChest.spriteAnimator.Library.name == "crystal_lib", "client-shell-library-swapped");
            Check(clientChest.ShadowSprite.Collection.name == "crystal_shadow" && clientChest.ShadowSprite.spriteId == 7,
                "client-shell-shadow-swapped");
            Check(clientChest.spriteAnimator.LastPlayedClip == "crystal_idle", "client-closed-anim-played");
            Check(clientChest.LootRollCount == 0 && clientChest.DuplicateDropCount == 0, "zero-loot-roll-on-closed-shell");

            // Duplicate packet must be idempotent (no redundant replay)
            int playCountBeforeDup = clientChest.spriteAnimator.PlayCount;
            Check(client.HandleCustomChestVisualState(bindPacket), "client-dup-packet-accepted-noop");
            Check(clientChest.spriteAnimator.PlayCount == playCountBeforeDup, "client-dup-packet-no-reapply");

            // Host opens chest -> notifies custom chest visual open state
            EtgMultiplayerPlugin.Instance = host;
            hostChest.IsOpen = true;
            Check(host.NotifyCustomChestOpenChanged(50123, true), "host-notify-open");
            Check(host.sentPackets.Count == 2, "host-published-open-packet");
            byte[] openPacket = host.sentPackets.Count > 1 ? host.sentPackets[1] : null;
            Check(CompatCustomChestWire.TryDecodeHeader(openPacket, EtgMultiplayerPlugin.ProtocolRevision, out decoded)
                && decoded.Revision == 2 && decoded.IsOpen, "wire-decode-open-packet");

            // Client handles open packet and TryApplyCustomChestOpenVisual
            EtgMultiplayerPlugin.Instance = client;
            Check(client.HandleCustomChestVisualState(openPacket), "client-handle-open-packet");
            Check(clientChest.spriteAnimator.LastPlayedClip == "crystal_open", "client-open-anim-played");

            string resolvedOpenAnim;
            Check(client.TryApplyCustomChestOpenVisual(50123, clientChest, out resolvedOpenAnim)
                && resolvedOpenAnim == "crystal_open", "client-try-apply-open-visual");
            Check(clientChest.LootRollCount == 0 && clientChest.DuplicateDropCount == 0, "zero-loot-roll-on-open-visual");
            Check(hostChest.LootRollCount == 0 && hostChest.DuplicateDropCount == 0, "zero-loot-roll-on-host-bind-open");

            // Stale older packet (rev 1) must NOT regress open chest back to closed
            Check(client.HandleCustomChestVisualState(bindPacket), "client-stale-packet-ignored");
            Check(clientChest.spriteAnimator.LastPlayedClip == "crystal_open", "client-stale-no-regress");

            // Explicit close transition (rev 3)
            EtgMultiplayerPlugin.Instance = host;
            Check(CompatApi.SetCustomChestOpenState(hostChest, false), "host-set-closed-state");
            byte[] closePacket = host.sentPackets.Count > 2 ? host.sentPackets[2] : null;
            EtgMultiplayerPlugin.Instance = client;
            Check(client.HandleCustomChestVisualState(closePacket), "client-handle-close-packet");
            Check(clientChest.spriteAnimator.LastPlayedClip == "crystal_idle", "client-close-anim-played");

            // Verify authority / personal ownership / dedup fields completely untouched
            Check(clientChest.LootTableTag == "tier_A_guns" && clientChest.PersonalOwnerSlot == 2
                && clientChest.ClaimedDedupToken == 7711, "authority-ownership-dedup-untouched");

            // 4. Deferred apply when chest spawns after packet arrives
            byte[] deferredPacket = CompatCustomChestWire.Build(
                60200, 1, 5f, 6f, false, "test.mod:obsidian_chest", EtgMultiplayerPlugin.ProtocolRevision);
            Check(client.HandleCustomChestVisualState(deferredPacket), "client-accepts-before-chest-spawn");
            Chest lateChest = MakeChest(60200, "vanilla_col", 1, "vanilla_lib", "vanilla_sh", 1,
                "vanilla_idle", "vanilla_open", 5f, 6f);
            client.worldChests[60200] = lateChest;
            Check(client.HandleCustomChestVisualState(deferredPacket), "client-applies-on-republish-after-spawn");
            Check(lateChest.sprite.Collection.name == "obsidian_col" && lateChest.spriteAnimator.LastPlayedClip == "obsidian_idle",
                "deferred-chest-visual-applied");
            Check(lateChest.LootRollCount == 0 && lateChest.DuplicateDropCount == 0, "zero-loot-roll-deferred");

            // 5. Unregistered key safe fallback to vanilla shell (never blocks open)
            Chest vanillaChest = MakeChest(70300, "vanilla_col", 10, "vanilla_lib", "vanilla_sh", 4,
                "vanilla_idle", "vanilla_open", 8f, 9f);
            client.worldChests[70300] = vanillaChest;
            byte[] unknownKeyPacket = CompatCustomChestWire.Build(
                70300, 1, 8f, 9f, false, "uninstalled.mod:mystery_chest", EtgMultiplayerPlugin.ProtocolRevision);
            Check(client.HandleCustomChestVisualState(unknownKeyPacket), "client-accepts-unregistered-key-safely");
            Check(vanillaChest.sprite.Collection.name == "vanilla_col" && vanillaChest.sprite.spriteId == 10
                && vanillaChest.spriteAnimator.Library.name == "vanilla_lib"
                && vanillaChest.openAnimName == "vanilla_open",
                "unregistered-key-keeps-vanilla-shell");
            string fallbackAnim;
            Check(!client.TryApplyCustomChestOpenVisual(70300, vanillaChest, out fallbackAnim) && fallbackAnim == null,
                "unregistered-key-fallback-open-returns-false");
            Check(vanillaChest.LootRollCount == 0 && vanillaChest.DuplicateDropCount == 0, "zero-loot-roll-unregistered");

            // 6. Destroyed shell prefab after registration safely falls back to vanilla
            Chest tempPrefab = MakeChest(0, "temp_col", 15, "temp_lib", "temp_sh", 2, "t_i", "t_o", 0f, 0f);
            Check(CompatApi.RegisterCustomChestVisual("test.mod:temp_chest", tempPrefab), "register-temp-prefab");
            tempPrefab._destroyed = true;
            Chest targetForDead = MakeChest(70400, "vanilla_col", 12, "vanilla_lib", "vanilla_sh", 5,
                "vanilla_idle", "vanilla_open", 1f, 2f);
            client.worldChests[70400] = targetForDead;
            byte[] deadPrefabPacket = CompatCustomChestWire.Build(
                70400, 1, 1f, 2f, true, "test.mod:temp_chest", EtgMultiplayerPlugin.ProtocolRevision);
            Check(client.HandleCustomChestVisualState(deadPrefabPacket), "client-handles-destroyed-prefab-safely");
            Check(targetForDead.sprite.Collection.name == "vanilla_col" && targetForDead.sprite.spriteId == 12,
                "destroyed-prefab-keeps-vanilla-shell");

            // 7. Coop revival chest is not clobbered by custom visual
            Chest coopChest = MakeChest(70500, "coop_col", 20, "coop_lib", "coop_sh", 3,
                "coop_idle", "coop_chest_open", 2f, 3f);
            client.worldChests[70500] = coopChest;
            client.environmentStates[70500] = new EtgMultiplayerPlugin.EnvironmentState { coopChest = true };
            byte[] coopTargetPacket = CompatCustomChestWire.Build(
                70500, 1, 2f, 3f, false, "test.mod:crystal_chest", EtgMultiplayerPlugin.ProtocolRevision);
            Check(client.HandleCustomChestVisualState(coopTargetPacket), "client-handles-coop-chest-packet");
            Check(coopChest.sprite.Collection.name == "coop_col", "coop-chest-not-clobbered");

            // 8. Wire malformed / forged / out-of-bounds packet rejections
            RejectWire(null, "reject-wire-null");
            RejectWire(new byte[10], "reject-wire-short");
            if (bindPacket != null)
            {
                byte[] truncated = new byte[bindPacket.Length - 1];
                Array.Copy(bindPacket, truncated, truncated.Length);
                RejectWire(truncated, "reject-wire-truncated");

                byte[] trailing = new byte[bindPacket.Length + 1];
                Array.Copy(bindPacket, trailing, bindPacket.Length);
                RejectWire(trailing, "reject-wire-trailing-byte");

                byte[] badMagic = (byte[])bindPacket.Clone();
                badMagic[0] ^= 0xFF;
                RejectWire(badMagic, "reject-wire-bad-magic");

                byte[] badOpcode = (byte[])bindPacket.Clone();
                badOpcode[4] = 0x38;
                RejectWire(badOpcode, "reject-wire-bad-opcode");

                byte[] badSlot = (byte[])bindPacket.Clone();
                badSlot[5] = 1;
                RejectWire(badSlot, "reject-wire-nonzero-slot");

                byte[] badReserved6 = (byte[])bindPacket.Clone();
                badReserved6[6] = 1;
                RejectWire(badReserved6, "reject-wire-nonzero-byte6");

                byte[] badProtoRev = (byte[])bindPacket.Clone();
                badProtoRev[7] = 254;
                RejectWire(badProtoRev, "reject-wire-bad-protocol-rev");

                byte[] badChestIdZero = (byte[])bindPacket.Clone();
                Array.Copy(BitConverter.GetBytes(0), 0, badChestIdZero, 8, 4);
                RejectWire(badChestIdZero, "reject-wire-zero-chest-id");

                byte[] badChestIdNeg = (byte[])bindPacket.Clone();
                Array.Copy(BitConverter.GetBytes(-7), 0, badChestIdNeg, 8, 4);
                RejectWire(badChestIdNeg, "reject-wire-neg-chest-id");

                byte[] badSeqZero = (byte[])bindPacket.Clone();
                Array.Copy(BitConverter.GetBytes(0u), 0, badSeqZero, 12, 4);
                RejectWire(badSeqZero, "reject-wire-zero-revision");

                byte[] badNaN = (byte[])bindPacket.Clone();
                Array.Copy(BitConverter.GetBytes(float.NaN), 0, badNaN, 16, 4);
                RejectWire(badNaN, "reject-wire-nan-x");

                byte[] badInf = (byte[])bindPacket.Clone();
                Array.Copy(BitConverter.GetBytes(float.PositiveInfinity), 0, badInf, 20, 4);
                RejectWire(badInf, "reject-wire-inf-y");

                byte[] badStatus = (byte[])bindPacket.Clone();
                badStatus[24] = 9;
                RejectWire(badStatus, "reject-wire-bad-status");

                byte[] badKind = (byte[])bindPacket.Clone();
                badKind[25] = 5;
                RejectWire(badKind, "reject-wire-bad-kind");

                byte[] badFlags = (byte[])bindPacket.Clone();
                badFlags[27] = 2;
                RejectWire(badFlags, "reject-wire-bad-flags");

                byte[] badReservedPad = (byte[])bindPacket.Clone();
                badReservedPad[31] = 1;
                RejectWire(badReservedPad, "reject-wire-nonzero-reserved-pad");

                byte[] badNonAsciiKey = (byte[])bindPacket.Clone();
                badNonAsciiKey[CompatCustomChestWire.Header + 1] = 0xFF;
                RejectWire(badNonAsciiKey, "reject-wire-non-ascii-key");

                byte[] badJournalKey = (byte[])bindPacket.Clone();
                byte[] jBytes = Encoding.ASCII.GetBytes("journal:chest_x");
                Array.Resize(ref badJournalKey, CompatCustomChestWire.Header + jBytes.Length);
                badJournalKey[26] = (byte)jBytes.Length;
                Array.Copy(jBytes, 0, badJournalKey, CompatCustomChestWire.Header, jBytes.Length);
                RejectWire(badJournalKey, "reject-wire-journal-namespace");
            }
            else
            {
                Check(false, "reject-wire-suite-skipped-no-bind-packet");
            }

            // 9. Floor reset clears bindings & states
            EtgMultiplayerPlugin.Instance = host;
            host.ClearCustomChestVisuals();
            Check(!CompatApi.TryGetCustomChestVisualKey(hostChest, out lookedUpKey), "clear-resets-host-bindings");

            // 10. Global zero-extra-loot-roll assertion across every chest touched
            int totalRolls = hostChest.LootRollCount + clientChest.LootRollCount + lateChest.LootRollCount
                + vanillaChest.LootRollCount + targetForDead.LootRollCount + coopChest.LootRollCount;
            int totalDupDrops = hostChest.DuplicateDropCount + clientChest.DuplicateDropCount + lateChest.DuplicateDropCount
                + vanillaChest.DuplicateDropCount + targetForDead.DuplicateDropCount + coopChest.DuplicateDropCount;
            Check(totalRolls == 0 && totalDupDrops == 0, "global-zero-extra-loot-roll-and-drop");

            Console.WriteLine("checks=" + checks + " passed=" + (checks - failures) + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
