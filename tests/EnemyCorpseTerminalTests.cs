using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public static class CompanionAdmission
    {
        public const byte DeathFlagsSilentRetire = 4, DeathFlagsDisplacerImage = 8;
        public static bool ActorIsCompanion(AIActor actor) { return false; }
    }

    public static class CorpseTerminalRunner
    {
        public static int Main() { return EtgMultiplayerPlugin.RunCorpseTerminals(); }
    }

    public partial class EtgMultiplayerPlugin
    {
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private readonly HashSet<int> silentRetiredEnemyIds = new HashSet<int>();
        private readonly List<int> scratchRemoveIds = new List<int>(), scratchBossDeathIds = new List<int>(),
            scratchPrunedDeadIds = new List<int>();
        private readonly List<int> scratchDisplacerImageIds = new List<int>();
        private readonly List<KeyValuePair<int, EnemyState>> scratchAliveEnemies = new List<KeyValuePair<int, EnemyState>>();
        private readonly List<EnemyDeathDescriptor> scratchDeaths = new List<EnemyDeathDescriptor>();
        private readonly List<PendingDeathResend> recentDeathDescriptors = new List<PendingDeathResend>(),
            pendingEnemyRemovals = new List<PendingDeathResend>(), recentEnemyRemovals = new List<PendingDeathResend>();
        private readonly Dictionary<int, BossChildrenRetirement> bossChildrenRetirements = new Dictionary<int, BossChildrenRetirement>();
        private readonly HashSet<int> pendingToadieEvents = new HashSet<int>();
        private readonly Dictionary<int, byte[]> pendingEnemySpawns = new Dictionary<int, byte[]>();
        private readonly Dictionary<int, float> pendingEnemySpawnAt = new Dictionary<int, float>(),
            replicaDiscardDeadlines = new Dictionary<int, float>();
        private readonly Dictionary<int, object> pendingEnemyPoses = new Dictionary<int, object>();
        private readonly HashSet<int> missingEnemyIds = new HashSet<int>();
        private readonly List<byte[]> sentPackets = new List<byte[]>();
        private readonly List<EnemyDeathDescriptor?> presentedDeaths = new List<EnemyDeathDescriptor?>();
        private object udpTransport = new object();
        private bool listenFailed;
        private bool TransportReady = true;
        private int roomDeaths, graces;
        private long hostDeadReplicaPruned, deathDescriptorsSent, deathDescriptorMisses, missingOwnerDescriptorDrops;
        private float terminalToCollisionOffMs, terminalToCollisionOffMaxMs;
        private bool lastGraceImageRole;
        private const int RecentDeathDescriptorCapacity = 256, RecentEnemyRemovalCapacity = 256,
            EnemySnapshotChunkSize = 32, EnemyRemovalResendCount = 3;
        private const float EnemyRemovalResendInterval = .25f;
        private const byte MsgEnemyRemove = 0x11, DeathFlagsBoss = 1, DeathFlagsStreamedBoss = 2;
        private sealed class PendingDeathResend { public byte[] packet; public float at; public int remaining; public uint seq; }
        private sealed class BossChildrenRetirement { public readonly Lifetime lifetime = new Lifetime(); }
        private sealed class Lifetime { public bool IsReplica; public bool Finished(float now, float gameTime = 0f) { return false; } }
        private void CaptureNpcTutorialKill(HealthHaver health) { }
        private bool TryRetireCompanionEnemy(int id, EnemyState state) { return false; }
        private int CollectEnemyScopeViewports() { return 0; }
        private bool ShouldSyncEnemy(EnemyState state, int viewportCount) { return true; }
        private void BuryEnemyId(int id) { }
        private void RememberDeadEnemyGuid(int id, string guid) { }
        private uint NextDeathStreamSeq() { return 1; }
        private void BroadcastWorldPacket(byte[] packet) { sentPackets.Add(packet); }
        private void BroadcastEnemySnapshotChunk(List<KeyValuePair<int, EnemyState>> alive, int start, int count) { }
        private void BroadcastEnemyChildPose(List<KeyValuePair<int, EnemyState>> alive) { }
        private void ProfileEntityRecords(int count) { }
        private string EnemyGuidFromSpawnPacket(byte[] packet) { return null; }
        private void DropEnemyStatusVfx(int id) { }
        private void DropEnemyFlash(int id, AIActor actor) { }
        private void DropReplicaBodyParts(int id) { }
        private void DropEnemyLaser(int id) { }
        private void DropMeduziRoot(int id) { }
        private void DropBossActorVisual(int id) { }
        private void RestoreLichCosmic(int id) { }
        private void DropMimicBeam(int id) { }
        private void DropDaggerReticles(int id) { }
        private void DropTreadnaughtPresentation(int id) { }
        private void DropBeholsterCharge(int id) { }
        private void SilentRetireCompanionReplica(int id, EnemyState state, bool hadState) { }
        private bool TryRetainDemonWallDeath(int id, EnemyState state) { return false; }
        private void DropBossChildren(int id, bool keep) { }
        private bool TryRetainPastSceneTerminal(int id, AIActor actor) { return false; }
        private bool TryBeginBashelliskDeathView(int id, AIActor actor) { return false; }
        private bool TryRetainStreamedBossTerminal(int id, AIActor actor, byte flags) { return false; }
        private void RemoveSpectreView(int id) { }
        private void ReplayBossDeathShow(EnemyState state) { }
        private void BeginCorpseGrace(int id, EnemyState state) { graces++; lastGraceImageRole = state.displacerImage; }

        private AIActor RegisterTerminalActor(bool dead, bool noPrefab)
        {
            AIActor actor = Actor();
            actor.healthHaver.IsDead = dead;
            if (noPrefab) actor.CorpseObject = null;
            enemyStates[7] = new EnemyState { actor = actor, guid = actor.EnemyGuid, wireId = 7 };
            hostDeathAngles[actor.gameObject.GetInstanceID()] = 64;
            var harmony = new HarmonyLib.Harmony();
            InstallCorpsePresentationHooks(harmony);
            return actor;
        }

        private void DeliverTerminal(byte expectedPolicy, string label)
        {
            var client = new EtgMultiplayerPlugin { hosting = false, IsClient = true };
            client.enemyStates[7] = new EnemyState { actor = Actor(), guid = "replica", wireId = 7 };
            int descriptors = 0, removals = 0;
            foreach (byte[] packet in sentPackets)
            {
                if (packet[4] == MsgEnemyDeath)
                {
                    Check(removals == 0, label + " descriptor sent before removal");
                    client.ParseDeathRecords(packet);
                    descriptors += packet[6];
                }
                else if (packet[4] == MsgEnemyRemove)
                {
                    client.HandleEnemyRemove(packet);
                    removals += packet[6];
                }
            }
            Check(descriptors == 1 && removals == 1, label + " broadcast sends one descriptor and terminal");
            Check(client.presentedDeaths.Count == 1 && client.presentedDeaths[0].HasValue
                && client.presentedDeaths[0].Value.corpsePolicy == expectedPolicy,
                label + " client removal hands actual policy to death playback");
            Check(client.graces == 0 && client.deathDescriptorMisses == 0
                && client.pendingDeathDescriptors.Count == 0 && client.enemyStates.Count == 0,
                label + " client consumes descriptor without fallback grace");
        }

        private void InstantDestroy(bool liveBody, bool noPrefab, bool subsequentTrue)
        {
            string label = liveBody ? "T-Bulon living destroy" : subsequentTrue ? "false then true" : "frozen destroy";
            AIActor actor = RegisterTerminalActor(!liveBody, noPrefab);
            actor.DuringForceDeath = delegate {
                Check(roomDeaths == 0 && finalizedHostDeaths.Count == 0,
                    label + " native body precedes terminal assembly");
            };
            actor.ForceDeath(Vector2.zero, false);
            actor.DuringForceDeath = null;
            Check(actor.nativeDeaths == 1 && roomDeaths == 1 && finalizedDeathCaptures == 1
                && finalizedHostDeaths.Count == 1, label + " false postfix captures once after native");
            Check(sentPackets.Count == 0, label + " capture waits for sweep to publish");
            if (subsequentTrue)
            {
                actor.ForceDeath(new Vector2(0, 1), true);
                HealthHaverFinalizeDeathPostfix(actor.healthHaver);
                HealthHaverFinalizeDeathPostfix(actor.healthHaver);
                FinalizedHostDeath retained;
                Check(finalizedHostDeaths.TryGetValue(7, out retained)
                    && retained.descriptor.corpsePolicy == EnemyDeathProfiles.CorpseNone,
                    label + " subsequent true retains first captured terminal");
                Check(roomDeaths == 1 && finalizedDeathCaptures == 1,
                    label + " later true and finalize do not repeat assembly");
            }
            UnityEngine.Object.Destroy(actor.gameObject);
            Check(actor == null && !ReferenceEquals(actor, null), label + " destroyed native body retains CLR reference");
            BroadcastEnemySnap();
            Check(roomDeaths == 1 && finalizedDeathPublishes == 1 && finalizedHostDeaths.Count == 0
                && enemyStates.Count == 0, label + " null sweep consumes captured terminal once");
            DeliverTerminal(EnemyDeathProfiles.CorpseNone, label);
            int packetCount = sentPackets.Count;
            BroadcastEnemySnap();
            HealthHaverFinalizeDeathPostfix(actor.healthHaver);
            Check(sentPackets.Count == packetCount && roomDeaths == 1 && finalizedHostDeaths.Count == 0,
                label + " repeat sweep and finalize cannot resurrect terminal");
        }

        private void FalseWithBodyRetained()
        {
            AIActor actor = RegisterTerminalActor(true, false);
            actor.ForceDeath(Vector2.zero, false);
            actor.ForceDeath(Vector2.zero, false);
            BroadcastEnemySnap();
            Check(roomDeaths == 1 && finalizedDeathCaptures == 1 && finalizedDeathPublishes == 1,
                "retained body dead sweep consumes false terminal without reassembly");
            actor.ForceDeath(new Vector2(0, 1), true);
            HealthHaverFinalizeDeathPostfix(actor.healthHaver);
            Check(roomDeaths == 1 && finalizedHostDeaths.Count == 0,
                "true and finalize after dead sweep find no enemy registration");
            DeliverTerminal(EnemyDeathProfiles.CorpseNone, "retained body");
        }

        private void NormalTrue(bool scanFirst)
        {
            string label = scanFirst ? "normal scan before finalize" : "normal finalize before scan";
            AIActor actor = RegisterTerminalActor(true, false);
            if (scanFirst) BroadcastEnemySnap();
            actor.ForceDeath(new Vector2(0, 1), true);
            Check(finalizedHostDeaths.Count == 0 && roomDeaths == (scanFirst ? 1 : 0),
                label + " true postfix does not capture early");
            HealthHaverFinalizeDeathPostfix(actor.healthHaver);
            HealthHaverFinalizeDeathPostfix(actor.healthHaver);
            Check(roomDeaths == 1 && finalizedDeathCaptures == (scanFirst ? 0 : 1),
                label + " normal finalize assembles at most once");
            UnityEngine.Object.Destroy(actor.gameObject);
            BroadcastEnemySnap();
            Check(roomDeaths == 1 && finalizedHostDeaths.Count == 0 && enemyStates.Count == 0,
                label + " normal terminal retirement completes once");
            DeliverTerminal(EnemyDeathProfiles.CorpseAuthoritative, label);
        }

        private void DisplacerTerminalRole()
        {
            RegisterTerminalActor(true, false);
            EnemyState state = enemyStates[7];
            state.guid = "45192ff6d6cb43ed8f1a874ab6bef316";
            state.displacerImage = true;
            BroadcastEnemySnap();
            byte[] descriptor = null, removal = null;
            foreach (byte[] packet in sentPackets)
            {
                if (packet[4] == MsgEnemyDeath) descriptor = packet;
                else if (packet[4] == MsgEnemyRemove) removal = packet;
            }
            Check(descriptor != null && (descriptor[13] & EnemyDeathProfiles.FlagDisplacerImage) != 0,
                "death descriptor carries mirror role");
            Check(removal != null && (removal[10] & CompanionAdmission.DeathFlagsDisplacerImage) != 0,
                "terminal removal independently carries mirror role");
            EtgMultiplayerPlugin client = new EtgMultiplayerPlugin { hosting = false, IsClient = true };
            client.enemyStates[7] = new EnemyState { actor = Actor(), guid = state.guid };
            client.HandleEnemyRemove(removal);
            Check(client.graces == 1 && client.lastGraceImageRole,
                "descriptorless terminal grace retains mirror role without 0xD4");
        }

        public static int RunCorpseTerminals()
        {
            Main();
            Instance = new EtgMultiplayerPlugin(); Instance.InstantDestroy(true, true, false);
            Instance = new EtgMultiplayerPlugin(); Instance.InstantDestroy(false, false, false);
            Instance = new EtgMultiplayerPlugin(); Instance.InstantDestroy(false, false, true);
            Instance = new EtgMultiplayerPlugin(); Instance.FalseWithBodyRetained();
            Instance = new EtgMultiplayerPlugin(); Instance.NormalTrue(false);
            Instance = new EtgMultiplayerPlugin(); Instance.NormalTrue(true);
            Instance = new EtgMultiplayerPlugin(); Instance.DisplacerTerminalRole();
            Console.WriteLine("CORPSE1297-TERMINAL checks={0} failures={1}", checks, failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
