using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using Dungeonator;
using HarmonyLib;
using HutongGames.PlayMaker;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin : IClientBleedSender
    {
        private static readonly FieldInfo BarrageSynergyGunField =
            AccessTools.Field(typeof(BarrageSynergyProcessor), "m_gun");

        private static readonly MethodInfo BarrageModuleAcquireTargetsMethod =
            AccessTools.Method(typeof(BarrageModule), "AcquireBarrageTargets", new Type[] { typeof(Vector2), typeof(Vector2) });

        private static readonly FieldInfo DownwellCooldownField =
            AccessTools.Field(typeof(DownwellBootsItem), "m_cooldown");

        private static readonly FieldInfo PassiveGooperCachedGoopField =
            AccessTools.Field(typeof(PassiveGooperItem), "m_cachedGoopType");

        private static readonly FieldInfo JetpackSpriteField =
            AccessTools.Field(typeof(JetpackItem), "instanceJetpackSprite");

        private static readonly FieldInfo DirectionalIsDoingBarrageField =
            AccessTools.Field(typeof(DirectionalAttackActiveItem), "m_isDoingBarrage");

        private static readonly FieldInfo DodgeRollSynergyItemField =
            AccessTools.Field(typeof(DodgeRollSynergyProcessor), "m_item");

        private static readonly FieldInfo DodgeRollSynergyPlayerField =
            AccessTools.Field(typeof(DodgeRollSynergyProcessor), "m_player");

        private static readonly FieldInfo GooperSynergyItemField =
            AccessTools.Field(typeof(GooperSynergyProcessor), "m_item");

        private static readonly FieldInfo GooperSynergyPlayerField =
            AccessTools.Field(typeof(GooperSynergyProcessor), "m_player");

        private static Dictionary<GoopDefinition, int> thrownGoopPickupIds;

        private const byte AuraSynergyTrapAction = 0xEB;

        private const byte BarrageSynergyTrapAction = 0xEA;

        private const byte BlastBootsExplosionTrapAction = 0xE9;

        private const byte SpikedArmorIgniteTrapAction = 0xE8;

        private const byte PinkGuonCharmTrapAction = 0xE7;

        private const byte ThrownGoopTrapAction = 0xE6;

        private const byte PassiveGooperTrapAction = 0xE5;

        private const byte PassiveGooperSynergyTrapAction = 0xE4;

        private const int SpongePickupId = 452;
        private const float SpongeInterval = 0.15f;

        private const byte WingsRollGoopTrapAction = 0xE3;

        private const byte IgniteGoopCircleTrapAction = 0xE2;

        private const byte DirectionalBarrageStrikeTrapAction = 0xD6;

        private const byte DodgeRollSynergyGoopTrapAction = 0xD5;

        private const byte GooperSynergyGoopTrapAction = 0xD4;

        private sealed class SynergySendCadence
        {
            internal float clientSpongeLastRunAt = -999f;
            internal float hostSpongeLastRunAt = -999f;
            internal float clientPassiveGooperLastSentAt = -999f;
            internal float clientWingsGoopLastSentAt = -999f;
            internal float clientJetpackIgniteLastSentAt = -999f;
            internal float clientDodgeRollSynergyGoopLastSentAt = -999f;
            internal float clientGooperSynergyGoopLastSentAt = -999f;
        }

        private readonly SynergySendCadence synergySendCadence = new SynergySendCadence();

        private int EnvironmentWirePickupId(int localId)
        {
            return pickupWireMap != null ? pickupWireMap.ToWirePickupId(localId) : -1;
        }

        private PickupObject EnvironmentPickupPrefab(int wireId)
        {
            int local = pickupWireMap != null ? pickupWireMap.FromWirePickupId(wireId) : -1;
            return local >= 0 && PickupObjectDatabase.HasInstance ? PickupObjectDatabase.GetById(local) : null;
        }

        private const byte ClientBleedStatusTrapAction = 0xB9;

        bool IClientBleedSender.TrySendClientBleed(int enemyId, ushort wireGun, float amount)
        {
            return SendCustomEnvironmentTrapRequest(enemyId, new Vector2(amount, wireGun), ClientBleedStatusTrapAction);
        }

        private static bool TryReadClientBleed(Vector2 position, out float amount)
        {
            amount = 0f;
            if (!ClientBleedCore.IsValidClientBleedAmount(position.x) || !IsFinite(position.y)
                || position.y < 0f || position.y > NoRemoteGun || position.y != (ushort)position.y) return false;
            // Preserve the existing full charge for the native projectile sentinel.
            amount = position.x == -1f ? 1f : position.x;
            return true;
        }

        private bool SendCustomEnvironmentTrapRequest(int customId, Vector2 position, byte direction, int sourceWire = 0)
        {
            // Only these actions name a pickup in @8. Others name entities, native DB entries,
            // quantities or already-packed parameters; never translate those as inventory IDs.
            switch (direction)
            {
                case AuraSynergyTrapAction: case BarrageSynergyTrapAction: case BlastBootsExplosionTrapAction:
                case ThrownGoopTrapAction: case PassiveGooperTrapAction: case PassiveGooperSynergyTrapAction:
                case WingsRollGoopTrapAction: case ProximityMineSpawnTrapAction: case RemoteMineDetonateTrapAction:
                case DecoySpawnTrapAction: case TargetedTransmogrifyTrapAction: case PuzzleBoxRitualTrapAction:
                case RelodestoneStartTrapAction: case FortuneFavorTrapAction: case DodgeRollSynergyGoopTrapAction:
                case GooperSynergyGoopTrapAction: case PlayerOrbitalExplosionTrapAction:
                case AuraOnReloadIgniteTrapAction: case AuraOnReloadIgniteSynergyTrapAction:
                    customId = EnvironmentWirePickupId(customId);
                    break;
            }
            if (direction == CheeseWheelEatEnemyTrapAction ? customId < 0 || customId > ushort.MaxValue : customId <= 0) return false;
            if (!TransportReady || !HasManualPeer) return false;
            if (environmentState.pendingEnvironmentSends.Count >= PendingEnvironmentSendsCapacity) return false;
            if (!IsFinite(position.x) || !IsFinite(position.y)) return false;
            uint txn = ResolveEnvironmentTransaction();
            byte[] packet = BuildEnvironmentTrapRequestPacket(customId, position, txn, direction);
            // For these effects @8 is the enemy; @32 identifies the pickup. Only C5/DE permit no source (-1).
            if (direction == AppliesGoopDoerTrapAction
                || direction == SpikedArmorIgniteTrapAction || direction == PinkGuonCharmTrapAction || direction == GrappleHitEnemyTrapAction
                || direction == DecoySpawnTrapAction)
                ProjectileWire.WriteUInt32(packet, 32, unchecked((uint)sourceWire));
            DispatchEnvironmentRequest(packet, customId, txn);
            // Dispatch may reject a terminal request before registering it or pacing it.
            if (direction == CheeseWheelEatEnemyTrapAction || direction == SupplyDropTrapAction || direction == RemoteMineDetonateTrapAction
                || direction == ClientBleedStatusTrapAction || direction == DecoySpawnTrapAction)
                return environmentState.pendingEnvironmentRequests.ContainsKey(txn) || environmentState.pendingEnvironmentSends.Contains(packet);
            return true;
        }

        private static int ResolveThrownGoopPickupId(ThrownGoopItem thrown)
        {
            if (thrown == null || thrown.goop == null) return 0;
            if (thrownGoopPickupIds == null)
            {
                PickupObjectDatabase db = PickupObjectDatabase.Instance;
                if (db == null || db.Objects == null) return 0;
                thrownGoopPickupIds = new Dictionary<GoopDefinition, int>();
                for (int i = 0; i < db.Objects.Count; i++)
                {
                    SpawnObjectPlayerItem spawn = db.Objects[i] as SpawnObjectPlayerItem;
                    if (spawn == null || spawn.PickupObjectId <= 0 || spawn.objectToSpawn == null) continue;
                    ThrownGoopItem comp = spawn.objectToSpawn.GetComponent<ThrownGoopItem>();
                    if (comp == null || comp.goop == null) continue;
                    // Two pickup prefabs sharing a definition may still have different radii.
                    thrownGoopPickupIds[comp.goop] = thrownGoopPickupIds.ContainsKey(comp.goop) ? 0 : spawn.PickupObjectId;
                }
            }
            int pickupId;
            return thrownGoopPickupIds.TryGetValue(thrown.goop, out pickupId) ? pickupId : 0;
        }

        private static void ClientAuraSynergyReloadPostfix(
            AuraSynergyProcessor __instance, PlayerController __0, Gun __1, bool __2)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (__instance == null || plugin == null || __1 == null) return;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            bool isLocal = __0 != null && __0 == primary;
            bool hasSynergy = __0 != null && __0.HasActiveBonusSynergy(__instance.RequiredSynergy);
            int gunId = __1.PickupObjectId;
            PlayerController owner = __1.CurrentOwner as PlayerController;
            // A reload press is delivered even on a full clip. Match the first HandleReloadTrigger iteration.
            if (MasteryHiddenFloorRules.ShouldSendClientAuraSynergyRequest(
                plugin.IsClient, plugin.sessionStarted, __instance.TriggeredOnReload, hasSynergy, isLocal, gunId)
                && __1.IsReloading && __1.enabled && owner != null && owner.CurrentRoom != null
                && !Dungeon.IsGenerating && (!__instance.HasOverrideDuration || __instance.OverrideDuration > 0f))
            {
                plugin.SendCustomEnvironmentTrapRequest(gunId, __0.CenterPosition, AuraSynergyTrapAction);
            }
        }

        private static bool ApplyAuraSynergyTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsAuraSynergyTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, AuraSynergyTrapAction, id))
            {
                return true;
            }
            Peer remote;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (__instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter
                || gm == null || gm.Dungeon == null || gm.Dungeon.data == null)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            Gun gunPrefab = __instance.EnvironmentPickupPrefab(id) as Gun;
            if (gunPrefab != null)
            {
                AuraSynergyProcessor[] procs = gunPrefab.GetComponents<AuraSynergyProcessor>();
                for (int i = 0; i < procs.Length; i++)
                {
                    AuraSynergyProcessor proc = procs[i];
                    if (proc == null || !proc.TriggeredOnReload) continue;
                    float duration = proc.HasOverrideDuration ? proc.OverrideDuration : Mathf.Max(0.5f, gunPrefab.reloadTime);
                    gm.Dungeon.StartCoroutine(__instance.HostAuraSynergyRoutine(
                        gm.Dungeon, remote, slot, proc, duration));
                }
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private System.Collections.IEnumerator HostAuraSynergyRoutine(
            Dungeon dungeon, Peer remote, int slot, AuraSynergyProcessor proc, float duration)
        {
            if (dungeon == null || remote == null || proc == null || duration <= 0f) yield break;
            Action<AIActor, float> apply = delegate(AIActor enemy, float dist)
            {
                if (enemy == null) return;
                if (proc.DoPoison && proc.PoisonEffect != null) enemy.ApplyEffect(proc.PoisonEffect);
                if (proc.DoFreeze && proc.FreezeEffect != null) enemy.ApplyEffect(proc.FreezeEffect, BraveTime.DeltaTime);
                if (proc.DoBurn && proc.FireEffect != null) enemy.ApplyEffect(proc.FireEffect);
                if (proc.DoCharm && proc.CharmEffect != null) enemy.ApplyEffect(proc.CharmEffect);
                if (proc.DoSlow && proc.SpeedEffect != null) enemy.ApplyEffect(proc.SpeedEffect);
                if (proc.DoStun && enemy.behaviorSpeculator != null)
                {
                    if (enemy.behaviorSpeculator.IsStunned) enemy.behaviorSpeculator.UpdateStun(proc.StunDuration);
                    else enemy.behaviorSpeculator.Stun(proc.StunDuration);
                }
            };
            float elapsed = 0f;
            while (elapsed < duration && hosting && sessionStarted && !IsClient
                && GameManager.HasInstance && GameManager.Instance.Dungeon == dungeon
                && CoopSlotConnected(slot) && remote.hasPos && remote.floor == hostFloorCounter)
            {
                elapsed += BraveTime.DeltaTime;
                RoomHandler room = RemoteRoomAt(remote, dungeon);
                if (room != null)
                {
                    int prevSlot = BeginEffectAttributionScope(slot);
                    try
                    {
                        room.ApplyActionToNearbyEnemies(remote.netPos, proc.AuraRadius, apply);
                    }
                    finally
                    {
                        EndEffectAttributionScope(prevSlot);
                    }
                }
                yield return null;
            }
        }

        private static bool ClientBarrageSynergyPrefix(BarrageSynergyProcessor __instance, PlayerController __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.IsClient || !plugin.sessionStarted || __instance == null) return true;
            Gun gun = BarrageSynergyGunField != null ? BarrageSynergyGunField.GetValue(__instance) as Gun : null;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            bool isLocal = __0 != null && __0 == primary && __0.CurrentRoom != null;
            bool hasReplica = isLocal && plugin.HasClientReplicaInRoom(__0.CurrentRoom);
            int gunId = gun != null ? gun.PickupObjectId : 0;
            if (MasteryHiddenFloorRules.ShouldSendClientBarrageSynergyRequest(
                plugin.IsClient, plugin.sessionStarted, isLocal, hasReplica, gunId))
            {
                plugin.SendCustomEnvironmentTrapRequest(gunId, __0.CenterPosition, BarrageSynergyTrapAction);
            }
            return false;
        }

        private static bool ApplyBarrageSynergyTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsBarrageSynergyTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, BarrageSynergyTrapAction, id))
            {
                return true;
            }
            Peer remote;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (__instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter
                || gm == null || gm.Dungeon == null || gm.Dungeon.data == null)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            Gun gunPrefab = __instance.EnvironmentPickupPrefab(id) as Gun;
            RoomHandler room = RemoteRoomAt(remote, gm.Dungeon);
            if (gunPrefab != null && room != null && BarrageModuleAcquireTargetsMethod != null)
            {
                BarrageSynergyProcessor proc = gunPrefab.GetComponent<BarrageSynergyProcessor>();
                List<AIActor> enemies = room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
                if (proc != null && proc.Barrage != null && enemies != null && enemies.Count > 0)
                {
                    AIActor target = enemies[UnityEngine.Random.Range(0, enemies.Count)];
                    if (target != null)
                    {
                        Vector2 dir = UnityEngine.Random.insideUnitCircle.normalized;
                        Vector2 startPoint = target.CenterPosition + -dir * (proc.Barrage.BarrageLength / 2f);
                        List<Vector2> targets = BarrageModuleAcquireTargetsMethod.Invoke(
                            proc.Barrage, new object[] { startPoint, dir }) as List<Vector2>;
                        if (targets != null && targets.Count > 0)
                        {
                            gm.Dungeon.StartCoroutine(__instance.HostBarrageSynergyRoutine(
                                gm.Dungeon, targets, proc.Barrage, slot));
                        }
                    }
                }
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private System.Collections.IEnumerator HostBarrageSynergyRoutine(
            Dungeon dungeon, List<Vector2> targets, BarrageModule barrage, int slot)
        {
            if (dungeon == null || targets == null || barrage == null || barrage.barrageExplosionData == null) yield break;
            float delay = barrage.delayBetweenStrikes / Mathf.Max(1, barrage.BarrageColumns);
            for (int i = 0; i < targets.Count; i++)
            {
                if (!hosting || !sessionStarted || IsClient
                    || !GameManager.HasInstance || GameManager.Instance.Dungeon != dungeon)
                {
                    yield break;
                }
                int prevSlot = BeginEffectAttributionScope(slot);
                try
                {
                    Exploder.Explode(targets[i], barrage.barrageExplosionData, Vector2.zero);
                }
                finally
                {
                    EndEffectAttributionScope(prevSlot);
                }
                yield return new WaitForSeconds(delay);
            }
        }

        private static bool ClientBlastBootsRollPrefix(DownwellBootsItem __instance, PlayerController __0, Vector2 __1)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (__instance == null || plugin == null || !plugin.IsClient || !plugin.sessionStarted) return true;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            bool isLocal = __0 != null && __0 == primary;
            bool hasSynergy = isLocal && __0.HasActiveBonusSynergy(CustomSynergyType.BLASTBOOTS);
            bool hasDownerwell = isLocal && __0.HasActiveBonusSynergy(CustomSynergyType.DOWNERWELL);
            float cooldown = DownwellCooldownField != null ? (float)DownwellCooldownField.GetValue(__instance) : 0f;
            if (MasteryHiddenFloorRules.ShouldSendClientBlastBootsRequest(
                plugin.IsClient, plugin.sessionStarted, isLocal, hasSynergy, cooldown, hasDownerwell, __instance.PickupObjectId))
            {
                Vector2 blastPos = __0.CenterPosition + -__1.normalized;
                plugin.SendCustomEnvironmentTrapRequest(__instance.PickupObjectId, blastPos, BlastBootsExplosionTrapAction);
            }
            return true;
        }

        private static bool ApplyBlastBootsTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (!MatchesHostTrapAction(__instance, direction, BlastBootsExplosionTrapAction)) return true;
            Peer remote;
            if (__instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter
                || ((Vector2)remote.netPos - position).sqrMagnitude > 64f)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            DownwellBootsItem prefab = __instance.EnvironmentPickupPrefab(id) as DownwellBootsItem;
            if (prefab != null && prefab.BlastBootsExplosion != null)
            {
                int prevSlot = __instance.BeginEffectAttributionScope(slot);
                try
                {
                    Exploder.Explode(position, prefab.BlastBootsExplosion, Vector2.zero, null, true);
                }
                finally
                {
                    __instance.EndEffectAttributionScope(prevSlot);
                }
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static void ClientSpikedArmorCollisionPostfix(SpikedArmorItem __instance, CollisionData __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (__instance == null || plugin == null || !__instance.HasIgniteSynergy || __0 == null
                || __0.OtherRigidbody == null || __0.OtherRigidbody.aiActor == null)
            {
                return;
            }
            PlayerController owner = __instance.Owner;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            bool isLocal = owner != null && owner == primary;
            bool synergy = isLocal && owner.HasActiveBonusSynergy(__instance.RequiredSynergy);
            AIActor actor = __0.OtherRigidbody.aiActor;
            if (!actor.IsNormalEnemy || actor.IsHarmlessEnemy || actor.healthHaver == null) return;
            int enemyId = 0;
            EnemyState enemy;
            if (plugin.TryFindEnemy(actor.healthHaver, out enemyId, out enemy) && enemy.floor != plugin.myFloor) enemyId = 0;
            if (MasteryHiddenFloorRules.ShouldSendClientSingleEnemyStatusRequest(
                plugin.IsClient, plugin.sessionStarted, synergy, isLocal, enemyId))
            {
                int wire = plugin.EnvironmentWirePickupId(__instance.PickupObjectId);
                if (wire >= 0) plugin.SendCustomEnvironmentTrapRequest(enemyId, actor.CenterPosition, SpikedArmorIgniteTrapAction, wire);
            }
        }

        private static bool ApplySpikedArmorIgniteTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction, byte[] packet)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsSingleEnemyStatusTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, SpikedArmorIgniteTrapAction, id))
            {
                return true;
            }
            Peer remote;
            EnemyState enemy;
            if (__instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter
                || !__instance.enemyStates.TryGetValue(id, out enemy) || enemy == null
                || enemy.actor == null || enemy.floor != __instance.hostFloorCounter
                || enemy.actor.healthHaver == null || enemy.actor.healthHaver.IsDead)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            SpikedArmorItem prefab = __instance.EnvironmentPickupPrefab(BitConverter.ToInt32(packet, 32)) as SpikedArmorItem;
            if (prefab != null && prefab.IgniteEffect != null && enemy.actor.IsNormalEnemy && !enemy.actor.IsHarmlessEnemy)
            {
                int prevSlot = __instance.BeginEffectAttributionScope(slot);
                try
                {
                    enemy.actor.ApplyEffect(prefab.IgniteEffect);
                }
                finally
                {
                    __instance.EndEffectAttributionScope(prevSlot);
                }
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static void ClientPinkGuonHitPostfix(IounStoneOrbitalItem __instance, Projectile __0, PlayerController __1)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (__instance == null || plugin == null || !__instance.SynergyCharmsEnemiesOnDamage
                || __0 == null || __0.Owner == null)
            {
                return;
            }
            AIActor actor = __0.Owner as AIActor;
            if (actor == null || actor.healthHaver == null) return;
            PlayerController owner = __instance.Owner;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            bool isLocal = owner != null && owner == primary && __1 == owner;
            bool synergy = OrbitalSynergyUpgradeActiveField != null
                && (bool)OrbitalSynergyUpgradeActiveField.GetValue(__instance);
            int enemyId = 0;
            EnemyState enemy;
            if (plugin.TryFindEnemy(actor.healthHaver, out enemyId, out enemy) && enemy.floor != plugin.myFloor) enemyId = 0;
            if (MasteryHiddenFloorRules.ShouldSendClientSingleEnemyStatusRequest(
                plugin.IsClient, plugin.sessionStarted, synergy, isLocal, enemyId))
            {
                int wire = plugin.EnvironmentWirePickupId(__instance.PickupObjectId);
                if (wire >= 0) plugin.SendCustomEnvironmentTrapRequest(enemyId, actor.CenterPosition, PinkGuonCharmTrapAction, wire);
            }
        }

        private static bool ApplyPinkGuonCharmTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction, byte[] packet)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsSingleEnemyStatusTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, PinkGuonCharmTrapAction, id))
            {
                return true;
            }
            Peer remote;
            EnemyState enemy;
            if (__instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter
                || !__instance.enemyStates.TryGetValue(id, out enemy) || enemy == null
                || enemy.actor == null || enemy.floor != __instance.hostFloorCounter
                || enemy.actor.healthHaver == null || enemy.actor.healthHaver.IsDead)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            IounStoneOrbitalItem prefab = __instance.EnvironmentPickupPrefab(BitConverter.ToInt32(packet, 32)) as IounStoneOrbitalItem;
            if (prefab != null && prefab.SynergyCharmsEnemiesOnDamage && prefab.CharmEffect != null)
            {
                enemy.actor.ApplyEffect(prefab.CharmEffect);
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static class ClientBeeJarBounce
        {
            private static bool ClientThrownGoopBouncedPrefix(ThrownGoopItem __instance, DebrisObject __0, out bool __state)
            {
                __state = false;
                if (ClientItemAuthorityPrefix()) return true;
                if (__instance == null || !__instance.CreatesProjectiles) return false;
                ClientBeeJar jar = __instance.GetComponent<ClientBeeJar>();
                if (jar == null) return false;

                // OnHitGround can call OnBounced again. Claim both the burst and its goop request once.
                if (jar.Burst) { __state = true; return false; }
                if (__0 == null || __0.sprite == null) return false;
                jar.Burst = true;
                if (__instance.goop == null) return true;

                // Mixed prefab: the host alone paints goop via the postfix. Mirror only the native burst.
                PlayerController owner = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
                int count = __instance.NumProjectiles;
                if (owner == null || owner.specRigidbody == null || count <= 0) return false;
                Projectile source = __instance.UsesSynergyOverrideProjectile && owner.HasActiveBonusSynergy(__instance.SynergyToCheck)
                    ? __instance.SynergyProjectile : __instance.SourceProjectile;
                if (source == null) return false;
                float step = 360f / count;
                float start = UnityEngine.Random.Range(0f, step);
                Vector2 center = __0.sprite.WorldCenter;
                for (int i = 0; i < count; i++)
                {
                    GameObject spawned = SpawnManager.SpawnProjectile(source.gameObject, center,
                        Quaternion.Euler(0f, 0f, start + step * i));
                    Projectile bee = spawned != null ? spawned.GetComponent<Projectile>() : null;
                    if (bee == null) continue;
                    bee.Owner = owner;
                    bee.Shooter = owner.specRigidbody;
                    bee.collidesWithPlayer = false;
                    bee.collidesWithEnemies = true;
                }
                return false;
            }

            private static void ClientThrownGoopBouncedPostfix(ThrownGoopItem __instance, DebrisObject __0, bool __state)
            {
                if (__state) return;
                EtgMultiplayerPlugin plugin = Instance;
                if (__instance == null || plugin == null || __0 == null || __0.sprite == null) return;
                int spawnId = ResolveThrownGoopPickupId(__instance);
                if (MasteryHiddenFloorRules.ShouldSendClientThrownGoopRequest(
                    plugin.IsClient, plugin.sessionStarted, __instance.goop != null, spawnId))
                {
                    plugin.SendCustomEnvironmentTrapRequest(spawnId, __0.sprite.WorldCenter, ThrownGoopTrapAction);
                }
            }
        }

        private static bool ApplyThrownGoopTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsThrownGoopTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, ThrownGoopTrapAction, id))
            {
                return true;
            }
            Peer remote;
            if (__instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter
                || ((Vector2)remote.netPos - position).sqrMagnitude > 4096f)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            SpawnObjectPlayerItem spawnPrefab = __instance.EnvironmentPickupPrefab(id) as SpawnObjectPlayerItem;
            ThrownGoopItem goopItem = spawnPrefab != null && spawnPrefab.objectToSpawn != null
                ? spawnPrefab.objectToSpawn.GetComponent<ThrownGoopItem>() : null;
            if (goopItem != null && goopItem.goop != null)
            {
                DeadlyDeadlyGoopManager mgr = DeadlyDeadlyGoopManager.GetGoopManagerForGoopType(goopItem.goop);
                if (mgr != null) __instance.RunWithFriendlyGoopAuthor(() => mgr.TimedAddGoopCircle(position, goopItem.goopRadius));
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static bool IsContinuousSponge(PassiveGooperItem item)
        {
            return item.PickupObjectId == SpongePickupId && item.IsDegooperator
                && item.condition == PassiveGooperItem.Condition.Always;
        }

        // Sponge follows its holder. A retry of a sampled position can arrive
        // rooms later, so drive the continuous effect from the current host view.
        private void TickHostSponges()
        {
            float now = Time.unscaledTime;
            if (now - synergySendCadence.hostSpongeLastRunAt < SpongeInterval) return;
            synergySendCadence.hostSpongeLastRunAt = now;
            if (remotePlayers.Count == 0 || !PickupObjectDatabase.HasInstance) return;
            PassiveGooperItem sponge = PickupObjectDatabase.GetById(SpongePickupId) as PassiveGooperItem;
            if (sponge == null || !IsContinuousSponge(sponge)) return;
            foreach (int slot in remotePlayers.Keys) TryClearRemoteSponge(slot, sponge);
        }

        private bool TryClearRemoteSponge(int slot, PassiveGooperItem sponge)
        {
            PlayerVitals vitals;
            Vector2 center;
            if (slot <= 0 || IsCoopDown(slot) || !playerVitals.TryGetValue(slot, out vitals)
                || Time.unscaledTime - vitals.lastPacket > 1.5f
                || !MasteryHiddenFloorRules.EquipTextContainsPickupId(vitals.equipText, SpongePickupId)
                || !TryCoopPosition(slot, out center)) return false;
            DeadlyDeadlyGoopManager.DelayedClearGoopsInRadius(center, sponge.goopRadius);
            return true;
        }

        private static bool ClientPassiveGooperDoGoopPrefix(PassiveGooperItem __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (__instance == null || plugin == null || !plugin.IsClient || !plugin.sessionStarted) return true;
            if (!__instance.IsDegooperator) return true;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (__instance.Owner == null || __instance.Owner != primary) return true;
            if (IsContinuousSponge(__instance))
            {
                // Keep the native AIR_SOFT ammo calculation on its own cadence.
                float now = Time.unscaledTime;
                if (now - plugin.synergySendCadence.clientSpongeLastRunAt < SpongeInterval
                    || plugin.IsCoopDown(plugin.mySlot)) return false;
                plugin.synergySendCadence.clientSpongeLastRunAt = now;
                return true;
            }
            return Time.unscaledTime - plugin.synergySendCadence.clientPassiveGooperLastSentAt >= 0.15f;
        }

        private static void ClientPassiveGooperDoGoopPostfix(PassiveGooperItem __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (__instance == null || plugin == null || IsContinuousSponge(__instance)) return;
            PlayerController owner = __instance.Owner;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            bool isLocal = owner != null && owner == primary && owner.specRigidbody != null;
            bool onDamaged = __instance.condition == PassiveGooperItem.Condition.OnDamaged;
            float now = Time.unscaledTime;
            if (!MasteryHiddenFloorRules.ShouldSendClientPassiveGooperRequest(
                plugin.IsClient, plugin.sessionStarted, isLocal, __instance.PickupObjectId,
                onDamaged, now - plugin.synergySendCadence.clientPassiveGooperLastSentAt, 0.15f))
            {
                return;
            }
            GoopDefinition cachedBase = PassiveGooperCachedGoopField != null
                ? PassiveGooperCachedGoopField.GetValue(__instance) as GoopDefinition : null;
            bool synergy = cachedBase != null && __instance.goopType != cachedBase;
            plugin.synergySendCadence.clientPassiveGooperLastSentAt = now;
            plugin.SendCustomEnvironmentTrapRequest(__instance.PickupObjectId, owner.specRigidbody.UnitCenter,
                synergy ? PassiveGooperSynergyTrapAction : PassiveGooperTrapAction);
        }

        private static bool ApplyPassiveGooperTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            bool useSynergyGoop;
            if (__instance == null || !MasteryHiddenFloorRules.IsPassiveGooperTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, PassiveGooperTrapAction, PassiveGooperSynergyTrapAction, id, out useSynergyGoop))
            {
                return true;
            }
            PassiveGooperItem prefab = __instance.EnvironmentPickupPrefab(id) as PassiveGooperItem;
            if (prefab != null && IsContinuousSponge(prefab))
            {
                // Older clients still send this action. Never clear at the stale wire position.
                byte result = __instance.TryClearRemoteSponge(slot, prefab) ? EnvironmentAckApplied : EnvironmentAckUnknown;
                __instance.SendEnvironmentAck(source, result, txn, id, 0f);
                return false;
            }
            Peer remote;
            if (prefab == null || __instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter
                || ((Vector2)remote.netPos - position).sqrMagnitude > 64f)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            if (prefab.IsDegooperator)
            {
                DeadlyDeadlyGoopManager.DelayedClearGoopsInRadius(position, prefab.goopRadius);
            }
            else
            {
                GoopDefinition goop = prefab.goopType;
                if (useSynergyGoop && prefab.Synergies != null && prefab.Synergies.Length > 0
                    && prefab.Synergies[0] != null && prefab.Synergies[0].overrideGoopType != null)
                {
                    goop = prefab.Synergies[0].overrideGoopType;
                }
                if (goop != null)
                {
                    DeadlyDeadlyGoopManager mgr = DeadlyDeadlyGoopManager.GetGoopManagerForGoopType(goop);
                    if (mgr != null)
                    {
                        __instance.RunWithFriendlyGoopAuthor(() =>
                        {
                            if (prefab.condition == PassiveGooperItem.Condition.OnDamaged)
                                mgr.TimedAddGoopCircle(position, prefab.goopRadius);
                            else
                                mgr.AddGoopCircle(position, prefab.goopRadius);
                        });
                    }
                }
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static void ClientWingsDoGoopPostfix(WingsItem __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (__instance == null || plugin == null) return;
            PlayerController owner = __instance.Owner;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            bool isLocal = owner != null && owner == primary && owner.specRigidbody != null;
            float now = Time.unscaledTime;
            if (!MasteryHiddenFloorRules.ShouldSendClientWingsRollGoopRequest(
                plugin.IsClient, plugin.sessionStarted, isLocal, __instance.RollGoop != null,
                __instance.PickupObjectId, now - plugin.synergySendCadence.clientWingsGoopLastSentAt, 0.12f))
            {
                return;
            }
            plugin.synergySendCadence.clientWingsGoopLastSentAt = now;
            plugin.SendCustomEnvironmentTrapRequest(
                __instance.PickupObjectId, owner.specRigidbody.UnitCenter, WingsRollGoopTrapAction);
        }

        private static bool ApplyWingsRollGoopTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsWingsRollGoopTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, WingsRollGoopTrapAction, id))
            {
                return true;
            }
            Peer remote;
            if (__instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter
                || ((Vector2)remote.netPos - position).sqrMagnitude > 64f)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            WingsItem prefab = __instance.EnvironmentPickupPrefab(id) as WingsItem;
            if (prefab != null && prefab.RollGoop != null)
            {
                DeadlyDeadlyGoopManager mgr = DeadlyDeadlyGoopManager.GetGoopManagerForGoopType(prefab.RollGoop);
                if (mgr != null) __instance.RunWithFriendlyGoopAuthor(() => mgr.AddGoopCircle(position, prefab.RollGoopRadius));
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static void ClientCigaretteBouncedPostfix(CigaretteItem __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (__instance == null || plugin == null) return;
            if (MasteryHiddenFloorRules.ShouldSendClientGoopIgniteRequest(
                plugin.IsClient, plugin.sessionStarted, __instance.transform != null, true))
            {
                plugin.SendCustomEnvironmentTrapRequest(
                    100, __instance.transform.position.XY(), IgniteGoopCircleTrapAction);
            }
        }

        private static void ClientJetpackUpdatePostfix(JetpackItem __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (__instance == null || plugin == null || !__instance.IsCurrentlyActive) return;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (__instance.LastOwner == null || __instance.LastOwner != primary) return;
            tk2dSprite sprite = JetpackSpriteField != null
                ? JetpackSpriteField.GetValue(__instance) as tk2dSprite : null;
            if (sprite == null) return;
            float now = Time.unscaledTime;
            bool throttleOk = now - plugin.synergySendCadence.clientJetpackIgniteLastSentAt >= 0.2f;
            if (!MasteryHiddenFloorRules.ShouldSendClientGoopIgniteRequest(
                plugin.IsClient, plugin.sessionStarted, true, throttleOk))
            {
                return;
            }
            Vector2 center = sprite.WorldBottomCenter;
            if (DeadlyDeadlyGoopManager.allGoopPositionMap == null
                || DeadlyDeadlyGoopManager.allGoopPositionMap.Count == 0)
            {
                return;
            }
            IntVector2 baseCell = (center / DeadlyDeadlyGoopManager.GOOP_GRID_SIZE).ToIntVector2(VectorConversions.Floor);
            bool hasIgnitableGoop = false;
            for (int dx = -2; dx <= 2 && !hasIgnitableGoop; dx++)
            {
                for (int dy = -2; dy <= 2; dy++)
                {
                    DeadlyDeadlyGoopManager mgr;
                    if (DeadlyDeadlyGoopManager.allGoopPositionMap.TryGetValue(
                        new IntVector2(baseCell.x + dx, baseCell.y + dy), out mgr)
                        && mgr != null && mgr.goopDefinition != null && mgr.goopDefinition.CanBeIgnited)
                    {
                        hasIgnitableGoop = true;
                        break;
                    }
                }
            }
            if (!hasIgnitableGoop) return;
            plugin.synergySendCadence.clientJetpackIgniteLastSentAt = now;
            plugin.SendCustomEnvironmentTrapRequest(50, center, IgniteGoopCircleTrapAction);
        }

        private static bool ApplyIgniteGoopCircleTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsGoopIgniteTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, IgniteGoopCircleTrapAction, id))
            {
                return true;
            }
            Peer remote;
            if (__instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter
                || ((Vector2)remote.netPos - position).sqrMagnitude > 4096f)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            DeadlyDeadlyGoopManager.IgniteGoopsCircle(
                position, MasteryHiddenFloorRules.DecodeClampedGoopIgniteRadius(id));
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static void ClientDirectionalBarragePrefix(DirectionalAttackActiveItem __instance, PlayerController __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null || __0 == null) return;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            bool isLocal = __0 == primary;
            bool doing = DirectionalIsDoingBarrageField != null && (bool)DirectionalIsDoingBarrageField.GetValue(__instance);
            if (!MasteryHiddenFloorRules.ShouldSendClientDirectionalBarrageRequest(
                plugin.IsClient,
                plugin.sessionStarted,
                isLocal,
                __instance.doesBarrage,
                doing,
                __instance.PickupObjectId))
            {
                return;
            }
            Vector2 center = __0.CenterPosition;
            Vector2 rawDir = __0.unadjustedAimPoint.XY() - center;
            Vector2 dir = rawDir.sqrMagnitude > 0.0001f ? rawDir.normalized : Vector2.right;
            Vector2 startPoint = center + dir * __instance.startDistance;
            float angleDeg = BraveMathCollege.Atan2Degrees(dir);
            int packed = MasteryHiddenFloorRules.PackDirectionalBarrageParams(
                plugin.EnvironmentWirePickupId(__instance.PickupObjectId), angleDeg, __instance.BarrageColumns);
            if (packed > 0)
            {
                plugin.SendCustomEnvironmentTrapRequest(packed, startPoint, DirectionalBarrageStrikeTrapAction);
            }
        }

        private System.Collections.IEnumerator HostDirectionalBarrageRoutine(
            List<Vector2> targets,
            ExplosionData explosionData,
            float interval)
        {
            if (targets == null || explosionData == null) yield break;
            float step = interval > 0.01f ? interval : 0.01f;
            for (int i = 0; i < targets.Count; i++)
            {
                if (!hosting || IsClient || !sessionStarted) yield break;
                Exploder.Explode(targets[i], explosionData, Vector2.zero);
                yield return new WaitForSeconds(step);
            }
        }

        private static bool ApplyDirectionalBarrageTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsDirectionalBarrageTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, DirectionalBarrageStrikeTrapAction, id))
            {
                return true;
            }
            Peer remote;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (__instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter
                || ((Vector2)remote.netPos - position).sqrMagnitude > 4096f
                || gm == null || gm.Dungeon == null || !PickupObjectDatabase.HasInstance)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            int pickupId;
            float angleDegrees;
            int cols;
            if (!MasteryHiddenFloorRules.TryUnpackDirectionalBarrageParams(id, out pickupId, out angleDegrees, out cols))
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            DirectionalAttackActiveItem prefab = __instance.EnvironmentPickupPrefab(pickupId) as DirectionalAttackActiveItem;
            if (prefab != null && prefab.doesBarrage && prefab.barrageExplosionData != null)
            {
                int baseCols = prefab.BarrageColumns > 0 ? prefab.BarrageColumns : 1;
                float widthScale = cols > baseCols ? (float)cols / (float)baseCols : 1f;
                float initW = prefab.initialWidth * widthScale;
                float finalW = prefab.finalWidth * widthScale;
                float radius = prefab.barrageRadius > 0f ? prefab.barrageRadius : 1.5f;
                float length = prefab.attackLength > 0f ? prefab.attackLength : 10f;
                List<Vector2> targets = new List<Vector2>();
                Quaternion rot = Quaternion.Euler(0f, 0f, angleDegrees);
                for (float d = -radius * 0.5f; d < length; d += radius)
                {
                    float t = Mathf.Clamp01(d / length);
                    float w = Mathf.Lerp(initW, finalW, t);
                    float x = Mathf.Clamp(d, 0f, length);
                    for (int c = 0; c < cols; c++)
                    {
                        float baseY = Mathf.Lerp(-w, w, ((float)c + 1f) / ((float)cols + 1f));
                        float jitterY = UnityEngine.Random.Range(-w / (4f * (float)cols), w / (4f * (float)cols));
                        Vector2 local = new Vector2(x, baseY + jitterY);
                        Vector2 offset = (rot * local).XY();
                        targets.Add(position + offset);
                    }
                }
                ExplosionData data = new ExplosionData();
                data.CopyFrom(prefab.barrageExplosionData);
                data.damageToPlayer = 0f;
                __instance.StartCoroutine(__instance.HostDirectionalBarrageRoutine(
                    targets, data, prefab.delayBetweenStrikes / (float)cols));
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static void ClientDodgeRollSynergyGoopPostfix(DodgeRollSynergyProcessor __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null || !__instance.LeavesGoopTrail) return;
            PlayerController owner = DodgeRollSynergyPlayerField != null
                ? DodgeRollSynergyPlayerField.GetValue(__instance) as PlayerController : null;
            PassiveItem item = DodgeRollSynergyItemField != null
                ? DodgeRollSynergyItemField.GetValue(__instance) as PassiveItem : null;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            bool isLocal = owner != null
                && owner == primary
                && owner.HasActiveBonusSynergy(__instance.GoopTrailRequiredSynergy)
                && item != null
                && item.Owner == owner
                && owner.specRigidbody != null;
            float now = Time.unscaledTime;
            float elapsed = now - plugin.synergySendCadence.clientDodgeRollSynergyGoopLastSentAt;
            if (!MasteryHiddenFloorRules.ShouldSendClientSynergyRollGoopRequest(
                plugin.IsClient,
                plugin.sessionStarted,
                isLocal,
                __instance.GoopTrailGoop != null,
                item != null ? item.PickupObjectId : 0,
                elapsed,
                0.12f))
            {
                return;
            }
            plugin.synergySendCadence.clientDodgeRollSynergyGoopLastSentAt = now;
            plugin.SendCustomEnvironmentTrapRequest(
                item.PickupObjectId, owner.specRigidbody.UnitCenter, DodgeRollSynergyGoopTrapAction);
        }

        private static bool ApplyDodgeRollSynergyGoopTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsSynergyRollGoopTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, DodgeRollSynergyGoopTrapAction, id))
            {
                return true;
            }
            Peer remote;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (__instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter
                || ((Vector2)remote.netPos - position).sqrMagnitude > 4096f
                || gm == null || gm.Dungeon == null || !PickupObjectDatabase.HasInstance)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            PickupObject itemPrefab = __instance.EnvironmentPickupPrefab(id);
            DodgeRollSynergyProcessor proc = itemPrefab != null
                ? itemPrefab.GetComponent<DodgeRollSynergyProcessor>() : null;
            if (proc != null && proc.GoopTrailGoop != null && proc.GoopTrailRadius > 0f)
            {
                __instance.RunWithFriendlyGoopAuthor(() =>
                    DeadlyDeadlyGoopManager.GetGoopManagerForGoopType(proc.GoopTrailGoop)
                        .AddGoopCircle(position, proc.GoopTrailRadius));
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static void ClientGooperSynergyGoopPostfix(GooperSynergyProcessor __instance, PlayerController __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null || !GameManager.HasInstance || GameManager.Instance.Dungeon == null) return;
            if (GameManager.Instance.IsFoyer || GameManager.Instance.Dungeon.IsEndTimes) return;
            PassiveItem item = GooperSynergyItemField != null
                ? GooperSynergyItemField.GetValue(__instance) as PassiveItem : null;
            PlayerController primary = GameManager.Instance.PrimaryPlayer;
            bool isLocal = __0 != null
                && __0 == primary
                && item != null
                && __0.specRigidbody != null;
            float now = Time.unscaledTime;
            float elapsed = now - plugin.synergySendCadence.clientGooperSynergyGoopLastSentAt;
            if (!MasteryHiddenFloorRules.ShouldSendClientSynergyRollGoopRequest(
                plugin.IsClient,
                plugin.sessionStarted,
                isLocal,
                __instance.goopDefinition != null && __instance.goopRadius > 0f,
                item != null ? item.PickupObjectId : 0,
                elapsed,
                0.12f))
            {
                return;
            }
            plugin.synergySendCadence.clientGooperSynergyGoopLastSentAt = now;
            plugin.SendCustomEnvironmentTrapRequest(
                item.PickupObjectId, __0.specRigidbody.UnitCenter, GooperSynergyGoopTrapAction);
        }

        private static bool ApplyGooperSynergyGoopTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsSynergyRollGoopTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, GooperSynergyGoopTrapAction, id))
            {
                return true;
            }
            Peer remote;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (__instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter
                || ((Vector2)remote.netPos - position).sqrMagnitude > 4096f
                || gm == null || gm.Dungeon == null || !PickupObjectDatabase.HasInstance)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            PickupObject itemPrefab = __instance.EnvironmentPickupPrefab(id);
            GooperSynergyProcessor proc = itemPrefab != null
                ? itemPrefab.GetComponent<GooperSynergyProcessor>() : null;
            if (proc != null && proc.goopDefinition != null && proc.goopRadius > 0f)
            {
                __instance.RunWithFriendlyGoopAuthor(() =>
                    DeadlyDeadlyGoopManager.GetGoopManagerForGoopType(proc.goopDefinition)
                        .AddGoopCircle(position, proc.goopRadius));
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }
    }
}
