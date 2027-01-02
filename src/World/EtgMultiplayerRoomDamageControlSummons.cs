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
    public partial class EtgMultiplayerPlugin
    {
        private static readonly MethodInfo IronCoinSlaughterRoomMethod =
            AccessTools.Method(typeof(IronCoinItem), "SlaughterRoom", new Type[] { typeof(RoomHandler) });

        private static readonly FieldInfo YellowChamberPlayerField =
            AccessTools.Field(typeof(YellowChamberItem), "m_player");

        private static readonly MethodInfo YellowChamberDelayedDestroyMethod =
            AccessTools.Method(typeof(YellowChamberItem), "DelayedDestroyEnemy",
                new Type[] { typeof(AIActor), typeof(tk2dSpriteAnimator) });

        private static readonly MethodInfo AuraGetRangeMultiplierMethod =
            AccessTools.Method(typeof(AuraItem), "GetRangeMultiplier", Type.EmptyTypes);

        private static readonly MethodInfo AuraGetDamageMultiplierMethod =
            AccessTools.Method(typeof(AuraItem), "GetDamageMultiplier", Type.EmptyTypes);

        private static readonly FieldInfo PlayerItemIsCurrentlyActiveField =
            AccessTools.Field(typeof(PlayerItem), "m_isCurrentlyActive");

        private static readonly FieldInfo PlayerItemActiveDurationField =
            AccessTools.Field(typeof(PlayerItem), "m_activeDuration");

        private static readonly FieldInfo PlayerItemActiveElapsedField =
            AccessTools.Field(typeof(PlayerItem), "m_activeElapsed");

        private static readonly FieldInfo ActiveSummonExtantCompanionField =
            AccessTools.Field(typeof(ActiveSummonItem), "m_extantCompanion");

        private static readonly MethodInfo ActiveSummonDestroyCompanionMethod =
            AccessTools.Method(typeof(ActiveSummonItem), "DestroyCompanion", Type.EmptyTypes);

        private static readonly FieldInfo GrappleModuleLastUserField =
            AccessTools.Field(typeof(GrappleModule), "m_lastUser");

        private static readonly FieldInfo TargetedAttackReticleField =
            AccessTools.Field(typeof(TargetedAttackPlayerItem), "m_extantReticleQuad");

        private static FieldInfo activeSummonLifespanOwnerField;

        private static bool activeSummonLifespanOwnerFieldSearched;

        private static IronCoinItem cachedIronCoinPrefab;

        private static YellowChamberItem cachedYellowChamberPrefab;

        private static StunEnemiesInRoomItem cachedChaffGrenadePrefab;

        private static RadialCharmItem cachedRadialCharmPrefab;

        private static ShrinkEnemiesInRoomItem cachedShrinkEnemiesPrefab;

        private static WingsItem cachedCatThronePrefab;

        private const byte BombCompanionAppTrapAction = 0xF6;

        private const byte IronCoinTrapAction = 0xF5;

        private const byte YellowChamberCharmTrapAction = 0xF4;

        private const byte ChaffGrenadeTrapAction = 0xF0;

        private const byte BracketKeyTrapAction = 0xEF;

        private const byte RadialCharmTrapAction = 0xEE;

        private const byte ShrinkEnemiesTrapAction = 0xED;

        private const byte CatThroneCharmTrapAction = 0xEC;

        private const byte GrappleHitEnemyTrapAction = 0xDE;

        private const byte TargetedTransmogrifyTrapAction = 0xDD;

        private const byte PuzzleBoxRitualTrapAction = 0xDC;

        private const byte RadialSlowInterfaceTrapAction = 0xDB;

        private readonly RoomItemFloorSentinelsCore roomItemFloors = new RoomItemFloorSentinelsCore();

        private readonly Dictionary<int, AIActor> remoteYellowChamberCharmed = new Dictionary<int, AIActor>();

        private readonly List<int> remoteYellowChamberSlotsScratch = new List<int>(MaxPeers);

        private readonly Dictionary<int, float> clientAuraPendingDamage = new Dictionary<int, float>();

        private readonly Dictionary<int, float> clientAuraLastFlushAt = new Dictionary<int, float>();

        private readonly List<AIActor> clientItemReplicaTargets = new List<AIActor>();

        private float clientCatThroneLastSentAt = -999f;

        private static IronCoinItem ResolveIronCoinPrefab()
        {
            if (cachedIronCoinPrefab != null) return cachedIronCoinPrefab;
            PickupObjectDatabase db = PickupObjectDatabase.Instance;
            if (db != null && db.Objects != null)
            {
                for (int i = 0; i < db.Objects.Count; i++)
                {
                    IronCoinItem item = db.Objects[i] as IronCoinItem;
                    if (item != null)
                    {
                        cachedIronCoinPrefab = item;
                        return cachedIronCoinPrefab;
                    }
                }
            }
            IronCoinItem[] loaded = Resources.FindObjectsOfTypeAll<IronCoinItem>();
            for (int i = 0; i < loaded.Length; i++)
            {
                if (loaded[i] != null)
                {
                    cachedIronCoinPrefab = loaded[i];
                    return cachedIronCoinPrefab;
                }
            }
            return null;
        }

        private static IEnumerable<CodeInstruction> BombCompanionAppProjectileTranspiler(IEnumerable<CodeInstruction> original)
        {
            MethodInfo retire = AccessTools.Method(typeof(Projectile), "DieInAir");
            MethodInfo replacement = AccessTools.Method(typeof(EtgMultiplayerPlugin), "BombCompanionAppRetireProjectile");
            foreach (CodeInstruction instruction in original)
            {
                if (instruction.Calls(retire))
                {
                    instruction.opcode = System.Reflection.Emit.OpCodes.Call;
                    instruction.operand = replacement;
                }
                yield return instruction;
            }
        }

        private static void BombCompanionAppRetireProjectile(Projectile projectile, bool suppressInAirEffects,
            bool allowActorSpawns, bool allowProjectileSpawns, bool killedEarly)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.IsClient && plugin.sessionStarted
                && (plugin.projectilesState.remoteProjectileIds.ContainsKey(projectile) || plugin.projectilesState.preparedProjectileIds.ContainsKey(projectile))) return;
            projectile.DieInAir(suppressInAirEffects, allowActorSpawns, allowProjectileSpawns, killedEarly);
        }

        private static void RetireBombCompanionAppProjectiles()
        {
            List<Projectile> targets = new List<Projectile>();
            foreach (Projectile projectile in StaticReferenceManager.AllProjectiles)
                if (projectile != null && projectile.GetComponent<ExplosiveModifier>() != null) targets.Add(projectile);
            foreach (Projectile projectile in targets)
                if (projectile != null) projectile.DieInAir();
        }

        private static void ClientBombCompanionAppDoEffectPostfix(BombCompanionAppItem __instance, PlayerController __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && MasteryHiddenFloorRules.ShouldSendClientBombCompanionAppRequest(
                plugin.IsClient, plugin.sessionStarted, __0 != null))
            {
                plugin.SendEnvironmentTrapRequest(__0.transform, BombCompanionAppTrapAction);
            }
        }

        private static bool ApplyBombCompanionAppTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (!MatchesHostTrapAction(__instance, direction, BombCompanionAppTrapAction)) return true;
            Peer remote;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (__instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter
                || gm == null || gm.Dungeon == null || gm.Dungeon.data == null)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            RoomHandler room = RemoteRoomAt(remote, gm.Dungeon);
            if (room != null)
            {
                List<AIActor> enemies = room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
                if (enemies != null)
                {
                    for (int i = enemies.Count - 1; i >= 0; i--)
                    {
                        AIActor actor = enemies[i];
                        if (actor == null || actor.IsSignatureEnemy) continue;
                        HealthHaver hh = actor.healthHaver;
                        if (hh == null || hh.IsDead || hh.IsBoss) continue;
                        ExplodeOnDeath explode = actor.GetComponent<ExplodeOnDeath>();
                        if (explode != null && !explode.immuneToIBombApp)
                        {
                            hh.ApplyDamage(2.1474836E+09f, Vector2.zero, "iBomb",
                                CoreDamageTypes.None, DamageCategory.Normal, true);
                        }
                    }
                }
                RetireBombCompanionAppProjectiles();
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static bool ClientIronCoinDoEffectPrefix(IronCoinItem __instance, PlayerController __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (__instance == null || plugin == null
                || !MasteryHiddenFloorRules.ShouldSendClientIronCoinRequest(
                    plugin.IsClient, plugin.sessionStarted, __0 != null))
            {
                return true;
            }
            if (__instance.OnUsedVFX != null)
            {
                __0.PlayEffectOnActor(__instance.OnUsedVFX, new Vector3(0f, 0.25f, 0f), false);
            }
            plugin.SendEnvironmentTrapRequest(__0.transform, IronCoinTrapAction);
            return false;
        }

        private static bool ApplyIronCoinTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (!MatchesHostTrapAction(__instance, direction, IronCoinTrapAction)) return true;
            Peer remote;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (__instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter
                || gm == null || gm.Dungeon == null || gm.Dungeon.data == null)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            IronCoinItem prefab = ResolveIronCoinPrefab();
            if (prefab != null && IronCoinSlaughterRoomMethod != null && gm.Dungeon.data.rooms != null)
            {
                List<RoomHandler> candidates = new List<RoomHandler>();
                for (int i = 0; i < gm.Dungeon.data.rooms.Count; i++)
                {
                    RoomHandler room = gm.Dungeon.data.rooms[i];
                    if (room == null || room.visibility != RoomHandler.VisibilityStatus.OBSCURED
                        || !room.HasActiveEnemies(RoomHandler.ActiveEnemyType.All))
                    {
                        continue;
                    }
                    if (room.area != null && room.area.PrototypeRoomCategory != PrototypeDungeonRoom.RoomCategory.BOSS)
                    {
                        candidates.Add(room);
                    }
                }
                if (candidates.Count > 0)
                {
                    RoomHandler targetRoom = candidates[UnityEngine.Random.Range(0, candidates.Count)];
                    gm.Dungeon.StartCoroutine((System.Collections.IEnumerator)IronCoinSlaughterRoomMethod.Invoke(
                        prefab, new object[] { targetRoom }));
                }
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static YellowChamberItem ResolveYellowChamberPrefab()
        {
            if (cachedYellowChamberPrefab != null) return cachedYellowChamberPrefab;
            PickupObjectDatabase db = PickupObjectDatabase.Instance;
            if (db != null && db.Objects != null)
            {
                for (int i = 0; i < db.Objects.Count; i++)
                {
                    YellowChamberItem item = db.Objects[i] as YellowChamberItem;
                    if (item != null)
                    {
                        cachedYellowChamberPrefab = item;
                        return cachedYellowChamberPrefab;
                    }
                }
            }
            YellowChamberItem[] loaded = Resources.FindObjectsOfTypeAll<YellowChamberItem>();
            for (int i = 0; i < loaded.Length; i++)
            {
                if (loaded[i] != null)
                {
                    cachedYellowChamberPrefab = loaded[i];
                    return cachedYellowChamberPrefab;
                }
            }
            return null;
        }

        private static StunEnemiesInRoomItem ResolveChaffGrenadePrefab()
        {
            if (cachedChaffGrenadePrefab != null) return cachedChaffGrenadePrefab;
            PickupObjectDatabase db = PickupObjectDatabase.Instance;
            if (db != null && db.Objects != null)
            {
                for (int i = 0; i < db.Objects.Count; i++)
                {
                    SpawnObjectPlayerItem spawn = db.Objects[i] as SpawnObjectPlayerItem;
                    if (spawn == null || spawn.objectToSpawn == null) continue;
                    StunEnemiesInRoomItem stun = spawn.objectToSpawn.GetComponent<StunEnemiesInRoomItem>();
                    if (stun != null)
                    {
                        cachedChaffGrenadePrefab = stun;
                        return cachedChaffGrenadePrefab;
                    }
                }
            }
            StunEnemiesInRoomItem[] loaded = Resources.FindObjectsOfTypeAll<StunEnemiesInRoomItem>();
            for (int i = 0; i < loaded.Length; i++)
            {
                if (loaded[i] != null)
                {
                    cachedChaffGrenadePrefab = loaded[i];
                    return cachedChaffGrenadePrefab;
                }
            }
            return null;
        }

        private bool HasClientReplicaInRoom(RoomHandler room)
        {
            if (room == null) return false;
            List<AIActor> targets = PlayerReplicaRoomTargets(room, clientItemReplicaTargets);
            for (int i = 0; i < targets.Count; i++)
            {
                AIActor actor = targets[i];
                if (actor != null && actor.healthHaver != null && actor.healthHaver.IsAlive) return true;
            }
            return false;
        }

        private void QueueClientRoomReplicaDamage(
            RoomHandler room,
            Vector2 center,
            float radius,
            float damage,
            CoreDamageTypes damageTypes,
            bool requireNormalNotGone,
            GameObject burstVfx)
        {
            if (room == null || damage <= 0f || radius <= 0f) return;
            List<AIActor> targets = PlayerReplicaRoomTargets(room, clientItemReplicaTargets);
            float sqrRadius = radius * radius;
            for (int i = 0; i < targets.Count; i++)
            {
                AIActor actor = targets[i];
                if (actor == null || actor.healthHaver == null || actor.healthHaver.IsDead) continue;
                if (requireNormalNotGone && (!actor.IsNormalEnemy || actor.IsGone)) continue;
                if ((actor.CenterPosition - center).sqrMagnitude >= sqrRadius) continue;
                int id;
                EnemyState enemy;
                if (!TryFindEnemy(actor.healthHaver, out id, out enemy) || enemy.floor != myFloor) continue;
                QueueEnemyHit(id, enemy, damage, Vector2.zero, damageTypes, DamageCategory.Normal,
                    false, null, false, EnemyHitNativePlayerInstantEffect);
                if (burstVfx != null) actor.PlayEffectOnActor(burstVfx, Vector3.zero);
            }
        }

        private static bool ClientYellowChamberEnteredCombatPrefix(YellowChamberItem __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.IsClient || !plugin.sessionStarted) return true;
            PlayerController owner = __instance != null && YellowChamberPlayerField != null
                ? YellowChamberPlayerField.GetValue(__instance) as PlayerController : null;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (owner == null || owner != primary || owner.CurrentRoom == null) return false;
            plugin.roomItemFloors.EnterYellowChamberFloor(plugin.myFloor);
            if (plugin.roomItemFloors.TryYellowChamberRoom(NetworkRoomKey(owner.CurrentRoom.area.basePosition), plugin.mySlot)
                && MasteryHiddenFloorRules.ShouldSendClientYellowChamberRequest(
                    plugin.IsClient, plugin.sessionStarted, true, UnityEngine.Random.value, __instance.ChanceToHappen))
            {
                plugin.SendEnvironmentTrapRequest(owner.transform, YellowChamberCharmTrapAction);
            }
            return false;
        }

        private static bool ApplyYellowChamberTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (!MatchesHostTrapAction(__instance, direction, YellowChamberCharmTrapAction)) return true;
            Peer remote;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (__instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || remote.floor != __instance.hostFloorCounter
                || gm == null || gm.Dungeon == null || gm.Dungeon.data == null)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            RoomHandler room = position.GetAbsoluteRoom();
            PendingEnvironmentRequest request = __instance.environmentState.resolvingEnvironmentTrap;
            bool expired = request != null && Time.unscaledTime >= request.receivedAt + EnvironmentRequestTotalTimeout;
            if (room == null || !remote.hasPos || RemoteRoomAt(remote, gm.Dungeon) != room)
            {
                bool awaitingPose = room != null && request != null && !expired && remote.poseUpdatedAt <= request.receivedAt;
                __instance.SendEnvironmentAck(source, awaitingPose ? EnvironmentAckBusy : EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            RoomItemFloorSentinelsCore.YellowChamberWave wave = __instance.HostYellowChamberWave(room);
            if (wave.Registering && !expired)
            {
                __instance.LiveRoomClearEnemies(room);
                if (wave.Registering)
                {
                    __instance.SendEnvironmentAck(source, EnvironmentAckBusy, txn, id, 0f);
                    return false;
                }
            }
            AIActor existing;
            int roomKey = NetworkRoomKey(room.area.basePosition);
            if (!__instance.roomItemFloors.TryYellowChamberRoom(roomKey, slot) || wave.Ended || expired
                || (__instance.remoteYellowChamberCharmed.TryGetValue(slot, out existing)
                    && existing != null && existing.healthHaver != null && existing.healthHaver.IsAlive))
            {
                __instance.SendEnvironmentAck(source, expired ? EnvironmentAckUnknown : EnvironmentAckApplied, txn, id, 0f);
                return false;
            }
            YellowChamberItem prefab = ResolveYellowChamberPrefab();
            if (prefab != null && prefab.CharmEffect != null)
            {
                List<AIActor> enemies = room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
                if (enemies != null)
                {
                    List<AIActor> candidates = new List<AIActor>();
                    for (int index = 0; index < enemies.Count; index++)
                    {
                        AIActor actor = enemies[index];
                        if (actor == null || !actor.IsNormalEnemy || actor.healthHaver == null
                            || actor.healthHaver.IsBoss || actor.IsHarmlessEnemy || actor.IgnoreForRoomClear
                            || actor.IsGone || actor.healthHaver.IsDead || actor.IsInReinforcementLayer
                            || !wave.Members.Contains(actor.GetInstanceID()))
                        {
                            continue;
                        }
                        candidates.Add(actor);
                    }
                    if (candidates.Count > 1)
                    {
                        AIActor chosen = candidates[UnityEngine.Random.Range(0, candidates.Count)];
                        chosen.IgnoreForRoomClear = true;
                        if (chosen.ParentRoom != null) chosen.ParentRoom.ResetEnemyHPPercentage();
                        chosen.ApplyEffect(prefab.CharmEffect);
                        __instance.remoteYellowChamberCharmed[slot] = chosen;
                    }
                }
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private void TickRemoteYellowChamberCharmed()
        {
            if (remoteYellowChamberCharmed.Count == 0) return;
            if (roomItemFloors.EnterYellowChamberFloor(hostFloorCounter))
            {
                remoteYellowChamberCharmed.Clear();
                return;
            }
            remoteYellowChamberSlotsScratch.Clear();
            remoteYellowChamberSlotsScratch.AddRange(remoteYellowChamberCharmed.Keys);
            YellowChamberItem prefab = ResolveYellowChamberPrefab();
            for (int i = 0; i < remoteYellowChamberSlotsScratch.Count; i++)
            {
                int slot = remoteYellowChamberSlotsScratch[i];
                AIActor enemy;
                if (!remoteYellowChamberCharmed.TryGetValue(slot, out enemy)) continue;
                bool alive = enemy != null && enemy.healthHaver != null && enemy.healthHaver.IsAlive;
                if (!alive)
                {
                    remoteYellowChamberCharmed.Remove(slot);
                    continue;
                }
                bool hasRoom = enemy.ParentRoom != null;
                int remaining = hasRoom ? enemy.ParentRoom.GetActiveEnemiesCount(RoomHandler.ActiveEnemyType.RoomClear) : 0;
                if (!MasteryHiddenFloorRules.ShouldEatRemoteYellowChamberEnemy(alive, hasRoom, remaining))
                {
                    continue;
                }
                remoteYellowChamberCharmed.Remove(slot);
                if (enemy.behaviorSpeculator != null) enemy.behaviorSpeculator.Stun(1f);
                if (enemy.knockbackDoer != null) enemy.knockbackDoer.SetImmobile(true, "YellowChamberItem");
                GameObject vfx = (prefab != null && prefab.EraseVFX != null)
                    ? enemy.PlayEffectOnActor(prefab.EraseVFX, new Vector3(0f, -1f, 0f), false) : null;
                tk2dSpriteAnimator vfxAnimator = vfx != null ? vfx.GetComponent<tk2dSpriteAnimator>() : null;
                if (vfxAnimator != null) vfxAnimator.alwaysUpdateOffscreen = true;
                if (prefab != null && YellowChamberDelayedDestroyMethod != null)
                {
                    enemy.StartCoroutine((System.Collections.IEnumerator)YellowChamberDelayedDestroyMethod.Invoke(
                        prefab, new object[] { enemy, vfxAnimator }));
                }
                else
                {
                    enemy.EraseFromExistence();
                }
            }
        }

        private static void ClientOnDamagedPassivePostfix(OnDamagedPassiveItem __instance, float __0, float __1)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (__instance == null || plugin == null) return;
            PlayerController owner = __instance.Owner;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            bool hasRoom = owner != null && owner == primary && owner.CurrentRoom != null;
            if (!MasteryHiddenFloorRules.ShouldSendClientOnDamagedRoomDamage(
                plugin.IsClient, plugin.sessionStarted, __instance.DoesDamageToEnemiesInRoom,
                __instance.DamageToEnemiesInRoom, __0, __1, __instance.DoesEffectOnArmorLoss, hasRoom))
            {
                return;
            }
            plugin.QueueClientRoomReplicaDamage(owner.CurrentRoom, owner.CenterPosition, 100f,
                __instance.DamageToEnemiesInRoom, CoreDamageTypes.None, false, null);
        }

        private static bool ClientAuraItemDoAuraPrefix(AuraItem __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.IsClient || !plugin.sessionStarted || __instance == null) return true;
            PlayerController owner = __instance.Owner;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (owner == null || owner != primary || owner.CurrentRoom == null) return false;
            if (plugin.roomItemFloors.EnterClientAuraFloor(plugin.myFloor))
            {
                plugin.clientAuraPendingDamage.Clear();
                plugin.clientAuraLastFlushAt.Clear();
            }
            float rangeMult = AuraGetRangeMultiplierMethod != null
                ? (float)AuraGetRangeMultiplierMethod.Invoke(__instance, null) : 1f;
            float dmgMult = AuraGetDamageMultiplierMethod != null
                ? (float)AuraGetDamageMultiplierMethod.Invoke(__instance, null) : 1f;
            float radius = __instance.AuraRadius * rangeMult;
            float dps = __instance.DamagePerSecond * dmgMult;
            float dt = BraveTime.DeltaTime;
            if (!MasteryHiddenFloorRules.ShouldRunClientAuraProxy(
                plugin.IsClient, plugin.sessionStarted, true, radius, dps, dt))
            {
                return false;
            }
            List<AIActor> targets = plugin.PlayerReplicaRoomTargets(owner.CurrentRoom, plugin.clientItemReplicaTargets);
            float now = Time.unscaledTime;
            bool didDamage = false;
            for (int i = 0; i < targets.Count; i++)
            {
                AIActor actor = targets[i];
                if (actor == null || actor.healthHaver == null || actor.healthHaver.IsDead) continue;
                int id;
                EnemyState enemy;
                if (!plugin.TryFindEnemy(actor.healthHaver, out id, out enemy) || enemy.floor != plugin.myFloor) continue;
                float dist = Vector2.Distance(actor.CenterPosition, owner.CenterPosition);
                float frameDamage = MasteryHiddenFloorRules.ComputeAuraFrameDamage(
                    dps, dt, dist, radius, __instance.DamageFallsOffInRadius);
                if (frameDamage <= 0f) continue;
                didDamage = true;
                float acc;
                plugin.clientAuraPendingDamage.TryGetValue(id, out acc);
                acc += frameDamage;
                float lastFlush;
                if (!plugin.clientAuraLastFlushAt.TryGetValue(id, out lastFlush))
                {
                    lastFlush = now;
                    plugin.clientAuraLastFlushAt[id] = now;
                }
                if (MasteryHiddenFloorRules.ShouldFlushAuraAccumulatedDamage(acc, now - lastFlush, 1.0f, 0.2f, 0.05f))
                {
                    plugin.QueueEnemyHit(id, enemy, acc, Vector2.zero, __instance.damageTypes,
                        DamageCategory.Normal, false, null, false, EnemyHitNativePlayerInstantEffect);
                    plugin.clientAuraPendingDamage[id] = 0f;
                    plugin.clientAuraLastFlushAt[id] = now;
                }
                else
                {
                    plugin.clientAuraPendingDamage[id] = acc;
                }
            }
            if (didDamage) owner.DidUnstealthyAction();
            return false;
        }

        private static int hostRadialSlowShopSeq;

        private static readonly MethodInfo RadialTrapProgram =
            AccessTools.Method(typeof(RadialSlowItem), "ProcessTrapSlow");

        private static readonly MethodInfo RadialHammerProgram =
            AccessTools.Method(typeof(RadialSlowItem), "ProcessHammerSlow");

        private static readonly MethodInfo RadialBehaviorProgram =
            AccessTools.Method(typeof(RadialSlowItem), "ProcessBehaviorSpeculatorSlow");

        private static readonly MethodInfo RadialActiveProgram =
            AccessTools.Method(typeof(RadialSlowItem), "HandleActive");

        private static void StartRadialOwnerClock(PlayerItem item, byte active)
        {
            RadialSlowItem slow = item as RadialSlowItem;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (active != 1 || slow == null || slow.IsCurrentlyActive || gm == null || gm.Dungeon == null
                || gm.PrimaryPlayer == null || !gm.PrimaryPlayer.activeItems.Contains(slow)) return;
            PlayerItemActiveElapsedField.SetValue(slow, 0f);
            gm.Dungeon.StartCoroutine((System.Collections.IEnumerator)RadialActiveProgram.Invoke(slow, null));
        }

        // The native Affect* methods would start HandleActive on the host's shared prefab.
        // Run only their world iterators here; return the gate to the owning item instance.
        private byte ApplyManagedRadialSlow(RadialSlowItem control, RoomHandler room, Vector2 origin)
        {
            float radius = control.EffectRadius;
            int gated = 0;
            List<AIActor> enemies = room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
            if (enemies != null)
            {
                foreach (AIActor actor in enemies)
                {
                    if (actor == null || !actor.IsNormalEnemy || actor.healthHaver == null
                        || actor.healthHaver.IsDead || actor.IsGone
                        || (actor.CenterPosition - origin).sqrMagnitude > radius * radius) continue;
                    StartCoroutine(RadialSlowCompositionHelper.ComposeRadialSlow(actor, RadialSlowProgram(actor, control.InTime,
                        control.HoldTime, control.OutTime, control.MaxTimeModifier)));
                    gated++;
                }
            }
            foreach (ProjectileTrapController trap in StaticReferenceManager.AllProjectileTraps)
            {
                if (trap == null || !trap.isActiveAndEnabled || trap.shootPoint == null
                    || Vector2.Distance(origin, trap.shootPoint.position) > radius) continue;
                trap.StartCoroutine((System.Collections.IEnumerator)RadialTrapProgram.Invoke(control, new object[] { trap }));
                gated++;
            }
            foreach (ForgeHammerController hammer in StaticReferenceManager.AllForgeHammers)
            {
                if (hammer == null || !hammer.isActiveAndEnabled || hammer.sprite == null
                    || Vector2.Distance(origin, hammer.sprite.WorldCenter) > radius) continue;
                hammer.StartCoroutine((System.Collections.IEnumerator)RadialHammerProgram.Invoke(control, new object[] { hammer }));
                gated++;
            }
            if (control.AllowStealing && StaticReferenceManager.AllShops != null)
            {
                foreach (BaseShopController shop in StaticReferenceManager.AllShops)
                {
                    if (shop == null || !shop.isActiveAndEnabled || shop.shopkeepFSM == null
                        || Vector2.Distance(origin, shop.CenterPosition) > radius) continue;
                    AIAnimator shopkeep = shop.shopkeepFSM.GetComponent<AIAnimator>();
                    string stealKey = "HostRadialSlowShop_" + (++hostRadialSlowShopSeq);
                    shop.StartCoroutine(HostProcessShopSlow(shop, shopkeep, control.InTime, control.HoldTime,
                        control.OutTime, control.MaxTimeModifier, stealKey));
                    gated++;
                }
            }
            // Native AffectMajorBreakable slows the behavior but does not start HandleActive.
            int affected = gated;
            foreach (MajorBreakable target in StaticReferenceManager.AllMajorBreakables)
            {
                if (target == null || target.specRigidbody == null || target.specRigidbody.PrimaryPixelCollider == null
                    || target.behaviorSpeculator == null
                    || Vector2.Distance(origin, target.specRigidbody.UnitCenter) > radius) continue;
                target.StartCoroutine((System.Collections.IEnumerator)RadialBehaviorProgram.Invoke(control,
                    new object[] { target.behaviorSpeculator }));
                affected++;
            }
            activeEffectsState.activeItemRadialControlAccepted++;
            activeEffectsState.activeItemRadialControlTargets += affected;
            return gated > 0 ? (byte)1 : (byte)0;
        }

        private static System.Collections.IEnumerator HostProcessShopSlow(
            BaseShopController target,
            AIAnimator shopkeep,
            float inTime,
            float holdTime,
            float outTime,
            float maxTimeModifier,
            string stealKey)
        {
            if (target == null) yield break;
            try
            {
                float elapsed = 0f;
                float holdDuration = holdTime + inTime;
                if (holdDuration > 0f)
                {
                    while (elapsed < holdDuration && target != null && !target.WasCaughtStealing)
                    {
                        elapsed += BraveTime.DeltaTime;
                        if (shopkeep != null) shopkeep.FpsScale = maxTimeModifier;
                        yield return null;
                    }
                }
                elapsed = 0f;
                if (outTime > 0f)
                {
                    while (elapsed < outTime && target != null && !target.WasCaughtStealing)
                    {
                        elapsed += BraveTime.DeltaTime;
                        if (shopkeep != null) shopkeep.FpsScale = Mathf.Lerp(maxTimeModifier, 1f, elapsed / outTime);
                        yield return null;
                    }
                }
            }
            finally
            {
                if (shopkeep != null) shopkeep.FpsScale = 1f;
            }
        }

        private static void ClientChaffGrenadeHitGroundPostfix(StunEnemiesInRoomItem __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !MasteryHiddenFloorRules.ShouldSendClientChaffGrenadeRequest(
                plugin.IsClient, plugin.sessionStarted, __instance != null && __instance.transform != null))
            {
                return;
            }
            plugin.SendEnvironmentTrapRequest(__instance.transform, ChaffGrenadeTrapAction);
        }

        private static bool ApplyChaffGrenadeTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (!MatchesHostTrapAction(__instance, direction, ChaffGrenadeTrapAction)) return true;
            Peer remote;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (__instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter
                || ((Vector2)remote.netPos - position).sqrMagnitude > 4096f
                || gm == null || gm.Dungeon == null || gm.Dungeon.data == null)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            StunEnemiesInRoomItem prefab = ResolveChaffGrenadePrefab();
            float duration = prefab != null ? prefab.StunDuration : 5f;
            bool doParticles = prefab == null || prefab.DoChaffParticles;
            bool allowSteal = prefab == null || prefab.AllowStealing;
            IntVector2 cell = position.ToIntVector2(VectorConversions.Floor);
            RoomHandler room = gm.Dungeon.data.CheckInBoundsAndValid(cell.x, cell.y)
                ? gm.Dungeon.data.GetAbsoluteRoomFromPosition(cell) : RemoteRoomAt(remote, gm.Dungeon);
            if (room != null)
            {
                List<AIActor> enemies = room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
                if (enemies != null)
                {
                    for (int i = 0; i < enemies.Count; i++)
                    {
                        AIActor actor = enemies[i];
                        if (actor != null && actor.behaviorSpeculator != null)
                        {
                            actor.behaviorSpeculator.Stun(duration);
                        }
                    }
                }
                if (doParticles && room.area != null)
                {
                    GlobalSparksDoer.DoRandomParticleBurst(100,
                        room.area.basePosition.ToVector3(),
                        room.area.basePosition.ToVector3() + room.area.dimensions.ToVector3(),
                        Vector3.up / 3f, 180f, 0f, 0.125f, duration, Color.yellow,
                        GlobalSparksDoer.SparksType.FLOATY_CHAFF);
                }
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static bool EligibleRoomItemTarget(AIActor actor, bool fairy)
        {
            if (actor == null || actor.IsGone || actor.healthHaver == null || actor.healthHaver.IsDead) return false;
            if (!fairy) return !actor.healthHaver.IsBoss;
            return actor.encounterTrackable != null && actor.encounterTrackable.journalData != null
                && actor.encounterTrackable.journalData.PrimaryDisplayName == "#GUNFAIRY_ENCNAME";
        }

        private bool HasRoomItemReplica(PlayerItem item, PlayerController user, bool fairy)
        {
            if (user == null || user.CurrentRoom == null || LocalOwnerForActiveItem(item) != user
                || !IsManagedActiveProfile(item, PendingActiveItemRequest.RoomTarget)) return false;
            List<AIActor> targets = PlayerReplicaRoomTargets(user.CurrentRoom, clientItemReplicaTargets);
            foreach (AIActor actor in targets)
                if (EligibleRoomItemTarget(actor, fairy)) return true;
            return false;
        }

        private static void ClientWandCanBeUsedPostfix(WandOfWonderItem __instance, PlayerController __0,
            ref bool __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (!__result && plugin != null) __result = plugin.HasRoomItemReplica(__instance, __0, false);
        }

        private static bool ClientWandDoEffectPrefix(WandOfWonderItem __instance, PlayerController __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __0 == null || plugin.LocalOwnerForActiveItem(__instance) != __0
                || !plugin.IsManagedActiveProfile(__instance, PendingActiveItemRequest.RoomTarget)) return true;
            plugin.SubmitActiveProfile(__instance, PendingActiveItemRequest.RoomTarget, __0.CenterPosition);
            return false;
        }

        private void CompleteFairyCapture(PlayerItem item, byte detail)
        {
            // Only the matched execution invokes this callback. Bank the grant before
            // confirming, even if the original bottle was dropped, filled or destroyed.
            activeEffectsState.activeUseLedger.GrantFairy();
            CompleteFairyCapture(item as EmptyBottleItem);
        }

        private void CompleteFairyCapture(EmptyBottleItem bottle)
        {
            PlayerController owner = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (activeEffectsState.activeItemFairyGrants == 0 || owner == null || owner.activeItems == null) return;
            EmptyBottleItem target = null;
            for (int i = 0; i < owner.activeItems.Count; i++)
            {
                EmptyBottleItem held = owner.activeItems[i] as EmptyBottleItem;
                if (held == null || held.Contents != EmptyBottleItem.EmptyBottleContents.NONE) continue;
                target = held;
                if (bottle == null || ReferenceEquals(held, bottle)) break;
            }
            if (target == null) return;
            target.Contents = EmptyBottleItem.EmptyBottleContents.FAIRY;
            activeEffectsState.activeUseLedger.ConsumeFairy();
        }

        // Do not remove a replica, predict the bottle contents or roll client loot. Resolve a
        // fresh target from this seat's current room before committing the profile on the host.
        private static Func<byte> PrepareActiveRoomEffect(EtgMultiplayerPlugin plugin, int slot,
            PlayerItem item, Vector2 origin)
        {
            Peer peer;
            if (!plugin.remotePlayers.TryGetValue(slot, out peer) || peer == null || !peer.hasPos
                || peer.floor != plugin.hostFloorCounter || plugin.IsCoopDown(slot)) return null;
            RoomHandler room = plugin.ResolveRemoteRoom(peer);
            if (room == null) return null;
            RadialSlowItem slow = item as RadialSlowItem;
            if (slow != null) return delegate { return plugin.ApplyManagedRadialSlow(slow, room, origin); };
            List<AIActor> actors = room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
            if (actors == null) return null;
            if (item is EmptyBottleItem)
            {
                for (int i = actors.Count - 1; i >= 0; i--)
                {
                    AIActor fairy = actors[i];
                    if (EligibleRoomItemTarget(fairy, true))
                        return delegate { fairy.EraseFromExistence(); return 0; };
                }
                return null;
            }
            WandOfWonderItem wand = item as WandOfWonderItem;
            if (wand == null) return null;
            List<AIActor> targets = actors.FindAll(delegate(AIActor actor) { return EligibleRoomItemTarget(actor, false); });
            if (targets.Count == 0) return null;
            return delegate { ApplyRoomWand(wand, room, targets); return 0; };
        }

        // The native ProcessSingleTarget requires a local PlayerController for its spawn room.
        // Use the resolved remote room instead, with the same per-use item/gun limits and rolls.
        private static void ApplyRoomWand(WandOfWonderItem wand, RoomHandler room, List<AIActor> targets)
        {
            int items = 0, guns = 0;
            int first = wand.AffectsAllEnemiesInRoom ? 0 : UnityEngine.Random.Range(0, targets.Count);
            int end = wand.AffectsAllEnemiesInRoom ? targets.Count : first + 1;
            for (int i = first; i < end; i++)
            {
                AIActor actor = targets[i];
                float itemChance = items == wand.MaxItemsPerRoom ? 0f : wand.ItemChance;
                float gunChance = guns == wand.MaxGunsPerRoom ? 0f : wand.GunChance;
                float roll = UnityEngine.Random.value * (itemChance + gunChance + wand.EnemyChance + wand.VanishChance);
                Vector2 center = actor.CenterPosition;
                actor.EraseFromExistence();
                if (wand.OnEffectVFX != null)
                    SpawnManager.SpawnVFX(wand.OnEffectVFX, center, Quaternion.identity);
                if (roll < itemChance)
                {
                    LootEngine.SpawnItem(wand.ItemTable.SelectByWeight(), center, Vector2.up, 1f);
                    items++;
                }
                else if (roll < itemChance + gunChance)
                {
                    LootEngine.SpawnItem(wand.GunTable.SelectByWeight(), center, Vector2.up, 1f);
                    guns++;
                }
                else if (roll < itemChance + gunChance + wand.EnemyChance)
                {
                    List<EnemyDatabaseEntry> candidates = EnemyDatabase.Instance.Entries.FindAll(
                        delegate(EnemyDatabaseEntry entry) { return entry != null && entry.isNormalEnemy && !entry.isInBossTab; });
                    if (candidates.Count != 0)
                    {
                        AIActor prefab = candidates[UnityEngine.Random.Range(0, candidates.Count)].GetPrefab<AIActor>();
                        AIActor.Spawn(prefab, center.ToIntVector2(VectorConversions.Floor), room, true);
                    }
                }
            }
        }

        private static void ClientEmptyBottleCanBeUsedPostfix(EmptyBottleItem __instance, PlayerController __0, ref bool __result)
        {
            if (__result || __instance == null || __0 == null) return;
            EtgMultiplayerPlugin plugin = Instance;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (plugin == null || __0 != primary || __0.CurrentRoom == null) return;
            if (__instance.Contents == EmptyBottleItem.EmptyBottleContents.NONE)
            {
                __result = plugin.HasRoomItemReplica(__instance, __0, true);
                return;
            }
            if (MasteryHiddenFloorRules.ShouldAllowClientEmptyBottleSoulUse(
                plugin.IsClient, plugin.sessionStarted,
                __instance.Contents == EmptyBottleItem.EmptyBottleContents.ENEMY_SOUL,
                plugin.HasClientReplicaInRoom(__0.CurrentRoom)))
            {
                __result = true;
            }
        }

        private static void ClientEmptyBottleFullCanBeConsumedPostfix(EmptyBottleItem __instance, PlayerController __0, ref bool __result)
        {
            ClientEmptyBottleCanBeUsedPostfix(__instance, __0, ref __result);
        }

        private static bool ClientEmptyBottleDoEffectPrefix(EmptyBottleItem __instance, PlayerController __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (__instance == null || plugin == null || __0 == null) return true;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            bool hasRoom = __0 == primary && __0.CurrentRoom != null;
            if (__instance.Contents == EmptyBottleItem.EmptyBottleContents.NONE
                && plugin.HasRoomItemReplica(__instance, __0, true))
            {
                plugin.SubmitActiveProfile(__instance, PendingActiveItemRequest.RoomTarget, __0.CenterPosition,
                    true, 0, 0, plugin.CompleteFairyCapture);
                AkSoundEngine.PostEvent("Play_OBJ_bottle_cork_01", __instance.gameObject);
                return false;
            }
            if (MasteryHiddenFloorRules.ShouldSendClientEmptyBottleSoulDamage(
                plugin.IsClient, plugin.sessionStarted,
                __instance.Contents == EmptyBottleItem.EmptyBottleContents.ENEMY_SOUL,
                __instance.SoulDamage, hasRoom))
            {
                plugin.QueueClientRoomReplicaDamage(__0.CurrentRoom, __0.transform.position.XY(),
                    100f, __instance.SoulDamage, CoreDamageTypes.None, true, __instance.OnBurstDamageVFX);
            }
            return true;
        }

        private static bool ClientSenseOfDirectionDoEffectPrefix(SenseOfDirectionItem __instance, PlayerController __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (plugin == null || !plugin.IsClient || !plugin.sessionStarted
                || __instance == null || __0 == null
                || gm == null || gm.Dungeon == null || gm.Dungeon.data == null || gm.Dungeon.data.rooms == null)
            {
                return true;
            }
            List<RoomHandler> rooms = gm.Dungeon.data.rooms;
            bool hasExit = false;
            RoomHandler floorBossRoom = null;
            RoomHandler anyBossRoom = null;
            for (int i = 0; i < rooms.Count; i++)
            {
                RoomHandler room = rooms[i];
                if (room == null || room.area == null) continue;
                if (room.area.PrototypeRoomCategory == PrototypeDungeonRoom.RoomCategory.EXIT)
                {
                    hasExit = true;
                    break;
                }
                if (room.area.PrototypeRoomCategory == PrototypeDungeonRoom.RoomCategory.BOSS)
                {
                    if (anyBossRoom == null) anyBossRoom = room;
                    if (floorBossRoom == null
                        && room.area.PrototypeRoomBossSubcategory == PrototypeDungeonRoom.RoomBossSubCategory.FLOOR_BOSS)
                    {
                        floorBossRoom = room;
                    }
                }
            }
            bool hasLich = false;
            if (!hasExit && StaticReferenceManager.AllEnemies != null)
            {
                List<AIActor> allEnemies = StaticReferenceManager.AllEnemies;
                for (int j = 0; j < allEnemies.Count; j++)
                {
                    if (allEnemies[j] != null && allEnemies[j].GetComponent<LichDeathController>() != null)
                    {
                        hasLich = true;
                        break;
                    }
                }
            }
            RoomHandler targetRoom = floorBossRoom != null ? floorBossRoom : anyBossRoom;
            if (!MasteryHiddenFloorRules.ShouldUseSenseOfDirectionBossFallback(
                plugin.IsClient, plugin.sessionStarted, hasExit, hasLich, targetRoom != null))
            {
                return true;
            }
            RoomHandler currentRoom = __0.CurrentRoom;
            if (currentRoom != null && targetRoom != currentRoom)
            {
                List<RoomHandler> path = SenseOfDirectionItem.FindPathBetweenNodes(currentRoom, targetRoom, rooms);
                IntVector2 targetCell = __0.CenterPosition.ToIntVector2(VectorConversions.Floor);
                if (path != null && path.Count > 0 && (path[0] != currentRoom || path.Count >= 2))
                {
                    RoomHandler nextRoom = path[0] != currentRoom ? path[0] : path[1];
                    RuntimeExitDefinition exitDef = currentRoom.GetExitDefinitionForConnectedRoom(nextRoom);
                    if (exitDef != null) targetCell = exitDef.GetUpstreamBasePosition();
                }
                Vector2 dir = targetCell.ToCenterVector2() - __0.CenterPosition;
                if (__instance.arrowVFX != null)
                {
                    SpawnManager.SpawnVFX(__instance.arrowVFX,
                        __0.SpriteBottomCenter + dir.ToVector3ZUp().normalized,
                        Quaternion.Euler(0f, 0f, BraveMathCollege.Atan2Degrees(dir)), false);
                }
            }
            return false;
        }

        private static RadialCharmItem ResolveRadialCharmPrefab()
        {
            if (cachedRadialCharmPrefab != null) return cachedRadialCharmPrefab;
            PickupObjectDatabase db = PickupObjectDatabase.Instance;
            if (db != null && db.Objects != null)
            {
                for (int i = 0; i < db.Objects.Count; i++)
                {
                    RadialCharmItem item = db.Objects[i] as RadialCharmItem;
                    if (item != null)
                    {
                        cachedRadialCharmPrefab = item;
                        return cachedRadialCharmPrefab;
                    }
                }
            }
            RadialCharmItem[] loaded = Resources.FindObjectsOfTypeAll<RadialCharmItem>();
            for (int i = 0; i < loaded.Length; i++)
            {
                if (loaded[i] != null)
                {
                    cachedRadialCharmPrefab = loaded[i];
                    return cachedRadialCharmPrefab;
                }
            }
            return null;
        }

        private static ShrinkEnemiesInRoomItem ResolveShrinkEnemiesPrefab()
        {
            if (cachedShrinkEnemiesPrefab != null) return cachedShrinkEnemiesPrefab;
            PickupObjectDatabase db = PickupObjectDatabase.Instance;
            if (db != null && db.Objects != null)
            {
                for (int i = 0; i < db.Objects.Count; i++)
                {
                    ShrinkEnemiesInRoomItem item = db.Objects[i] as ShrinkEnemiesInRoomItem;
                    if (item != null)
                    {
                        cachedShrinkEnemiesPrefab = item;
                        return cachedShrinkEnemiesPrefab;
                    }
                }
            }
            ShrinkEnemiesInRoomItem[] loaded = Resources.FindObjectsOfTypeAll<ShrinkEnemiesInRoomItem>();
            for (int i = 0; i < loaded.Length; i++)
            {
                if (loaded[i] != null)
                {
                    cachedShrinkEnemiesPrefab = loaded[i];
                    return cachedShrinkEnemiesPrefab;
                }
            }
            return null;
        }

        private static WingsItem ResolveCatThronePrefab()
        {
            if (cachedCatThronePrefab != null) return cachedCatThronePrefab;
            PickupObjectDatabase db = PickupObjectDatabase.Instance;
            if (db != null && db.Objects != null)
            {
                for (int i = 0; i < db.Objects.Count; i++)
                {
                    WingsItem item = db.Objects[i] as WingsItem;
                    if (item != null && item.IsCatThrone)
                    {
                        cachedCatThronePrefab = item;
                        return cachedCatThronePrefab;
                    }
                }
            }
            WingsItem[] loaded = Resources.FindObjectsOfTypeAll<WingsItem>();
            for (int i = 0; i < loaded.Length; i++)
            {
                if (loaded[i] != null && loaded[i].IsCatThrone)
                {
                    cachedCatThronePrefab = loaded[i];
                    return cachedCatThronePrefab;
                }
            }
            return null;
        }

        private bool HasClientRoomClearReplicaInRoom(RoomHandler room)
        {
            if (room == null) return false;
            List<AIActor> targets = PlayerReplicaRoomTargets(room, clientItemReplicaTargets);
            for (int i = 0; i < targets.Count; i++)
            {
                AIActor actor = targets[i];
                if (actor != null && actor.healthHaver != null && actor.healthHaver.IsAlive && !actor.IgnoreForRoomClear)
                {
                    return true;
                }
            }
            return false;
        }

        private static bool BracketKeyDamagePrefix(DamageEnemiesInRadiusItem __instance)
        {
            return __instance.PickupObjectId != MasteryHiddenFloorRules.BracketKeyPickupId || ClientItemAuthorityPrefix();
        }

        private static bool ClientBracketKeyDoEffectPrefix(DamageEnemiesInRadiusItem __instance, PlayerController __0,
            ref bool? __state)
        {
            if (BracketKeyDamagePrefix(__instance)) return true;
            if (__0 == null || !GameManager.HasInstance || __0 != GameManager.Instance.PrimaryPlayer
                || __0.CurrentRoom == null) return false;
            EtgMultiplayerPlugin plugin = Instance;
            Vector2 center = __0.CenterPosition;
            bool sent = plugin.SendCustomEnvironmentTrapRequest(EnvironmentId(EnvironmentTrap, __0.transform),
                center, BracketKeyTrapAction);
            plugin.LogBoth("BRACKET-KEY request slot=" + plugin.mySlot + " center=" + center
                + (sent ? " txn=" + plugin.PeekEnvironmentRequestId() : " not queued"));
            __state = __instance.PreventsReinforcements;
            __instance.PreventsReinforcements = false;
            clientProjectileRoomTargetsDepth++;
            return true;
        }

        private static void ClientBracketKeyDoEffectFinalizer(DamageEnemiesInRadiusItem __instance, bool? __state)
        {
            if (!__state.HasValue) return;
            clientProjectileRoomTargetsDepth--;
            __instance.PreventsReinforcements = __state.Value;
        }

        private static bool ApplyBracketKeyTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (!MatchesHostTrapAction(__instance, direction, BracketKeyTrapAction)) return true;
            Peer remote;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (__instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter
                || !IsFinite(position.x) || !IsFinite(position.y)
                || !IsFinite(remote.netPos.x) || !IsFinite(remote.netPos.y)
                || ((Vector2)remote.netPos - position).sqrMagnitude > 64f
                || gm == null || gm.Dungeon == null || gm.Dungeon.data == null)
            {
                __instance.LogBoth("BRACKET-KEY rejected slot=" + slot + " txn=" + txn + " invalid user or center=" + position);
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            // The synced position bounds the request; only the actual cast center selects the room and targets.
            IntVector2 cell = position.ToIntVector2(VectorConversions.Floor);
            RoomHandler room = gm.Dungeon.data.CheckInBoundsAndValid(cell.x, cell.y)
                ? gm.Dungeon.data.GetAbsoluteRoomFromPosition(cell) : null;
            DamageEnemiesInRadiusItem prefab = PickupObjectDatabase.HasInstance
                ? PickupObjectDatabase.GetById(MasteryHiddenFloorRules.BracketKeyPickupId) as DamageEnemiesInRadiusItem : null;
            bool missingItem = prefab == null || prefab.PickupObjectId != MasteryHiddenFloorRules.BracketKeyPickupId;
            if (room == null || room.area == null || missingItem)
            {
                __instance.LogBoth("BRACKET-KEY rejected slot=" + slot + " txn=" + txn
                    + (missingItem ? " missing item 439" : " missing room at " + position));
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            bool isBossRoom = room.area.PrototypeRoomCategory == PrototypeDungeonRoom.RoomCategory.BOSS;
            int clearedLayers = 0;
            if (MasteryHiddenFloorRules.ShouldClearReinforcementsForBracketKey(prefab.PreventsReinforcements, isBossRoom))
            {
                // A clear attempt alone is not evidence of an effect. The game may replace the list.
                var layers = GunSoulReinforcements == null ? null
                    : GunSoulReinforcements.GetValue(room) as List<PrototypeRoomObjectLayer>;
                int beforeClear = layers == null ? 0 : layers.Count;
                room.ClearReinforcementLayers();
                if (beforeClear > 0)
                {
                    var remaining = GunSoulReinforcements.GetValue(room) as List<PrototypeRoomObjectLayer>;
                    clearedLayers = Math.Max(0, beforeClear - (remaining == null ? 0 : remaining.Count));
                }
                else if (GunSoulReinforcements == null)
                {
                    __instance.LogBoth("BRACKET-KEY txn=" + txn + " cannot verify reinforcement clear");
                }
            }
            List<AIActor> enemies = new List<AIActor>();
            room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All, ref enemies);
            int damaged = 0;
            int prevSlot = __instance.BeginEffectAttributionScope(slot);
            try
            {
                for (int i = 0; enemies != null && i < enemies.Count; i++)
                {
                    AIActor actor = enemies[i];
                    if (actor == null || !actor.IsNormalEnemy) continue;
                    HealthHaver health = actor.healthHaver;
                    if (health == null || health.IsDead) continue;
                    Vector2 target = actor.CenterPosition;
                    if (!(Vector2.Distance(position, target) <= prefab.EffectRadius)) continue;
                    float before = health.GetCurrentHealth() + health.Armor;
                    health.ApplyDamage(prefab.Damage, Vector2.zero, string.Empty);
                    if (health.GetCurrentHealth() + health.Armor < before) damaged++;
                    if (prefab.OnTargetEffectVFX != null)
                    {
                        SpawnManager.SpawnVFX(prefab.OnTargetEffectVFX, target, Quaternion.identity, false);
                    }
                }
            }
            finally { __instance.EndEffectAttributionScope(prevSlot); }
            byte answer = damaged > 0 || clearedLayers > 0 ? EnvironmentAckApplied : EnvironmentAckUnknown;
            __instance.SendEnvironmentAck(source, answer, txn, id, 0f);
            __instance.LogBoth("BRACKET-KEY slot=" + slot + " txn=" + txn + " center=" + position
                + " boss=" + isBossRoom + " damaged=" + damaged + " clearedLayers=" + clearedLayers + " ack=" + answer);
            return false;
        }

        private static void ClientRadialCharmDoEffectPostfix(AffectEnemiesInRadiusItem __instance, PlayerController __0)
        {
            RadialCharmItem charm = __instance as RadialCharmItem;
            if (charm == null) return;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            bool hasRoom = __0 != null && __0 == primary && __0.CurrentRoom != null;
            if (!MasteryHiddenFloorRules.ShouldSendClientRadialCharmRequest(
                plugin.IsClient, plugin.sessionStarted, charm.DoCharm, hasRoom))
            {
                return;
            }
            plugin.SendEnvironmentTrapRequest(__0.transform, RadialCharmTrapAction);
            if (charm.HasProjectileSynergy && charm.SynergyVolley != null
                && __0.HasActiveBonusSynergy(charm.ProjectileSynergyRequired))
            {
                List<AIActor> targets = plugin.PlayerReplicaRoomTargets(__0.CurrentRoom, plugin.clientItemReplicaTargets);
                for (int i = 0; i < targets.Count; i++)
                {
                    AIActor actor = targets[i];
                    if (actor == null || !actor.IsNormalEnemy || actor.healthHaver == null || actor.healthHaver.IsDead)
                    {
                        continue;
                    }
                    if (Vector2.Distance(__0.CenterPosition, actor.CenterPosition) <= charm.EffectRadius)
                    {
                        VolleyUtility.FireVolley(charm.SynergyVolley, __0.CenterPosition,
                            actor.CenterPosition - __0.CenterPosition, __0);
                    }
                }
            }
        }

        private static bool ApplyRadialCharmTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (!MatchesHostTrapAction(__instance, direction, RadialCharmTrapAction)) return true;
            Peer remote;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (__instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter
                || gm == null || gm.Dungeon == null || gm.Dungeon.data == null)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            RadialCharmItem prefab = ResolveRadialCharmPrefab();
            RoomHandler room = RemoteRoomAt(remote, gm.Dungeon);
            if (prefab != null && prefab.DoCharm && prefab.CharmEffect != null)
            {
                Vector2 origin = remote.netPos;
                if (room != null)
                {
                    List<AIActor> enemies = room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
                    if (enemies != null)
                    {
                        for (int i = 0; i < enemies.Count; i++)
                        {
                            AIActor actor = enemies[i];
                            if (actor == null || !actor.IsNormalEnemy) continue;
                            if (Vector2.Distance(origin, actor.CenterPosition) <= prefab.EffectRadius)
                            {
                                actor.ApplyEffect(prefab.CharmEffect);
                                if (prefab.OnTargetEffectVFX != null)
                                {
                                    SpawnManager.SpawnVFX(prefab.OnTargetEffectVFX, actor.CenterPosition, Quaternion.identity, false);
                                }
                            }
                        }
                    }
                }
                List<BaseShopController> shops = StaticReferenceManager.AllShops;
                if (shops != null)
                {
                    for (int j = 0; j < shops.Count; j++)
                    {
                        BaseShopController shop = shops[j];
                        if (shop == null) continue;
                        if (Vector2.Distance(origin, shop.CenterPosition) <= prefab.EffectRadius)
                        {
                            FakeGameActorEffectHandler fakeHandler = shop.GetComponentInChildren<FakeGameActorEffectHandler>();
                            if (fakeHandler != null) fakeHandler.ApplyEffect(prefab.CharmEffect);
                            if (prefab.OnTargetEffectVFX != null)
                            {
                                SpawnManager.SpawnVFX(prefab.OnTargetEffectVFX, shop.CenterPosition, Quaternion.identity, false);
                            }
                        }
                    }
                }
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static void ClientShrinkEnemiesDoEffectPostfix(AffectEnemiesInRoomItem __instance, PlayerController __0)
        {
            ShrinkEnemiesInRoomItem shrink = __instance as ShrinkEnemiesInRoomItem;
            if (shrink == null) return;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            bool hasRoom = __0 != null && __0 == primary && __0.CurrentRoom != null;
            if (MasteryHiddenFloorRules.ShouldSendClientShrinkEnemiesRequest(plugin.IsClient, plugin.sessionStarted, hasRoom))
            {
                plugin.SendEnvironmentTrapRequest(__0.transform, ShrinkEnemiesTrapAction);
            }
        }

        private static bool ApplyShrinkEnemiesTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (!MatchesHostTrapAction(__instance, direction, ShrinkEnemiesTrapAction)) return true;
            Peer remote;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (__instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter
                || gm == null || gm.Dungeon == null || gm.Dungeon.data == null)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            ShrinkEnemiesInRoomItem prefab = ResolveShrinkEnemiesPrefab();
            RoomHandler room = RemoteRoomAt(remote, gm.Dungeon);
            if (prefab != null && room != null)
            {
                List<AIActor> enemies = room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
                if (enemies != null)
                {
                    for (int i = 0; i < enemies.Count; i++)
                    {
                        AIActor actor = enemies[i];
                        if (actor == null || actor.healthHaver == null) continue;
                        if (!prefab.AffectsBosses && actor.healthHaver.IsBoss) continue;
                        actor.StartCoroutine(HostShrinkEnemyRoutine(actor, prefab));
                    }
                }
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static System.Collections.IEnumerator HostShrinkEnemyRoutine(AIActor target, ShrinkEnemiesInRoomItem prefab)
        {
            if (target == null || prefab == null) yield break;
            Vector2 startScale = target.EnemyScale;
            int cachedLayer = target.gameObject.layer;
            int cachedOutlineLayer = cachedLayer;
            bool depixelate = prefab.DepixelatesTargets;
            if (depixelate)
            {
                int unpix = LayerMask.NameToLayer("Unpixelated");
                target.gameObject.layer = unpix;
                if (target.sprite != null) cachedOutlineLayer = SpriteOutlineManager.ChangeOutlineLayer(target.sprite, unpix);
            }
            target.ClearPath();
            DazedBehavior db = new DazedBehavior
            {
                PointReachedPauseTime = 0.5f,
                PathInterval = 0.5f
            };
            bool modifiedWeight = target.knockbackDoer != null;
            if (modifiedWeight) target.knockbackDoer.weight /= 3f;
            bool modifiedDmg = target.healthHaver != null;
            if (modifiedDmg) target.healthHaver.AllDamageMultiplier *= prefab.DamageMultiplier;
            if (target.behaviorSpeculator != null)
            {
                target.behaviorSpeculator.OverrideBehaviors.Insert(0, db);
                target.behaviorSpeculator.RefreshBehaviors();
            }
            float elapsed = 0f;
            while (target != null && elapsed < prefab.ShrinkTime)
            {
                elapsed += target.LocalDeltaTime;
                target.EnemyScale = Vector2.Lerp(startScale, prefab.TargetScale, elapsed / prefab.ShrinkTime);
                yield return null;
            }
            elapsed = 0f;
            while (target != null && elapsed < prefab.HoldTime)
            {
                elapsed += target.LocalDeltaTime;
                yield return null;
            }
            elapsed = 0f;
            while (target != null && elapsed < prefab.RegrowTime)
            {
                elapsed += target.LocalDeltaTime;
                target.EnemyScale = Vector2.Lerp(prefab.TargetScale, startScale, elapsed / prefab.RegrowTime);
                yield return null;
            }
            if (target != null)
            {
                if (modifiedWeight && target.knockbackDoer != null) target.knockbackDoer.weight *= 3f;
                if (modifiedDmg && target.healthHaver != null) target.healthHaver.AllDamageMultiplier /= prefab.DamageMultiplier;
                if (target.behaviorSpeculator != null)
                {
                    target.behaviorSpeculator.OverrideBehaviors.Remove(db);
                    target.behaviorSpeculator.RefreshBehaviors();
                }
                if (depixelate)
                {
                    target.gameObject.layer = cachedLayer;
                    if (target.sprite != null) SpriteOutlineManager.ChangeOutlineLayer(target.sprite, cachedOutlineLayer);
                }
            }
        }

        private static void ClientSpawnObjectCanBeUsedPostfix(
            SpawnObjectPlayerItem __instance, PlayerController __0, ref bool __result)
        {
            if (__result || __instance == null || __0 == null) return;
            EtgMultiplayerPlugin plugin = Instance;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (plugin == null || __0 != primary || __0.CurrentRoom == null) return;
            bool blockedByCigs = __instance.IsCigarettes && __0.healthHaver != null && !__0.healthHaver.IsVulnerable;
            if (MasteryHiddenFloorRules.ShouldAllowClientSpawnObjectWithEnemiesUse(
                plugin.IsClient, plugin.sessionStarted, __instance.RequireEnemiesInRoom,
                blockedByCigs, plugin.HasClientReplicaInRoom(__0.CurrentRoom)))
            {
                __result = true;
            }
        }

        private static void ClientActiveSummonCanBeUsedPostfix(
            ActiveSummonItem __instance, PlayerController __0, ref bool __result)
        {
            if (__result || __instance == null || __0 == null) return;
            EtgMultiplayerPlugin plugin = Instance;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (plugin == null || __0 != primary || __0.CurrentRoom == null) return;
            if (MasteryHiddenFloorRules.ShouldAllowClientActiveSummonUse(
                plugin.IsClient, plugin.sessionStarted, plugin.HasClientRoomClearReplicaInRoom(__0.CurrentRoom)))
            {
                __result = true;
            }
        }

        private static bool ClientActiveSummonHandleLifespanPrefix(
            ActiveSummonItem __instance, GameObject __0, PlayerController __1, ref System.Collections.IEnumerator __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (plugin == null || !plugin.IsClient || !plugin.sessionStarted || __instance == null || __1 == null || __1 != primary)
            {
                return true;
            }
            __result = plugin.ClientActiveSummonLifespanRoutine(__instance, __0, __1);
            return false;
        }

        private System.Collections.IEnumerator ClientActiveSummonLifespanRoutine(
            ActiveSummonItem item, GameObject targetCompanion, PlayerController owner)
        {
            if (item == null) yield break;
            if (PlayerItemIsCurrentlyActiveField != null) PlayerItemIsCurrentlyActiveField.SetValue(item, true);
            if (PlayerItemActiveDurationField != null) PlayerItemActiveDurationField.SetValue(item, item.Lifespan);
            if (PlayerItemActiveElapsedField != null) PlayerItemActiveElapsedField.SetValue(item, 0f);
            float elapsed = 0f;
            while (MasteryHiddenFloorRules.ShouldContinueClientActiveSummonLifespan(
                owner != null && owner.CurrentRoom != null,
                owner != null && owner.CurrentRoom != null && HasClientRoomClearReplicaInRoom(owner.CurrentRoom),
                elapsed, item.Lifespan))
            {
                elapsed += BraveTime.DeltaTime;
                if (PlayerItemActiveElapsedField != null) PlayerItemActiveElapsedField.SetValue(item, elapsed);
                yield return null;
            }
            if (PlayerItemIsCurrentlyActiveField != null) PlayerItemIsCurrentlyActiveField.SetValue(item, false);
            GameObject extant = ActiveSummonExtantCompanionField != null
                ? ActiveSummonExtantCompanionField.GetValue(item) as GameObject : null;
            if (extant == targetCompanion && ActiveSummonDestroyCompanionMethod != null)
            {
                ActiveSummonDestroyCompanionMethod.Invoke(item, null);
            }
        }

        private static void ClientCardboardBoxCanAnyBossSeePostfix(
            CardboardBoxItem __instance, PlayerController __0, ref bool __result)
        {
            if (__result || __0 == null || __0.CurrentRoom == null) return;
            EtgMultiplayerPlugin plugin = Instance;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (plugin == null || !plugin.IsClient || !plugin.sessionStarted || __0 != primary) return;
            List<AIActor> targets = plugin.PlayerReplicaRoomTargets(__0.CurrentRoom, plugin.clientItemReplicaTargets);
            Vector2 playerCenter = __0.CenterPosition;
            int visibilityMask = CollisionMask.StandardEnemyVisibilityMask;
            for (int i = 0; i < targets.Count; i++)
            {
                AIActor boss = targets[i];
                if (boss == null || boss.specRigidbody == null || boss.healthHaver == null
                    || !boss.healthHaver.IsBoss || boss.healthHaver.IsDead)
                {
                    continue;
                }
                Vector2 bossCenter = boss.specRigidbody.UnitCenter;
                Vector2 delta = playerCenter - bossCenter;
                RaycastResult rayResult;
                bool hit = PhysicsEngine.Instance.Raycast(bossCenter, delta, delta.magnitude, out rayResult,
                    true, true, visibilityMask, null, false, null, boss.specRigidbody);
                bool seen = hit && rayResult.SpeculativeRigidbody != null && rayResult.SpeculativeRigidbody.gameObject == __0.gameObject;
                RaycastResult.Pool.Free(ref rayResult);
                if (MasteryHiddenFloorRules.ShouldOverrideClientCardboardBossSight(
                    plugin.IsClient, plugin.sessionStarted, __result, seen))
                {
                    __result = true;
                    return;
                }
            }
        }

        private static void ClientWingsUpdatePostfix(WingsItem __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.IsClient || !plugin.sessionStarted || __instance == null
                || !__instance.IsCatThrone || __instance.CatCharmEffect == null
                || __instance.CatThroneCharmGuids == null || __instance.CatThroneCharmGuids.Count == 0)
            {
                return;
            }
            PlayerController owner = __instance.Owner;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (owner == null || owner != primary || owner.CurrentRoom == null
                || !owner.HasActiveBonusSynergy(CustomSynergyType.TRUE_CAT_KING))
            {
                return;
            }
            float now = Time.unscaledTime;
            if (now - plugin.clientCatThroneLastSentAt < 0.5f) return;
            List<AIActor> targets = plugin.PlayerReplicaRoomTargets(owner.CurrentRoom, plugin.clientItemReplicaTargets);
            bool hasCandidate = false;
            string charmId = __instance.CatCharmEffect.effectIdentifier;
            for (int i = 0; i < targets.Count; i++)
            {
                AIActor actor = targets[i];
                if (actor == null || actor.healthHaver == null || actor.healthHaver.IsDead) continue;
                if (!__instance.CatThroneCharmGuids.Contains(actor.EnemyGuid)) continue;
                if (actor.GetEffect(charmId) != null) continue;
                hasCandidate = true;
                break;
            }
            if (MasteryHiddenFloorRules.ShouldSendClientCatThroneCharmRequest(
                plugin.IsClient, plugin.sessionStarted, __instance.IsCatThrone,
                true, hasCandidate, now - plugin.clientCatThroneLastSentAt, 0.5f))
            {
                plugin.clientCatThroneLastSentAt = now;
                plugin.SendEnvironmentTrapRequest(owner.transform, CatThroneCharmTrapAction);
            }
        }

        private static bool ApplyCatThroneCharmTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (!MatchesHostTrapAction(__instance, direction, CatThroneCharmTrapAction)) return true;
            Peer remote;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (__instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter
                || gm == null || gm.Dungeon == null || gm.Dungeon.data == null)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            WingsItem prefab = ResolveCatThronePrefab();
            RoomHandler room = RemoteRoomAt(remote, gm.Dungeon);
            if (prefab != null && prefab.CatCharmEffect != null && prefab.CatThroneCharmGuids != null && room != null)
            {
                List<AIActor> enemies = room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
                if (enemies != null)
                {
                    string charmId = prefab.CatCharmEffect.effectIdentifier;
                    for (int i = 0; i < enemies.Count; i++)
                    {
                        AIActor actor = enemies[i];
                        if (actor == null || !prefab.CatThroneCharmGuids.Contains(actor.EnemyGuid)) continue;
                        if (actor.GetEffect(charmId) != null) continue;
                        actor.ApplyEffect(prefab.CatCharmEffect);
                    }
                }
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static void ClientGrappleImpactedRigidbodyPostfix(GrappleModule __instance, CollisionData __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.IsClient || !plugin.sessionStarted || __instance == null
                || __0 == null || __0.OtherRigidbody == null || __0.OtherRigidbody.aiActor == null)
            {
                return;
            }
            PlayerController lastUser = GrappleModuleLastUserField != null
                ? GrappleModuleLastUserField.GetValue(__instance) as PlayerController : null;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            bool isLocal = lastUser != null && lastUser == primary;
            AIActor actor = __0.OtherRigidbody.aiActor;
            if (actor.healthHaver == null) return;
            int enemyId = 0;
            EnemyState enemy;
            if (plugin.TryFindEnemy(actor.healthHaver, out enemyId, out enemy) && enemy.floor != plugin.myFloor) enemyId = 0;
            if (MasteryHiddenFloorRules.ShouldSendClientGrappleHitEnemyRequest(
                plugin.IsClient, plugin.sessionStarted, isLocal, enemyId))
            {
                // Both GrapplingHookItem.InitializeModule and TrackInputDirectionalPad.Awake
                // bind the module to the actual pickup's gameObject.
                int wire = -1;
                if (__instance.sourceGameObject != null)
                {
                    PickupObject item = __instance.sourceGameObject.GetComponent<PickupObject>();
                    wire = item != null ? plugin.EnvironmentWirePickupId(item.PickupObjectId) : -1;
                    if (wire < 0) return;
                }
                plugin.SendCustomEnvironmentTrapRequest(enemyId, actor.CenterPosition, GrappleHitEnemyTrapAction, wire);
            }
        }

        private static bool ApplyGrappleHitEnemyTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction, byte[] packet)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsGrappleHitEnemyTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, GrappleHitEnemyTrapAction, id))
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
            int wire = BitConverter.ToInt32(packet, 32);
            float damage = 10f, kbForce = 10f; // Legacy module with no pickup source.
            if (wire != -1)
            {
                PickupObject item = __instance.EnvironmentPickupPrefab(wire);
                GrapplingHookItem hook = item as GrapplingHookItem;
                if (hook != null)
                {
                    damage = hook.DamageToEnemies;
                    kbForce = hook.EnemyKnockbackForce;
                }
                else
                {
                    TrackInputDirectionalPad pad = item is Gun ? item.GetComponent<TrackInputDirectionalPad>() : null;
                    if (pad == null || pad.grappleModule == null)
                    {
                        __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                        return false;
                    }
                    damage = pad.grappleModule.DamageToEnemies;
                    kbForce = pad.grappleModule.EnemyKnockbackForce;
                }
            }
            Vector2 dir = (enemy.actor.CenterPosition - (Vector2)remote.netPos).normalized;
            int prevSlot = __instance.BeginEffectAttributionScope(slot);
            try
            {
                enemy.actor.healthHaver.ApplyDamage(damage, dir, "Grapple");
                if (enemy.actor.knockbackDoer != null) enemy.actor.knockbackDoer.ApplyKnockback(dir, kbForce);
                if (enemy.actor.behaviorSpeculator != null) enemy.actor.behaviorSpeculator.Stun(3f);
            }
            finally
            {
                __instance.EndEffectAttributionScope(prevSlot);
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static bool ClientTargetedTransmogrifyPrefix(TargetedAttackPlayerItem __instance, PlayerController __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (__instance == null || plugin == null || !plugin.IsClient || !plugin.sessionStarted) return true;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            bool isLocal = __0 != null && __0 == primary;
            tk2dBaseSprite reticle = TargetedAttackReticleField != null
                ? TargetedAttackReticleField.GetValue(__instance) as tk2dBaseSprite : null;
            if (isLocal) ActiveAimReticlePostfix(__instance, __0, reticle);
            if (MasteryHiddenFloorRules.ShouldSendClientTargetedTransmogrifyRequest(
                plugin.IsClient, plugin.sessionStarted, isLocal, __instance.TransmogrifySurvivors,
                !string.IsNullOrEmpty(__instance.TransmogrifyTargetGuid), reticle != null, __instance.PickupObjectId))
            {
                plugin.SendCustomEnvironmentTrapRequest(
                    __instance.PickupObjectId, reticle.WorldCenter, TargetedTransmogrifyTrapAction);
            }
            return true;
        }

        private static bool ApplyTargetedTransmogrifyTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsTargetedTransmogrifyTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, TargetedTransmogrifyTrapAction, id))
            {
                return true;
            }
            Peer remote;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (__instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter
                || ((Vector2)remote.netPos - position).sqrMagnitude > 4096f
                || gm == null || gm.Dungeon == null || gm.Dungeon.data == null)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            TargetedAttackPlayerItem prefab = __instance.EnvironmentPickupPrefab(id) as TargetedAttackPlayerItem;
            RoomHandler room = RemoteRoomAt(remote, gm.Dungeon);
            if (prefab != null && prefab.TransmogrifySurvivors && !string.IsNullOrEmpty(prefab.TransmogrifyTargetGuid) && room != null)
            {
                AIActor transmogPrefab = EnemyDatabase.GetOrLoadByGuid(prefab.TransmogrifyTargetGuid);
                List<AIActor> enemies = room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
                if (transmogPrefab != null && enemies != null)
                {
                    for (int i = 0; i < enemies.Count; i++)
                    {
                        AIActor actor = enemies[i];
                        if (actor != null && actor.HasBeenEngaged && actor.healthHaver != null && actor.IsNormalEnemy
                            && !actor.healthHaver.IsDead && !actor.healthHaver.IsBoss && !actor.IsTransmogrified
                            && UnityEngine.Random.value < prefab.TransmogrifyChance
                            && Vector2.Distance(actor.CenterPosition, position) < prefab.TransmogrifyRadius)
                        {
                            actor.Transmogrify(transmogPrefab, null);
                        }
                    }
                }
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private System.Collections.IEnumerator HostPuzzleBoxTimedKillRoutine(AIActor targetActor)
        {
            yield return new WaitForSeconds(60f);
            if (targetActor != null && targetActor.healthHaver != null && targetActor.healthHaver.IsAlive)
            {
                LogBoth("PUZZLE-ERASE floor=" + hostFloorCounter + " native=" + targetActor.healthHaver.GetInstanceID()
                    + " guid=" + targetActor.EnemyGuid + " room=" + RoomLedgerKey(targetActor.healthHaver));
                targetActor.EraseFromExistence();
            }
        }

        private static bool ClientPuzzleBoxCheckRitualPrefix(PuzzleBoxItem __instance, PlayerController __0, bool __1)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.IsClient || !plugin.sessionStarted || __instance == null) return true;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            bool isLocal = __0 != null && __0 == primary;
            bool hasRoom = isLocal && __0.CurrentRoom != null;
            float roll = UnityEngine.Random.value;
            bool ritual = MasteryHiddenFloorRules.ShouldSendClientPuzzleBoxRitualRequest(
                plugin.IsClient, plugin.sessionStarted, isLocal, hasRoom, __1,
                __instance.ShouldUseRitualEveryUse, roll, __instance.DemonicRitualChance, __instance.PickupObjectId);
            if (hasRoom)
                plugin.LogBoth("PUZZLE-USE floor=" + plugin.myFloor + " slot=" + plugin.mySlot
                    + " room=" + __0.CurrentRoom.GetRoomName() + " open=" + __1 + " ritual=" + ritual);
            if (ritual)
            {
                plugin.SendCustomEnvironmentTrapRequest(
                    __instance.PickupObjectId, __0.CenterPosition, PuzzleBoxRitualTrapAction);
            }
            return false;
        }

        private static bool ApplyPuzzleBoxRitualTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsPuzzleBoxRitualTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, PuzzleBoxRitualTrapAction, id))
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
            PuzzleBoxItem prefab = __instance.EnvironmentPickupPrefab(id) as PuzzleBoxItem;
            RoomHandler room = RemoteRoomAt(remote, gm.Dungeon);
            if (prefab != null && room != null)
            {
                bool wasUnsealed = !room.IsSealed;
                IntVector2 targetCenter = ((Vector2)remote.netPos).ToIntVector2(VectorConversions.Floor);
                FloodFillUtility.PreprocessContiguousCells(room, targetCenter);
                int spawnedCount = 0;
                float draw = UnityEngine.Random.Range(2f, prefab.MaxEnemiesToSpawn);
                for (int i = 0; i < draw; i++)
                {
                    string guid = prefab.DevilEnemyGuid;
                    if (prefab.AdditionalEnemyGuids != null && prefab.AdditionalEnemyGuids.Length > 0)
                    {
                        int pick = UnityEngine.Random.Range(-1, prefab.AdditionalEnemyGuids.Length);
                        if (pick >= 0) guid = prefab.AdditionalEnemyGuids[pick];
                    }
                    AIActor enemyPrefab = EnemyDatabase.GetOrLoadByGuid(guid);
                    if (enemyPrefab == null) continue;
                    bool checkContiguous = true;
                    Pathfinding.CellValidator cellValidator = delegate(IntVector2 c)
                    {
                        if (checkContiguous && !FloodFillUtility.WasFilled(c)) return false;
                        for (int k = 0; k < enemyPrefab.Clearance.x; k++)
                        {
                            for (int l = 0; l < enemyPrefab.Clearance.y; l++)
                            {
                                if (gm.Dungeon.data.isTopWall(c.x + k, c.y + l)) return false;
                                float dist = IntVector2.Distance(targetCenter, c.x + k, c.y + l);
                                if (dist < 4f || dist > 20f) return false;
                            }
                        }
                        return true;
                    };
                    IntVector2? cell = room.GetRandomAvailableCell(
                        enemyPrefab.Clearance, enemyPrefab.PathableTiles, false, cellValidator);
                    if (!cell.HasValue)
                    {
                        checkContiguous = false;
                        cell = room.GetRandomAvailableCell(
                            enemyPrefab.Clearance, enemyPrefab.PathableTiles, false, cellValidator);
                    }
                    if (cell.HasValue)
                    {
                        AIActor spawned = AIActor.Spawn(enemyPrefab, cell.Value, room, true);
                        if (spawned != null)
                        {
                            spawned.StartCoroutine(__instance.HostPuzzleBoxTimedKillRoutine(spawned));
                            __instance.LogBoth("PUZZLE-SPAWN floor=" + __instance.hostFloorCounter + " slot=" + slot
                                + " txn=" + txn + " room=" + room.GetRoomName() + " guid=" + spawned.EnemyGuid
                                + " native=" + spawned.healthHaver.GetInstanceID());
                            spawnedCount++;
                            spawned.HandleReinforcementFallIntoRoom();
                        }
                    }
                }
                if (spawnedCount > 0)
                {
                    if (room.area != null && room.area.runtimePrototypeData != null && room.area.runtimePrototypeData.roomEvents != null)
                    {
                        bool hasUnseal = false;
                        for (int j = 0; j < room.area.runtimePrototypeData.roomEvents.Count; j++)
                        {
                            RoomEventDefinition ev = room.area.runtimePrototypeData.roomEvents[j];
                            if (ev.condition == RoomEventTriggerCondition.ON_ENEMIES_CLEARED
                                && ev.action == RoomEventTriggerAction.UNSEAL_ROOM)
                            {
                                hasUnseal = true;
                                break;
                            }
                        }
                        if (!hasUnseal)
                        {
                            room.area.runtimePrototypeData.roomEvents.Add(new RoomEventDefinition(
                                RoomEventTriggerCondition.ON_ENEMIES_CLEARED, RoomEventTriggerAction.UNSEAL_ROOM));
                        }
                    }
                    if (wasUnsealed) room.PreventStandardRoomReward = true;
                    room.SealRoom();
                }
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static readonly MethodInfo RadialSlowProcessCirclePassMethod =
            AccessTools.Method(typeof(RadialSlowInterface), "ProcessCirclePass", new Type[] { typeof(Vector2) });
        private static readonly MethodInfo RadialSlowProcessEnsepiaMethod =
            AccessTools.Method(typeof(RadialSlowInterface), "ProcessEnsepia", Type.EmptyTypes);
        private uint radialSlowVisualRevision;
        private CompatProjectileImpactVfxRules.EventWindow radialSlowVisualEvents;

        private void ReceiveRadialSlowVisualTrap(byte[] packet, uint revision)
        {
            // @8 encodes the effect profile. Only the host revision identifies a cast.
            if (!sessionStarted || ClientRecoveryEnvironmentHeld() || !radialSlowVisualEvents.TryMark(revision)) return;
            if (!EnvironmentReplayAllowed() || !TryReplayEnvironmentState(packet))
            {
                // Environment object IDs are positive. Reserve negative queue keys for these events.
                int key = unchecked((int)revision) | int.MinValue;
                DeferEnvironmentReplay(key, packet, readyForUpdate: true);
            }
        }

        private void PublishRadialSlowVisualTrap(int packed, Vector2 center)
        {
            if (IsClient || !hosting || !sessionStarted || packed <= 0 || !IsFinite(center.x) || !IsFinite(center.y))
                return;
            radialSlowVisualRevision++;
            if (radialSlowVisualRevision == 0) radialSlowVisualRevision = 1;
            EnvironmentState state = new EnvironmentState
            {
                id = packed,
                kind = EnvironmentTrap,
                position = center,
                switchDirection = RadialSlowInterfaceTrapAction,
                revision = radialSlowVisualRevision
            };
            PublishEnvironmentState(state, EnvironmentTriggered, RadialSlowInterfaceTrapAction);
        }

        private bool PlayRadialSlowVisualEffects(Vector2 center, float inTime, float holdTime, float outTime,
            float radius, bool doesCirclePass, bool doesSepia)
        {
            if (!Pixelator.HasInstance || Pixelator.Instance == null) return false;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (primary == null) return false;
            if (((Vector2)primary.CenterPosition - center).sqrMagnitude > 4096f) return true;
            RadialSlowInterface visual = new RadialSlowInterface
            {
                RadialSlowInTime = inTime,
                RadialSlowHoldTime = holdTime,
                RadialSlowOutTime = outTime,
                EffectRadius = radius,
                DoesCirclePass = doesCirclePass,
                DoesSepia = doesSepia
            };
            if (doesCirclePass && RadialSlowProcessCirclePassMethod != null)
            {
                System.Collections.IEnumerator circleRoutine =
                    RadialSlowProcessCirclePassMethod.Invoke(visual, new object[] { center }) as System.Collections.IEnumerator;
                if (circleRoutine != null) Pixelator.Instance.StartCoroutine(circleRoutine);
            }
            if (doesSepia && RadialSlowProcessEnsepiaMethod != null)
            {
                System.Collections.IEnumerator sepiaRoutine =
                    RadialSlowProcessEnsepiaMethod.Invoke(visual, null) as System.Collections.IEnumerator;
                if (sepiaRoutine != null) Pixelator.Instance.StartCoroutine(sepiaRoutine);
            }
            return true;
        }

        private static bool TryReplayRadialSlowVisualTrapPrefix(EtgMultiplayerPlugin __instance, byte[] packet, ref bool __result)
        {
            if (__instance == null || !__instance.IsClient || !__instance.sessionStarted
                || packet == null || packet.Length < EnvironmentPacketSize
                || packet[24] != EnvironmentTriggered || packet[25] != EnvironmentTrap
                || packet[EnvironmentFlipDirectionOffset] != RadialSlowInterfaceTrapAction)
            {
                return true;
            }
            int packed = BitConverter.ToInt32(packet, 8);
            Vector2 position = new Vector2(BitConverter.ToSingle(packet, 16), BitConverter.ToSingle(packet, 20));
            float inTime, holdTime, outTime, timeModifier, radius;
            bool updatesForNewEnemies, doesCirclePass, doesSepia;
            if (IsFinite(position.x) && IsFinite(position.y)
                && MasteryHiddenFloorRules.TryUnpackRadialSlowParams(packed, out inTime, out holdTime, out outTime,
                    out timeModifier, out radius, out updatesForNewEnemies, out doesCirclePass, out doesSepia)
                && (doesCirclePass || doesSepia))
            {
                // ClientItemAuthorityPrefix suppressed the client's native pass, including for the shooter.
                __result = __instance.PlayRadialSlowVisualEffects(position, inTime, holdTime, outTime,
                    radius, doesCirclePass, doesSepia);
            }
            else __result = true;
            return false;
        }

        private static void ClientRadialSlowInterfacePostfix(RadialSlowInterface __instance, Vector2 __0, RoomHandler __1)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null || !IsFinite(__0.x) || !IsFinite(__0.y)) return;
            int packed = MasteryHiddenFloorRules.PackRadialSlowParams(
                __instance.RadialSlowInTime,
                __instance.RadialSlowHoldTime,
                __instance.RadialSlowOutTime,
                __instance.RadialSlowTimeModifier,
                __instance.EffectRadius,
                __instance.UpdatesForNewEnemies,
                __instance.DoesCirclePass,
                __instance.DoesSepia);
            if (!plugin.IsClient)
            {
                if (plugin.hosting && plugin.sessionStarted && !plugin.environmentState.replayingTrap
                    && (__instance.DoesCirclePass || __instance.DoesSepia))
                {
                    plugin.PublishRadialSlowVisualTrap(packed, __0);
                }
                return;
            }
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            bool withinRange = primary != null
                && (primary.CurrentRoom == __1
                    || ((Vector2)primary.CenterPosition - __0).sqrMagnitude <= 4096f);
            if (!MasteryHiddenFloorRules.ShouldSendClientRadialSlowRequest(
                plugin.IsClient, plugin.sessionStarted, plugin.environmentState.replayingTrap, __1 != null, withinRange))
            {
                return;
            }
            plugin.SendCustomEnvironmentTrapRequest(packed, __0, RadialSlowInterfaceTrapAction);
        }

        private System.Collections.IEnumerator RadialSlowZoneProgram(AIActor actor, Vector2 center,
            float radius, float inTime, float holdTime, float outTime, float modifier, float elapsed)
        {
            float total = inTime + holdTime + outTime;
            float sqrRadius = radius * radius;
            while (elapsed < total && hosting && !IsClient && sessionStarted && SlowTargetAlive(actor) && !actor.IsGone)
            {
                elapsed += BraveTime.DeltaTime;
                float scale = modifier;
                if ((actor.CenterPosition - center).sqrMagnitude > sqrRadius) scale = 1f;
                else if (elapsed < inTime) scale = Mathf.Lerp(1f, modifier, elapsed / inTime);
                else if (outTime > 0f && elapsed > inTime + holdTime)
                    scale = Mathf.Lerp(modifier, 1f, (elapsed - inTime - holdTime) / outTime);
                actor.LocalTimeScale = scale;
                yield return null;
            }
            // ComposeRadialSlow removes just this contribution on exit.
        }

        private System.Collections.IEnumerator HostRadialSlowNewEnemiesRoutine(
            RoomHandler targetRoom,
            Vector2 center,
            float radius,
            float inTime,
            float holdTime,
            float outTime,
            float timeModifier)
        {
            float totalDuration = inTime + holdTime + outTime;
            if (targetRoom == null || totalDuration <= 0f) yield break;
            float elapsed = 0f;
            Action<AIActor> enemyAdded = delegate(AIActor actor)
            {
                if (!hosting || IsClient || !sessionStarted || actor == null || !actor.IsNormalEnemy
                    || actor.healthHaver == null || actor.healthHaver.IsDead || actor.IsGone)
                {
                    return;
                }
                StartCoroutine(RadialSlowCompositionHelper.ComposeRadialSlow(actor, RadialSlowZoneProgram(actor, center, radius,
                    inTime, holdTime, outTime, timeModifier, elapsed)));
            };
            targetRoom.OnEnemyRegistered = (Action<AIActor>)Delegate.Combine(targetRoom.OnEnemyRegistered, enemyAdded);
            try
            {
                while (elapsed < totalDuration && hosting && !IsClient && sessionStarted
                    && GameManager.HasInstance && GameManager.Instance.Dungeon != null)
                {
                    elapsed += BraveTime.DeltaTime;
                    yield return null;
                }
            }
            finally
            {
                targetRoom.OnEnemyRegistered = (Action<AIActor>)Delegate.Remove(targetRoom.OnEnemyRegistered, enemyAdded);
            }
        }

        private static bool ApplyRadialSlowInterfaceTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsRadialSlowInterfaceTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, RadialSlowInterfaceTrapAction, id))
            {
                return true;
            }
            Peer remote;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (__instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter
                || ((Vector2)remote.netPos - position).sqrMagnitude > 4096f
                || gm == null || gm.Dungeon == null || gm.Dungeon.data == null)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            float inTime;
            float holdTime;
            float outTime;
            float timeModifier;
            float radius;
            bool updatesForNewEnemies;
            bool doesCirclePass;
            bool doesSepia;
            if (!MasteryHiddenFloorRules.TryUnpackRadialSlowParams(
                id, out inTime, out holdTime, out outTime, out timeModifier, out radius,
                out updatesForNewEnemies, out doesCirclePass, out doesSepia))
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            RoomHandler room = gm.Dungeon.data.GetAbsoluteRoomFromPosition(
                position.ToIntVector2(VectorConversions.Floor)) ?? RemoteRoomAt(remote, gm.Dungeon);
            if (room != null)
            {
                List<AIActor> enemies = room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
                if (enemies != null)
                {
                    for (int i = 0; i < enemies.Count; i++)
                    {
                        AIActor actor = enemies[i];
                        if (actor == null || !actor.IsNormalEnemy || actor.healthHaver == null
                            || actor.healthHaver.IsDead || actor.IsGone)
                        {
                            continue;
                        }
                        __instance.StartCoroutine(RadialSlowCompositionHelper.ComposeRadialSlow(actor,
                            __instance.RadialSlowZoneProgram(actor, position, radius,
                                inTime, holdTime, outTime, timeModifier, 0f)));
                    }
                }
                if (updatesForNewEnemies && inTime + holdTime + outTime > 0f)
                {
                    __instance.StartCoroutine(__instance.HostRadialSlowNewEnemiesRoutine(
                        room, position, radius, inTime, holdTime, outTime, timeModifier));
                }
            }
            if (doesCirclePass || doesSepia)
            {
                __instance.PlayRadialSlowVisualEffects(position, inTime, holdTime, outTime,
                    radius, doesCirclePass, doesSepia);
                __instance.PublishRadialSlowVisualTrap(id, position);
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }
    }
}
