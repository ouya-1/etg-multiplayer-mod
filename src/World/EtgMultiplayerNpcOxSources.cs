using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const float NpcOxPendingDropTimeoutSeconds = 30f;

        private struct PendingNpcOxDrop
        {
            public bool Pending;
            public RoomHandler Room;
            public Vector2 Requested;
            public float ExpiresAt;
        }

        private sealed class NpcOxOwner
        {
            public NpcOxProgress Progress;
            public AIActor ArmCarrier, BalloonCarrier;
            public PendingNpcOxDrop PendingArmDrop, PendingBalloonDrop;
            public Guid Process;
            public uint LastReport;
        }

        private sealed class NpcOxSourcesTailState
        {
            internal readonly Dictionary<Guid, NpcOxOwner> npcOxOwners = new Dictionary<Guid, NpcOxOwner>();
            internal PickupObject npcOxArmDrop, npcOxBalloonDrop;
            internal BalloonAttachmentDoer npcOxCarrierBalloon;
            internal AIActor npcOxShownCarrier;
            internal bool npcOxAllocating;
        }

        private readonly NpcOxSourcesTailState npcOxSourcesTail = new NpcOxSourcesTailState();

        private NpcOxProgress npcOxLocal;
        private float npcOxSendTimer;
        private bool npcOxAwaitingSnapshot;

        partial void InstallNpcOxSourceHooks(Harmony harmony)
        {
            Type hooks = typeof(EtgMultiplayerPlugin);
            foreach (MethodInfo target in new[] {
                AccessTools.Method(typeof(RobotArmQuestController), "HandlePuzzleSetup"),
                AccessTools.Method(typeof(RobotArmItem), "Pickup") })
                harmony.Patch(target, transpiler: new HarmonyMethod(hooks, "NpcOxSourceTranspiler"));
            harmony.Patch(AccessTools.Method(typeof(RobotArmQuestController), "HandlePuzzleSetup"),
                postfix: new HarmonyMethod(hooks, "NpcOxSetupFinished"));
            foreach (Type item in new[] { typeof(RobotArmItem), typeof(RobotArmBalloonsItem) })
                harmony.Patch(AccessTools.Method(item, "Pickup"),
                    prefix: new HarmonyMethod(hooks, "NpcOxPickupPrefix"),
                    postfix: new HarmonyMethod(hooks, "NpcOxPickupPostfix"));
            harmony.Patch(AccessTools.Method(typeof(RobotArmQuestController), "CombineBalloonsWithArm"),
                postfix: new HarmonyMethod(hooks, "NpcOxCombinedPostfix"));
            harmony.Patch(AccessTools.Method(typeof(RobotArmBalloonsItem), "AttachBalloonToGameActor"),
                prefix: new HarmonyMethod(hooks, "NpcOxAttachPrefix"));
            harmony.Patch(AccessTools.Method(typeof(AIActor), "HandleLootPinata"),
                postfix: new HarmonyMethod(hooks, "NpcOxDeathPostfix"));
        }

        public static IEnumerable<CodeInstruction> NpcOxSourceTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo flag = AccessTools.Method(typeof(GameStatsManager), "GetFlag", new[] { typeof(GungeonFlags) });
            MethodInfo stat = AccessTools.Method(typeof(GameStatsManager), "GetPlayerStatValue");
            MethodInfo distribute = AccessTools.Method(typeof(DungeonData), "DistributeComplexSecretPuzzleItems");
            foreach (CodeInstruction instruction in instructions)
            {
                CodeInstruction copy = new CodeInstruction(instruction);
                string replacement = copy.Calls(flag) ? "NpcOxPersonalFlag" : copy.Calls(stat) ? "NpcOxPersonalStat"
                    : copy.Calls(distribute) ? "DistributeNpcOxSources" : null;
                if (replacement != null)
                {
                    copy.opcode = OpCodes.Call;
                    copy.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), replacement);
                }
                yield return copy;
            }
        }

        public static bool NpcOxPersonalFlag(GameStatsManager stats, GungeonFlags flag)
        {
            return Instance != null && Instance.sessionStarted ? stats.m_flags.Contains(flag) : stats.GetFlag(flag);
        }

        public static float NpcOxPersonalStat(GameStatsManager stats, TrackedStats stat)
        {
            if (Instance == null || !Instance.sessionStarted) return stats.GetPlayerStatValue(stat);
            GameStats session = (GameStats)NativeSessionStats.GetValue(stats);
            float total = session == null ? 0f : session.GetStatValue(stat);
            foreach (GameStats character in stats.m_characterStats.Values) total += character.GetStatValue(stat);
            return total;
        }

        private void RefreshNpcOxProgress()
        {
            GameStatsManager stats = GameStatsManager.Instance;
            byte flags = (byte)((stats.m_flags.Contains(GungeonFlags.META_SHOP_EVER_SEEN_ROBOT_ARM) ? NpcOxSourceWire.Seen : 0)
                | (stats.m_flags.Contains(GungeonFlags.META_SHOP_DELIVERED_ROBOT_ARM) ? NpcOxSourceWire.Delivered : 0)
                | (stats.m_flags.Contains(GungeonFlags.META_SHOP_RECEIVED_ROBOT_ARM_REWARD) ? NpcOxSourceWire.Rewarded : 0)
                | (NpcOxPersonalStat(stats, TrackedStats.TIMES_CLEARED_FORGE) > 0f ? NpcOxSourceWire.Eligible : 0));
            byte stage = (byte)Mathf.Clamp(stats.CurrentRobotArmFloor, 0, 5);
            if (npcOxLocal == null) npcOxLocal = new NpcOxProgress { Stage = stage, Flags = flags };
            else
            {
                flags |= (byte)(npcOxLocal.Flags & (NpcOxSourceWire.Completed | NpcOxSourceWire.Eligible));
                if (npcOxLocal.Stage != stage || npcOxLocal.Flags != flags)
                {
                    npcOxLocal.Stage = stage; npcOxLocal.Flags = flags; npcOxLocal.Revision++;
                }
            }
        }

        public static void DistributeNpcOxSources(DungeonData data, List<PickupObject> required, RoomHandler room,
            bool preferSignatureEnemies, float preferBossesChance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || GameManager.Instance.IsFoyer)
            {
                data.DistributeComplexSecretPuzzleItems(required, room, preferSignatureEnemies, preferBossesChance);
                return;
            }
            plugin.RefreshNpcOxProgress();
            byte requested = plugin.npcOxLocal.Requested;
            foreach (PickupObject item in required)
                requested |= item is RobotArmItem ? (byte)1 : item is RobotArmBalloonsItem ? (byte)2 : (byte)0;
            if (requested != plugin.npcOxLocal.Requested)
            {
                plugin.npcOxLocal.Requested = requested; plugin.npcOxLocal.Revision++;
            }
            plugin.npcOxSendTimer = 0f;
        }

        public static void NpcOxSetupFinished()
        {
            if (Instance != null && Instance.sessionStarted && !GameManager.Instance.IsFoyer)
            {
                Instance.RefreshNpcOxProgress();
                Instance.RetireNpcOxTakenSources();
            }
        }

        public static bool NpcOxPickupPrefix(PickupObject __instance, PlayerController player, ref bool __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return true;
            if (player != GameManager.Instance.PrimaryPlayer || plugin.ClientRecoveryBlocked) return false;
            __state = !(bool)(__instance is RobotArmItem ? NpcOxArmPicked : NpcOxBalloonsPicked).GetValue(__instance);
            return true;
        }

        public static void NpcOxPickupPostfix(PickupObject __instance, bool __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (!__state || plugin == null || !plugin.sessionStarted) return;
            plugin.RefreshNpcOxProgress();
            byte bit = __instance is RobotArmItem ? (byte)1 : (byte)2;
            if ((CaptureNpcOxItems(GameManager.Instance.PrimaryPlayer) & (bit == 1 ? NpcOxArmHeld : NpcOxBalloonsHeld)) == 0
                && (plugin.npcOxLocal.Flags & NpcOxSourceWire.Completed) == 0) return;
            plugin.npcOxLocal.Taken |= bit;
            if (bit == 1) plugin.npcOxSourcesTail.npcOxArmDrop = null; else plugin.npcOxSourcesTail.npcOxBalloonDrop = null;
            plugin.npcOxLocal.Revision++;
            plugin.npcOxSendTimer = 0f;
            plugin.PersistClientRecovery();
        }

        public static void NpcOxCombinedPostfix()
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return;
            plugin.RefreshNpcOxProgress();
            plugin.npcOxLocal.Flags |= NpcOxSourceWire.Completed;
            plugin.npcOxLocal.Taken = 3;
            plugin.npcOxSourcesTail.npcOxArmDrop = plugin.npcOxSourcesTail.npcOxBalloonDrop = null;
            plugin.npcOxLocal.Arm = new NpcOxSource(); plugin.npcOxLocal.Balloons = new NpcOxSource();
            plugin.npcOxLocal.Revision++;
            plugin.npcOxSendTimer = 0f;
            plugin.PersistClientRecovery();
        }

        public static bool NpcOxAttachPrefix()
        {
            return Instance == null || !Instance.npcOxSourcesTail.npcOxAllocating;
        }

        private void AcceptNpcOxReport(Guid owner, Guid process, NpcOxProgress report)
        {
            NpcOxOwner entry;
            if (!npcOxSourcesTail.npcOxOwners.TryGetValue(owner, out entry))
            {
                entry = new NpcOxOwner { Progress = report.Copy() };
                entry.Progress.Arm = new NpcOxSource(); entry.Progress.Balloons = new NpcOxSource();
                npcOxSourcesTail.npcOxOwners.Add(owner, entry);
            }
            if (entry.Process == process && report.Revision < entry.LastReport) return;
            entry.Process = process; entry.LastReport = report.Revision;
            entry.Progress.Revision = report.Revision;
            entry.Progress.Stage = (byte)Math.Min(entry.Progress.Stage, report.Stage);
            entry.Progress.Flags |= report.Flags; entry.Progress.Requested |= report.Requested; entry.Progress.Taken |= report.Taken;
            bool active = (entry.Progress.Flags & (NpcOxSourceWire.Completed | NpcOxSourceWire.Delivered | NpcOxSourceWire.Rewarded)) == 0
                && (entry.Progress.Flags & NpcOxSourceWire.Eligible) != 0
                && GameManager.Instance.Dungeon.tileIndices.tilesetId == NpcOxTileset(entry.Progress.Stage);
            foreach (byte bit in new byte[] { 1, 2 })
            {
                NpcOxSource source = bit == 1 ? entry.Progress.Arm : entry.Progress.Balloons;
                NpcOxSource reportedSource = bit == 1 ? report.Arm : report.Balloons;
                if (source.State == NpcOxSourceWire.SourceGone || reportedSource.State == NpcOxSourceWire.SourceGone)
                {
                    source.State = NpcOxSourceWire.SourceGone;
                    if (bit == 1) { entry.ArmCarrier = null; entry.PendingArmDrop = default(PendingNpcOxDrop); }
                    else { entry.BalloonCarrier = null; entry.PendingBalloonDrop = default(PendingNpcOxDrop); }
                    continue;
                }
                if (!active || (entry.Progress.Taken & bit) != 0)
                {
                    source.State = 0;
                    if (bit == 1) { entry.ArmCarrier = null; entry.PendingArmDrop = default(PendingNpcOxDrop); }
                    else { entry.BalloonCarrier = null; entry.PendingBalloonDrop = default(PendingNpcOxDrop); }
                }
                else if ((entry.Progress.Requested & bit) != 0 && source.State == 0) source.State = 1;
            }
        }

        private static GlobalDungeonData.ValidTilesets NpcOxTileset(byte stage)
        {
            switch (stage)
            {
                case 5: return GlobalDungeonData.ValidTilesets.FORGEGEON;
                case 4: return GlobalDungeonData.ValidTilesets.CATACOMBGEON;
                case 3: return GlobalDungeonData.ValidTilesets.MINEGEON;
                case 2: return GlobalDungeonData.ValidTilesets.GUNGEON;
                case 1: return GlobalDungeonData.ValidTilesets.CASTLEGEON;
                default: return (GlobalDungeonData.ValidTilesets)(-1);
            }
        }

        private void AssignNpcOxCarriers(NpcOxOwner owner)
        {
            if (owner.Progress.Arm.State == 2 && (owner.ArmCarrier == null || owner.ArmCarrier.IsTransmogrified))
                owner.Progress.Arm.State = 1;
            if (owner.Progress.Balloons.State == 2 && (owner.BalloonCarrier == null || owner.BalloonCarrier.IsTransmogrified))
                owner.Progress.Balloons.State = 1;
            List<PickupObject> required = new List<PickupObject>();
            if (owner.Progress.Arm.State == 1 && !owner.PendingArmDrop.Pending) required.Add(PickupObjectDatabase.GetById(GlobalItemIds.RobotArm));
            if (owner.Progress.Balloons.State == 1 && !owner.PendingBalloonDrop.Pending) required.Add(PickupObjectDatabase.GetById(GlobalItemIds.RobotBalloons));
            if (required.Count == 0) return;
            Dictionary<AIActor, int> counts = new Dictionary<AIActor, int>();
            foreach (AIActor actor in StaticReferenceManager.AllEnemies)
                if (actor != null) counts[actor] = actor.AdditionalSimpleItemDrops.Count;
            bool eligible = false;
            foreach (AIActor actor in counts.Keys)
                if (actor.IsNormalEnemy && !actor.IsHarmlessEnemy && !actor.IsInReinforcementLayer
                    && actor.healthHaver != null && !actor.healthHaver.IsBoss && !actor.healthHaver.IsDead
                    && EnemyIdForActor(actor) >= 0) eligible = true;
            if (!eligible) return;
            npcOxSourcesTail.npcOxAllocating = true;
            try { GameManager.Instance.Dungeon.data.DistributeComplexSecretPuzzleItems(required, null, true); }
            finally { npcOxSourcesTail.npcOxAllocating = false; }
            foreach (KeyValuePair<AIActor, int> previous in counts)
            {
                AIActor actor = previous.Key;
                for (int index = actor.AdditionalSimpleItemDrops.Count - 1; index >= previous.Value; index--)
                {
                    PickupObject item = actor.AdditionalSimpleItemDrops[index];
                    if (!required.Contains(item)) continue;
                    actor.AdditionalSimpleItemDrops.RemoveAt(index);
                    int enemy = EnemyIdForActor(actor);
                    if (enemy < 0 || actor.healthHaver.IsDead) continue;
                    NpcOxSource source = item is RobotArmItem ? owner.Progress.Arm : owner.Progress.Balloons;
                    source.State = 2; source.Enemy = (ushort)enemy;
                    source.X = actor.transform.position.x; source.Y = actor.transform.position.y;
                    if (item is RobotArmItem) owner.ArmCarrier = actor; else owner.BalloonCarrier = actor;
                }
            }
        }

        public static void NpcOxDeathPostfix(AIActor __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || plugin.IsClient) return;
            Vector3 position = __instance.specRigidbody == null ? __instance.transform.position
                : __instance.specRigidbody.UnitCenter.ToVector3ZUp(__instance.transform.position.z);
            foreach (NpcOxOwner owner in plugin.npcOxSourcesTail.npcOxOwners.Values)
                foreach (byte bit in new byte[] { 1, 2 })
                {
                    NpcOxSource source = bit == 1 ? owner.Progress.Arm : owner.Progress.Balloons;
                    if (source.State != 2 || (bit == 1 ? owner.ArmCarrier : owner.BalloonCarrier) != __instance) continue;
                    PickupObject prefab = PickupObjectDatabase.GetById(bit == 1 ? GlobalItemIds.RobotArm : GlobalItemIds.RobotBalloons);
                    Vector2 requested = new Vector2(position.x - prefab.sprite.GetBounds().center.x, position.y);
                    Vector2 resolved;
                    if (GroundDropPosition.TryResolve(__instance.ParentRoom, requested, true, out resolved))
                    {
                        source.State = 3; source.X = resolved.x; source.Y = resolved.y;
                        if (bit == 1) owner.PendingArmDrop = default(PendingNpcOxDrop);
                        else owner.PendingBalloonDrop = default(PendingNpcOxDrop);
                    }
                    else
                    {
                        source.State = 1;
                        if (bit == 1)
                        {
                            owner.ArmCarrier = null;
                            owner.PendingArmDrop = new PendingNpcOxDrop { Pending = true, Room = __instance.ParentRoom,
                                Requested = requested, ExpiresAt = Time.unscaledTime + NpcOxPendingDropTimeoutSeconds };
                        }
                        else
                        {
                            owner.BalloonCarrier = null;
                            owner.PendingBalloonDrop = new PendingNpcOxDrop { Pending = true, Room = __instance.ParentRoom,
                                Requested = requested, ExpiresAt = Time.unscaledTime + NpcOxPendingDropTimeoutSeconds };
                        }
                        plugin.LogBoth("NPC-OX-DROP-UNRESOLVED: no floor cell; holding drop pending until floor resolves");
                    }
                }
            plugin.npcOxSendTimer = 0f;
        }

        private static void ResolvePendingNpcOxDrops(NpcOxOwner owner)
        {
            if (owner.PendingArmDrop.Pending)
            {
                Vector2 resolved;
                if (GroundDropPosition.TryResolve(owner.PendingArmDrop.Room, owner.PendingArmDrop.Requested, true, out resolved))
                {
                    owner.Progress.Arm.State = 3;
                    owner.Progress.Arm.X = resolved.x;
                    owner.Progress.Arm.Y = resolved.y;
                    owner.PendingArmDrop = default(PendingNpcOxDrop);
                }
                else if (owner.PendingArmDrop.Room == null && Time.unscaledTime >= owner.PendingArmDrop.ExpiresAt)
                {
                    owner.Progress.Arm.State = NpcOxSourceWire.SourceGone;
                    owner.PendingArmDrop = default(PendingNpcOxDrop);
                    Instance.LogBoth("NPC-OX-DROP-ABANDONED: arm room-null timeout after 30s without floor cell");
                }
            }
            if (owner.PendingBalloonDrop.Pending)
            {
                Vector2 resolved;
                if (GroundDropPosition.TryResolve(owner.PendingBalloonDrop.Room, owner.PendingBalloonDrop.Requested, true, out resolved))
                {
                    owner.Progress.Balloons.State = 3;
                    owner.Progress.Balloons.X = resolved.x;
                    owner.Progress.Balloons.Y = resolved.y;
                    owner.PendingBalloonDrop = default(PendingNpcOxDrop);
                }
                else if (owner.PendingBalloonDrop.Room == null && Time.unscaledTime >= owner.PendingBalloonDrop.ExpiresAt)
                {
                    owner.Progress.Balloons.State = NpcOxSourceWire.SourceGone;
                    owner.PendingBalloonDrop = default(PendingNpcOxDrop);
                    Instance.LogBoth("NPC-OX-DROP-ABANDONED: balloons room-null timeout after 30s without floor cell");
                }
            }
        }

        private void HandleClientNpcOxSource(byte[] packet, Peer connection)
        {
            if (packet[5] != NpcOxSourceWire.Report || currentEnvelopeBinding != connection.originBinding) return;
            AcceptNpcOxReport(connection.participantId, connection.processIdentity, NpcOxSourceWire.Read(packet));
            npcOxSendTimer = 0f;
        }

        private void HandleNpcOxSource(byte[] packet)
        {
            QueueRecoveryReceive(packet, manualPeer);
        }

        private void ProcessReceivedNpcOxSource(byte[] packet)
        {
            if (packet[5] != NpcOxSourceWire.Snapshot || npcOxLocal == null) return;
            NpcOxProgress snapshot = NpcOxSourceWire.Read(packet);
            if (snapshot.Revision != npcOxLocal.Revision) return;
            npcOxAwaitingSnapshot = false;
            bool changed = npcOxLocal.Stage != snapshot.Stage || npcOxLocal.Flags != snapshot.Flags
                || npcOxLocal.Taken != snapshot.Taken
                || (snapshot.Arm.State == NpcOxSourceWire.SourceGone && npcOxLocal.Arm.State != snapshot.Arm.State)
                || (snapshot.Balloons.State == NpcOxSourceWire.SourceGone && npcOxLocal.Balloons.State != snapshot.Balloons.State);
            npcOxLocal.Stage = snapshot.Stage; npcOxLocal.Flags |= snapshot.Flags; npcOxLocal.Taken |= snapshot.Taken;
            npcOxLocal.Requested |= snapshot.Requested;
            if (snapshot.Arm.State >= npcOxLocal.Arm.State) npcOxLocal.Arm = snapshot.Arm;
            if (snapshot.Balloons.State >= npcOxLocal.Balloons.State) npcOxLocal.Balloons = snapshot.Balloons;
            if (changed)
            {
                ApplyNpcOxPersonalProgress(npcOxLocal);
                RetireNpcOxTakenSources();
                npcOxLocal.Revision++;
                PersistClientRecovery();
            }
            if (!ClientRecoveryBlocked && !CheckpointLocalBlocked && CanCreateEnemyDummies()) ShowNpcOxSources();
        }

        private bool ObserveNpcOxSourceLoss()
        {
            bool changed = false;
            foreach (byte bit in new byte[] { 1, 2 })
            {
                NpcOxSource source = bit == 1 ? npcOxLocal.Arm : npcOxLocal.Balloons;
                PickupObject drop = bit == 1 ? npcOxSourcesTail.npcOxArmDrop : npcOxSourcesTail.npcOxBalloonDrop;
                if (source.State != 3 || (npcOxLocal.Taken & bit) != 0
                    || ReferenceEquals(drop, null) || drop != null) continue;
                source.State = NpcOxSourceWire.SourceGone;
                if (bit == 1) npcOxSourcesTail.npcOxArmDrop = null; else npcOxSourcesTail.npcOxBalloonDrop = null;
                changed = true;
            }
            if (changed)
            {
                npcOxLocal.Revision++;
                npcOxSendTimer = 0f;
            }
            return changed;
        }

        private void ShowNpcOxSources()
        {
            if (npcOxAwaitingSnapshot) return;
            if (ObserveNpcOxSourceLoss()) PersistClientRecovery();
            foreach (byte bit in new byte[] { 1, 2 })
            {
                NpcOxSource source = bit == 1 ? npcOxLocal.Arm : npcOxLocal.Balloons;
                PickupObject drop = bit == 1 ? npcOxSourcesTail.npcOxArmDrop : npcOxSourcesTail.npcOxBalloonDrop;
                if ((npcOxLocal.Taken & bit) != 0 || source.State == NpcOxSourceWire.SourceGone)
                {
                    if (drop != null) UnityEngine.Object.Destroy(drop.gameObject);
                    if (bit == 1) npcOxSourcesTail.npcOxArmDrop = null; else npcOxSourcesTail.npcOxBalloonDrop = null;
                    continue;
                }
                if (source.State != 3 || (npcOxLocal.Taken & bit) != 0) continue;
                if (drop != null) continue;
                PickupObject prefab = PickupObjectDatabase.GetById(bit == 1 ? GlobalItemIds.RobotArm : GlobalItemIds.RobotBalloons);
                DebrisObject created = LootEngine.SpawnItem(prefab.gameObject, new Vector3(source.X, source.Y, 0f),
                    Vector2.zero, 0.5f, true, true);
                if (bit == 1) npcOxSourcesTail.npcOxArmDrop = created.GetComponent<PickupObject>();
                else npcOxSourcesTail.npcOxBalloonDrop = created.GetComponent<PickupObject>();
            }
            AIActor carrier = null;
            EnemyState enemy;
            if (npcOxLocal.Balloons.State == 2 && (npcOxLocal.Taken & 2) == 0
                && enemyStates.TryGetValue(npcOxLocal.Balloons.Enemy, out enemy)) carrier = enemy.actor;
            if (carrier == npcOxSourcesTail.npcOxShownCarrier && (carrier == null || npcOxSourcesTail.npcOxCarrierBalloon != null)) return;
            if (npcOxSourcesTail.npcOxCarrierBalloon != null) UnityEngine.Object.Destroy(npcOxSourcesTail.npcOxCarrierBalloon.gameObject);
            npcOxSourcesTail.npcOxShownCarrier = carrier;
            npcOxSourcesTail.npcOxCarrierBalloon = null;
            if (carrier == null) return;
            RobotArmBalloonsItem balloons = (RobotArmBalloonsItem)PickupObjectDatabase.GetById(GlobalItemIds.RobotBalloons);
            GameObject attachment = UnityEngine.Object.Instantiate(balloons.BalloonAttachPrefab.gameObject);
            npcOxSourcesTail.npcOxCarrierBalloon = attachment.GetComponent<BalloonAttachmentDoer>();
            npcOxSourcesTail.npcOxCarrierBalloon.Initialize(carrier);
        }

        private void TickNpcOxSources(float dt)
        {
            if (!sessionStarted || !CanCreateEnemyDummies() || GameManager.Instance.IsFoyer
                || ClientRecoveryBlocked || CheckpointLocalBlocked) return;
            RefreshNpcOxProgress();
            ShowNpcOxSources();
            npcOxSendTimer -= dt;
            if (npcOxSendTimer > 0f) return;
            npcOxSendTimer = 0.35f;
            if (IsClient)
            {
                SendWorldPacket(NpcOxSourceWire.Write(npcOxLocal, NpcOxSourceWire.Report, ProtocolRevision), manualPeer);
                return;
            }
            AcceptNpcOxReport(participantId, connectionProcessId, npcOxLocal);
            foreach (KeyValuePair<Guid, NpcOxOwner> pair in npcOxSourcesTail.npcOxOwners)
            {
                ResolvePendingNpcOxDrops(pair.Value);
                AssignNpcOxCarriers(pair.Value);
                if (pair.Key == participantId)
                {
                    npcOxLocal.Arm = pair.Value.Progress.Arm.Copy(); npcOxLocal.Balloons = pair.Value.Progress.Balloons.Copy();
                    ShowNpcOxSources();
                    continue;
                }
                foreach (Peer peer in peers.Values)
                    if (peer.participantId == pair.Key && peer.assignedSlot > 0 && !peer.recoveryRequired)
                        SendWorldPacket(NpcOxSourceWire.Write(pair.Value.Progress, NpcOxSourceWire.Snapshot, ProtocolRevision), peer.handle);
            }
        }

        private void ClearNpcOxSources()
        {
            npcOxSourcesTail.npcOxOwners.Clear(); npcOxLocal = null; npcOxSendTimer = 0f;
            npcOxAwaitingSnapshot = false;
            if (npcOxSourcesTail.npcOxArmDrop != null) UnityEngine.Object.Destroy(npcOxSourcesTail.npcOxArmDrop.gameObject);
            if (npcOxSourcesTail.npcOxBalloonDrop != null) UnityEngine.Object.Destroy(npcOxSourcesTail.npcOxBalloonDrop.gameObject);
            npcOxSourcesTail.npcOxArmDrop = npcOxSourcesTail.npcOxBalloonDrop = null; npcOxSourcesTail.npcOxShownCarrier = null;
            if (npcOxSourcesTail.npcOxCarrierBalloon != null) UnityEngine.Object.Destroy(npcOxSourcesTail.npcOxCarrierBalloon.gameObject);
            npcOxSourcesTail.npcOxCarrierBalloon = null;
        }
    }
}
