using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using EtgMultiplayer;
using HarmonyLib;

namespace UnityEngine
{
    public static class Time { public static float unscaledTime; }
}

public enum PlayableCharacters { Pilot, Convict, Robot, Ninja, Cosmonaut, Soldier, Guide, CoopCultist, Bullet, Eevee, Gunslinger }
public class PlayerController
{
    public PlayableCharacters characterIdentity;
    public bool downed;
    public bool CharacterUsesRandomGuns;
    public bool IsTemporaryEeveeForUnlock { get; set; }
}
public partial class GameManager
{
    public enum GameMode { NORMAL, SHORTCUT, BOSSRUSH, SUPERBOSSRUSH }
    public static GameManager Instance = new GameManager();
    public PlayerController PrimaryPlayer = new PlayerController();
    public GameMode CurrentGameMode;
    public PlatformInterface platformInterface = new PlatformInterface();
    public static bool IsTurboMode { get { return GameStatsManager.Instance.isTurboMode; } }
}

public class AmmonomiconController
{
    public static AmmonomiconController Instance = new AmmonomiconController();
    public readonly List<int> writesAtVictory = new List<int>();
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void OpenAmmonomicon(bool isDeath, bool isVictory)
    {
        if (isDeath && isVictory) writesAtVictory.Add(GameStatsManager.Instance.writes.Count);
    }
}

public enum GungeonFlags
{
    NONE = 0, TUTORIAL_COMPLETED = 1, TUTORIAL_RECEIVED_META_CURRENCY = 2,
    TUTORIAL_KILLED_MANFREDS_RIVAL = 2002,
    BOSSKILLED_BULLET_KING = 10000, BOSSKILLED_BULLET_BROS = 10010, BOSSKILLED_GATLING_GULL = 10100,
    BOSSKILLED_MEDUZI = 10110, BOSSKILLED_BASHELLISK = 10120, BOSSKILLED_TANK = 10130,
    BOSSKILLED_POWDERSKULL = 10140, BOSSKILLED_DOORMIMIC = 10150, BOSSKILLED_STATUES = 10160,
    BOSSKILLED_DEMONWALL = 10170, BOSSKILLED_OLDKING = 10180, BOSSKILLED_BLOBULORD = 10190,
    BOSSKILLED_BUNKER_BOSS = 10200, BOSSKILLED_BLOCKNER = 10210, BOSSKILLED_RESOURCEFULRAT = 10220,
    RESOURCEFUL_RAT_PUNCHOUT_BEATEN = 20121,
    BOSSKILLED_BEHOLSTER = 10300, BOSSKILLED_HIGH_PRIEST = 10400, BOSSKILLED_DRAGUN = 10500,
    BOSSKILLED_DRAGUN_WITH_ROBOT = 10501, BOSSKILLED_DRAGUN_WITH_BULLET = 10502,
    BOSSKILLED_DRAGUN_TURBO_MODE = 10503, BOSSKILLED_DRAGUN_PARADOX = 10504,
    BOSSKILLED_HELICOPTER = 10505, BOSSKILLED_MINEFLAYER = 10600,
    BOSSKILLED_MINI_PHANTOM_BLOCKNER = 10601, BOSSKILLED_MINI_FUSELIER = 10602,
    BOSSKILLED_ROGUE_PAST = 18001, BOSSKILLED_CONVICT_PAST = 18002, BOSSKILLED_SOLDIER_PAST = 18003,
    BOSSKILLED_GUIDE_PAST = 18004, BOSSKILLED_ROBOT_PAST = 18005, BOSSKILLED_BULLET_PAST = 18006,
    BOSSKILLED_LICH = 19000, BOSSKILLED_HIGHDRAGUN = 19001,
    BOSSKILLED_BOSSRUSH = 19700, BOSSKILLED_SUPERBOSSRUSH = 19705,
    SHERPA_BOSSRUSH_COMPLETE = 30022, SHERPA_SUPERBOSSRUSH_COMPLETE = 30023,
    SORCERESS_BLESSED_MODE_COMPLETE = 55515, DAISUKE_CHALLENGE_COMPLETE = 56515,
    DAISUKE_MEGA_CHALLENGE_COMPLETE = 56525, DAISUKE_CHALLENGE_ITEM_UNLOCK = 56530,
    TONIC_TURBO_MODE_COMPLETE = 57003,
    BOWLER_RAINBOW_RUN_COMPLETE = 57503,
    ACHIEVEMENT_KILL_JAMMED_BOSS = 300024,
    GUNSLINGER_UNLOCKED = 52000, GUNSLINGER_PAST_KILLED = 52001, COOP_PAST_REACHED = 100000,
    FLAG_EEVEE_UNLOCKED = 130001, ITEMSPECIFIC_ALTERNATE_GUNS_UNLOCKED = 175000,
    ITEMSPECIFIC_SUNLIGHT_SPEAR_UNLOCK = 177000
}

public enum Achievement { KILL_BOSS_WITH_GLITTER = 47, BEAT_A_JAMMED_BOSS = 53 }

public class PlatformInterface
{
    public readonly List<Achievement> unlocks = new List<Achievement>();
    public readonly List<int> playerIndices = new List<int>();
    public readonly List<string> order = new List<string>();
    public bool throwUnlock;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void AchievementUnlock(Achievement achievement, int playerIndex = 0)
    {
        if (throwUnlock) throw new InvalidOperationException("platform-standin-failure");
        if (achievement == Achievement.BEAT_A_JAMMED_BOSS)
            GameStatsManager.Instance.SetFlag(GungeonFlags.ACHIEVEMENT_KILL_JAMMED_BOSS, true);
        order.Add("mapped");
        unlocks.Add(achievement);
        playerIndices.Add(playerIndex);
        order.Add("platform");
    }
}

// GameManager is declared above.

public partial class GameStatsManager
{
    public static GameStatsManager Instance;
    public readonly HashSet<GungeonFlags> flags = new HashSet<GungeonFlags>();
    public readonly List<GungeonFlags> writes = new List<GungeonFlags>();
    public bool beastmode;
    public bool rainbowRunToggled;
    public bool isTurboMode;
    public bool IsRainbowRun { get { return rainbowRunToggled; } }
    public int achievements, beastAchievements;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void SetFlag(GungeonFlags flag, bool value)
    {
        if (flag == GungeonFlags.NONE) return;
        if (value) flags.Add(flag); else flags.Remove(flag);
        writes.Add(flag);
        if (value) achievements++;
        if (value && flag == GungeonFlags.BOSSKILLED_DRAGUN && beastmode) beastAchievements++;
    }
}

public enum CharacterSpecificGungeonFlags
{
    NONE = 0, KILLED_PAST = 1000, KILLED_PAST_ALTERNATE_COSTUME = 1001, CLEARED_BULLET_HELL = 1100
}

public partial class GameStatsManager
{
    public sealed class CharacterWrite
    {
        public PlayableCharacters character;
        public CharacterSpecificGungeonFlags flag;
        public bool value;
    }

    public PlayableCharacters sessionCharacter;
    public bool alternateCostume, temporaryEevee, secondaryAlternateCostume;
    public readonly Dictionary<PlayableCharacters, HashSet<CharacterSpecificGungeonFlags>> characterFlags =
        new Dictionary<PlayableCharacters, HashSet<CharacterSpecificGungeonFlags>>();
    public readonly List<CharacterWrite> characterWrites = new List<CharacterWrite>();
    public readonly List<int> eventsAtCharacterWrite = new List<int>();

    [MethodImpl(MethodImplOptions.NoInlining)]
    public void SetCharacterSpecificFlag(CharacterSpecificGungeonFlags flag, bool value)
    {
        SetCharacterSpecificFlag(sessionCharacter, flag, value);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public void SetCharacterSpecificFlag(PlayableCharacters character, CharacterSpecificGungeonFlags flag, bool value)
    {
        HashSet<CharacterSpecificGungeonFlags> saved;
        if (!characterFlags.TryGetValue(character, out saved))
        {
            saved = new HashSet<CharacterSpecificGungeonFlags>();
            characterFlags.Add(character, saved);
        }
        if (value) saved.Add(flag); else saved.Remove(flag);
        characterWrites.Add(new CharacterWrite { character = character, flag = flag, value = value });
        eventsAtCharacterWrite.Add(EtgMultiplayerPlugin.Instance == null ? -1 : EtgMultiplayerPlugin.Instance.sent.Count);
        if (flag == CharacterSpecificGungeonFlags.KILLED_PAST)
        {
            if (character != PlayableCharacters.CoopCultist && temporaryEevee) SetFlag(GungeonFlags.FLAG_EEVEE_UNLOCKED, true);
            if (character == PlayableCharacters.CoopCultist ? secondaryAlternateCostume : alternateCostume)
            {
                if (value) saved.Add(CharacterSpecificGungeonFlags.KILLED_PAST_ALTERNATE_COSTUME);
                else saved.Remove(CharacterSpecificGungeonFlags.KILLED_PAST_ALTERNATE_COSTUME);
                if (value) SetFlag(GungeonFlags.ITEMSPECIFIC_ALTERNATE_GUNS_UNLOCKED, true);
            }
        }
    }
}

public enum TrackedStats { ENEMIES_KILLED = 22, META_CURRENCY = 25, TIMES_KILLED_PAST = 50 }

public partial class GameStatsManager
{
    public bool sessionActive = true, throwBeforeMeta, throwAfterMeta;
    public float meta, pasts;
    public int pastWrites, metaCalls, metaWrites, metaOverloadWrites;
    public readonly List<int> eventsAtMetaWrite = new List<int>();
    public bool IsInSession { get { return sessionActive; } }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void RegisterStatChange(TrackedStats stat, float value)
    {
        metaCalls++;
        if (!sessionActive || float.IsNaN(value) || float.IsInfinity(value) || Math.Abs(value) > 10000f) return;
        if (throwBeforeMeta) throw new InvalidOperationException("stand-in before increment");
        if (stat == TrackedStats.META_CURRENCY) meta += value;
        if (stat == TrackedStats.TIMES_KILLED_PAST) { pasts += value; pastWrites++; }
        metaWrites++;
        eventsAtMetaWrite.Add(EtgMultiplayerPlugin.Instance == null ? -1 : EtgMultiplayerPlugin.Instance.sent.Count);
        if (throwAfterMeta) throw new InvalidOperationException("stand-in after increment");
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void RegisterStatChange(TrackedStats stat, int value) { metaOverloadWrites++; }
}

public class FakeActor
{
    public bool alreadyRewarded, transformed, setsFlag = true;
    public GungeonFlags flag = GungeonFlags.BOSSKILLED_BULLET_KING;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void Rewards(GameStatsManager manager)
    {
        if (alreadyRewarded || transformed) return;
        if (setsFlag)
        {
            manager.SetFlag(flag, true);
            if ((flag == GungeonFlags.BOSSKILLED_DRAGUN || flag == GungeonFlags.BOSSKILLED_HIGHDRAGUN)
                && GameManager.Instance.PrimaryPlayer.CharacterUsesRandomGuns)
                manager.SetFlag(GungeonFlags.SORCERESS_BLESSED_MODE_COMPLETE, true);
            if ((flag == GungeonFlags.BOSSKILLED_DRAGUN || flag == GungeonFlags.BOSSKILLED_HIGHDRAGUN)
                && GameManager.IsTurboMode)
            {
                manager.SetFlag(GungeonFlags.BOSSKILLED_DRAGUN_TURBO_MODE, true);
                manager.SetFlag(GungeonFlags.TONIC_TURBO_MODE_COMPLETE, true);
            }
        }
        alreadyRewarded = true;
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void Activation(GameStatsManager manager) { manager.SetFlag(flag, true); }
}

public class FakeBro
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void Death(GameStatsManager manager, bool otherBro)
    {
        if (!otherBro) manager.SetFlag(GungeonFlags.BOSSKILLED_BULLET_BROS, true);
    }
}

public class FakeStatues
{
    public int living = 4;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void Death(GameStatsManager manager)
    {
        living--;
        if (living == 0) manager.SetFlag(GungeonFlags.BOSSKILLED_STATUES, true);
    }
}

public enum ChallengeModeType { None, ChallengeMode, ChallengeMegaMode, GunslingKingTemporary }
public class ChallengeManager
{
    public static ChallengeManager Instance = new ChallengeManager();
    public static bool CHALLENGE_MODE_ACTIVE;
    public ChallengeModeType ChallengeMode;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void StartAttempt(int attempts)
    {
        if (attempts >= 30) GameStatsManager.Instance.SetFlag(GungeonFlags.DAISUKE_CHALLENGE_ITEM_UNLOCK, true);
    }
}
public class FakeFloor
{
    public enum Tileset { Castle = 2, Forge = 64, Hell = 128 }
    public Tileset tileset = Tileset.Forge;
    public int levelOverride, timesCleared, tailCalls;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void FloorCleared()
    {
        if (levelOverride != 0) return;
        timesCleared++;
        if (ChallengeManager.CHALLENGE_MODE_ACTIVE && tileset == Tileset.Forge)
        {
            GameStatsManager.Instance.SetFlag(GungeonFlags.DAISUKE_CHALLENGE_COMPLETE, true);
            GameStatsManager.Instance.SetFlag(GungeonFlags.DAISUKE_CHALLENGE_ITEM_UNLOCK, true);
            if (ChallengeManager.Instance.ChallengeMode == ChallengeModeType.ChallengeMegaMode)
                GameStatsManager.Instance.SetFlag(GungeonFlags.DAISUKE_MEGA_CHALLENGE_COMPLETE, true);
        }
        tailCalls++;
    }
}

public class DraGunDeathController
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    private IEnumerator OnDeathExplosionsCR()
    {
        yield return null;
        if (GameManager.Instance.CurrentGameMode == GameManager.GameMode.BOSSRUSH)
        {
            GameStatsManager.Instance.SetFlag(GungeonFlags.SHERPA_BOSSRUSH_COMPLETE, true);
            GameStatsManager.Instance.SetFlag(GungeonFlags.BOSSKILLED_BOSSRUSH, true);
            AmmonomiconController.Instance.OpenAmmonomicon(true, true);
        }
        if (GameStatsManager.Instance.IsRainbowRun)
            GameStatsManager.Instance.SetFlag(GungeonFlags.BOWLER_RAINBOW_RUN_COMPLETE, true);
    }
    public IEnumerator Begin() { return OnDeathExplosionsCR(); }
}

public class AdvancedDraGunDeathController
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    private IEnumerator OnDeathExplosionsCR()
    {
        yield return null;
        if (GameManager.Instance.CurrentGameMode == GameManager.GameMode.BOSSRUSH)
        {
            GameStatsManager.Instance.SetFlag(GungeonFlags.SHERPA_BOSSRUSH_COMPLETE, true);
            GameStatsManager.Instance.SetFlag(GungeonFlags.BOSSKILLED_BOSSRUSH, true);
            AmmonomiconController.Instance.OpenAmmonomicon(true, true);
        }
        if (GameStatsManager.Instance.IsRainbowRun)
            GameStatsManager.Instance.SetFlag(GungeonFlags.BOWLER_RAINBOW_RUN_COMPLETE, true);
    }
    public IEnumerator Begin() { return OnDeathExplosionsCR(); }
}

namespace EtgMultiplayer
{
    public struct PeerHandle : IEquatable<PeerHandle>
    {
        public int id;
        public PeerHandle(int value) { id = value; }
        public bool Equals(PeerHandle other) { return id == other.id; }
        public override bool Equals(object value) { return value is PeerHandle && Equals((PeerHandle)value); }
        public override int GetHashCode() { return id; }
    }
    public enum ChannelId { Control, State, Event, Bulk }
    public enum DeliveryKind { Unreliable, UnreliableNoDelay, Reliable, ReliableNoNagle }
    public partial class EtgMultiplayerPlugin
    {
        private const uint Magic = WireProtocol.Magic;
        private const byte ProtocolRevision = WireProtocol.Revision;
        private const float PeerTimeout = 8f;
        private sealed class Peer
        {
            public PeerHandle handle;
            public int assignedSlot;
            public float lastRx;
            public uint originBinding;
            public bool connected = true;
        }
        public static EtgMultiplayerPlugin Instance;
        private bool sessionStarted = true, IsClient;
        private Guid wireSessionId = new Guid("01000000000000000000000000000000");
        private uint sessionEpoch = 11u, localOriginBinding, currentEnvelopeBinding;
        private int hostFloorCounter = 1;
        private PeerHandle manualPeer = new PeerHandle(0);
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        public readonly List<byte[]> sent = new List<byte[]>();
        public readonly List<PeerHandle> destinations = new List<PeerHandle>();
        public readonly List<int> writesAtSend = new List<int>();
        public readonly List<int> unlocksAtSend = new List<int>();
        private bool PeerSendable(PeerHandle target) { return peers[target].connected; }
        private void SendWorldPacket(byte[] packet, PeerHandle target)
        {
            sent.Add(packet); destinations.Add(target); writesAtSend.Add(GameStatsManager.Instance.writes.Count);
            unlocksAtSend.Add(GameManager.Instance.platformInterface.unlocks.Count);
        }
        public void Activate(GameStatsManager manager)
        {
            Instance = this;
            GameStatsManager.Instance = manager;
            GameManager.Instance.platformInterface = new PlatformInterface();
        }
        public void Client(uint binding) { IsClient = true; localOriginBinding = binding; }
        public void Started(bool started) { sessionStarted = started; }
        public void AddPeer(int handle, int slot, uint binding, float silence, bool connected)
        {
            PeerHandle target = new PeerHandle(handle);
            peers[target] = new Peer { handle = target, assignedSlot = slot, originBinding = binding,
                lastRx = silence, connected = connected };
        }
        public void Rebind(int handle, uint binding) { peers[new PeerHandle(handle)].originBinding = binding; }
        public void RemovePeer(int handle) { peers.Remove(new PeerHandle(handle)); }
        public void Receive(byte[] packet) { HandleBossFlagProgress(packet); }
        public void Ack(byte[] packet, int handle, uint binding)
        {
            currentEnvelopeBinding = binding;
            HandleBossFlagProgressAck(packet, peers[new PeerHandle(handle)]);
        }
        public void Tick() { TickBossFlagProgress(); }
        public void Floor(int floor) { hostFloorCounter = floor; }
        public void Epoch(uint epoch) { sessionEpoch = epoch; }
        public void Wire(Guid wire) { wireSessionId = wire; }
        public void Leave() { sessionEpoch = 0u; RefreshBossFlagProgressRun(); }
        public int Pending() { return pendingBossFlagProgress.Count; }
        public int Applied() { return appliedBossFlagProgress.Count; }
        public void ClearSent() { sent.Clear(); destinations.Clear(); writesAtSend.Clear(); unlocksAtSend.Clear(); }
        public static bool Valid(byte[] packet)
        {
            return packet != null && packet.Length >= 8 && BitConverter.ToUInt32(packet, 0) == Magic
                && (packet[4] == MsgBossFlagProgress || packet[4] == MsgBossFlagProgressAck)
                && BossFlagProgressPacketValid(packet);
        }
        public static byte[] Event(uint eventId, uint binding, GungeonFlags flag)
        {
            byte[] packet = new byte[20];
            Array.Copy(BitConverter.GetBytes(Magic), packet, 4);
            packet[4] = MsgBossFlagProgress; packet[7] = ProtocolRevision;
            Array.Copy(BitConverter.GetBytes(eventId), 0, packet, 8, 4);
            Array.Copy(BitConverter.GetBytes(binding), 0, packet, 12, 4);
            Array.Copy(BitConverter.GetBytes((int)flag), 0, packet, 16, 4);
            return packet;
        }
        public static byte[] AckPacket(uint eventId)
        {
            byte[] packet = new byte[12];
            Array.Copy(BitConverter.GetBytes(Magic), packet, 4);
            packet[4] = MsgBossFlagProgressAck; packet[7] = ProtocolRevision;
            Array.Copy(BitConverter.GetBytes(eventId), 0, packet, 8, 4);
            return packet;
        }
    }
}

internal static class BossFlagProgressTests
{
    private static int checks, failures;
    private static void Check(bool condition, string name)
    {
        checks++; if (!condition) failures++;
        Console.WriteLine((condition ? "PASS " : "FAIL ") + name);
    }
    public static int Main()
    {
        MethodInfo setFlag = typeof(GameStatsManager).GetMethod("SetFlag");
        MethodInfo replacement = typeof(EtgMultiplayerPlugin).GetMethod("SetSharedBossFlag");
        CodeInstruction call = new CodeInstruction(OpCodes.Callvirt, setFlag);
        CodeInstruction[] rewritten = EtgMultiplayerPlugin.BossFlagProgressTranspiler(new[] { call }).ToArray();
        Check(rewritten.Length == 1 && rewritten[0].opcode == OpCodes.Call && rewritten[0].Calls(replacement),
            "transpiler-replaces-only-setflag-with-same-stack-wrapper");
        CodeInstruction untouched = new CodeInstruction(OpCodes.Ret);
        Check(EtgMultiplayerPlugin.BossFlagProgressTranspiler(new[] { untouched }).Single() == untouched,
            "unrelated-instructions-remain-unchanged");
        Harmony harmony = new Harmony("etgm.634.clr.standins");
        foreach (MethodInfo method in new[] { typeof(FakeActor).GetMethod("Rewards"), typeof(FakeBro).GetMethod("Death"),
            typeof(FakeStatues).GetMethod("Death") })
            harmony.Patch(method, transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "BossFlagProgressTranspiler"));
        UnityEngine.Time.unscaledTime = 0f;
        EtgMultiplayerPlugin host = new EtgMultiplayerPlugin(); GameStatsManager hostStats = new GameStatsManager();
        host.Activate(hostStats); host.AddPeer(1, 1, 101u, 0f, true); host.AddPeer(2, 2, 102u, 0f, true);
        host.AddPeer(3, 0, 103u, 0f, true); host.AddPeer(4, 3, 104u, 8f, true); host.AddPeer(5, 3, 105u, 0f, false);
        FakeActor ordinary = new FakeActor(); ordinary.Rewards(hostStats);
        Check(hostStats.writes.Count == 1 && hostStats.flags.Contains(GungeonFlags.BOSSKILLED_BULLET_KING),
            "host-native-flag-write-is-not-repeated");
        Check(host.sent.Count == 2 && host.destinations.All(target => target.id == 1 || target.id == 2),
            "event-time-audience-excludes-unassigned-timeout-disconnected");
        Check(host.writesAtSend.All(count => count == 1), "publishing-occurs-after-original-native-flag-write");
        byte[] first = host.sent[0];
        Check(EtgMultiplayerPlugin.Valid(first) && first.Length == 20 && first[4] == 0xE9
            && BitConverter.ToUInt32(first, 8) == 1u && BitConverter.ToUInt32(first, 12) == 101u
            && BitConverter.ToInt32(first, 16) == 10000, "dedicated-event-carries-original-flag-and-recipient");
        host.ClearSent(); ordinary.Rewards(hostStats);
        Check(host.sent.Count == 0 && hostStats.writes.Count == 1, "already-rewarded-actor-model-does-not-publish");
        new FakeActor { transformed = true }.Rewards(hostStats);
        Check(host.sent.Count == 0 && hostStats.writes.Count == 1, "new-transformed-actor-model-does-not-publish");
        new FakeActor { setsFlag = false }.Rewards(hostStats);
        Check(host.sent.Count == 0 && hostStats.writes.Count == 1, "actor-without-bound-flag-does-not-publish");
        new FakeActor().Activation(hostStats);
        Check(host.sent.Count == 0 && hostStats.writes.Count == 2, "activation-is-not-a-patched-reward-source");
        new FakeActor().Rewards(hostStats);
        Check(host.sent.Count == 2 && BitConverter.ToUInt32(host.sent[0], 8) == 2u,
            "host-already-has-flag-still-publishes-new-qualified-event");

        GungeonFlags[] excluded = { GungeonFlags.NONE, GungeonFlags.TUTORIAL_COMPLETED,
            GungeonFlags.FLAG_EEVEE_UNLOCKED, GungeonFlags.BOSSKILLED_LICH, GungeonFlags.ITEMSPECIFIC_ALTERNATE_GUNS_UNLOCKED,
            GungeonFlags.BOSSKILLED_BLOCKNER, GungeonFlags.BOSSKILLED_DRAGUN_WITH_ROBOT,
            GungeonFlags.BOSSKILLED_DRAGUN_WITH_BULLET, GungeonFlags.BOSSKILLED_DRAGUN_PARADOX,
            GungeonFlags.SORCERESS_BLESSED_MODE_COMPLETE };
        host.ClearSent(); foreach (GungeonFlags flag in excluded) new FakeActor { flag = flag }.Rewards(hostStats);
        Check(host.sent.Count == 0 && excluded.Where(flag => flag != GungeonFlags.NONE).All(flag => hostStats.flags.Contains(flag)),
            "excluded-tutorial-past-mode-character-and-unbound-flags-keep-native-write-only");
        EtgMultiplayerPlugin.SetSharedBossFlag(hostStats, GungeonFlags.BOSSKILLED_BULLET_KING, false);
        Check(host.sent.Count == 0 && !hostStats.flags.Contains(GungeonFlags.BOSSKILLED_BULLET_KING),
            "false-flag-write-keeps-native-removal-without-award-event");
        FakeBro bro = new FakeBro(); bro.Death(hostStats, true);
        Check(host.sent.Count == 0 && !hostStats.flags.Contains(GungeonFlags.BOSSKILLED_BULLET_BROS),
            "first-bro-death-model-does-not-grant-group-flag");
        bro.Death(hostStats, false);
        Check(host.sent.Count == 2 && BitConverter.ToInt32(host.sent[0], 16) == 10010,
            "last-bro-death-model-publishes-original-direct-writer");
        FakeStatues statues = new FakeStatues(); host.ClearSent();
        for (int index = 0; index < 3; index++) statues.Death(hostStats);
        Check(host.sent.Count == 0 && !hostStats.flags.Contains(GungeonFlags.BOSSKILLED_STATUES),
            "first-three-statue-deaths-model-do-not-grant-group-flag");
        statues.Death(hostStats);
        Check(host.sent.Count == 2 && BitConverter.ToInt32(host.sent[0], 16) == 10160,
            "fourth-statue-death-model-publishes-original-direct-writer");

        EtgMultiplayerPlugin client = new EtgMultiplayerPlugin(); GameStatsManager clientStats = new GameStatsManager();
        clientStats.flags.Add(GungeonFlags.BOSSKILLED_OLDKING); client.Client(101u); client.Activate(clientStats); client.Receive(first);
        Check(clientStats.writes.Count == 1 && clientStats.flags.Contains(GungeonFlags.BOSSKILLED_BULLET_KING)
            && clientStats.flags.Contains(GungeonFlags.BOSSKILLED_OLDKING), "client-keeps-own-old-flags-and-applies-only-event-flag");
        Check(client.sent.Count == 1 && EtgMultiplayerPlugin.Valid(client.sent[0]) && client.sent[0][4] == 0xEA
            && client.sent[0].Length == 12, "client-emits-valid-dedicated-ack-without-source-loop");
        client.Receive(first);
        Check(clientStats.writes.Count == 1 && clientStats.achievements == 1 && client.sent.Count == 2,
            "same-event-retransmission-does-not-repeat-native-side-effects");
        client.Floor(2); client.Receive(first);
        Check(client.Applied() == 1 && clientStats.writes.Count == 1, "same-run-floor-change-keeps-dedup");
        client.Receive(EtgMultiplayerPlugin.Event(2u, 101u, GungeonFlags.BOSSKILLED_BULLET_KING));
        Check(clientStats.writes.Count == 2 && client.Applied() == 2,
            "distinct-qualified-event-keeps-original-idempotent-flag-side-effects");
        client.Client(999u); client.ClearSent(); client.Receive(first);
        Check(client.sent.Count == 0 && clientStats.writes.Count == 2, "old-recipient-event-does-not-award-rebound-client");
        client.Client(101u); client.Epoch(12u); client.Receive(first);
        Check(client.Applied() == 1 && clientStats.writes.Count == 3, "new-epoch-resets-delivery-not-own-flags");
        client.Wire(new Guid("02000000000000000000000000000000")); client.Receive(first);
        Check(client.Applied() == 1 && clientStats.writes.Count == 4, "new-wire-resets-delivery-namespace");
        client.Leave(); Check(client.Applied() == 0, "explicit-leave-clears-applied-events");
        clientStats.beastmode = true; client.Receive(EtgMultiplayerPlugin.Event(3u, 101u, GungeonFlags.BOSSKILLED_DRAGUN));
        Check(clientStats.beastAchievements == 1, "client-original-setflag-keeps-own-beastmode-consumer");

        host.Activate(hostStats); host.ClearSent(); host.AddPeer(6, 3, 106u, 0f, true);
        UnityEngine.Time.unscaledTime = 0.2f; host.Tick();
        Check(host.sent.Count == 0, "retry-respects-original-cadence");
        UnityEngine.Time.unscaledTime = 0.36f; host.Tick();
        Check(host.sent.Count == 8 && host.destinations.All(target => target.id == 1 || target.id == 2)
            && object.ReferenceEquals(first, host.sent[0]), "retry-keeps-original-four-event-audiences-not-late-joiner");
        host.Ack(EtgMultiplayerPlugin.AckPacket(1u), 1, 999u); host.ClearSent();
        UnityEngine.Time.unscaledTime = 0.8f; host.Tick();
        Check(host.sent.Count == 8, "wrong-envelope-binding-does-not-retire-recipient");
        host.Ack(EtgMultiplayerPlugin.AckPacket(1u), 1, 101u); host.Ack(EtgMultiplayerPlugin.AckPacket(1u), 1, 101u);
        host.ClearSent(); UnityEngine.Time.unscaledTime = 1.2f; host.Tick();
        Check(host.sent.Count == 7 && host.Pending() == 4, "ack-retires-own-recipient-and-duplicate-is-idempotent");
        host.Ack(EtgMultiplayerPlugin.AckPacket(1u), 2, 102u);
        Check(host.Pending() == 3, "both-recipient-acks-retire-only-matching-event");
        host.Rebind(1, 201u); host.RemovePeer(2); host.ClearSent(); UnityEngine.Time.unscaledTime = 1.6f; host.Tick();
        Check(host.sent.Count == 0 && host.Pending() == 0, "rebound-and-departed-connections-drop-old-pending-events");
        host.Epoch(12u); host.Tick(); host.ClearSent(); new FakeActor().Rewards(hostStats);
        Check(host.sent.Count == 2 && BitConverter.ToUInt32(host.sent[0], 8) == 1u, "new-run-starts-source-event-counter-fresh");
        host.Leave(); Check(host.Pending() == 0, "explicit-leave-clears-pending-events");
        host.ClearSent(); host.Started(false); new FakeActor().Rewards(hostStats);
        Check(host.sent.Count == 0 && hostStats.flags.Contains(GungeonFlags.BOSSKILLED_BULLET_KING),
            "non-network-run-preserves-original-flag-writer");

        EtgMultiplayerPlugin catalogue = new EtgMultiplayerPlugin(); GameStatsManager catalogueStats = new GameStatsManager();
        catalogue.AddPeer(1, 1, 301u, 0f, true); catalogue.Activate(catalogueStats);
        int[] shared = { 10000, 10010, 10100, 10110, 10120, 10130, 10140, 10150, 10160, 10170, 10180,
            10190, 10200, 10220, 10300, 10400, 10500, 10505, 10600, 10601, 10602, 19001 };
        foreach (int flag in shared) new FakeActor { flag = (GungeonFlags)flag }.Rewards(catalogueStats);
        Check(catalogue.sent.Count == 22 && catalogue.sent.All(EtgMultiplayerPlugin.Valid)
            && catalogue.sent.Select(packet => BitConverter.ToInt32(packet, 16)).SequenceEqual(shared),
            "all-twenty-two-actual-bound-flags-share-without-guessing-other-enums");
        Check(catalogue.sent.Any(packet => BitConverter.ToInt32(packet, 16) == 10220),
            "rat-mech-dynamic-flag-binding-is-not-dropped-for-missing-controller-hardcode");
        bool excludedRejected = excluded.All(flag => !EtgMultiplayerPlugin.Valid(EtgMultiplayerPlugin.Event(9u, 301u, flag)));
        Check(excludedRejected, "receive-boundary-rejects-all-excluded-flag-kinds");
        byte[] valid = EtgMultiplayerPlugin.Event(9u, 301u, GungeonFlags.BOSSKILLED_BULLET_KING);
        bool truncatedRejected = true;
        for (int length = 0; length < valid.Length; length++)
        {
            byte[] truncated = new byte[length]; Array.Copy(valid, truncated, length);
            truncatedRejected &= !EtgMultiplayerPlugin.Valid(truncated);
        }
        Check(truncatedRejected, "all-truncated-event-lengths-rejected-at-boundary");
        byte[] extra = new byte[21]; Array.Copy(valid, extra, valid.Length);
        Check(!EtgMultiplayerPlugin.Valid(extra), "trailing-event-bytes-rejected");
        byte[] bad = (byte[])valid.Clone(); bad[7] = 254;
        Check(!EtgMultiplayerPlugin.Valid(bad), "prior-revision-event-rejected");
        bad = (byte[])valid.Clone(); bad[5] = 1;
        Check(!EtgMultiplayerPlugin.Valid(bad), "nonzero-header-slot-rejected");
        bad = (byte[])valid.Clone(); bad[6] = 1;
        Check(!EtgMultiplayerPlugin.Valid(bad), "nonzero-header-kind-rejected");
        bad = (byte[])valid.Clone(); Array.Clear(bad, 8, 4);
        Check(!EtgMultiplayerPlugin.Valid(bad), "zero-event-id-rejected");
        bad = (byte[])valid.Clone(); Array.Clear(bad, 12, 4);
        Check(!EtgMultiplayerPlugin.Valid(bad), "zero-recipient-binding-rejected");
        bad = (byte[])valid.Clone(); bad[4] = 0xE7;
        Check(!EtgMultiplayerPlugin.Valid(bad), "stat-opcode-is-not-a-boss-flag-event");
        Check(EtgMultiplayerPlugin.Valid(valid) && EtgMultiplayerPlugin.Valid(EtgMultiplayerPlugin.AckPacket(9u)),
            "valid-event-and-ack-accepted");
        Check(WireProtocol.ScopeOf(0xE9) == WireProtocol.ScopeRun && WireProtocol.ScopeOf(0xEA) == WireProtocol.ScopeRun,
            "event-and-ack-are-run-scoped");
        Check(WireProtocol.Revision == 255, "candidate-wire-byte-is-255");
        TransportOpcodePolicy policy;
        Check(EtgMultiplayerTransportPolicy.TryGet(0xE9, out policy) && policy.Channel == ChannelId.Event
            && policy.Delivery == DeliveryKind.ReliableNoNagle, "event-policy-is-reliable-no-nagle");
        Check(EtgMultiplayerTransportPolicy.TryGet(0xEA, out policy) && policy.Channel == ChannelId.Event
            && policy.Delivery == DeliveryKind.ReliableNoNagle, "ack-policy-is-reliable-no-nagle");

        PlayableCharacters[] characters = { PlayableCharacters.Robot, PlayableCharacters.Bullet, PlayableCharacters.Eevee };
        GungeonFlags[] ownFlags = { GungeonFlags.BOSSKILLED_DRAGUN_WITH_ROBOT, GungeonFlags.BOSSKILLED_DRAGUN_WITH_BULLET,
            GungeonFlags.BOSSKILLED_DRAGUN_PARADOX };
        foreach (GungeonFlags dragun in new[] { GungeonFlags.BOSSKILLED_DRAGUN, GungeonFlags.BOSSKILLED_HIGHDRAGUN })
        {
            for (int index = 0; index < characters.Length; index++)
            {
                EtgMultiplayerPlugin personal = new EtgMultiplayerPlugin();
                GameStatsManager personalStats = new GameStatsManager();
                personal.Client(501u); personal.Activate(personalStats);
                GameManager.Instance.PrimaryPlayer.characterIdentity = characters[index];
                GameManager.Instance.PrimaryPlayer.downed = true;
                byte[] dragunEvent = EtgMultiplayerPlugin.Event(1u, 501u, dragun);
                personal.Receive(dragunEvent);
                Check(personalStats.flags.Contains(dragun) && personalStats.flags.Contains(ownFlags[index])
                    && ownFlags.Where(flag => flag != ownFlags[index]).All(flag => !personalStats.flags.Contains(flag))
                    && personalStats.writes.Count == 2, "own-character-only-" + characters[index] + "-" + dragun);
                personal.Receive(dragunEvent);
                Check(personalStats.writes.Count == 2 && personalStats.achievements == 2,
                    "duplicate-does-not-repeat-own-character-flag-" + characters[index] + "-" + dragun);
                GameManager.Instance.PrimaryPlayer.characterIdentity = PlayableCharacters.Pilot;
                personal.Receive(dragunEvent);
                Check(personalStats.writes.Count == 2, "changing-character-does-not-reconsume-old-event-" + characters[index] + "-" + dragun);
            }
        }
        EtgMultiplayerPlugin ordinaryCharacter = new EtgMultiplayerPlugin();
        GameStatsManager ordinaryCharacterStats = new GameStatsManager();
        ordinaryCharacter.Client(601u); ordinaryCharacter.Activate(ordinaryCharacterStats);
        GameManager.Instance.PrimaryPlayer.characterIdentity = PlayableCharacters.Pilot;
        ordinaryCharacter.Receive(EtgMultiplayerPlugin.Event(1u, 601u, GungeonFlags.BOSSKILLED_DRAGUN));
        Check(ordinaryCharacterStats.writes.Count == 1 && ownFlags.All(flag => !ordinaryCharacterStats.flags.Contains(flag)),
            "ordinary-character-only-gets-original-world-dragun-flag");
        GameManager.Instance.PrimaryPlayer.characterIdentity = PlayableCharacters.Robot;
        ordinaryCharacter.Receive(EtgMultiplayerPlugin.Event(2u, 601u, GungeonFlags.BOSSKILLED_BULLET_KING));
        Check(ordinaryCharacterStats.writes.Count == 2 && ownFlags.All(flag => !ordinaryCharacterStats.flags.Contains(flag)),
            "robot-non-dragun-world-event-does-not-grant-character-flag");
        ordinaryCharacter.Client(999u);
        ordinaryCharacter.Receive(EtgMultiplayerPlugin.Event(3u, 601u, GungeonFlags.BOSSKILLED_DRAGUN));
        Check(ordinaryCharacterStats.writes.Count == 2 && ownFlags.All(flag => !ordinaryCharacterStats.flags.Contains(flag)),
            "rebound-character-does-not-earn-old-recipient-dragun-event");

        foreach (Type controller in new[] { typeof(DraGunDeathController), typeof(AdvancedDraGunDeathController) })
            harmony.Patch(AccessTools.EnumeratorMoveNext(AccessTools.Method(controller, "OnDeathExplosionsCR")),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "BossFlagProgressTranspiler"));
        Check(EtgMultiplayerPlugin.Valid(EtgMultiplayerPlugin.Event(1u, 701u, GungeonFlags.BOWLER_RAINBOW_RUN_COMPLETE)),
            "rainbow-completion-is-in-receive-boundary");
        GungeonFlags[] unrelatedModeFlags = { GungeonFlags.FLAG_EEVEE_UNLOCKED, GungeonFlags.ITEMSPECIFIC_ALTERNATE_GUNS_UNLOCKED,
            GungeonFlags.SORCERESS_BLESSED_MODE_COMPLETE };
        Check(unrelatedModeFlags.All(flag => !EtgMultiplayerPlugin.Valid(EtgMultiplayerPlugin.Event(2u, 701u, flag))),
            "other-mode-completions-remain-outside-scope");
        byte[] rejectedRainbow = EtgMultiplayerPlugin.Event(1u, 701u, GungeonFlags.BOWLER_RAINBOW_RUN_COMPLETE);
        rejectedRainbow[7] = 182;
        Check(!EtgMultiplayerPlugin.Valid(rejectedRainbow), "parent-revision-cannot-silently-drop-rainbow-award");

        foreach (bool advanced in new[] { false, true })
        {
            foreach (bool rainbow in new[] { false, true })
            {
                string context = (advanced ? "advanced" : "normal") + (rainbow ? "-rainbow" : "-ordinary");
                UnityEngine.Time.unscaledTime = 0f;
                EtgMultiplayerPlugin endingHost = new EtgMultiplayerPlugin();
                GameStatsManager endingStats = new GameStatsManager { rainbowRunToggled = rainbow };
                endingStats.flags.Add(GungeonFlags.BOWLER_RAINBOW_RUN_COMPLETE);
                endingHost.Activate(endingStats);
                endingHost.AddPeer(1, 1, 701u, 0f, true);
                endingHost.AddPeer(2, 2, 702u, 0f, true);
                endingHost.AddPeer(3, 0, 703u, 0f, true);
                endingHost.AddPeer(4, 3, 704u, 8f, true);
                IEnumerator ending = advanced ? new AdvancedDraGunDeathController().Begin() : new DraGunDeathController().Begin();
                Check(ending.MoveNext() && endingStats.writes.Count == 0 && endingHost.sent.Count == 0,
                    "iterator-does-not-award-before-native-terminal-" + context);
                Check(!ending.MoveNext() && endingStats.writes.Count == (rainbow ? 1 : 0)
                    && endingHost.sent.Count == (rainbow ? 2 : 0), "original-mode-predicate-decides-terminal-award-" + context);
                Check(endingHost.sent.All(packet => BitConverter.ToInt32(packet, 16) == 57503)
                    && endingHost.writesAtSend.All(count => count == 1), "only-original-completion-published-after-write-" + context);
                Check(!ending.MoveNext() && endingStats.writes.Count == (rainbow ? 1 : 0)
                    && endingHost.sent.Count == (rainbow ? 2 : 0), "ended-iterator-does-not-repeat-award-" + context);
                if (!rainbow) continue;

                byte[] rainbowEvent = endingHost.sent[0];
                Check(endingHost.destinations.All(target => target.id == 1 || target.id == 2),
                    "rainbow-award-audience-uses-original-assigned-connections-" + context);
                EtgMultiplayerPlugin endingClient = new EtgMultiplayerPlugin();
                GameStatsManager ownStats = new GameStatsManager { rainbowRunToggled = false };
                ownStats.flags.Add(GungeonFlags.BOSSKILLED_OLDKING);
                endingClient.Client(701u); endingClient.Activate(ownStats);
                GameManager.Instance.PrimaryPlayer.characterIdentity = PlayableCharacters.Robot;
                GameManager.Instance.PrimaryPlayer.downed = true;
                endingClient.Receive(rainbowEvent);
                Check(ownStats.writes.SequenceEqual(new[] { GungeonFlags.BOWLER_RAINBOW_RUN_COMPLETE })
                    && ownStats.flags.Contains(GungeonFlags.BOSSKILLED_OLDKING)
                    && ownFlags.All(flag => !ownStats.flags.Contains(flag)), "client-keeps-own-history-and-does-not-recompute-mode-" + context);
                Check(endingClient.sent.Count == 1 && EtgMultiplayerPlugin.Valid(endingClient.sent[0])
                    && endingClient.sent[0][4] == 0xEA, "rainbow-client-acks-original-event-" + context);
                endingClient.Receive(rainbowEvent);
                Check(ownStats.writes.Count == 1 && ownStats.achievements == 1 && endingClient.sent.Count == 2,
                    "rainbow-retransmission-does-not-repeat-own-side-effects-" + context);
                endingClient.Floor(2); endingClient.Receive(rainbowEvent);
                Check(ownStats.writes.Count == 1, "same-run-floor-change-keeps-rainbow-consumed-" + context);
                endingClient.Client(999u); endingClient.ClearSent(); endingClient.Receive(rainbowEvent);
                Check(ownStats.writes.Count == 1 && endingClient.sent.Count == 0,
                    "rebound-client-cannot-receive-old-rainbow-award-" + context);
                endingHost.Activate(endingStats); endingHost.AddPeer(5, 3, 705u, 0f, true); endingHost.ClearSent();
                UnityEngine.Time.unscaledTime = 0.36f; endingHost.Tick();
                Check(endingHost.sent.Count == 2 && endingHost.destinations.All(target => target.id == 1 || target.id == 2),
                    "late-joiner-is-not-backfilled-rainbow-history-" + context);
                endingHost.Ack(EtgMultiplayerPlugin.AckPacket(1u), 1, 701u);
                endingHost.Ack(EtgMultiplayerPlugin.AckPacket(1u), 2, 702u);
                Check(endingHost.Pending() == 0 && endingStats.writes.Count == 1,
                    "rainbow-acks-retire-delivery-not-repeat-host-write-" + context);
            }
        }
        foreach (bool advanced in new[] { false, true })
        {
            EtgMultiplayerPlugin offlineHost = new EtgMultiplayerPlugin();
            GameStatsManager offlineStats = new GameStatsManager { rainbowRunToggled = true };
            offlineHost.Activate(offlineStats); offlineHost.Started(false);
            IEnumerator offlineEnding = advanced ? new AdvancedDraGunDeathController().Begin() : new DraGunDeathController().Begin();
            offlineEnding.MoveNext(); offlineEnding.MoveNext();
            Check(offlineStats.writes.Count == 1 && offlineHost.sent.Count == 0,
                "offline-original-rainbow-completion-remains-local-" + advanced);
            EtgMultiplayerPlugin localReplica = new EtgMultiplayerPlugin();
            GameStatsManager replicaStats = new GameStatsManager { rainbowRunToggled = true };
            localReplica.Client(701u); localReplica.Activate(replicaStats);
            IEnumerator replicaEnding = advanced ? new AdvancedDraGunDeathController().Begin() : new DraGunDeathController().Begin();
            replicaEnding.MoveNext(); replicaEnding.MoveNext();
            Check(replicaStats.writes.Count == 1 && localReplica.sent.Count == 0,
                "wrapper-keeps-client-original-call-without-publishing-authority-" + advanced);
        }

        GungeonFlags[] bossRushFlags = { GungeonFlags.SHERPA_BOSSRUSH_COMPLETE, GungeonFlags.BOSSKILLED_BOSSRUSH };
        Check(bossRushFlags.All(flag => EtgMultiplayerPlugin.Valid(EtgMultiplayerPlugin.Event(1u, 801u, flag))),
            "both-original-bossrush-flags-are-admitted-at-receive-boundary");
        byte[] oldBossRush = EtgMultiplayerPlugin.Event(1u, 801u, GungeonFlags.BOSSKILLED_BOSSRUSH);
        oldBossRush[7] = 188;
        Check(!EtgMultiplayerPlugin.Valid(oldBossRush), "parent-revision-cannot-silently-drop-bossrush-completion");
        foreach (bool advanced in new[] { false, true })
        {
            foreach (GameManager.GameMode mode in Enum.GetValues(typeof(GameManager.GameMode)))
            {
                string context = (advanced ? "advanced" : "normal") + "-" + mode;
                bool qualified = mode == GameManager.GameMode.BOSSRUSH;
                UnityEngine.Time.unscaledTime = 0f;
                GameManager.Instance.CurrentGameMode = mode;
                AmmonomiconController.Instance.writesAtVictory.Clear();
                EtgMultiplayerPlugin rushHost = new EtgMultiplayerPlugin();
                GameStatsManager rushStats = new GameStatsManager();
                foreach (GungeonFlags flag in bossRushFlags) rushStats.flags.Add(flag);
                rushHost.Activate(rushStats);
                rushHost.AddPeer(1, 1, 801u, 0f, true);
                rushHost.AddPeer(2, 2, 802u, 0f, true);
                rushHost.AddPeer(3, 3, 803u, 0f, true);
                rushHost.AddPeer(4, 0, 804u, 0f, true);
                rushHost.AddPeer(5, 3, 805u, 8f, true);
                rushHost.AddPeer(6, 3, 806u, 0f, false);
                IEnumerator ending = advanced ? new AdvancedDraGunDeathController().Begin() : new DraGunDeathController().Begin();
                Check(ending.MoveNext() && rushStats.writes.Count == 0 && rushHost.sent.Count == 0,
                    "bossrush-factory-and-first-yield-are-not-completion-" + context);
                Check(!ending.MoveNext() && rushStats.writes.SequenceEqual(qualified ? bossRushFlags : new GungeonFlags[0])
                    && rushHost.sent.Count == (qualified ? 6 : 0), "only-original-bossrush-terminal-predicate-publishes-two-flags-" + context);
                Check(AmmonomiconController.Instance.writesAtVictory.SequenceEqual(qualified ? new[] { 2 } : new int[0]),
                    "both-original-flag-writes-precede-native-victory-call-" + context);
                Check(!ending.MoveNext() && rushStats.writes.Count == (qualified ? 2 : 0)
                    && rushHost.sent.Count == (qualified ? 6 : 0), "ended-bossrush-iterator-does-not-publish-again-" + context);
                if (!qualified) continue;

                Check(rushHost.destinations.All(target => target.id >= 1 && target.id <= 3)
                    && rushHost.sent.All(EtgMultiplayerPlugin.Valid), "bossrush-audience-is-three-assigned-active-accounts-" + context);
                Check(rushHost.sent.Select(packet => BitConverter.ToInt32(packet, 16)).SequenceEqual(new[] { 30022, 30022, 30022, 19700, 19700, 19700 })
                    && rushHost.writesAtSend.SequenceEqual(new[] { 1, 1, 1, 2, 2, 2 }), "bossrush-events-retain-original-flag-and-write-order-" + context);
                for (int owner = 1; owner <= 3; owner++)
                {
                    uint binding = (uint)(800 + owner);
                    byte[][] ownEvents = rushHost.sent.Where(packet => BitConverter.ToUInt32(packet, 12) == binding).ToArray();
                    EtgMultiplayerPlugin rushClient = new EtgMultiplayerPlugin();
                    GameStatsManager ownStats = new GameStatsManager();
                    ownStats.flags.Add(GungeonFlags.BOSSKILLED_OLDKING);
                    if (owner == 2) ownStats.flags.Add(GungeonFlags.SHERPA_BOSSRUSH_COMPLETE);
                    if (owner == 3) foreach (GungeonFlags flag in bossRushFlags) ownStats.flags.Add(flag);
                    rushClient.Client(binding); rushClient.Activate(ownStats);
                    GameManager.Instance.CurrentGameMode = GameManager.GameMode.SUPERBOSSRUSH;
                    GameManager.Instance.PrimaryPlayer.characterIdentity = PlayableCharacters.Robot;
                    GameManager.Instance.PrimaryPlayer.downed = true;
                    rushClient.Receive(ownEvents[0]); rushClient.Receive(ownEvents[1]);
                    Check(ownStats.writes.SequenceEqual(bossRushFlags) && ownStats.flags.Contains(GungeonFlags.BOSSKILLED_OLDKING)
                        && ownFlags.All(flag => !ownStats.flags.Contains(flag)), "bossrush-personal-account-consumes-events-not-local-mode-or-character-" + context + "-" + owner);
                    Check(rushClient.sent.Count == 2 && rushClient.sent.All(packet => EtgMultiplayerPlugin.Valid(packet) && packet[4] == 0xEA),
                        "bossrush-each-original-flag-has-own-ack-" + context + "-" + owner);
                    rushClient.Receive(ownEvents[0]); rushClient.Receive(ownEvents[1]);
                    Check(ownStats.writes.Count == 2 && ownStats.achievements == 2 && rushClient.sent.Count == 4,
                        "duplicate-bossrush-events-do-not-repeat-personal-side-effects-" + context + "-" + owner);
                    rushClient.Floor(2); rushClient.Receive(ownEvents[0]); rushClient.Receive(ownEvents[1]);
                    Check(ownStats.writes.Count == 2, "same-run-floor-change-keeps-both-bossrush-events-consumed-" + context + "-" + owner);
                    rushClient.Client(999u); rushClient.ClearSent(); rushClient.Receive(ownEvents[0]); rushClient.Receive(ownEvents[1]);
                    Check(ownStats.writes.Count == 2 && rushClient.sent.Count == 0,
                        "rebound-account-does-not-consume-old-bossrush-events-" + context + "-" + owner);
                }
                rushHost.Activate(rushStats); rushHost.AddPeer(7, 3, 807u, 0f, true); rushHost.ClearSent();
                UnityEngine.Time.unscaledTime = 0.36f; rushHost.Tick();
                Check(rushHost.sent.Count == 6 && rushHost.destinations.All(target => target.id >= 1 && target.id <= 3),
                    "bossrush-late-joiner-does-not-receive-old-completion-" + context);
                for (int owner = 1; owner <= 3; owner++)
                {
                    uint binding = (uint)(800 + owner);
                    rushHost.Ack(EtgMultiplayerPlugin.AckPacket(1u), owner, binding);
                    rushHost.Ack(EtgMultiplayerPlugin.AckPacket(2u), owner, binding);
                }
                Check(rushHost.Pending() == 0 && rushStats.writes.Count == 2, "bossrush-acks-retire-two-deliveries-without-repeat-host-writes-" + context);
            }
        }
        foreach (bool advanced in new[] { false, true })
        {
            GameManager.Instance.CurrentGameMode = GameManager.GameMode.BOSSRUSH;
            EtgMultiplayerPlugin offlineRush = new EtgMultiplayerPlugin();
            GameStatsManager offlineStats = new GameStatsManager();
            offlineRush.Activate(offlineStats); offlineRush.Started(false);
            IEnumerator ending = advanced ? new AdvancedDraGunDeathController().Begin() : new DraGunDeathController().Begin();
            ending.MoveNext(); ending.MoveNext();
            Check(offlineStats.writes.SequenceEqual(bossRushFlags) && offlineRush.sent.Count == 0,
                "offline-bossrush-keeps-original-local-writes-" + advanced);
            EtgMultiplayerPlugin mixedHost = new EtgMultiplayerPlugin();
            GameStatsManager mixedStats = new GameStatsManager { rainbowRunToggled = true };
            mixedHost.Activate(mixedStats); mixedHost.AddPeer(1, 1, 901u, 0f, true);
            IEnumerator mixedEnding = advanced ? new AdvancedDraGunDeathController().Begin() : new DraGunDeathController().Begin();
            mixedEnding.MoveNext(); mixedEnding.MoveNext();
            Check(mixedStats.writes.SequenceEqual(new[] { GungeonFlags.SHERPA_BOSSRUSH_COMPLETE,
                    GungeonFlags.BOSSKILLED_BOSSRUSH, GungeonFlags.BOWLER_RAINBOW_RUN_COMPLETE })
                && mixedHost.sent.Select(packet => BitConverter.ToInt32(packet, 16)).SequenceEqual(new[] { 30022, 19700, 57503 }),
                "bossrush-and-rainbow-completions-retain-two-original-predicates-" + advanced);
        }
        harmony.Patch(typeof(FakeFloor).GetMethod("FloorCleared"),
            transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "BossFlagProgressTranspiler"));
        GungeonFlags[] challengeFlags = { GungeonFlags.DAISUKE_CHALLENGE_COMPLETE,
            GungeonFlags.DAISUKE_CHALLENGE_ITEM_UNLOCK, GungeonFlags.DAISUKE_MEGA_CHALLENGE_COMPLETE };
        Check(challengeFlags.All(flag => EtgMultiplayerPlugin.Valid(EtgMultiplayerPlugin.Event(1u, 1001u, flag))),
            "challenge-three-original-flags-are-admitted-at-receive-boundary");
        byte[] oldChallenge = EtgMultiplayerPlugin.Event(1u, 1001u, GungeonFlags.DAISUKE_CHALLENGE_COMPLETE);
        oldChallenge[7] = 189;
        Check(!EtgMultiplayerPlugin.Valid(oldChallenge), "parent-revision-cannot-silently-drop-challenge-flags");
        foreach (bool mega in new[] { false, true })
        {
            GungeonFlags[] awarded = mega ? challengeFlags : challengeFlags.Take(2).ToArray();
            UnityEngine.Time.unscaledTime = 0f;
            ChallengeManager.CHALLENGE_MODE_ACTIVE = true;
            ChallengeManager.Instance.ChallengeMode = mega ? ChallengeModeType.ChallengeMegaMode : ChallengeModeType.ChallengeMode;
            FakeFloor floor = new FakeFloor();
            EtgMultiplayerPlugin challengeHost = new EtgMultiplayerPlugin();
            GameStatsManager challengeStats = new GameStatsManager();
            foreach (GungeonFlags flag in awarded) challengeStats.flags.Add(flag);
            challengeHost.Activate(challengeStats);
            challengeHost.AddPeer(1, 1, 1001u, 0f, true);
            challengeHost.AddPeer(2, 2, 1002u, 0f, true);
            challengeHost.AddPeer(3, 3, 1003u, 0f, true);
            challengeHost.AddPeer(4, 0, 1004u, 0f, true);
            challengeHost.AddPeer(5, 3, 1005u, 8f, true);
            challengeHost.AddPeer(6, 3, 1006u, 0f, false);
            floor.FloorCleared();
            Check(challengeStats.writes.SequenceEqual(awarded) && challengeHost.sent.Count == awarded.Length * 3
                && floor.timesCleared == 1 && floor.tailCalls == 1,
                "original-forge-challenge-writes-and-other-floor-work-remain-on-host-" + mega);
            Check(challengeHost.destinations.All(target => target.id >= 1 && target.id <= 3)
                && challengeHost.sent.Select(packet => BitConverter.ToInt32(packet, 16))
                    .SequenceEqual(awarded.SelectMany(flag => Enumerable.Repeat((int)flag, 3)))
                && challengeHost.writesAtSend.SequenceEqual(Enumerable.Range(1, awarded.Length).SelectMany(count => Enumerable.Repeat(count, 3))),
                "challenge-fixed-audience-events-follow-original-write-order-" + mega);
            for (int owner = 1; owner <= 3; owner++)
            {
                uint binding = (uint)(1000 + owner);
                byte[][] ownEvents = challengeHost.sent.Where(packet => BitConverter.ToUInt32(packet, 12) == binding).ToArray();
                EtgMultiplayerPlugin challengeClient = new EtgMultiplayerPlugin();
                GameStatsManager ownStats = new GameStatsManager();
                ownStats.flags.Add(GungeonFlags.BOSSKILLED_OLDKING);
                if (owner == 2) ownStats.flags.Add(GungeonFlags.DAISUKE_CHALLENGE_ITEM_UNLOCK);
                if (owner == 3) foreach (GungeonFlags flag in awarded) ownStats.flags.Add(flag);
                FakeFloor clientFloor = new FakeFloor { tileset = FakeFloor.Tileset.Castle, levelOverride = 1 };
                ChallengeManager.CHALLENGE_MODE_ACTIVE = false;
                ChallengeManager.Instance.ChallengeMode = ChallengeModeType.None;
                GameManager.Instance.PrimaryPlayer.characterIdentity = PlayableCharacters.Robot;
                GameManager.Instance.PrimaryPlayer.downed = true;
                challengeClient.Client(binding); challengeClient.Activate(ownStats);
                foreach (byte[] packet in ownEvents) challengeClient.Receive(packet);
                Check(ownStats.writes.SequenceEqual(awarded) && ownStats.flags.Contains(GungeonFlags.BOSSKILLED_OLDKING)
                    && ownFlags.All(flag => !ownStats.flags.Contains(flag)) && clientFloor.timesCleared == 0 && clientFloor.tailCalls == 0,
                    "challenge-personal-consumption-keeps-history-without-local-mode-or-whole-floor-replay-" + mega + "-" + owner);
                Check(challengeClient.sent.Count == awarded.Length
                    && challengeClient.sent.All(packet => EtgMultiplayerPlugin.Valid(packet) && packet[4] == 0xEA),
                    "each-challenge-original-flag-has-own-ack-" + mega + "-" + owner);
                foreach (byte[] packet in ownEvents) challengeClient.Receive(packet);
                Check(ownStats.writes.Count == awarded.Length && ownStats.achievements == awarded.Length
                    && challengeClient.sent.Count == awarded.Length * 2,
                    "duplicate-challenge-events-do-not-repeat-personal-side-effects-" + mega + "-" + owner);
                challengeClient.Floor(2); foreach (byte[] packet in ownEvents) challengeClient.Receive(packet);
                Check(ownStats.writes.Count == awarded.Length,
                    "challenge-floor-change-retains-consumed-run-events-" + mega + "-" + owner);
                challengeClient.Client(999u); challengeClient.ClearSent();
                foreach (byte[] packet in ownEvents) challengeClient.Receive(packet);
                Check(ownStats.writes.Count == awarded.Length && challengeClient.sent.Count == 0,
                    "rebound-account-does-not-consume-old-challenge-events-" + mega + "-" + owner);
            }
            challengeHost.Activate(challengeStats); challengeHost.AddPeer(7, 3, 1007u, 0f, true); challengeHost.ClearSent();
            UnityEngine.Time.unscaledTime = 0.36f; challengeHost.Tick();
            Check(challengeHost.sent.Count == awarded.Length * 3 && challengeHost.destinations.All(target => target.id >= 1 && target.id <= 3),
                "challenge-late-joiner-does-not-receive-old-forge-completion-" + mega);
            for (int owner = 1; owner <= 3; owner++)
                for (int eventId = 1; eventId <= awarded.Length; eventId++)
                    challengeHost.Ack(EtgMultiplayerPlugin.AckPacket((uint)eventId), owner, (uint)(1000 + owner));
            Check(challengeHost.Pending() == 0 && challengeStats.writes.Count == awarded.Length,
                "challenge-acks-retire-events-without-repeat-host-writes-" + mega);
            Check(mega || !challengeStats.flags.Contains(GungeonFlags.DAISUKE_MEGA_CHALLENGE_COMPLETE),
                "ordinary-challenge-does-not-invent-mega-completion-" + mega);
        }
        for (int scenario = 0; scenario < 4; scenario++)
        {
            ChallengeManager.CHALLENGE_MODE_ACTIVE = scenario != 0;
            ChallengeManager.Instance.ChallengeMode = ChallengeModeType.ChallengeMegaMode;
            FakeFloor floor = new FakeFloor { tileset = scenario == 1 ? FakeFloor.Tileset.Castle
                : scenario == 3 ? FakeFloor.Tileset.Hell : FakeFloor.Tileset.Forge, levelOverride = scenario == 2 ? 1 : 0 };
            EtgMultiplayerPlugin negativeHost = new EtgMultiplayerPlugin(); GameStatsManager negativeStats = new GameStatsManager();
            negativeHost.Activate(negativeStats); negativeHost.AddPeer(1, 1, 1101u, 0f, true); floor.FloorCleared();
            Check(negativeStats.writes.Count == 0 && negativeHost.sent.Count == 0,
                "inactive-nonforge-or-override-floor-keeps-original-no-challenge-award-" + scenario);
        }
        foreach (bool mega in new[] { false, true })
        {
            ChallengeManager.CHALLENGE_MODE_ACTIVE = true;
            ChallengeManager.Instance.ChallengeMode = mega ? ChallengeModeType.ChallengeMegaMode : ChallengeModeType.ChallengeMode;
            EtgMultiplayerPlugin offlineChallenge = new EtgMultiplayerPlugin(); GameStatsManager offlineStats = new GameStatsManager();
            offlineChallenge.Activate(offlineStats); offlineChallenge.Started(false); new FakeFloor().FloorCleared();
            Check(offlineStats.writes.SequenceEqual(mega ? challengeFlags : challengeFlags.Take(2).ToArray()) && offlineChallenge.sent.Count == 0,
                "offline-forge-challenge-keeps-original-local-writes-" + mega);
        }
        EtgMultiplayerPlugin attemptHost = new EtgMultiplayerPlugin(); GameStatsManager attemptStats = new GameStatsManager();
        attemptHost.Activate(attemptStats); attemptHost.AddPeer(1, 1, 1201u, 0f, true);
        ChallengeManager.Instance.StartAttempt(29);
        Check(attemptStats.writes.Count == 0 && attemptHost.sent.Count == 0, "below-thirty-attempts-keeps-original-no-chaos-unlock");
        ChallengeManager.Instance.StartAttempt(30);
        Check(attemptStats.writes.SequenceEqual(new[] { GungeonFlags.DAISUKE_CHALLENGE_ITEM_UNLOCK }) && attemptHost.sent.Count == 0,
            "unpatched-thirty-attempt-source-keeps-personal-chaos-unlock-without-team-history");
        EtgMultiplayerPlugin originalClient = new EtgMultiplayerPlugin(); GameStatsManager originalClientStats = new GameStatsManager();
        originalClient.Client(1301u); originalClient.Activate(originalClientStats); new FakeFloor().FloorCleared();
        Check(originalClientStats.writes.SequenceEqual(challengeFlags) && originalClient.sent.Count == 0,
            "wrapper-keeps-original-client-call-without-republishing-authority");
        GungeonFlags[] turboFlags = { GungeonFlags.BOSSKILLED_DRAGUN_TURBO_MODE, GungeonFlags.TONIC_TURBO_MODE_COMPLETE };
        Check(turboFlags.All(flag => EtgMultiplayerPlugin.Valid(EtgMultiplayerPlugin.Event(1u, 1401u, flag))),
            "turbo-two-original-flags-are-admitted-at-receive-boundary");
        byte[] oldTurbo = EtgMultiplayerPlugin.Event(1u, 1401u, GungeonFlags.TONIC_TURBO_MODE_COMPLETE);
        oldTurbo[7] = 190;
        Check(!EtgMultiplayerPlugin.Valid(oldTurbo), "parent-revision-cannot-silently-drop-turbo-flags");
        foreach (GungeonFlags dragunFlag in new[] { GungeonFlags.BOSSKILLED_DRAGUN, GungeonFlags.BOSSKILLED_HIGHDRAGUN })
        {
            UnityEngine.Time.unscaledTime = 0f;
            GungeonFlags[] awarded = new[] { dragunFlag }.Concat(turboFlags).ToArray();
            EtgMultiplayerPlugin turboHost = new EtgMultiplayerPlugin();
            GameStatsManager turboStats = new GameStatsManager { isTurboMode = true };
            foreach (GungeonFlags flag in awarded) turboStats.flags.Add(flag);
            turboHost.Activate(turboStats);
            turboHost.AddPeer(1, 1, 1401u, 0f, true);
            turboHost.AddPeer(2, 2, 1402u, 0f, true);
            turboHost.AddPeer(3, 3, 1403u, 0f, true);
            turboHost.AddPeer(4, 0, 1404u, 0f, true);
            turboHost.AddPeer(5, 3, 1405u, 8f, true);
            turboHost.AddPeer(6, 3, 1406u, 0f, false);
            FakeActor turboActor = new FakeActor { flag = dragunFlag }; turboActor.Rewards(turboStats);
            Check(turboStats.writes.SequenceEqual(awarded) && turboHost.sent.Count == 9,
                "turbo-source-keeps-original-dragun-and-two-mode-writes-" + dragunFlag);
            Check(turboHost.destinations.All(target => target.id >= 1 && target.id <= 3)
                && turboHost.sent.Select(packet => BitConverter.ToInt32(packet, 16))
                    .SequenceEqual(awarded.SelectMany(flag => Enumerable.Repeat((int)flag, 3)))
                && turboHost.writesAtSend.SequenceEqual(new[] { 1, 1, 1, 2, 2, 2, 3, 3, 3 }),
                "turbo-audience-and-publishing-retain-original-write-order-" + dragunFlag);
            turboActor.Rewards(turboStats);
            Check(turboStats.writes.Count == 3 && turboHost.sent.Count == 9,
                "already-rewarded-turbo-actor-does-not-publish-again-" + dragunFlag);
            for (int owner = 1; owner <= 3; owner++)
            {
                uint binding = (uint)(1400 + owner);
                byte[][] ownEvents = turboHost.sent.Where(packet => BitConverter.ToUInt32(packet, 12) == binding
                    && turboFlags.Contains((GungeonFlags)BitConverter.ToInt32(packet, 16))).ToArray();
                EtgMultiplayerPlugin turboClient = new EtgMultiplayerPlugin();
                GameStatsManager ownStats = new GameStatsManager { isTurboMode = owner == 3 };
                ownStats.flags.Add(GungeonFlags.BOSSKILLED_OLDKING);
                if (owner == 2) ownStats.flags.Add(GungeonFlags.BOSSKILLED_DRAGUN_TURBO_MODE);
                if (owner == 3) foreach (GungeonFlags flag in turboFlags) ownStats.flags.Add(flag);
                GameManager.Instance.PrimaryPlayer.characterIdentity = PlayableCharacters.Robot;
                GameManager.Instance.PrimaryPlayer.downed = true;
                turboClient.Client(binding); turboClient.Activate(ownStats);
                foreach (byte[] packet in ownEvents) turboClient.Receive(packet);
                Check(ownStats.writes.SequenceEqual(turboFlags) && ownStats.flags.Contains(GungeonFlags.BOSSKILLED_OLDKING)
                    && ownFlags.All(flag => !ownStats.flags.Contains(flag))
                    && !ownStats.flags.Contains(GungeonFlags.SORCERESS_BLESSED_MODE_COMPLETE),
                    "turbo-personal-consumption-does-not-rejudge-toggle-or-grant-character-or-blessing-" + dragunFlag + "-" + owner);
                Check(turboClient.sent.Count == 2 && turboClient.sent.All(packet => EtgMultiplayerPlugin.Valid(packet) && packet[4] == 0xEA),
                    "each-turbo-mode-flag-has-own-ack-" + dragunFlag + "-" + owner);
                foreach (byte[] packet in ownEvents) turboClient.Receive(packet);
                Check(ownStats.writes.Count == 2 && ownStats.achievements == 2 && turboClient.sent.Count == 4,
                    "duplicate-turbo-mode-events-do-not-repeat-personal-side-effects-" + dragunFlag + "-" + owner);
                turboClient.Floor(2); foreach (byte[] packet in ownEvents) turboClient.Receive(packet);
                Check(ownStats.writes.Count == 2, "turbo-floor-change-retains-consumed-run-events-" + dragunFlag + "-" + owner);
                turboClient.Client(999u); turboClient.ClearSent();
                foreach (byte[] packet in ownEvents) turboClient.Receive(packet);
                Check(ownStats.writes.Count == 2 && turboClient.sent.Count == 0,
                    "rebound-account-does-not-consume-old-turbo-mode-events-" + dragunFlag + "-" + owner);
            }
            turboHost.Activate(turboStats); turboHost.AddPeer(7, 3, 1407u, 0f, true); turboHost.ClearSent();
            UnityEngine.Time.unscaledTime = 0.36f; turboHost.Tick();
            Check(turboHost.sent.Count == 9 && turboHost.destinations.All(target => target.id >= 1 && target.id <= 3),
                "turbo-late-joiner-does-not-receive-old-completion-" + dragunFlag);
            for (int owner = 1; owner <= 3; owner++)
                for (int eventId = 1; eventId <= 3; eventId++)
                    turboHost.Ack(EtgMultiplayerPlugin.AckPacket((uint)eventId), owner, (uint)(1400 + owner));
            Check(turboHost.Pending() == 0 && turboStats.writes.Count == 3,
                "turbo-acks-retire-deliveries-without-repeat-host-writes-" + dragunFlag);
            EtgMultiplayerPlugin offlineTurbo = new EtgMultiplayerPlugin(); GameStatsManager offlineStats = new GameStatsManager { isTurboMode = true };
            offlineTurbo.Activate(offlineStats); offlineTurbo.Started(false); new FakeActor { flag = dragunFlag }.Rewards(offlineStats);
            Check(offlineStats.writes.SequenceEqual(awarded) && offlineTurbo.sent.Count == 0,
                "offline-turbo-keeps-original-local-writes-" + dragunFlag);
        }
        for (int scenario = 0; scenario < 5; scenario++)
        {
            EtgMultiplayerPlugin negativeHost = new EtgMultiplayerPlugin(); GameStatsManager negativeStats = new GameStatsManager { isTurboMode = scenario != 0 };
            negativeHost.Activate(negativeStats); negativeHost.AddPeer(1, 1, 1501u, 0f, true);
            FakeActor actor = new FakeActor { flag = scenario == 1 ? GungeonFlags.BOSSKILLED_BULLET_KING : GungeonFlags.BOSSKILLED_DRAGUN,
                transformed = scenario == 2, alreadyRewarded = scenario == 3, setsFlag = scenario != 4 };
            actor.Rewards(negativeStats);
            Check(!negativeStats.writes.Any(flag => turboFlags.Contains(flag))
                && !negativeHost.sent.Any(packet => turboFlags.Contains((GungeonFlags)BitConverter.ToInt32(packet, 16))),
                "nonturbo-nondragun-transformed-rewarded-or-unbound-actor-keeps-no-turbo-award-" + scenario);
        }
        foreach (GungeonFlags dragun in new[] { GungeonFlags.BOSSKILLED_DRAGUN, GungeonFlags.BOSSKILLED_HIGHDRAGUN })
        {
            foreach (bool hostBlessed in new[] { false, true })
            {
                foreach (bool clientBlessed in new[] { false, true })
                {
                    EtgMultiplayerPlugin blessingHost = new EtgMultiplayerPlugin();
                    GameStatsManager blessingHostStats = new GameStatsManager();
                    blessingHost.AddPeer(1, 1, 701u, 0f, true); blessingHost.Activate(blessingHostStats);
                    GameManager.Instance.PrimaryPlayer = new PlayerController { characterIdentity = PlayableCharacters.Pilot,
                        CharacterUsesRandomGuns = hostBlessed };
                    new FakeActor { flag = dragun }.Rewards(blessingHostStats);
                    string scenario = dragun + "-host-" + hostBlessed + "-client-" + clientBlessed;
                    Check(blessingHostStats.flags.Contains(dragun)
                        && blessingHostStats.flags.Contains(GungeonFlags.SORCERESS_BLESSED_MODE_COMPLETE) == hostBlessed
                        && blessingHostStats.writes.Count == (hostBlessed ? 2 : 1), "host-own-native-blessing-write-" + scenario);
                    Check(blessingHost.sent.Count == 1 && EtgMultiplayerPlugin.Valid(blessingHost.sent[0])
                        && BitConverter.ToInt32(blessingHost.sent[0], 16) == (int)dragun
                        && blessingHost.writesAtSend.Single() == 1, "only-world-qualification-published-before-personal-write-" + scenario);
                    EtgMultiplayerPlugin blessingClient = new EtgMultiplayerPlugin();
                    GameStatsManager blessingClientStats = new GameStatsManager();
                    blessingClient.Client(701u); blessingClient.Activate(blessingClientStats);
                    GameManager.Instance.PrimaryPlayer = new PlayerController { characterIdentity = PlayableCharacters.Pilot,
                        CharacterUsesRandomGuns = clientBlessed, downed = true };
                    byte[] blessingEvent = blessingHost.sent[0];
                    blessingClient.Receive(blessingEvent);
                    Check(blessingClientStats.flags.Contains(dragun)
                        && blessingClientStats.flags.Contains(GungeonFlags.SORCERESS_BLESSED_MODE_COMPLETE) == clientBlessed
                        && blessingClientStats.writes.Count == (clientBlessed ? 2 : 1), "client-own-blessing-not-host-condition-" + scenario);
                    GameManager.Instance.PrimaryPlayer.CharacterUsesRandomGuns = !clientBlessed;
                    blessingClient.Receive(blessingEvent);
                    Check(blessingClientStats.writes.Count == (clientBlessed ? 2 : 1)
                        && blessingClientStats.achievements == (clientBlessed ? 2 : 1)
                        && blessingClient.sent.Count == 2 && blessingClient.Applied() == 1,
                        "duplicate-does-not-recheck-new-blessing-or-repeat-writer-" + scenario);
                }
            }
        }
        EtgMultiplayerPlugin retainedBlessing = new EtgMultiplayerPlugin();
        GameStatsManager retainedBlessingStats = new GameStatsManager();
        retainedBlessingStats.flags.Add(GungeonFlags.SORCERESS_BLESSED_MODE_COMPLETE);
        retainedBlessing.Client(801u); retainedBlessing.Activate(retainedBlessingStats);
        GameManager.Instance.PrimaryPlayer = new PlayerController { characterIdentity = PlayableCharacters.Pilot };
        retainedBlessing.Receive(EtgMultiplayerPlugin.Event(1u, 801u, GungeonFlags.BOSSKILLED_DRAGUN));
        Check(retainedBlessingStats.flags.Contains(GungeonFlags.SORCERESS_BLESSED_MODE_COMPLETE)
            && retainedBlessingStats.writes.Count == 1, "unblessed-client-keeps-old-personal-flag-without-regrant");
        EtgMultiplayerPlugin otherBossBlessing = new EtgMultiplayerPlugin();
        GameStatsManager otherBossBlessingStats = new GameStatsManager();
        otherBossBlessing.Client(802u); otherBossBlessing.Activate(otherBossBlessingStats);
        GameManager.Instance.PrimaryPlayer = new PlayerController { characterIdentity = PlayableCharacters.Pilot,
            CharacterUsesRandomGuns = true };
        otherBossBlessing.Receive(EtgMultiplayerPlugin.Event(1u, 802u, GungeonFlags.BOSSKILLED_BULLET_KING));
        Check(otherBossBlessingStats.writes.Count == 1
            && !otherBossBlessingStats.flags.Contains(GungeonFlags.SORCERESS_BLESSED_MODE_COMPLETE),
            "blessed-client-other-boss-does-not-grant-completion");
        EtgMultiplayerPlugin unqualifiedBlessing = new EtgMultiplayerPlugin();
        GameStatsManager unqualifiedBlessingStats = new GameStatsManager();
        unqualifiedBlessing.AddPeer(1, 1, 803u, 0f, true); unqualifiedBlessing.Activate(unqualifiedBlessingStats);
        new FakeActor { flag = GungeonFlags.BOSSKILLED_DRAGUN, setsFlag = false }.Rewards(unqualifiedBlessingStats);
        Check(unqualifiedBlessingStats.writes.Count == 0 && unqualifiedBlessing.sent.Count == 0,
            "blessing-does-not-bypass-original-bound-world-qualification");
        EtgMultiplayerPlugin offlineBlessing = new EtgMultiplayerPlugin();
        GameStatsManager offlineBlessingStats = new GameStatsManager();
        offlineBlessing.Started(false); offlineBlessing.Activate(offlineBlessingStats);
        GameManager.Instance.PrimaryPlayer = new PlayerController { characterIdentity = PlayableCharacters.Pilot, CharacterUsesRandomGuns = true };
        new FakeActor { flag = GungeonFlags.BOSSKILLED_DRAGUN }.Rewards(offlineBlessingStats);
        Check(offlineBlessingStats.writes.Count == 2 && offlineBlessing.sent.Count == 0
            && offlineBlessingStats.flags.Contains(GungeonFlags.SORCERESS_BLESSED_MODE_COMPLETE),
            "offline-original-personal-blessing-writer-remains-local");
        Console.WriteLine("BOSS_FLAG_PROGRESS checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
