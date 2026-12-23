using System;
using System.Collections.Generic;
using System.Reflection;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const float CircleBurstReplaySeconds = 0.5f;

        private sealed class ChallengeCircleTailState
        {
            internal readonly VisualWireScratch<uint> circleLinkIds = new VisualWireScratch<uint>(
                (WireProtocol.MaxInnerPayload - ChallengeCircleWire.HeaderSize) / ChallengeCircleWire.LinkRecordSize);
            internal readonly Dictionary<CircleBurstChallengeModifier, CircleBurstHostWave> circleBurstHostWaves =
                new Dictionary<CircleBurstChallengeModifier, CircleBurstHostWave>();
            internal readonly Dictionary<int, CircleBurstClientWave> circleBurstClientWaves =
                new Dictionary<int, CircleBurstClientWave>();
            internal readonly Dictionary<Projectile, ChainLightningModifier> circleBurstClientLinks =
                new Dictionary<Projectile, ChainLightningModifier>();
            internal readonly HashSet<GameObject> circleBurstTellPrefabs = new HashSet<GameObject>();
            internal readonly List<CircleBurstChallengeModifier> scratchCircleBurstHostDrops =
                new List<CircleBurstChallengeModifier>();
            internal readonly List<int> scratchCircleBurstClientDrops = new List<int>();
            internal uint circleBurstWaveSequence;
        }

        private readonly ChallengeCircleTailState challengeCircleTailState = new ChallengeCircleTailState();

        private sealed class CircleBurstHostWave
        {
            internal CircleBurstChallengeModifier Modifier;
            internal ChallengeRoomGroup Group;
            internal ushort CatalogId;
            internal uint Wave;
            internal bool TellCaptured;
            internal bool TellEnded;
            internal GameObject TellInstance;
            internal Vector3 TellPosition;
            internal Quaternion TellRotation;
            internal float NextTellSendAt;
            internal readonly List<uint> ProjectileIds = new List<uint>();
            internal byte[] LinkPacket;
            internal float NextLinksSendAt;
        }

        private sealed class CircleBurstClientWave
        {
            internal int Room;
            internal uint Generation;
            internal uint Wave;
            internal ushort CatalogId;
            internal bool TellReceived;
            internal bool TellApplied;
            internal bool TellEnded;
            internal Vector3 TellPosition;
            internal Quaternion TellRotation;
            internal GameObject Tell;
            internal bool LinksComplete;
            internal uint[] ProjectileIds;
            internal readonly Dictionary<int, ChainLightningModifier> Links =
                new Dictionary<int, ChainLightningModifier>();
        }

        private static readonly FieldInfo CircleBurstLinkListField =
            AccessTools.Field(typeof(CircleBurstChallengeModifier), "m_clms");

        private void InstallCircleBurstChallengeHooks(Harmony harmony)
        {
            Type hooks = typeof(EtgMultiplayerPlugin);
            harmony.Patch(AccessTools.Method(typeof(SpawnManager), "SpawnVFX",
                    new Type[] { typeof(GameObject), typeof(Vector3), typeof(Quaternion) }),
                postfix: new HarmonyMethod(hooks, "CircleBurstTellSpawned"));
            harmony.Patch(AccessTools.Method(typeof(CircleBurstChallengeModifier), "OnBulletCreated"),
                postfix: new HarmonyMethod(hooks, "CircleBurstBulletCreated"));
            harmony.Patch(AccessTools.Method(typeof(Projectile), "OnDespawned", new Type[0]),
                postfix: new HarmonyMethod(hooks, "CircleBurstProjectileDespawned"));
        }

        public static void CircleBurstTellSpawned(GameObject prefab, Vector3 position, Quaternion rotation,
            GameObject __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || __result == null || !plugin.sessionStarted) return;
            if (!plugin.challengeCircleTailState.circleBurstTellPrefabs.Contains(prefab)) return;
            RoomHandler room = position.GetAbsoluteRoom();
            if (room == null) return;
            ChallengeBinding binding = plugin.CircleBurstTellBinding(prefab, room);
            if (binding == null) return;
            CircleBurstChallengeModifier modifier = (CircleBurstChallengeModifier)binding.Modifier;
            CircleBurstHostWave wave = new CircleBurstHostWave
            {
                Modifier = modifier,
                Group = binding.Group,
                CatalogId = binding.CatalogId,
                Wave = ++plugin.challengeCircleTailState.circleBurstWaveSequence,
                TellCaptured = true,
                TellInstance = __result,
                TellPosition = position,
                TellRotation = rotation
            };
            plugin.challengeCircleTailState.circleBurstHostWaves[modifier] = wave;
            plugin.TryPublishCircleBurstTell(wave);
        }

        public static void CircleBurstBulletCreated(CircleBurstChallengeModifier __instance,
            Brave.BulletScript.Bullet __0, Projectile __1)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.sessionStarted) return;
            ChallengeBinding binding;
            if (!plugin.challengeModifierBindings.TryGetValue(__instance, out binding)
                || !binding.Started || binding.Group.ForceStopped) return;
            AIBulletBank bank = __instance.GetComponent<AIBulletBank>();
            int module = bank.Bullets.IndexOf(bank.GetBullet(string.IsNullOrEmpty(__0.BankName) ? "default" : __0.BankName));
            plugin.RegisterHostProjectile(__1, TrapOwnerFamily, RoomChallengeProjectileKind,
                binding.CatalogId, (byte)module, (byte)binding.Group.Manager.ChallengeMode);
            List<ChainLightningModifier> nativeLinks = (List<ChainLightningModifier>)CircleBurstLinkListField.GetValue(__instance);
            CircleBurstHostWave wave;
            if (!plugin.challengeCircleTailState.circleBurstHostWaves.TryGetValue(__instance, out wave)
                || (wave.ProjectileIds.Count > 0 && nativeLinks.Count == 1))
            {
                wave = new CircleBurstHostWave
                {
                    Modifier = __instance,
                    Group = binding.Group,
                    CatalogId = binding.CatalogId,
                    Wave = ++plugin.challengeCircleTailState.circleBurstWaveSequence,
                    TellEnded = true
                };
                plugin.challengeCircleTailState.circleBurstHostWaves[__instance] = wave;
            }
            wave.ProjectileIds.Add(plugin.projectilesState.hostProjectileIds[__1]);
        }

        public static void CircleBurstProjectileDespawned(Projectile __instance)
        {
            if (Instance != null) Instance.ReleaseCircleBurstProjectile(__instance);
        }

        private ChallengeBinding CircleBurstTellBinding(GameObject prefab, RoomHandler room)
        {
            foreach (ChallengeBinding binding in challengeModifierBindings.Values)
            {
                CircleBurstChallengeModifier modifier = binding.Modifier as CircleBurstChallengeModifier;
                if (modifier == null || !binding.Started || binding.Group.ForceStopped
                    || binding.Group.Room != room || modifier.tellVFX != prefab) continue;
                return binding;
            }
            return null;
        }

        private static ChallengeBinding CircleBurstBinding(ChallengeRoomGroup group, ushort catalogId)
        {
            foreach (ChallengeBinding binding in group.Bindings)
                if (binding.CatalogId == catalogId && binding.Modifier is CircleBurstChallengeModifier)
                    return binding;
            return null;
        }

        private void TickCircleBurstChallenge()
        {
            if (IsClient)
            {
                TickCircleBurstClientWaves();
                return;
            }
            if (!sessionStarted) return;
            challengeCircleTailState.circleBurstTellPrefabs.Clear();
            foreach (ChallengeBinding binding in challengeModifierBindings.Values)
            {
                CircleBurstChallengeModifier modifier = binding.Modifier as CircleBurstChallengeModifier;
                if (modifier != null && binding.Started && modifier.tellVFX != null)
                    challengeCircleTailState.circleBurstTellPrefabs.Add(modifier.tellVFX);
            }
            challengeCircleTailState.scratchCircleBurstHostDrops.Clear();
            foreach (KeyValuePair<CircleBurstChallengeModifier, CircleBurstHostWave> pair in challengeCircleTailState.circleBurstHostWaves)
            {
                CircleBurstHostWave wave = pair.Value;
                ChallengeBinding binding;
                if (!challengeModifierBindings.TryGetValue(wave.Modifier, out binding)
                    || binding.Group != wave.Group || !binding.Started)
                {
                    challengeCircleTailState.scratchCircleBurstHostDrops.Add(pair.Key);
                    continue;
                }
                TryPublishCircleBurstTell(wave);
                TryPublishCircleBurstLinks(wave);
            }
            for (int index = 0; index < challengeCircleTailState.scratchCircleBurstHostDrops.Count; index++)
                challengeCircleTailState.circleBurstHostWaves.Remove(challengeCircleTailState.scratchCircleBurstHostDrops[index]);
            challengeCircleTailState.scratchCircleBurstHostDrops.Clear();
        }

        private void TryPublishCircleBurstTell(CircleBurstHostWave wave)
        {
            if (!wave.TellCaptured || wave.Group == null || wave.Group.Room == null
                || Time.unscaledTime < wave.NextTellSendAt) return;
            bool active = !wave.TellEnded && wave.TellInstance != null && wave.TellInstance.activeSelf;
            if (!active) wave.TellEnded = true;
            byte[] packet = ChallengeCircleWire.WriteTell(ProtocolRevision,
                NetworkRoomKey(wave.Group.Room.area.basePosition), wave.Group.Generation, wave.Wave, wave.CatalogId,
                wave.TellPosition.x, wave.TellPosition.y, wave.TellPosition.z,
                wave.TellRotation.x, wave.TellRotation.y, wave.TellRotation.z, wave.TellRotation.w, active);
            if (BroadcastWorldPacket(packet))
                wave.NextTellSendAt = Time.unscaledTime + CircleBurstReplaySeconds;
        }

        private void TryPublishCircleBurstLinks(CircleBurstHostWave wave)
        {
            if (wave.ProjectileIds.Count == 0 || Time.unscaledTime < wave.NextLinksSendAt) return;
            if (wave.LinkPacket == null)
            {
                ChallengeCircleWire.LinkWave packet = new ChallengeCircleWire.LinkWave
                {
                    Room = NetworkRoomKey(wave.Group.Room.area.basePosition),
                    Generation = wave.Group.Generation,
                    Wave = wave.Wave,
                    CatalogId = wave.CatalogId,
                    ProjectileIds = challengeCircleTailState.circleLinkIds.Copy(wave.ProjectileIds)
                };
                wave.LinkPacket = ChallengeCircleWire.WriteLinks(ProtocolRevision, packet);
            }
            if (wave.LinkPacket == null || !BroadcastWorldPacket(wave.LinkPacket)) return;
            wave.NextLinksSendAt = Time.unscaledTime + CircleBurstReplaySeconds;
        }

        private void TickCircleBurstClientWaves()
        {
            challengeCircleTailState.scratchCircleBurstClientDrops.Clear();
            foreach (KeyValuePair<int, CircleBurstClientWave> pair in challengeCircleTailState.circleBurstClientWaves)
            {
                CircleBurstClientWave wave = pair.Value;
                ChallengeRoomGroup group;
                if (!challengeRoomGroups.TryGetValue(wave.Room, out group))
                {
                    challengeCircleTailState.scratchCircleBurstClientDrops.Add(pair.Key);
                    continue;
                }
                if (group.Generation != wave.Generation || group.ForceStopped)
                {
                    challengeCircleTailState.scratchCircleBurstClientDrops.Add(pair.Key);
                    continue;
                }
                if (wave.TellApplied && wave.Tell == null)
                    wave.TellEnded = true;
                else if (wave.Tell != null)
                {
                    if (!wave.Tell.activeSelf)
                    {
                        ReleaseCircleBurstTell(wave);
                        wave.TellEnded = true;
                    }
                }
                if (wave.TellReceived && !wave.TellApplied && !wave.TellEnded)
                    ApplyCircleBurstTell(wave, group);
                if (wave.Tell != null) UpdateCircleBurstTellPose(wave);
                if (wave.LinksComplete) BindCircleBurstLinks(wave, group);
            }
            for (int index = 0; index < challengeCircleTailState.scratchCircleBurstClientDrops.Count; index++)
            {
                int room = challengeCircleTailState.scratchCircleBurstClientDrops[index];
                CircleBurstClientWave wave;
                if (challengeCircleTailState.circleBurstClientWaves.TryGetValue(room, out wave))
                {
                    CleanupCircleBurstClientWave(wave);
                    challengeCircleTailState.circleBurstClientWaves.Remove(room);
                }
            }
            challengeCircleTailState.scratchCircleBurstClientDrops.Clear();
        }

        private void HandleCircleBurstChallengePacket(byte[] packet)
        {
            if (!IsClient) return;
            ChallengeCircleWire.Packet record;
            if (!ChallengeCircleWire.TryRead(packet, ProtocolRevision, out record)) return;
            ChallengeRoomGroup group;
            if (!challengeRoomGroups.TryGetValue(record.Room, out group)
                || group.Generation != record.Generation
                || group.ForceStopped
                || CircleBurstBinding(group, record.CatalogId) == null) return;
            CircleBurstClientWave wave = CircleBurstClientWaveFor(record);
            if (wave == null) return;
            if (record.Kind == ChallengeCircleWire.Tell)
            {
                AcceptCircleBurstTell(wave, group, record);
                return;
            }
            wave.TellEnded = true;
            if (wave.LinksComplete) return;
            wave.ProjectileIds = record.ProjectileIds;
            wave.LinksComplete = true;
            BindCircleBurstLinks(wave, group);
        }

        private CircleBurstClientWave CircleBurstClientWaveFor(ChallengeCircleWire.Packet record)
        {
            CircleBurstClientWave wave;
            if (challengeCircleTailState.circleBurstClientWaves.TryGetValue(record.Room, out wave))
            {
                int delta = unchecked((int)(record.Wave - wave.Wave));
                if (delta < 0) return null;
                if (delta == 0)
                    return wave.Generation == record.Generation && wave.CatalogId == record.CatalogId ? wave : null;
                CleanupCircleBurstClientWave(wave);
            }
            wave = new CircleBurstClientWave
            {
                Room = record.Room,
                Generation = record.Generation,
                Wave = record.Wave,
                CatalogId = record.CatalogId
            };
            challengeCircleTailState.circleBurstClientWaves[record.Room] = wave;
            return wave;
        }

        private void AcceptCircleBurstTell(CircleBurstClientWave wave, ChallengeRoomGroup group,
            ChallengeCircleWire.Packet record)
        {
            wave.TellReceived = true;
            if (!record.TellActive)
            {
                wave.TellEnded = true;
                ReleaseCircleBurstTell(wave);
                return;
            }
            wave.TellPosition = new Vector3(record.X, record.Y, record.Z);
            wave.TellRotation = new Quaternion(record.RotationX, record.RotationY,
                record.RotationZ, record.RotationW);
            if (!wave.TellApplied)
            {
                if (wave.TellEnded) return;
                ApplyCircleBurstTell(wave, group);
            }
            else if (wave.Tell != null) UpdateCircleBurstTellPose(wave);
        }

        private void ApplyCircleBurstTell(CircleBurstClientWave wave, ChallengeRoomGroup group)
        {
            ChallengeBinding binding = CircleBurstBinding(group, wave.CatalogId);
            if (binding == null || binding.Modifier == null) return;
            CircleBurstChallengeModifier modifier = (CircleBurstChallengeModifier)binding.Modifier;
            wave.TellApplied = true;
            if (modifier.tellVFX == null) return;
            GameObject tell = SpawnManager.SpawnVFX(modifier.tellVFX, wave.TellPosition, wave.TellRotation);
            if (tell == null) return;
            tell.transform.position = wave.TellPosition;
            tell.transform.rotation = wave.TellRotation;
            wave.Tell = tell;
        }

        private void UpdateCircleBurstTellPose(CircleBurstClientWave wave)
        {
            wave.Tell.transform.position = wave.TellPosition;
            wave.Tell.transform.rotation = wave.TellRotation;
            tk2dBaseSprite sprite = wave.Tell.GetComponent<tk2dBaseSprite>();
            if (sprite != null)
                sprite.PlaceAtPositionByAnchor(wave.TellPosition, tk2dBaseSprite.Anchor.MiddleCenter);
        }

        private void BindCircleBurstLinks(CircleBurstClientWave wave, ChallengeRoomGroup group)
        {
            ChallengeBinding binding = CircleBurstBinding(group, wave.CatalogId);
            if (binding == null || binding.Modifier == null) return;
            CircleBurstChallengeModifier modifier = (CircleBurstChallengeModifier)binding.Modifier;
            uint[] ids = wave.ProjectileIds;
            for (int index = 0; index < ids.Length; index++)
            {
                ChainLightningModifier existing;
                if (wave.Links.TryGetValue(index, out existing))
                {
                    if (CircleBurstRemoteProjectile(ids[index]) != null) continue;
                    wave.Links.Remove(index);
                    continue;
                }
                Projectile projectile = CircleBurstRemoteProjectile(ids[index]);
                if (projectile == null) continue;
                ChainLightningModifier link = projectile.gameObject.GetOrAddComponent<ChainLightningModifier>();
                link.enabled = true;
                link.DamagesPlayers = true;
                link.DamagesEnemies = false;
                link.RequiresSameProjectileClass = true;
                link.LinkVFXPrefab = modifier.ChainLightningVFX;
                link.damageTypes = CoreDamageTypes.Electric;
                link.maximumLinkDistance = 100f;
                link.damagePerHit = 0.5f;
                link.damageCooldown = 1f;
                link.UsesDispersalParticles = false;
                link.UseForcedLinkProjectile = true;
                wave.Links[index] = link;
                challengeCircleTailState.circleBurstClientLinks[projectile] = link;
            }
            foreach (KeyValuePair<int, ChainLightningModifier> entry in wave.Links)
            {
                ChainLightningModifier link = entry.Value;
                if (link == null) continue;
                link.ForcedLinkProjectile =
                    CircleBurstRemoteProjectile(ids[(entry.Key + ids.Length - 1) % ids.Length]);
                link.BackLinkProjectile =
                    CircleBurstRemoteProjectile(ids[(entry.Key + 1) % ids.Length]);
            }
        }

        private Projectile CircleBurstRemoteProjectile(uint id)
        {
            if (projectilesState.removedProjectileIds.Contains(id)) return null;
            NetworkProjectile state;
            return projectilesState.remoteProjectiles.TryGetValue(id, out state) && state.projectile != null
                ? state.projectile : null;
        }

        private void ReleaseCircleBurstProjectile(Projectile projectile)
        {
            if (projectile == null) return;
            ChainLightningModifier link;
            if (!challengeCircleTailState.circleBurstClientLinks.TryGetValue(projectile, out link)) return;
            challengeCircleTailState.circleBurstClientLinks.Remove(projectile);
            if (link == null) return;
            link.enabled = false;
            UnityEngine.Object.Destroy(link);
        }

        private void CleanupCircleBurstClientWave(CircleBurstClientWave wave)
        {
            if (wave == null) return;
            ReleaseCircleBurstTell(wave);
            foreach (ChainLightningModifier link in wave.Links.Values)
            {
                if (link == null) continue;
                Projectile projectile = link.projectile;
                if (projectile != null) challengeCircleTailState.circleBurstClientLinks.Remove(projectile);
                link.enabled = false;
                UnityEngine.Object.Destroy(link);
            }
            wave.Links.Clear();
        }

        private void ReleaseCircleBurstTell(CircleBurstClientWave wave)
        {
            if (wave == null || wave.Tell == null) return;
            if (!SpawnManager.Despawn(wave.Tell)) UnityEngine.Object.Destroy(wave.Tell);
            wave.Tell = null;
        }

        private void ClearCircleBurstChallenge(ChallengeRoomGroup group)
        {
            if (group == null) return;
            challengeCircleTailState.scratchCircleBurstHostDrops.Clear();
            foreach (KeyValuePair<CircleBurstChallengeModifier, CircleBurstHostWave> pair in challengeCircleTailState.circleBurstHostWaves)
                if (pair.Value.Group == group) challengeCircleTailState.scratchCircleBurstHostDrops.Add(pair.Key);
            for (int index = 0; index < challengeCircleTailState.scratchCircleBurstHostDrops.Count; index++)
                challengeCircleTailState.circleBurstHostWaves.Remove(challengeCircleTailState.scratchCircleBurstHostDrops[index]);
            challengeCircleTailState.scratchCircleBurstHostDrops.Clear();
            int room = NetworkRoomKey(group.Room.area.basePosition);
            CircleBurstClientWave wave;
            if (challengeCircleTailState.circleBurstClientWaves.TryGetValue(room, out wave) && wave.Generation == group.Generation)
            {
                CleanupCircleBurstClientWave(wave);
                challengeCircleTailState.circleBurstClientWaves.Remove(room);
            }
        }

        private void ClearAllCircleBurstChallenge()
        {
            foreach (CircleBurstClientWave wave in challengeCircleTailState.circleBurstClientWaves.Values)
                CleanupCircleBurstClientWave(wave);
            challengeCircleTailState.circleBurstClientWaves.Clear();
            challengeCircleTailState.circleBurstHostWaves.Clear();
            challengeCircleTailState.circleBurstClientLinks.Clear();
            challengeCircleTailState.circleBurstTellPrefabs.Clear();
            challengeCircleTailState.scratchCircleBurstHostDrops.Clear();
            challengeCircleTailState.scratchCircleBurstClientDrops.Clear();
            challengeCircleTailState.circleBurstWaveSequence = 0;
        }
    }
}
