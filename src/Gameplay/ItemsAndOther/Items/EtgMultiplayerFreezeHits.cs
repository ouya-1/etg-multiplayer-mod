using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    internal sealed class FreezeHitAttributionSlotCore
    {
        private int applyingFreezeHitSlot = -1;

        internal int Current { get { return applyingFreezeHitSlot; } }

        internal void EnterSource(int sourceSlot) { applyingFreezeHitSlot = sourceSlot; }
        internal void EnterHost() { applyingFreezeHitSlot = 0; }
        internal void Restore(int previousSlot) { applyingFreezeHitSlot = previousSlot; }
    }

    public partial class EtgMultiplayerPlugin
    {
        // These three authored-shot lookups are shared with capture; keep their implementation there.
        internal static class FreezeResourceShots
        {
            internal static bool TryModule(Gun gun, int index, out ProjectileModule module)
            {
                return TryGunShotModule(gun, index, out module);
            }

            internal static Projectile ProjectileAt(ProjectileModule module, int kind, int variant)
            {
                return GunShotProjectileAt(module, kind, variant);
            }

            internal static bool Matches(Projectile prefab, Projectile shot)
            {
                return ProjectileMatches(prefab, shot, true);
            }
        }

        private const byte EnemyHitFreeze = 0x2C;
        private const byte DirectGunStatus = 9; // Ordinary projectile's authored charm or cheese.
        private readonly FreezeHitAttributionSlotCore freezeHitAttribution = new FreezeHitAttributionSlotCore();
        private readonly Dictionary<RuntimeGameActorEffectData, Guid> freezeHitOwners =
            new Dictionary<RuntimeGameActorEffectData, Guid>();

        private sealed class FreezeHitAction
        {
            public byte kind;
            public Guid target;
            public FreezeResources.FreezeEffectSource source;
            public float amount, partial;
            public byte stunFlags;
            public float stunDuration;
        }

        private void InstallFreezeHitHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(GameActor), "ApplyEffect"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "FreezeHitEffectPrefix"));
            harmony.Patch(AccessTools.Method(typeof(Projectile), "HandleDamage"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "FreezeHitDamagePrefix"),
                finalizer: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "DevolverScopeFinalizer"));
            harmony.Patch(AccessTools.Method(typeof(GameActorFreezeEffect), "OnEffectApplied"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "FreezeHitAppliedPostfix"));
            harmony.Patch(AccessTools.Method(typeof(GameActorFreezeEffect), "OnEffectRemoved"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "FreezeHitRemovedPrefix"),
                finalizer: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "FreezeHitRemovedFinalizer"));
            harmony.Patch(AccessTools.Method(typeof(GameActor), "OnDestroy"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "FreezeHitActorDestroyedPrefix"));
            harmony.Patch(AccessTools.Method(typeof(AIActor), "OnDestroy"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "FreezeHitActorDestroyedPrefix"));
        }

        public static void FreezeHitActorDestroyedPrefix(GameActor __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.freezeHitOwners.Count == 0) return;
            List<RuntimeGameActorEffectData> remove = new List<RuntimeGameActorEffectData>();
            foreach (RuntimeGameActorEffectData effect in plugin.freezeHitOwners.Keys)
                if (effect.actor == __instance) remove.Add(effect);
            foreach (RuntimeGameActorEffectData effect in remove) plugin.freezeHitOwners.Remove(effect);
        }

        public static void FreezeHitAppliedPostfix(RuntimeGameActorEffectData effectData)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.hosting || !plugin.sessionStarted || !(effectData.actor is AIActor)) return;
            Guid owner = plugin.CaptureStatusParticipant(plugin.freezeHitAttribution.Current);
            if (owner != Guid.Empty) plugin.freezeHitOwners.Add(effectData, owner);
        }

        public static void FreezeHitRemovedPrefix(RuntimeGameActorEffectData effectData, ref Guid? __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            __state = plugin.statusDamageScope.DamageParticipant;
            if (!plugin.hosting || !plugin.sessionStarted || !(effectData.actor is AIActor)) return;
            Guid owner;
            if (plugin.freezeHitOwners.TryGetValue(effectData, out owner)) plugin.freezeHitOwners.Remove(effectData);
            plugin.statusDamageScope.EnterStatusDamage(owner);
        }

        public static void FreezeHitRemovedFinalizer(Guid? __state)
        {
            if (Instance != null) Instance.statusDamageScope.RestoreStatusDamage(__state);
        }

        public static void FreezeHitDamagePrefix(Projectile __instance, ref object __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && (plugin.devolverScope == null || plugin.devolverScope.projectile != __instance))
                __state = plugin.BeginDevolverScope(__instance);
        }

        public static bool FreezeHitEffectPrefix(GameActor __instance, GameActorEffect effect, float sourcePartialAmount)
        {
            return CaptureProjectileEffect(__instance, effect, sourcePartialAmount, null);
        }

        public static void ApplyDirectGunStatus(GameActor actor, GameActorEffect effect, float partial, Projectile sourceProjectile, Projectile shot)
        {
            if (CaptureProjectileEffect(actor, effect, partial, shot)) actor.ApplyEffect(effect, partial, sourceProjectile);
        }

        private static bool CaptureProjectileEffect(GameActor target, GameActorEffect effect, float sourcePartialAmount, Projectile directShot)
        {
            EtgMultiplayerPlugin plugin = Instance;
            GameActorFreezeEffect freeze = effect as GameActorFreezeEffect;
            GameActorHealthEffect health = effect as GameActorHealthEffect;
            bool healthEffect = health != null && (health.GetType() == typeof(GameActorHealthEffect)
                || health.GetType() == typeof(GameActorFireEffect));
            AIActor actor = target as AIActor;
            if (plugin == null || !plugin.IsClient || plugin.devolverScope == null || actor == null) return true;
            if (directShot != null && (plugin.devolverScope.beam || plugin.devolverScope.projectile != directShot)) return true;
            if (freeze == null && !healthEffect && directShot == null) return true;
            int id;
            EnemyState enemy;
            if (!plugin.TryFindEnemy(actor.healthHaver, out id, out enemy) || enemy.floor != plugin.myFloor) return true;
            FreezeResources.FreezeEffectSource source;
            if (directShot != null)
            {
                if (!FreezeResources.TryDescribeDirectGunStatus(directShot, effect, out source)) return true;
            }
            else if (!(freeze != null ? FreezeResources.TryDescribeFreezeEffect(freeze, out source)
                : FreezeResources.TryDescribeHealthEffect(health, out source)))
            {
                plugin.LogBoth("Status hit source unresolved: " + effect.effectIdentifier);
                return false;
            }
            DevolverHit hit = null;
            for (int index = plugin.devolverScope.hits.Count - 1; index >= 0; index--)
                if (plugin.devolverScope.hits[index].id == id)
                {
                    hit = plugin.devolverScope.hits[index];
                    break;
                }
            if (hit == null)
            {
                int before = plugin.devolverScope.hits.Count;
                plugin.QueueEnemyHit(id, enemy, 0f, Vector2.zero, CoreDamageTypes.None,
                    DamageCategory.Normal, false, null, false, EnemyHitFreeze);
                if (plugin.devolverScope.hits.Count == before) return false;
                hit = plugin.devolverScope.hits[before];
            }
            if (hit.effects == null)
            {
                hit.effects = new List<FreezeHitAction>();
                if (hit.targets != null)
                {
                    foreach (Guid guid in hit.targets) hit.effects.Add(new FreezeHitAction { target = guid });
                    hit.targets = null;
                }
            }
            byte kind = directShot != null ? DirectGunStatus : freeze != null ? (plugin.devolverScope.beam ? (byte)2 : (byte)1)
                : (byte)((health is GameActorFireEffect ? 5 : 4) + (plugin.devolverScope.beam ? 2 : 0));
            hit.effects.Add(new FreezeHitAction { kind = kind,
                source = source, amount = freeze != null ? freeze.FreezeAmount : 0f, partial = sourcePartialAmount });
            return false;
        }

        private static byte[] BuildFreezeHitPacket(DevolverHit hit, byte hitKind = EnemyHitFreeze)
        {
            byte[] packet = new byte[32 + hit.effects.Count * 20];
            Array.Copy(hit.packet, packet, 32);
            packet[6] = (byte)((packet[6] & 3) | hitKind);
            for (int index = 0; index < hit.effects.Count; index++)
            {
                FreezeHitAction action = hit.effects[index];
                int offset = 32 + index * 20;
                packet[offset] = action.kind;
                if (action.kind == 0 || action.kind == 8) Array.Copy(action.target.ToByteArray(), 0, packet, offset + 4, 16);
                else if (action.kind == 3)
                {
                    packet[offset + 1] = action.stunFlags;
                    ProjectileWire.WriteSingle(packet, offset + 8, action.stunDuration);
                }
                else
                {
                    int wire = Instance.pickupWireMap != null ? Instance.pickupWireMap.ToWirePickupId(action.source.pickup) : -1;
                    ProjectileWire.WriteUInt16(packet, offset + 1, unchecked((ushort)wire));
                    packet[offset + 3] = action.source.kind;
                    packet[offset + 4] = action.source.projectileKind;
                    packet[offset + 5] = action.source.module;
                    packet[offset + 6] = action.source.variant;
                    packet[offset + 7] = action.source.component;
                    ProjectileWire.WriteSingle(packet, offset + 8, action.amount);
                    ProjectileWire.WriteSingle(packet, offset + 12, action.partial);
                }
            }
            return packet;
        }

        private static bool FreezeHitPacketValid(byte[] packet, int start = 0, int packetLength = -1)
        {
            if (packetLength < 0) packetLength = packet == null ? 0 : packet.Length;
            if (packetLength < 52 || packetLength > WireProtocol.MaxInnerPayload || (packetLength - 32) % 20 != 0)
                return false;
            for (int offset = 32; offset < packetLength; offset += 20)
            {
                if (packet[start + offset] > 7 && packet[start + offset] != DirectGunStatus) return false;
                if (packet[start + offset] == 0)
                {
                    if (packet[start + offset + 1] != 0 || packet[start + offset + 2] != 0 || packet[start + offset + 3] != 0) return false;
                }
                else if (packet[start + offset] == 3)
                {
                    if ((packet[start + offset + 1] & ~3) != 0 || BitConverter.ToUInt16(packet, start + offset + 2) != 0
                        || BitConverter.ToUInt32(packet, start + offset + 4) != 0
                        || !IsFinite(BitConverter.ToSingle(packet, start + offset + 8))
                        || BitConverter.ToUInt32(packet, start + offset + 12) != 0
                        || BitConverter.ToUInt32(packet, start + offset + 16) != 0) return false;
                }
                else if (packet[start + offset + 3] > 6 || !IsFinite(BitConverter.ToSingle(packet, start + offset + 8))
                    || !IsFinite(BitConverter.ToSingle(packet, start + offset + 12))
                    || (packet[start + offset] >= 4 && BitConverter.ToSingle(packet, start + offset + 8) != 0f)
                    || BitConverter.ToUInt32(packet, start + offset + 16) != 0) return false;
            }
            return true;
        }

        private static FreezeHitAction[] ReadFreezeHitActions(byte[] packet)
        {
            int kind = packet[6] & 0xFC;
            if (kind != EnemyHitFreeze && kind != EnemyHitWolf
                && (kind != EnemyHitNativePlayerExplosion || packet.Length != 52)) return null;
            FreezeHitAction[] actions = new FreezeHitAction[(packet.Length - 32) / 20];
            for (int index = 0; index < actions.Length; index++)
            {
                int offset = 32 + index * 20;
                FreezeHitAction action = new FreezeHitAction { kind = packet[offset] };
                if (action.kind == 0 || action.kind == 8)
                {
                    byte[] guid = new byte[16];
                    Array.Copy(packet, offset + 4, guid, 0, 16);
                    action.target = new Guid(guid);
                }
                else if (action.kind == 3)
                {
                    action.stunFlags = packet[offset + 1];
                    action.stunDuration = BitConverter.ToSingle(packet, offset + 8);
                }
                else
                {
                    int wire = BitConverter.ToUInt16(packet, offset + 1);
                    action.source = new FreezeResources.FreezeEffectSource { pickup = Instance.pickupWireMap != null ? Instance.pickupWireMap.FromWirePickupId(wire) : -1,
                        kind = packet[offset + 3], projectileKind = packet[offset + 4], module = packet[offset + 5],
                        variant = packet[offset + 6], component = packet[offset + 7] };
                    action.amount = BitConverter.ToSingle(packet, offset + 8);
                    action.partial = BitConverter.ToSingle(packet, offset + 12);
                }
                actions[index] = action;
            }
            return actions;
        }

        private void ApplyRemoteFreezeHits(AIActor actor, FreezeHitAction[] actions, int slot)
        {
            if (actions == null) return;
            bool survivedDirectHit = !actor.healthHaver.IsDead;
            foreach (FreezeHitAction action in actions)
            {
                if (action.kind == 8)
                {
                    AIActorDebuffEffect effect = ResolveWolfDebuff(action.target);
                    if (effect != null) actor.ApplyEffect(effect);
                    else LogBoth("Wolf debuff resource unresolved: " + action.target);
                }
                else if (action.kind == 0)
                {
                    if (actor.healthHaver.IsDead) continue;
                    AIActor target = EnemyDatabase.GetOrLoadByGuid(action.target.ToString("N"));
                    if (target != null) TransformDevolverEnemy(actor, target,
                        (GameObject)ResourceCache.Acquire("Global VFX/VFX_Item_Spawn_Poof"), slot);
                }
                else if (action.kind == 3)
                {
                    if (((action.stunFlags & 2) != 0 || survivedDirectHit) && actor.behaviorSpeculator != null)
                        ApplyStunHit(actor.behaviorSpeculator, action.stunDuration, (action.stunFlags & 1) != 0, slot);
                }
                else if (action.kind == DirectGunStatus)
                {
                    if (!survivedDirectHit) continue;
                    GameActorEffect effect = FreezeResources.ResolveDirectGunStatus(action.source);
                    if (effect != null) actor.ApplyEffect(effect, action.partial);
                    else LogBoth("Direct gun status unresolved: " + action.source.pickup + "/" + action.source.variant);
                }
                else if (action.kind == 2 || action.kind >= 6 || survivedDirectHit)
                {
                    GameActorEffect effect = action.kind <= 2
                        ? (GameActorEffect)FreezeResources.ResolveFreezeEffect(action.source, action.amount)
                        : FreezeResources.ResolveHealthEffect(action.source, action.kind == 5 || action.kind == 7);
                    if (effect != null)
                    {
                        int previousFreeze = freezeHitAttribution.Current;
                        int previousHealth = statusDamageScope.HealthHitSlot;
                        if (action.kind <= 2) freezeHitAttribution.EnterSource(slot);
                        else statusDamageScope.EnterHealthHit(slot);
                        try { actor.ApplyEffect(effect, action.partial); }
                        finally
                        {
                            freezeHitAttribution.Restore(previousFreeze);
                            statusDamageScope.RestoreHealthHit(previousHealth);
                        }
                    }
                    else LogBoth("Status hit resource unresolved: " + action.source.pickup + "/" + action.source.kind);
                }
            }
        }
    }
}
