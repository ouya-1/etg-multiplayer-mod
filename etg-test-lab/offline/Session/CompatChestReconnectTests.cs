using System;
using System.Collections.Generic;
using Dungeonator;
using EtgMultiplayer;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public static Vector2 zero { get { return new Vector2(); } }
        public static Vector2 operator *(Vector2 a, float b) { return new Vector2(a.x * b, a.y * b); }
        public static explicit operator Vector2(Vector3 p) { return new Vector2(p.x, p.y); }
        public static Vector2 operator -(Vector2 a, Vector2 b) { return new Vector2(a.x - b.x, a.y - b.y); }
    }

    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
    }

    public class GameObject
    {
        public bool activeSelf = true;
        public bool activeInHierarchy { get { return activeSelf; } }
        public void SetActive(bool value) { activeSelf = value; }
    }

    public class Transform
    {
        public Vector3 position;
    }

    public class Component
    {
        public GameObject gameObject = new GameObject();
        public Transform transform = new Transform();
    }
}

namespace Dungeonator
{
    public struct IntVector2
    {
        public int x, y;
        public IntVector2(int x, int y) { this.x = x; this.y = y; }
    }

    public class CellArea
    {
        public IntVector2 basePosition;
    }

    public class RoomHandler
    {
        public CellArea area = new CellArea();
        private readonly HashSet<object> registered = new HashSet<object>();

        public void RegisterInteractable(object target) { registered.Add(target); }
        public bool IsRegistered(object target) { return registered.Contains(target); }
        public void DeregisterInteractable(object target) { registered.Remove(target); }
    }
}

public static class RoomPositionExtensions
{
    public static readonly Dictionary<long, RoomHandler> RoomByPos = new Dictionary<long, RoomHandler>();

    public static void BindRoom(Vector3 pos, RoomHandler room)
    {
        RoomByPos[Key(pos)] = room;
    }

    public static RoomHandler GetAbsoluteRoom(this Vector3 pos)
    {
        RoomHandler room;
        return RoomByPos.TryGetValue(Key(pos), out room) ? room : null;
    }

    private static long Key(Vector3 pos)
    {
        int ix = (int)Math.Round(pos.x * 100f);
        int iy = (int)Math.Round(pos.y * 100f);
        return ((long)ix << 32) | (uint)iy;
    }
}

public class tk2dSpriteCollectionData
{
    public string Name;
    public tk2dSpriteCollectionData(string name) { Name = name; }
}

public class tk2dBaseSprite
{
    public tk2dSpriteCollectionData Collection;
    public int spriteId;
    public int SetSpriteCalls;
    public class Renderer { public bool enabled = true; }
    public Renderer renderer = new Renderer();

    public void SetSprite(tk2dSpriteCollectionData collection, int id)
    {
        Collection = collection;
        spriteId = id;
        SetSpriteCalls++;
    }

    public void SetSprite(int id)
    {
        spriteId = id;
        SetSpriteCalls++;
    }
}

public class tk2dSpriteAnimationFrame
{
    public tk2dSpriteCollectionData spriteCollection;
    public int spriteId;
}

public class tk2dSpriteAnimationClip
{
    public string name;
    public tk2dSpriteAnimationFrame[] frames;
    public float fps = 10f;
}

public class tk2dSpriteAnimation
{
    public string Name;
    public readonly Dictionary<string, tk2dSpriteAnimationClip> Clips =
        new Dictionary<string, tk2dSpriteAnimationClip>(StringComparer.Ordinal);

    public tk2dSpriteAnimation(string name) { Name = name; }

    public void AddClip(string clipName, tk2dSpriteCollectionData col, params int[] spriteIds)
    {
        tk2dSpriteAnimationFrame[] frames = new tk2dSpriteAnimationFrame[spriteIds.Length];
        for (int i = 0; i < spriteIds.Length; i++)
            frames[i] = new tk2dSpriteAnimationFrame { spriteCollection = col, spriteId = spriteIds[i] };
        Clips[clipName] = new tk2dSpriteAnimationClip { name = clipName, frames = frames };
    }
}

public class tk2dSpriteAnimator : Component
{
    public tk2dSpriteAnimation Library;
    public int PlayCalls;
    public int StopCalls;
    public string LastPlayed;
    public bool Playing;
    public void Play() { PlayCalls++; }
    public void Play(tk2dSpriteAnimationClip clip) { Play(clip.name); }
    public bool IsPlaying(tk2dSpriteAnimationClip clip) { return Playing && clip != null && LastPlayed == clip.name; }

    public void Play(string clipName)
    {
        PlayCalls++;
        LastPlayed = clipName;
        Playing = true;
    }

    public void Stop()
    {
        StopCalls++;
        Playing = false;
    }

    public tk2dSpriteAnimationClip GetClipByName(string clipName)
    {
        if (Library == null || clipName == null) return null;
        tk2dSpriteAnimationClip clip;
        return Library.Clips.TryGetValue(clipName, out clip) ? clip : null;
    }
}

public class Chest : Component
{
    public tk2dBaseSprite sprite = new tk2dBaseSprite();
    public tk2dSpriteAnimator spriteAnimator = new tk2dSpriteAnimator();
    public tk2dBaseSprite ShadowSprite = new tk2dBaseSprite();
    public tk2dSpriteAnimator LockAnimator = new tk2dSpriteAnimator();
    public string spawnAnimName = "vanilla_closed";
    public string openAnimName = "vanilla_open";
    public bool IsOpen;
    public bool IsBroken;
    public bool pickedUp;
#if M6
    public enum SpecialChestIdentifier { NORMAL, SECRET_RAINBOW, RAT }
    public SpecialChestIdentifier ChestIdentifier;
    public string breakAnimName = "break", overrideBreakAnimName, overrideOpenAnimName;
    public bool IsMirrorChest, IsTruthChest, IsMimic, TemporarilyUnopenable, m_hasBeenCheckedForFuses;
    public MajorBreakable majorBreakable;
    public T GetComponent<T>() where T : class { return majorBreakable as T; }
    public tk2dSpriteAnimator[] SubAnimators;
    public class Body { public bool enabled = true; }
    public Body specRigidbody = new Body();
    public GameObject VFX_PreSpawn;
    public object extantFuse;
    public int explosions, exchanges;
    public void ForceKillFuse() { extantFuse = null; }
    public void TriggerCountdownTimer() { extantFuse = new object(); }
    public void ExplodeInSadness() { explosions++; IsBroken = true; pickedUp = true; }
    public void StartCoroutine(object coroutine) { exchanges++; }
    public void RevealSecretRainbow() {}
    public void DeregisterChestOnMinimap() {}
#endif
    public bool IsLocked;

    public int OpenCalls;
    public int DetermineContentsCalls;
    public int SpewContentsCalls;

    public void Open() { OpenCalls++; IsOpen = true; }
    public void DetermineContents() { DetermineContentsCalls++; }
    public void SpewContentsOntoGround() { SpewContentsCalls++; }
}

namespace EtgMultiplayer
{
    internal static class WireProtocol
    {
        internal const uint Magic = 0x4554474Du;
    }

    internal struct PeerHandle
    {
        public int PeerId;
        public PeerHandle(int id) { PeerId = id; }
    }

    internal sealed partial class EnvironmentState
    {
        public bool coopChest;
    }

    public partial class EtgMultiplayerPlugin
    {
        internal static EtgMultiplayerPlugin Instance;
        internal const byte EnvironmentChest = 5;
        internal byte ProtocolRevision = 255;
        internal bool IsClient;
        internal bool hosting = true;
        internal bool sessionStarted = true;
        internal uint sessionEpoch = 7u;
        internal int hostFloorCounter = 2;
        internal int myFloor = 2;

        internal readonly Dictionary<int, EnvironmentState> environmentStates =
            new Dictionary<int, EnvironmentState>();
        internal readonly Dictionary<Chest, int> testChestIds = new Dictionary<Chest, int>();
        internal readonly Dictionary<int, Chest> testWorldChests = new Dictionary<int, Chest>();
        internal readonly List<byte[]> sentWorldPackets = new List<byte[]>();

        // PR08 personal claim record ledger (chestId -> claimed player Guids).
        internal readonly Dictionary<int, HashSet<Guid>> pr08PersonalClaims =
            new Dictionary<int, HashSet<Guid>>();

        internal bool RecordPr08PersonalClaim(int chestId, Guid playerId)
        {
            HashSet<Guid> claimed;
            if (!pr08PersonalClaims.TryGetValue(chestId, out claimed))
            {
                claimed = new HashSet<Guid>();
                pr08PersonalClaims[chestId] = claimed;
            }
            return claimed.Add(playerId);
        }

        internal bool HasPr08PersonalClaim(int chestId, Guid playerId)
        {
            HashSet<Guid> claimed;
            return pr08PersonalClaims.TryGetValue(chestId, out claimed) && claimed.Contains(playerId);
        }

        internal void FreezeEnvironmentId(byte kind, Component component) { }

        internal int EnvironmentId(byte kind, Component component)
        {
#if M6
            MajorBreakable major = component as MajorBreakable;
            if (major != null) return major.id;
#endif
            Chest chest = component as Chest;
            if (chest == null) return 0;
            int id;
            return testChestIds.TryGetValue(chest, out id) ? id : 0;
        }

        internal static int NetworkRoomKey(IntVector2 origin)
        {
            return (origin.x << 16) | (origin.y & 65535);
        }

        internal static bool IsFinite(float v)
        {
            return !float.IsNaN(v) && !float.IsInfinity(v);
        }

        internal Chest FindTruthChest(int id)
        {
            Chest chest;
            return testWorldChests.TryGetValue(id, out chest) ? chest : null;
        }

        internal Chest FindChestCarrySource(int id, Vector2 pos)
        {
            return FindTruthChest(id);
        }

        internal void SendWorldPacket(byte[] packet, PeerHandle target)
        {
            sentWorldPackets.Add(packet);
        }

#if !BASELINE_NO_PR23
        internal void TestReplayTo(PeerHandle target)
        {
            ReplayCompatChestReconnectSnapshotsTo(target);
        }
#endif
    }
}

internal static class CompatChestReconnectTests
{
    private static int passed;
    private static int failed;

    internal static void Check(string name, bool condition)
    {
        if (condition)
        {
            passed++;
            Console.WriteLine("PASS " + name);
        }
        else
        {
            failed++;
            Console.WriteLine("FAIL " + name);
        }
    }

    internal static Chest MakeChest(string colName, int closedSpriteId, int openLastSpriteId,
        string closedAnim, string openAnim, Vector3 pos, RoomHandler room)
    {
        tk2dSpriteCollectionData col = new tk2dSpriteCollectionData(colName);
        tk2dSpriteAnimation lib = new tk2dSpriteAnimation(colName + "_lib");
        lib.AddClip(closedAnim, col, closedSpriteId, closedSpriteId + 1);
        lib.AddClip(openAnim, col, openLastSpriteId - 2, openLastSpriteId - 1, openLastSpriteId);
        lib.AddClip("break", col, openLastSpriteId + 1, openLastSpriteId + 2);

        Chest c = new Chest();
        c.transform.position = pos;
        c.sprite.Collection = col;
        c.sprite.spriteId = closedSpriteId;
        c.spriteAnimator.Library = lib;
        c.ShadowSprite.Collection = col;
        c.ShadowSprite.spriteId = closedSpriteId + 100;
        c.spawnAnimName = closedAnim;
        c.openAnimName = openAnim;
        c.IsLocked = true;
        if (room != null)
        {
            RoomPositionExtensions.BindRoom(pos, room);
            room.RegisterInteractable(c);
        }
        return c;
    }

    public static int Main()
    {
#if BASELINE_NO_PR23
        string[] baselineCases = new string[]
        {
            "late-join-closed-custom-chest",
            "reconnect-open-custom-chest-silent-terminal",
            "reconnect-preserves-pr08-personal-claims",
            "unregistered-key-vanilla-silent-fallback",
            "idempotent-duplicate-and-stale-revision",
            "coop-chest-excluded",
            "host-replay-uses-cached-packet",
            "floor-clear-wipes-prior-floor-records",
            "reject-old-floor-snapshot-on-new-floor",
            "reject-old-session-epoch-snapshot",
            "reject-cross-room-snapshot",
            "reject-wrong-instance-id",
            "reject-invalid-keys",
            "reject-forged-and-truncated-packets"
        };
        for (int i = 0; i < baselineCases.Length; i++)
            Check(baselineCases[i], false);
        Console.WriteLine("SUMMARY passed=" + passed + " failed=" + failed);
        return failed == 0 ? 0 : 1;
#else
        RoomPositionExtensions.RoomByPos.Clear();
        CompatApi.ChestReconnectVisuals.Clear();

        RoomHandler roomA = new RoomHandler();
        roomA.area.basePosition = new IntVector2(12, 8);
        RoomHandler roomB = new RoomHandler();
        roomB.area.basePosition = new IntVector2(30, 40);

        Chest customPrefab = MakeChest("custom_vault", 700, 709, "vault_closed", "vault_open",
            new Vector3(0f, 0f, 0f), null);
        Check("register-valid-pr22-key",
            CompatApi.RegisterChestReconnectVisual("mod.alpha:gold_vault", customPrefab, "vault_closed", "vault_open"));

        // 1. Late-join closed custom chest restoration
        EtgMultiplayerPlugin host = new EtgMultiplayerPlugin { IsClient = false, hosting = true, sessionEpoch = 7u, hostFloorCounter = 2 };
        EtgMultiplayerPlugin.Instance = host;
        Vector3 posA = new Vector3(14.5f, 10.25f, 0f);
        Chest hostChest = MakeChest("vanilla_blue", 10, 19, "vanilla_closed", "vanilla_open", posA, roomA);
        host.testChestIds[hostChest] = 501;
        Check("host-track-chest", CompatApi.TrackHostChestForReconnect(hostChest, "mod.alpha:gold_vault"));
        host.TestReplayTo(new PeerHandle(1));
        Check("host-replay-sent-closed", host.sentWorldPackets.Count == 1);
        byte[] closedPacket = host.sentWorldPackets[0];

        EtgMultiplayerPlugin client = new EtgMultiplayerPlugin { IsClient = true, hosting = false, sessionEpoch = 7u, myFloor = 2 };
        Chest clientChest = MakeChest("vanilla_blue", 10, 19, "vanilla_closed", "vanilla_open", posA, roomA);
        client.testChestIds[clientChest] = 501;
        client.testWorldChests[501] = clientChest;

        bool appliedClosed = client.HandleCompatChestReconnectSnapshot(closedPacket);
        Check("late-join-closed-custom-chest",
            appliedClosed
            && !clientChest.IsOpen && !clientChest.pickedUp
            && clientChest.sprite.Collection == customPrefab.sprite.Collection
            && clientChest.sprite.spriteId == 700
            && clientChest.spriteAnimator.PlayCalls == 0
            && clientChest.OpenCalls == 0
            && clientChest.DetermineContentsCalls == 0
            && clientChest.SpewContentsCalls == 0);

        // 2. Reconnect open custom chest silent terminal state + PR08 personal claim preservation
        Guid playerA = new Guid("11111111-1111-1111-1111-111111111111");
        Guid playerB = new Guid("22222222-2222-2222-2222-222222222222");
        Check("pr08-initial-claim-playerA", host.RecordPr08PersonalClaim(501, playerA));

        hostChest.IsOpen = true;
        Check("host-notify-open", host.NotifyCompatChestReconnectOpenChanged(501, true));
        host.sentWorldPackets.Clear();
        host.TestReplayTo(new PeerHandle(1));
        Check("host-replay-sent-open", host.sentWorldPackets.Count == 1);
        byte[] openPacket = host.sentWorldPackets[0];

        // Cached packet reuse check (second peer gets same byte[] reference)
        host.TestReplayTo(new PeerHandle(2));
        Check("host-replay-uses-cached-packet",
            host.sentWorldPackets.Count == 2 && ReferenceEquals(host.sentWorldPackets[0], host.sentWorldPackets[1]));

        // Simulate reconnecting client with fresh unopened local chest instance in same floor/room
        Chest reconnectChest = MakeChest("vanilla_blue", 10, 19, "vanilla_closed", "vanilla_open", posA, roomA);
        EtgMultiplayerPlugin reconnectClient = new EtgMultiplayerPlugin { IsClient = true, hosting = false, sessionEpoch = 7u, myFloor = 2 };
        reconnectClient.testChestIds[reconnectChest] = 501;
        reconnectClient.testWorldChests[501] = reconnectChest;
        reconnectClient.RecordPr08PersonalClaim(501, playerA);

        bool appliedOpen = reconnectClient.HandleCompatChestReconnectSnapshot(openPacket);
        Check("reconnect-open-custom-chest-silent-terminal",
            appliedOpen
            && reconnectChest.IsOpen
            && reconnectChest.pickedUp
            && !reconnectChest.IsLocked
            && !reconnectChest.LockAnimator.gameObject.activeSelf
            && !roomA.IsRegistered(reconnectChest)
            && reconnectChest.sprite.Collection == customPrefab.sprite.Collection
            && reconnectChest.sprite.spriteId == 709
            && reconnectChest.spriteAnimator.StopCalls > 0
            && reconnectChest.spriteAnimator.PlayCalls == 0
            && reconnectChest.OpenCalls == 0
            && reconnectChest.DetermineContentsCalls == 0
            && reconnectChest.SpewContentsCalls == 0);

        Check("reconnect-preserves-pr08-personal-claims",
            host.HasPr08PersonalClaim(501, playerA)
            && !host.RecordPr08PersonalClaim(501, playerA)
            && reconnectClient.HasPr08PersonalClaim(501, playerA)
            && !reconnectClient.RecordPr08PersonalClaim(501, playerA)
            && !host.HasPr08PersonalClaim(501, playerB));

        // 3. Idempotent duplicate & stale revision
        int setSpriteBefore = reconnectChest.sprite.SetSpriteCalls;
        bool dupHandled = reconnectClient.HandleCompatChestReconnectSnapshot(openPacket);
        bool staleHandled = reconnectClient.HandleCompatChestReconnectSnapshot(closedPacket);
        Check("idempotent-duplicate-and-stale-revision",
            dupHandled && staleHandled
            && reconnectChest.IsOpen
            && reconnectChest.sprite.SetSpriteCalls == setSpriteBefore
            && reconnectChest.spriteAnimator.PlayCalls == 0
            && reconnectChest.DetermineContentsCalls == 0
            && reconnectChest.SpewContentsCalls == 0);

#if M6
        // A newer reconnect snapshot has an independent revision, not authority
        // to repaint a confirmed terminal as closed.
        int key = EtgMultiplayerPlugin.NetworkRoomKey(roomA.area.basePosition);
        byte[] laterClosed = CompatChestReconnectWire.Build(7u, 2, key, 501, 20u,
            posA.x, posA.y, false, "mod.alpha:gold_vault", 255);
        reconnectChest.sprite.spriteId = 700;
        reconnectChest.IsMimic = true;
        reconnectChest.LockAnimator.gameObject = reconnectChest.gameObject;
        reconnectChest.spriteAnimator.Play("breathe");
        reconnectChest.specRigidbody.enabled = false;
        roomA.RegisterInteractable(reconnectChest);
        Check("newer-closed-cannot-regress-open",
            reconnectClient.HandleCompatChestReconnectSnapshot(laterClosed)
            && reconnectChest.sprite.spriteId == 709 && reconnectChest.IsOpen && !reconnectChest.IsMimic
            && !reconnectChest.spriteAnimator.Playing && reconnectChest.specRigidbody.enabled
            && !roomA.IsRegistered(reconnectChest));
        Check("lock-cannot-hide-root", reconnectChest.gameObject.activeInHierarchy);
        reconnectClient.TestChestReplay(roomA);
#endif

        // 4. Unregistered visual key -> safe vanilla silent terminal fallback
        Vector3 posFallback = new Vector3(16.0f, 10.25f, 0f);
        Chest fallbackChest = MakeChest("vanilla_green", 20, 29, "vanilla_closed", "vanilla_open", posFallback, roomA);
        reconnectClient.testChestIds[fallbackChest] = 502;
        reconnectClient.testWorldChests[502] = fallbackChest;
        byte[] unknownKeyOpen = CompatChestReconnectWire.Build(
            7u, 2, EtgMultiplayerPlugin.NetworkRoomKey(roomA.area.basePosition),
            502, 1u, posFallback.x, posFallback.y, true, "mod.unknown:alien_box", 255);
        bool appliedFallback = reconnectClient.HandleCompatChestReconnectSnapshot(unknownKeyOpen);
        Check("unregistered-key-vanilla-silent-fallback",
            appliedFallback
            && fallbackChest.IsOpen
            && fallbackChest.pickedUp
            && !fallbackChest.IsLocked
            && !fallbackChest.LockAnimator.gameObject.activeSelf
            && fallbackChest.sprite.Collection.Name == "vanilla_green"
            && fallbackChest.sprite.spriteId == 29
            && fallbackChest.spriteAnimator.PlayCalls == 0
            && fallbackChest.OpenCalls == 0
            && fallbackChest.DetermineContentsCalls == 0
            && fallbackChest.SpewContentsCalls == 0);

        // 5. Coop chest excluded
        Vector3 posCoop = new Vector3(18.0f, 10.25f, 0f);
        Chest coopChest = MakeChest("vanilla_coop", 30, 39, "vanilla_closed", "vanilla_open", posCoop, roomA);
        reconnectClient.testChestIds[coopChest] = 503;
        reconnectClient.testWorldChests[503] = coopChest;
        reconnectClient.environmentStates[503] = new EnvironmentState { coopChest = true };
        byte[] coopSnap = CompatChestReconnectWire.Build(
            7u, 2, EtgMultiplayerPlugin.NetworkRoomKey(roomA.area.basePosition),
            503, 1u, posCoop.x, posCoop.y, true, "mod.alpha:gold_vault", 255);
        Check("coop-chest-excluded",
            !reconnectClient.HandleCompatChestReconnectSnapshot(coopSnap)
            && !coopChest.IsOpen
            && coopChest.sprite.spriteId == 30);

        // 6. Reject old floor snapshot applied to new floor chest (hard red line #4)
        EtgMultiplayerPlugin floor3Client = new EtgMultiplayerPlugin { IsClient = true, hosting = false, sessionEpoch = 7u, myFloor = 3 };
        Chest floor3Chest = MakeChest("vanilla_red", 40, 49, "vanilla_closed", "vanilla_open", posA, roomA);
        floor3Client.testChestIds[floor3Chest] = 501;
        floor3Client.testWorldChests[501] = floor3Chest;
        bool oldFloorRejected = !floor3Client.HandleCompatChestReconnectSnapshot(openPacket);
        Check("reject-old-floor-snapshot-on-new-floor",
            oldFloorRejected
            && !floor3Chest.IsOpen
            && !floor3Chest.pickedUp
            && floor3Chest.sprite.Collection.Name == "vanilla_red"
            && floor3Chest.sprite.spriteId == 40
            && floor3Chest.spriteAnimator.PlayCalls == 0
            && floor3Chest.DetermineContentsCalls == 0
            && floor3Chest.SpewContentsCalls == 0);

        // 7. Reject old session epoch snapshot
        EtgMultiplayerPlugin nextSessionClient = new EtgMultiplayerPlugin { IsClient = true, hosting = false, sessionEpoch = 8u, myFloor = 2 };
        Chest nextSessionChest = MakeChest("vanilla_red", 40, 49, "vanilla_closed", "vanilla_open", posA, roomA);
        nextSessionClient.testChestIds[nextSessionChest] = 501;
        nextSessionClient.testWorldChests[501] = nextSessionChest;
        Check("reject-old-session-epoch-snapshot",
            !nextSessionClient.HandleCompatChestReconnectSnapshot(openPacket)
            && !nextSessionChest.IsOpen
            && nextSessionChest.sprite.spriteId == 40);

        // 8. Reject cross-room snapshot
        Vector3 posB = new Vector3(32.5f, 41.0f, 0f);
        EtgMultiplayerPlugin crossRoomClient = new EtgMultiplayerPlugin { IsClient = true, hosting = false, sessionEpoch = 7u, myFloor = 2 };
        Chest chestInRoomB = MakeChest("vanilla_blue", 10, 19, "vanilla_closed", "vanilla_open", posB, roomB);
        crossRoomClient.testChestIds[chestInRoomB] = 501;
        crossRoomClient.testWorldChests[501] = chestInRoomB;
        Check("reject-cross-room-snapshot",
            !crossRoomClient.HandleCompatChestReconnectSnapshot(openPacket)
            && !chestInRoomB.IsOpen
            && chestInRoomB.sprite.spriteId == 10);

        // 9. Reject wrong instance ID
        EtgMultiplayerPlugin wrongIdClient = new EtgMultiplayerPlugin { IsClient = true, hosting = false, sessionEpoch = 7u, myFloor = 2 };
        Chest mismatchedChest = MakeChest("vanilla_blue", 10, 19, "vanilla_closed", "vanilla_open", posA, roomA);
        wrongIdClient.testChestIds[mismatchedChest] = 999; // differs from snapshot ChestId=501
        wrongIdClient.testWorldChests[501] = mismatchedChest;
        Check("reject-wrong-instance-id",
            !wrongIdClient.HandleCompatChestReconnectSnapshot(openPacket)
            && !mismatchedChest.IsOpen
            && mismatchedChest.sprite.spriteId == 10);

        // 10. Floor clear wipes prior floor records
        host.ClearCompatChestReconnectState();
        host.sentWorldPackets.Clear();
        host.TestReplayTo(new PeerHandle(1));
        Check("floor-clear-wipes-prior-floor-records", host.sentWorldPackets.Count == 0);

        // 11. Invalid keys rejected
        string[] badKeys = new string[]
        {
            null, "", "ab", "nocolon", ":leading", "trailing:", "a:b:c",
            "journal:chest", "bad space:key", "mod/slash:key",
            "mod:" + new string('a', CompatChestReconnectVisualRegistry.MaxKeyBytes)
        };
        bool allBadKeysRejected = true;
        for (int i = 0; i < badKeys.Length; i++)
        {
            if (CompatChestReconnectVisualRegistry.IsValidKey(badKeys[i])) allBadKeysRejected = false;
            if (CompatChestReconnectWire.Build(7u, 2, 1234, 501, 1u, 1f, 2f, false, badKeys[i], 255) != null)
                allBadKeysRejected = false;
        }
        Check("reject-invalid-keys", allBadKeysRejected);

        // 12. Forged and truncated packets rejected
        CompatChestReconnectSnapshot decoded;
        bool allForgedRejected = true;

        // Truncated
        byte[] truncated = new byte[CompatChestReconnectWire.Header + 2];
        Array.Copy(openPacket, truncated, truncated.Length);
        if (CompatChestReconnectWire.TryDecodeHeader(truncated, 255, out decoded)) allForgedRejected = false;

        // Wrong opcode
        byte[] wrongOp = (byte[])openPacket.Clone();
        wrongOp[4] = 0x38;
        if (CompatChestReconnectWire.TryDecodeHeader(wrongOp, 255, out decoded)) allForgedRejected = false;

        // Wrong kind (PR22 kind=22)
        byte[] wrongKind = (byte[])openPacket.Clone();
        wrongKind[25] = 22;
        if (CompatChestReconnectWire.TryDecodeHeader(wrongKind, 255, out decoded)) allForgedRejected = false;

        // Unknown flags bit
        byte[] badFlags = (byte[])openPacket.Clone();
        badFlags[27] = 0x02;
        if (CompatChestReconnectWire.TryDecodeHeader(badFlags, 255, out decoded)) allForgedRejected = false;

        // Non-zero reserved byte
        byte[] badReserved = (byte[])openPacket.Clone();
        badReserved[44] = 1;
        if (CompatChestReconnectWire.TryDecodeHeader(badReserved, 255, out decoded)) allForgedRejected = false;

        // Zero floor generation
        byte[] zeroFloor = (byte[])openPacket.Clone();
        Array.Copy(BitConverter.GetBytes(0), 0, zeroFloor, 32, 4);
        if (CompatChestReconnectWire.TryDecodeHeader(zeroFloor, 255, out decoded)) allForgedRejected = false;

        // Zero room key
        byte[] zeroRoom = (byte[])openPacket.Clone();
        Array.Copy(BitConverter.GetBytes(0), 0, zeroRoom, 36, 4);
        if (CompatChestReconnectWire.TryDecodeHeader(zeroRoom, 255, out decoded)) allForgedRejected = false;

        // NaN coordinate
        byte[] nanCoord = (byte[])openPacket.Clone();
        Array.Copy(BitConverter.GetBytes(float.NaN), 0, nanCoord, 16, 4);
        if (CompatChestReconnectWire.TryDecodeHeader(nanCoord, 255, out decoded)) allForgedRejected = false;

        // Forged journal: key on wire
        byte[] forgedJournal = (byte[])openPacket.Clone();
        byte[] jBytes = System.Text.Encoding.ASCII.GetBytes("journal:gold_vault  ");
        Array.Copy(jBytes, 0, forgedJournal, CompatChestReconnectWire.Header, openPacket.Length - CompatChestReconnectWire.Header);
        if (CompatChestReconnectWire.TryDecodeHeader(forgedJournal, 255, out decoded)) allForgedRejected = false;

        Check("reject-forged-and-truncated-packets", allForgedRejected);

        Console.WriteLine("SUMMARY passed=" + passed + " failed=" + failed);
        return failed == 0 ? 0 : 1;
#endif
    }
}
