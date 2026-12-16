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
        private static readonly FieldInfo RemoteMineExtantEffectField =
            AccessTools.Field(typeof(RemoteMineItem), "m_extantEffect");

        private const byte ProximityMineSpawnTrapAction = 0xE1;

        private const byte RemoteMineDetonateTrapAction = 0xE0;

        private const byte DecoySpawnTrapAction = 0xDF;

        private const byte RelodestoneStartTrapAction = 0xDA;

        private const byte RelodestoneStopTrapAction = 0xD9;

        private const byte FortuneFavorTrapAction = 0xD8;

        private readonly Dictionary<int, int> hostRelodestoneTokens = new Dictionary<int, int>();

        private readonly Dictionary<int, int> hostFortuneFavorTokens = new Dictionary<int, int>();

        private static bool ClientMineOrDecoyAuthorityPrefix()
        {
            EtgMultiplayerPlugin plugin = Instance;
            return plugin == null || !plugin.IsClient || !plugin.sessionStarted;
        }

        private static bool ClientMineOrDecoyStartPrefix(ref System.Collections.IEnumerator __result)
        {
            if (ClientMineOrDecoyAuthorityPrefix()) return true;
            __result = EmptyItemRoutine();
            return false;
        }

        private System.Collections.IEnumerator SendClientMineWhenLandedRoutine(GameObject spawned, int pickupId)
        {
            yield return new WaitForSeconds(0.25f);
            if (spawned == null) yield break;
            if (IsClient && sessionStarted)
                SendCustomEnvironmentTrapRequest(pickupId, spawned.transform.position.XY(), ProximityMineSpawnTrapAction);
            UnityEngine.Object.Destroy(spawned);
        }

        private static void ClientSpawnObjectMineOrDecoyPostfix(SpawnObjectPlayerItem __instance, PlayerController __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.IsClient || !plugin.sessionStarted || __instance == null) return;
            GameObject spawned = __instance.spawnedPlayerObject;
            if (spawned == null) return;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            bool isLocal = __0 != null && __0 == primary;
            if (!isLocal) return;
            if (__instance.PickupObjectId == 432 && spawned.GetComponent<ThrownGoopItem>() != null
                && spawned.GetComponent<ClientBeeJar>() == null)
                spawned.AddComponent<ClientBeeJar>();
            if (spawned.GetComponent<ProximityMine>() != null)
            {
                if (MasteryHiddenFloorRules.ShouldSendClientProximityMineSpawnRequest(
                    plugin.IsClient, plugin.sessionStarted, true, true, __instance.PickupObjectId))
                {
                    if (__instance.tossForce > 0f)
                        plugin.StartCoroutine(plugin.SendClientMineWhenLandedRoutine(spawned, __instance.PickupObjectId));
                    else
                    {
                        plugin.SendCustomEnvironmentTrapRequest(
                            __instance.PickupObjectId, spawned.transform.position.XY(), ProximityMineSpawnTrapAction);
                        UnityEngine.Object.Destroy(spawned);
                    }
                }
            }
            else if (spawned.GetComponent<Decoy>() != null)
            {
                if (MasteryHiddenFloorRules.ShouldSendClientDecoySpawnRequest(
                    plugin.IsClient, plugin.sessionStarted, true, true, __instance.PickupObjectId))
                {
                    plugin.SendCustomEnvironmentTrapRequest(
                        __instance.PickupObjectId, spawned.transform.position.XY(), DecoySpawnTrapAction);
                    UnityEngine.Object.Destroy(spawned);
                }
            }
        }

        private static bool ApplyProximityMineSpawnTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsProximityMineSpawnTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, ProximityMineSpawnTrapAction, id))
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
            SpawnObjectPlayerItem spawnPrefab = __instance.EnvironmentPickupPrefab(id) as SpawnObjectPlayerItem;
            GameObject objPrefab = null;
            if (spawnPrefab != null)
            {
                if (spawnPrefab.objectToSpawn != null && spawnPrefab.objectToSpawn.GetComponent<ProximityMine>() != null)
                    objPrefab = spawnPrefab.objectToSpawn;
                else if (spawnPrefab.SynergyObjectToSpawn != null
                    && spawnPrefab.SynergyObjectToSpawn.GetComponent<ProximityMine>() != null)
                    objPrefab = spawnPrefab.SynergyObjectToSpawn;
            }
            if (objPrefab != null)
            {
                GameObject obj = UnityEngine.Object.Instantiate(objPrefab, position.ToVector3ZUp(), Quaternion.identity);
                tk2dBaseSprite sprite = obj != null ? obj.GetComponent<tk2dBaseSprite>() : null;
                if (sprite != null) sprite.PlaceAtPositionByAnchor(position.ToVector3ZUp(sprite.transform.position.z),
                    tk2dBaseSprite.Anchor.MiddleCenter);
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static bool ApplyDecoySpawnTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsDecoySpawnTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, DecoySpawnTrapAction, id))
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
            SpawnObjectPlayerItem spawnPrefab = __instance.EnvironmentPickupPrefab(id) as SpawnObjectPlayerItem;
            GameObject decoyPrefab = null;
            if (spawnPrefab != null)
            {
                if (spawnPrefab.objectToSpawn != null && spawnPrefab.objectToSpawn.GetComponent<Decoy>() != null)
                    decoyPrefab = spawnPrefab.objectToSpawn;
                else if (spawnPrefab.SynergyObjectToSpawn != null
                    && spawnPrefab.SynergyObjectToSpawn.GetComponent<Decoy>() != null)
                    decoyPrefab = spawnPrefab.SynergyObjectToSpawn;
            }
            if (decoyPrefab != null)
            {
                GameObject obj = UnityEngine.Object.Instantiate(decoyPrefab, position.ToVector3ZUp(), Quaternion.identity);
                tk2dBaseSprite sprite = obj != null ? obj.GetComponent<tk2dBaseSprite>() : null;
                if (sprite != null) sprite.PlaceAtPositionByAnchor(position.ToVector3ZUp(sprite.transform.position.z),
                    tk2dBaseSprite.Anchor.MiddleCenter);
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static bool ClientRemoteMineDetonatePrefix(RemoteMineItem __instance, PlayerController __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (__instance == null || plugin == null || !plugin.IsClient || !plugin.sessionStarted) return true;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            bool isLocal = __0 != null && __0 == primary;
            RemoteMineController mine = RemoteMineExtantEffectField != null
                ? RemoteMineExtantEffectField.GetValue(__instance) as RemoteMineController : null;
            if (isLocal && mine != null && __instance.PickupObjectId <= 0) return false;
            if (MasteryHiddenFloorRules.ShouldSendClientRemoteMineDetonateRequest(
                plugin.IsClient, plugin.sessionStarted, isLocal, mine != null, __instance.PickupObjectId))
            {
                Vector2 pos = mine.sprite != null ? mine.sprite.WorldCenter : mine.transform.position.XY();
                // Do not fall through to the native detonation on refusal: leave the mine armed for retry.
                if (!plugin.SendCustomEnvironmentTrapRequest(__instance.PickupObjectId, pos, RemoteMineDetonateTrapAction))
                    return false;
                UnityEngine.Object.Destroy(mine.gameObject);
                RemoteMineExtantEffectField.SetValue(__instance, null);
            }
            return true;
        }

        private static bool ApplyRemoteMineDetonateTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsRemoteMineDetonateTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, RemoteMineDetonateTrapAction, id))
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
            RemoteMineItem prefab = __instance.EnvironmentPickupPrefab(id) as RemoteMineItem;
            RemoteMineController ctrl = prefab != null && prefab.objectToSpawn != null
                ? prefab.objectToSpawn.GetComponent<RemoteMineController>() : null;
            if (ctrl != null && ctrl.explosionData != null)
            {
                ExplosionData data = new ExplosionData();
                data.CopyFrom(ctrl.explosionData);
                if (data.damageToPlayer > 0f) data.damageToPlayer = 0f;
                int prevSlot = __instance.applyingEffectAttributionSlot;
                __instance.applyingEffectAttributionSlot = slot;
                try
                {
                    Exploder.Explode(position.ToVector3ZUp(), data, Vector2.zero);
                }
                finally
                {
                    __instance.applyingEffectAttributionSlot = prevSlot;
                }
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static void ClientRelodestoneDoEffectPostfix(RelodestoneItem __instance, PlayerController __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null || !GameManager.HasInstance) return;
            PlayerController primary = GameManager.Instance.PrimaryPlayer;
            bool isLocal = __0 != null && __0 == primary;
            bool isEndTimes = GameManager.Instance.CurrentLevelOverrideState == GameManager.LevelOverrideState.END_TIMES;
            if (!MasteryHiddenFloorRules.ShouldSendClientRelodestoneStartRequest(
                plugin.IsClient, plugin.sessionStarted, isLocal, isEndTimes, __instance.PickupObjectId))
            {
                return;
            }
            plugin.SendCustomEnvironmentTrapRequest(
                __instance.PickupObjectId, __0.CenterPosition, RelodestoneStartTrapAction);
        }

        private static void ClientRelodestoneStopPrefix(RelodestoneItem __instance, PlayerController __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null) return;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            bool isLocal = __0 != null && __0 == primary;
            if (!MasteryHiddenFloorRules.ShouldSendClientRelodestoneStopRequest(
                plugin.IsClient, plugin.sessionStarted, isLocal, __instance.IsCurrentlyActive, __instance.PickupObjectId))
            {
                return;
            }
            plugin.SendCustomEnvironmentTrapRequest(
                1, __0.CenterPosition, RelodestoneStopTrapAction); // Stops the reporting slot's token; no prefab.
        }

        private System.Collections.IEnumerator HostRelodestonePullRoutine(
            int slot,
            int token,
            float duration,
            float effectRadius,
            float gravitationalForce)
        {
            float elapsed = 0f;
            while (elapsed < duration && hosting && !IsClient && sessionStarted && !IsCoopDown(slot))
            {
                int curToken;
                Peer remote;
                if (!hostRelodestoneTokens.TryGetValue(slot, out curToken) || curToken != token
                    || !remotePlayers.TryGetValue(slot, out remote) || remote == null
                    || !remote.hasPos || remote.floor != hostFloorCounter)
                {
                    yield break;
                }
                Vector2 center = remote.netPos;
                System.Collections.ObjectModel.ReadOnlyCollection<Projectile> allProjectiles = StaticReferenceManager.AllProjectiles;
                if (allProjectiles != null)
                {
                    for (int i = allProjectiles.Count - 1; i >= 0; i--)
                    {
                        Projectile projectile = allProjectiles[i];
                        if (projectile == null || projectile.specRigidbody == null) continue;
                        if (projectile.Owner is PlayerController) continue;
                        SpeculativeRigidbody other = projectile.specRigidbody;
                        Vector2 offset = other.UnitCenter - center;
                        float sqrDist = Vector2.SqrMagnitude(offset);
                        if (sqrDist >= effectRadius) continue;
                        if (other.GetComponent<BlackHoleDoer>() != null) continue;
                        ChainLightningModifier chain = projectile.GetComponent<ChainLightningModifier>();
                        if (chain != null) UnityEngine.Object.Destroy(chain);
                        projectile.collidesWithPlayer = false;
                        Vector2 vel = other.Velocity;
                        if (vel == Vector2.zero)
                        {
                            if (!projectile.IsBulletScript) continue;
                            Vector2 toCenter = center - other.UnitCenter;
                            if (toCenter == Vector2.zero)
                                toCenter = new Vector2(UnityEngine.Random.value - 0.5f, UnityEngine.Random.value - 0.5f);
                            vel = toCenter.normalized * 3f;
                        }
                        if (sqrDist < 2f)
                        {
                            projectile.DieInAir();
                            continue;
                        }
                        float dist = Mathf.Sqrt(sqrDist);
                        float falloff = Mathf.Clamp01(1f - dist / effectRadius);
                        float g = gravitationalForce * falloff * falloff;
                        Vector2 accel = (center - other.UnitCenter).normalized * g;
                        float dt = Mathf.Clamp(BraveTime.DeltaTime, 0f, 0.02f);
                        Vector2 nextVel = vel + accel * dt;
                        if (BraveTime.DeltaTime > 0.02f && BraveTime.DeltaTime > 0f)
                        {
                            nextVel *= 0.02f / BraveTime.DeltaTime;
                        }
                        other.Velocity = nextVel;
                        if (projectile.IsBulletScript) projectile.RemoveBulletScriptControl();
                        if (nextVel != Vector2.zero)
                        {
                            projectile.Direction = nextVel.normalized;
                            projectile.Speed = Mathf.Max(3f, nextVel.magnitude);
                            other.Velocity = projectile.Direction * projectile.Speed;
                            if (projectile.shouldRotate && (nextVel.x != 0f || nextVel.y != 0f))
                            {
                                float deg = BraveMathCollege.Atan2Degrees(projectile.Direction);
                                if (!float.IsNaN(deg) && !float.IsInfinity(deg))
                                {
                                    Quaternion rot = Quaternion.Euler(0f, 0f, deg);
                                    if (!float.IsNaN(rot.x) && !float.IsNaN(rot.y))
                                    {
                                        projectile.transform.rotation = rot;
                                    }
                                }
                            }
                        }
                    }
                }
                elapsed += BraveTime.DeltaTime;
                yield return null;
            }
        }

        private static bool ApplyRelodestoneStartTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsRelodestoneStartTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, RelodestoneStartTrapAction, id))
            {
                return true;
            }
            Peer remote;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (__instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter
                || gm == null || gm.Dungeon == null || gm.CurrentLevelOverrideState == GameManager.LevelOverrideState.END_TIMES)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            RelodestoneItem prefab = __instance.EnvironmentPickupPrefab(id) as RelodestoneItem;
            if (prefab == null)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            float duration = prefab.duration > 0f ? prefab.duration : 3f;
            float effectRadius = prefab.EffectRadius > 0f ? prefab.EffectRadius : 10f;
            float force = prefab.GravitationalForce > 0f ? prefab.GravitationalForce : 500f;
            int prevToken = 0;
            __instance.hostRelodestoneTokens.TryGetValue(slot, out prevToken);
            int nextToken = prevToken + 1;
            __instance.hostRelodestoneTokens[slot] = nextToken;
            __instance.StartCoroutine(__instance.HostRelodestonePullRoutine(
                slot, nextToken, duration, effectRadius, force));
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static bool ApplyRelodestoneStopTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsRelodestoneStopTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, RelodestoneStopTrapAction, id))
            {
                return true;
            }
            int prevToken = 0;
            __instance.hostRelodestoneTokens.TryGetValue(slot, out prevToken);
            __instance.hostRelodestoneTokens[slot] = prevToken + 1;
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static void ClientFortuneFavorDoEffectPostfix(FortuneFavorItem __instance, PlayerController __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null) return;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            bool isLocal = __0 != null && __0 == primary;
            if (!MasteryHiddenFloorRules.ShouldSendClientFortuneFavorRequest(
                plugin.IsClient, plugin.sessionStarted, isLocal, __instance.PickupObjectId))
            {
                return;
            }
            plugin.SendCustomEnvironmentTrapRequest(
                __instance.PickupObjectId, __0.CenterPosition, FortuneFavorTrapAction);
        }

        private static Vector2 FortuneProjectileWorldCenter(Projectile p)
        {
            if (p.sprite != null) return p.sprite.WorldCenter;
            if (p.specRigidbody != null) return p.specRigidbody.UnitCenter;
            return p.transform.position.XY();
        }

        private System.Collections.IEnumerator HostFortuneFavorRoutine(
            int slot,
            int token,
            float duration,
            float pushRadius,
            float secondRadius,
            float finalRadius,
            float pushStrength)
        {
            float elapsed = 0f;
            float innerSqr = pushRadius * pushRadius;
            float outerSqr = secondRadius * secondRadius;
            float finalSqr = finalRadius * finalRadius;
            float pushRadians = pushStrength * ((float)Math.PI / 180f);
            List<Projectile> ensnared = new List<Projectile>();
            List<Vector2> initialDirs = new List<Vector2>();
            while (elapsed < duration && hosting && !IsClient && sessionStarted && !IsCoopDown(slot))
            {
                int curToken;
                Peer remote;
                if (!hostFortuneFavorTokens.TryGetValue(slot, out curToken) || curToken != token
                    || !remotePlayers.TryGetValue(slot, out remote) || remote == null
                    || !remote.hasPos || remote.floor != hostFloorCounter)
                {
                    yield break;
                }
                Vector2 playerCenter = remote.netPos;
                System.Collections.ObjectModel.ReadOnlyCollection<Projectile> allProjectiles = StaticReferenceManager.AllProjectiles;
                if (allProjectiles != null)
                {
                    for (int i = 0; i < allProjectiles.Count; i++)
                    {
                        Projectile projectile = allProjectiles[i];
                        if (projectile == null || projectile.Owner is PlayerController) continue;
                        Vector2 pCenter = FortuneProjectileWorldCenter(projectile);
                        float sqr = Vector2.SqrMagnitude(pCenter - playerCenter);
                        if (sqr < innerSqr && !ensnared.Contains(projectile))
                        {
                            projectile.RemoveBulletScriptControl();
                            ensnared.Add(projectile);
                            initialDirs.Add(projectile.Direction);
                        }
                    }
                }
                for (int j = 0; j < ensnared.Count; j++)
                {
                    Projectile p2 = ensnared[j];
                    if (p2 == null || !p2.gameObject.activeInHierarchy)
                    {
                        ensnared.RemoveAt(j);
                        initialDirs.RemoveAt(j);
                        j--;
                        continue;
                    }
                    Vector2 p2Center = FortuneProjectileWorldCenter(p2);
                    Vector2 toPlayer = playerCenter - p2Center;
                    float sqrDist = Vector2.SqrMagnitude(toPlayer);
                    if (sqrDist > finalSqr)
                    {
                        ensnared.RemoveAt(j);
                        initialDirs.RemoveAt(j);
                        j--;
                        continue;
                    }
                    if (sqrDist > outerSqr)
                    {
                        Vector3 rotOut = Vector3.RotateTowards(
                            new Vector3(p2.Direction.x, p2.Direction.y, 0f),
                            new Vector3(initialDirs[j].x, initialDirs[j].y, 0f),
                            pushRadians * BraveTime.DeltaTime * 0.5f,
                            0f);
                        p2.Direction = new Vector2(rotOut.x, rotOut.y).normalized;
                        continue;
                    }
                    Vector2 away = toPlayer * -1f;
                    float mult = (innerSqr > 0f && sqrDist / innerSqr < 0.75f) ? 3f : 1f;
                    Vector2 targetDir = ((away.normalized + initialDirs[j].normalized) * 0.5f).normalized;
                    Vector3 rot = Vector3.RotateTowards(
                        new Vector3(p2.Direction.x, p2.Direction.y, 0f),
                        new Vector3(targetDir.x, targetDir.y, 0f),
                        pushRadians * BraveTime.DeltaTime * mult,
                        0f);
                    p2.Direction = new Vector2(rot.x, rot.y).normalized;
                }
                elapsed += BraveTime.DeltaTime;
                yield return null;
            }
        }

        private static bool ApplyFortuneFavorTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsFortuneFavorTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, FortuneFavorTrapAction, id))
            {
                return true;
            }
            Peer remote;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (__instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter
                || gm == null || gm.Dungeon == null)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            FortuneFavorItem prefab = __instance.EnvironmentPickupPrefab(id) as FortuneFavorItem;
            if (prefab == null)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            float duration = prefab.duration > 0f ? prefab.duration : 5f;
            float pushRadius = prefab.pushRadius > 0f ? prefab.pushRadius : 4f;
            float secondRadius = prefab.secondRadius > 0f ? prefab.secondRadius : 6f;
            float finalRadius = prefab.finalRadius > 0f ? prefab.finalRadius : 8f;
            float pushStrength = prefab.pushStrength > 0f ? prefab.pushStrength : 10f;
            int prevToken = 0;
            __instance.hostFortuneFavorTokens.TryGetValue(slot, out prevToken);
            int nextToken = prevToken + 1;
            __instance.hostFortuneFavorTokens[slot] = nextToken;
            __instance.StartCoroutine(__instance.HostFortuneFavorRoutine(
                slot, nextToken, duration, pushRadius, secondRadius, finalRadius, pushStrength));
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }
    }
}
