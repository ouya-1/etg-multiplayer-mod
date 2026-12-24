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
        private static readonly FieldInfo BloodthirstPlayerField =
            AccessTools.Field(typeof(Bloodthirst), "m_player");

        private static readonly FieldInfo BloodthirstKillsField =
            AccessTools.Field(typeof(Bloodthirst), "m_currentNumKills");

        private static readonly FieldInfo BloodthirstRequiredField =
            AccessTools.Field(typeof(Bloodthirst), "m_currentNumKillsRequired");

        private static readonly FieldInfo OnKilledSynergyLastActiveTimeField =
            AccessTools.Field(typeof(OnKilledEnemySynergyProcessor), "m_lastActiveTime");

        [ThreadStatic] private static int clientBeamTransmogItemId;

        private static GameActorCharmEffect cachedStandardCharmEffect;

        private static GameActorSpeedEffect cachedStandardSlowEffect;

        private static readonly Dictionary<int, GameActorSpeedEffect> cachedDynamicSlowEffects =
            new Dictionary<int, GameActorSpeedEffect>();

        private const byte ClientCharmStatusTrapAction = 0xC3;

        private const byte SniperWolfTrapAction = 0xB3;

        private const byte ClientSpeedStatusTrapAction = 0xC2;

        private const byte ClientBeamTransmogTrapAction = 0xC1;

        private const byte DejamEnemyTrapAction = 0xC0;

        private const byte KatanaChainExplosionTrapAction = 0xBF;

        private const byte ClientCheeseStatusTrapAction = 0xB8;

        private readonly Dictionary<int, float> clientCheesePartialAccum = new Dictionary<int, float>();

        private readonly EtgMultiplayerBloodthirstAccumulatorCore bloodthirstAccumulator =
            new EtgMultiplayerBloodthirstAccumulatorCore();

        private readonly Dictionary<int, float> clientBloodthirstHitAt = new Dictionary<int, float>();

        private int clientStatusEffectFloor = int.MinValue;

        private sealed class StatusMorphKillSynergiesTailState
        {
            internal readonly Dictionary<int, float> clientCharmStatusLastSentAt = new Dictionary<int, float>();
            internal readonly Dictionary<int, float> clientCheeseStatusLastSentAt = new Dictionary<int, float>();
            internal int clientBeamTransmogFloor = int.MinValue;
            internal readonly HashSet<int> clientBeamTransmogSentEnemies = new HashSet<int>();
            internal readonly KillSynergyCollision[] kills = new KillSynergyCollision[HitCapacity];
        }

        private readonly StatusMorphKillSynergiesTailState statusMorphKillSynergiesTailState = new StatusMorphKillSynergiesTailState();

        private readonly Dictionary<int, float> clientSpeedStatusLastSentAt = new Dictionary<int, float>();

        private void TryCreditClientBloodthirstKill(PlayerController local, int enemyId)
        {
            if (local == null || enemyId <= 0 || bloodthirstAccumulator.AuraFloor != myFloor) return;
            Bloodthirst bloodthirst = local.GetComponent<Bloodthirst>();
            float hitAt;
            if (bloodthirst == null || !clientBloodthirstHitAt.TryGetValue(enemyId, out hitAt)) return;
            clientBloodthirstHitAt.Remove(enemyId);
            if (!MasteryHiddenFloorRules.ShouldCreditClientBloodthirstKill(
                true, true, Time.unscaledTime - hitAt, 2.0f))
            {
                return;
            }
            if (BloodthirstKillsField == null || BloodthirstRequiredField == null) return;
            int kills = (int)BloodthirstKillsField.GetValue(bloodthirst) + 1;
            int required = (int)BloodthirstRequiredField.GetValue(bloodthirst);
            if (kills >= required)
            {
                kills = 0;
                if (local.healthHaver != null && local.healthHaver.GetCurrentHealthPercentage() < 1f)
                {
                    local.healthHaver.ApplyHealing(0.5f);
                    if (GameManager.HasInstance && GameManager.Instance.BloodthirstOptions != null)
                    {
                        BloodthirstSettings opts = GameManager.Instance.BloodthirstOptions;
                        required = Mathf.Min(opts.NumKillsRequiredCap, required + opts.NumKillsAddedPerHealthGained);
                    }
                    GameObject vfx = BraveResources.Load<GameObject>("Global VFX/VFX_Healing_Sparkles_001");
                    if (vfx != null) local.PlayEffectOnActor(vfx, Vector3.zero);
                    AkSoundEngine.PostEvent("Play_OBJ_med_kit_01", bloodthirst.gameObject);
                }
            }
            BloodthirstKillsField.SetValue(bloodthirst, kills);
            BloodthirstRequiredField.SetValue(bloodthirst, required);
        }

        private static GameActorCharmEffect ResolveStandardCharmEffect()
        {
            if (cachedStandardCharmEffect != null) return cachedStandardCharmEffect;
            if (PickupObjectDatabase.HasInstance && PickupObjectDatabase.Instance != null
                && PickupObjectDatabase.Instance.Objects != null)
            {
                for (int i = 0; i < PickupObjectDatabase.Instance.Objects.Count; i++)
                {
                    BulletStatusEffectItem b = PickupObjectDatabase.Instance.Objects[i] as BulletStatusEffectItem;
                    if (b != null && b.AppliesCharm && b.CharmModifierEffect != null)
                    {
                        cachedStandardCharmEffect = b.CharmModifierEffect;
                        return cachedStandardCharmEffect;
                    }
                    ChaosBulletsItem c = PickupObjectDatabase.Instance.Objects[i] as ChaosBulletsItem;
                    if (c != null && c.CharmModifierEffect != null)
                    {
                        cachedStandardCharmEffect = c.CharmModifierEffect;
                        return cachedStandardCharmEffect;
                    }
                }
            }
            return null;
        }

        private static GameActorSpeedEffect ResolveStandardSlowEffect()
        {
            if (cachedStandardSlowEffect != null) return cachedStandardSlowEffect;
            if (PickupObjectDatabase.HasInstance && PickupObjectDatabase.Instance != null
                && PickupObjectDatabase.Instance.Objects != null)
            {
                for (int i = 0; i < PickupObjectDatabase.Instance.Objects.Count; i++)
                {
                    BulletStatusEffectItem b = PickupObjectDatabase.Instance.Objects[i] as BulletStatusEffectItem;
                    if (b != null && b.AppliesSpeedModifier && b.SpeedModifierEffect != null)
                    {
                        cachedStandardSlowEffect = b.SpeedModifierEffect;
                        return cachedStandardSlowEffect;
                    }
                    ChaosBulletsItem c = PickupObjectDatabase.Instance.Objects[i] as ChaosBulletsItem;
                    if (c != null && c.SpeedModifierEffect != null)
                    {
                        cachedStandardSlowEffect = c.SpeedModifierEffect;
                        return cachedStandardSlowEffect;
                    }
                }
            }
            return null;
        }

        [HarmonyPriority(Priority.Last)]
        private static bool ClientEnemyStatusEffectPrefix(GameActor __instance, ref GameActorEffect __0, float __1, Projectile __2)
        {
            EtgMultiplayerPlugin plugin = Instance;
            AIActor actor = __instance as AIActor;
            if (plugin == null || !plugin.IsClient || !plugin.sessionStarted
                || actor == null || actor.CompanionOwner != null) return true;
            int enemyId;
            EnemyState enemy;
            if (!plugin.TryFindEnemy(actor.healthHaver, out enemyId, out enemy) || enemy.floor != plugin.myFloor)
                return true;
            GameActorBleedEffect bleed = __0 as GameActorBleedEffect;
            if (bleed != null && bleed.vfxExplosion != null
                && bleed.vfxExplosion.GetComponent<HammerOfDawnController>() != null)
            {
                if (__2 == null || !__2.AppliesBleed || __2.bleedEffect != bleed || bleed.vfxChargingReticle == null
                    || plugin.LocalCombatOwnerSlot(__2.Owner) != 0 || IsShadowProjectile(__2)
                    || !actor.IsNormalEnemy || actor.IsHarmlessEnemy || !plugin.CanBoomerangTargetReplica(actor))
                    return false;
                BasicBeamController beam = __2.GetComponent<BasicBeamController>();
                if (beam == null || beam.Owner != __2.Owner || IsShadowBeam(beam)
                    || beam.Gun == null || beam.Gun.PickupObjectId != 515)
                    return false;
                List<ClientDawnCharge> charges = plugin.enemyStatusState.DawnCharges;
                bool inUse = false;
                foreach (ClientDawnCharge charge in charges)
                {
                    if (charge.Target == enemy)
                    {
                        __0 = charge.Effect;
                        return true;
                    }
                    if (charge.Effect == bleed) inUse = true;
                }
                if (inUse) bleed = EtgMultiplayerClientBleedEffects.CreateRuntimeBleedEffect(bleed, bleed.effectIdentifier);
                __0 = bleed;
                charges.Add(new ClientDawnCharge { Target = enemy, Effect = bleed });
                return true;
            }
            ClientEnemyStatusEffectPostfix(__instance, __0, __1, __2);
            return false;
        }

        private static void ClientEnemyStatusEffectPostfix(
            GameActor __instance,
            GameActorEffect __0,
            float __1,
            Projectile __2)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.IsClient || !plugin.sessionStarted) return;
            AIActor actor = __instance as AIActor;
            if (actor == null || !actor.IsNormalEnemy || actor.IsHarmlessEnemy
                || actor.healthHaver == null || actor.healthHaver.IsDead)
            {
                return;
            }
            if (plugin.clientStatusEffectFloor != plugin.myFloor)
            {
                plugin.clientStatusEffectFloor = plugin.myFloor;
                plugin.statusMorphKillSynergiesTailState.clientCharmStatusLastSentAt.Clear();
                plugin.clientSpeedStatusLastSentAt.Clear();
                plugin.clientBleed.Clear();
                plugin.statusMorphKillSynergiesTailState.clientCheeseStatusLastSentAt.Clear();
                plugin.clientCheesePartialAccum.Clear();
            }
            int enemyId = 0;
            EnemyState enemy;
            if (!plugin.TryFindEnemy(actor.healthHaver, out enemyId, out enemy) || enemy.floor != plugin.myFloor)
            {
                return;
            }
            float now = Time.unscaledTime;
            GameActorCharmEffect charm = __0 as GameActorCharmEffect;
            if (charm != null)
            {
                if (cachedStandardCharmEffect == null) cachedStandardCharmEffect = charm;
                bool isCharmedBow = (__2 != null && __2.PossibleSourceGun != null && __2.PossibleSourceGun.PickupObjectId == 200)
                    || (plugin.devolverScope != null && !plugin.devolverScope.beam
                        && plugin.devolverScope.projectile != null
                        && plugin.devolverScope.projectile.PossibleSourceGun != null
                        && plugin.devolverScope.projectile.PossibleSourceGun.PickupObjectId == 200);
                float lastCharmAt;
                if (!plugin.statusMorphKillSynergiesTailState.clientCharmStatusLastSentAt.TryGetValue(enemyId, out lastCharmAt)) lastCharmAt = -999f;
                if (MasteryHiddenFloorRules.ShouldSendClientCharmStatusRequest(
                    plugin.IsClient, plugin.sessionStarted, isCharmedBow, enemyId, now - lastCharmAt, 0.5f))
                {
                    plugin.statusMorphKillSynergiesTailState.clientCharmStatusLastSentAt[enemyId] = now;
                    plugin.SendCustomEnvironmentTrapRequest(enemyId, actor.CenterPosition, ClientCharmStatusTrapAction);
                }
                return;
            }
            GameActorSpeedEffect speed = __0 as GameActorSpeedEffect;
            if (speed != null)
            {
                if (cachedStandardSlowEffect == null && speed.SpeedMultiplier > 0f && speed.SpeedMultiplier < 1f)
                {
                    cachedStandardSlowEffect = speed;
                }
                float lastSlowAt;
                if (!plugin.clientSpeedStatusLastSentAt.TryGetValue(enemyId, out lastSlowAt)) lastSlowAt = -999f;
                if (MasteryHiddenFloorRules.ShouldSendClientSlowStatusRequest(
                    plugin.IsClient, plugin.sessionStarted, enemyId,
                    speed.SpeedMultiplier, speed.duration, now - lastSlowAt, 0.5f))
                {
                    int packed = MasteryHiddenFloorRules.PackEnemySlowParams(
                        enemyId, speed.SpeedMultiplier, speed.duration);
                    if (packed > 0)
                    {
                        plugin.clientSpeedStatusLastSentAt[enemyId] = now;
                        plugin.SendCustomEnvironmentTrapRequest(packed, actor.CenterPosition, ClientSpeedStatusTrapAction);
                    }
                }
                return;
            }
            GameActorBleedEffect bleed = __0 as GameActorBleedEffect;
            if (bleed != null)
            {
                Gun gun = __2 != null ? __2.PossibleSourceGun : null;
                plugin.clientBleed.Observe(plugin, enemyId, gun != null ? plugin.ToWireGunId(gun.PickupObjectId) : NoRemoteGun,
                    __1, now);
                return;
            }
            GameActorCheeseEffect cheese = __0 as GameActorCheeseEffect;
            if (cheese != null)
            {
                if (cachedStandardCheeseEffect == null) cachedStandardCheeseEffect = cheese;
                if (__1 > 0f && __1 < 1f)
                {
                    float accum;
                    plugin.clientCheesePartialAccum.TryGetValue(enemyId, out accum);
                    accum += __1;
                    if (accum < 1f)
                    {
                        plugin.clientCheesePartialAccum[enemyId] = accum;
                        return;
                    }
                    plugin.clientCheesePartialAccum[enemyId] = accum - 1f;
                }
                float lastCheeseAt;
                if (!plugin.statusMorphKillSynergiesTailState.clientCheeseStatusLastSentAt.TryGetValue(enemyId, out lastCheeseAt)) lastCheeseAt = -999f;
                if (now - lastCheeseAt >= 0.25f)
                {
                    plugin.statusMorphKillSynergiesTailState.clientCheeseStatusLastSentAt[enemyId] = now;
                    plugin.SendCustomEnvironmentTrapRequest(enemyId, actor.CenterPosition, ClientCheeseStatusTrapAction);
                }
            }
        }

        private static GameActorBleedEffect cachedStandardBleedTemplate;
        private static GameActorCheeseEffect cachedStandardCheeseEffect;

        private static GameActorCheeseEffect ResolveStandardCheeseEffect()
        {
            if (cachedStandardCheeseEffect != null) return cachedStandardCheeseEffect;
            Gun elimentaler = PickupObjectDatabase.GetById(626) as Gun;
            if (elimentaler != null && elimentaler.DefaultModule != null
                && elimentaler.DefaultModule.projectiles != null
                && elimentaler.DefaultModule.projectiles.Count > 0
                && elimentaler.DefaultModule.projectiles[0] != null)
            {
                cachedStandardCheeseEffect = elimentaler.DefaultModule.projectiles[0].cheeseEffect;
            }
            return cachedStandardCheeseEffect;
        }

        private static bool ApplyClientBleedCheeseStatusTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || __instance.IsClient || !__instance.hosting || !__instance.sessionStarted
                || (direction != ClientBleedStatusTrapAction && direction != ClientCheeseStatusTrapAction)
                || id <= 0)
            {
                return true;
            }
            Peer remote;
            EnemyState state;
            if (__instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter
                || !__instance.enemyStates.TryGetValue(id, out state) || state == null
                || state.floor != __instance.hostFloorCounter || state.actor == null
                || !state.actor.IsNormalEnemy || state.actor.IsHarmlessEnemy
                || state.actor.healthHaver == null || state.actor.healthHaver.IsDead
                || ((Vector2)remote.netPos - (Vector2)state.actor.CenterPosition).sqrMagnitude > 4096f)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            if (direction == ClientBleedStatusTrapAction)
            {
                float amount;
                GameActorBleedEffect effect;
                // The gun ID is a hint, not host evidence of the peer's source.
                if (!TryReadClientBleed(position, out amount)
                    || (effect = EtgMultiplayerClientBleedEffects.GetClientBleedRuntimeEffect(state.actor,
                        EtgMultiplayerClientBleedEffects.ResolveStandardBleedTemplate(ref cachedStandardBleedTemplate))) == null)
                {
                    __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                    return false;
                }
                state.actor.ApplyEffect(effect, amount, null);
            }
            else
            {
                GameActorCheeseEffect effect = ResolveStandardCheeseEffect();
                if (effect != null) state.actor.ApplyEffect(effect, 1f, null);
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private void SendSniperWolfOnEngagement(EnemyState state)
        {
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            if (IsLivingLocalRoomOccupant(player) && player.CurrentRoom != null
                && player.CurrentRoom == state.net.GetAbsoluteRoom()
                && player.HasActiveBonusSynergy(CustomSynergyType.SNIPER_WOLF))
                SendCustomEnvironmentTrapRequest(state.wireId + 1, state.net, SniperWolfTrapAction);
        }

        private static bool ApplyClientCharmStatusTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            bool sniperWolf = direction == SniperWolfTrapAction;
            if (__instance == null || !MasteryHiddenFloorRules.IsClientCharmStatusTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, sniperWolf ? SniperWolfTrapAction : ClientCharmStatusTrapAction, id))
            {
                return true;
            }
            Peer remote;
            EnemyState state;
            if (__instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter
                || !__instance.enemyStates.TryGetValue(sniperWolf ? id - 1 : id, out state) || state == null
                || state.floor != __instance.hostFloorCounter || state.actor == null
                || !state.actor.IsNormalEnemy || state.actor.IsHarmlessEnemy
                || state.actor.healthHaver == null || state.actor.healthHaver.IsDead
                || ((Vector2)remote.netPos - (Vector2)state.actor.CenterPosition).sqrMagnitude > 4096f)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            GameActorCharmEffect charm;
            if (sniperWolf)
            {
                Dungeon dungeon = GameManager.Instance.Dungeon;
                RoomHandler room = state.actor.ParentRoom;
                if (state.actor.IdentifierForEffects != AIActor.EnemyTypeIdentifier.SNIPER_TYPE
                    || !state.actor.HasBeenEngaged || state.actor.IsGone || room == null
                    || RemoteRoomAt(remote, dungeon) != room || position.GetAbsoluteRoom() != room)
                {
                    __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                    return false;
                }
                charm = dungeon.sharedSettingsPrefab.DefaultPermanentCharmEffect;
            }
            else charm = ResolveStandardCharmEffect();
            if (charm != null) state.actor.ApplyEffect(charm);
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static bool ApplyClientSpeedStatusTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsClientSlowStatusTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, ClientSpeedStatusTrapAction, id))
            {
                return true;
            }
            int enemyId;
            float speedMult;
            float durationSec;
            Peer remote;
            EnemyState state;
            if (!MasteryHiddenFloorRules.TryUnpackEnemySlowParams(id, out enemyId, out speedMult, out durationSec)
                || __instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter
                || !__instance.enemyStates.TryGetValue(enemyId, out state) || state == null
                || state.floor != __instance.hostFloorCounter || state.actor == null
                || !state.actor.IsNormalEnemy || state.actor.IsHarmlessEnemy
                || state.actor.healthHaver == null || state.actor.healthHaver.IsDead
                || ((Vector2)remote.netPos - (Vector2)state.actor.CenterPosition).sqrMagnitude > 4096f)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            int key = ((id >> 17) & 0xFFF);
            GameActorSpeedEffect slow;
            if (!cachedDynamicSlowEffects.TryGetValue(key, out slow) || slow == null)
            {
                GameActorSpeedEffect tmpl = ResolveStandardSlowEffect();
                slow = new GameActorSpeedEffect();
                slow.effectIdentifier = "coop_slow_" + key;
                slow.SpeedMultiplier = speedMult;
                slow.duration = durationSec;
                if (tmpl != null)
                {
                    slow.AppliesTint = tmpl.AppliesTint;
                    slow.TintColor = tmpl.TintColor;
                    slow.OverheadVFX = tmpl.OverheadVFX;
                }
                else
                {
                    slow.AppliesTint = true;
                    slow.TintColor = new Color(0.55f, 0.7f, 1f, 0.5f);
                }
                cachedDynamicSlowEffects[key] = slow;
            }
            state.actor.ApplyEffect(slow);
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static void ClientBulletStatusBeamTickPrefix(BulletStatusEffectItem __instance, out int __state)
        {
            __state = clientBeamTransmogItemId;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.IsClient && plugin.sessionStarted && __instance != null
                && __instance.AppliesTransmog && !string.IsNullOrEmpty(__instance.TransmogTargetGuid))
            {
                clientBeamTransmogItemId = __instance.PickupObjectId;
            }
        }

        private static void ClientChaosBeamTickPrefix(ChaosBulletsItem __instance, out int __state)
        {
            __state = clientBeamTransmogItemId;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.IsClient && plugin.sessionStarted && __instance != null
                && __instance.TransmogrifyModifierWeight > 0f
                && !string.IsNullOrEmpty(__instance.TransmogTargetGuid))
            {
                clientBeamTransmogItemId = __instance.PickupObjectId;
            }
        }

        private static void ClientBeamTransmogScopeFinalizer(int __state)
        {
            clientBeamTransmogItemId = __state;
        }

        private static bool ClientBeamTransmogrifyPrefix(AIActor __instance)
        {
            int itemId = clientBeamTransmogItemId;
            EtgMultiplayerPlugin plugin = Instance;
            if (itemId <= 0 || plugin == null || !plugin.IsClient || !plugin.sessionStarted
                || __instance == null || __instance.healthHaver == null)
            {
                return true;
            }
            int enemyId = 0;
            EnemyState enemy;
            if (plugin.TryFindEnemy(__instance.healthHaver, out enemyId, out enemy) && enemy.floor != plugin.myFloor)
            {
                enemyId = 0;
            }
            if (!MasteryHiddenFloorRules.ShouldSendClientBeamTransmogRequest(
                plugin.IsClient,
                plugin.sessionStarted,
                itemId,
                enemyId,
                __instance.healthHaver.IsBoss,
                __instance.IsTransmogrified))
            {
                return true;
            }
            if (plugin.statusMorphKillSynergiesTailState.clientBeamTransmogFloor != plugin.myFloor)
            {
                plugin.statusMorphKillSynergiesTailState.clientBeamTransmogFloor = plugin.myFloor;
                plugin.statusMorphKillSynergiesTailState.clientBeamTransmogSentEnemies.Clear();
            }
            int wire = plugin.EnvironmentWirePickupId(itemId);
            if (wire < 0 || !plugin.statusMorphKillSynergiesTailState.clientBeamTransmogSentEnemies.Add(enemyId)) return true;
            plugin.SendCustomEnvironmentTrapRequest(enemyId, __instance.CenterPosition, ClientBeamTransmogTrapAction, wire);
            return true;
        }

        private static bool ApplyClientBeamTransmogTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction, byte[] packet)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsClientBeamTransmogTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, ClientBeamTransmogTrapAction, id))
            {
                return true;
            }
            Peer remote;
            EnemyState state;
            if (__instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter
                || !__instance.enemyStates.TryGetValue(id, out state) || state == null
                || state.floor != __instance.hostFloorCounter || state.actor == null
                || !state.actor.IsNormalEnemy || state.actor.healthHaver == null
                || state.actor.healthHaver.IsDead || state.actor.healthHaver.IsBoss
                || state.actor.IsTransmogrified
                || ((Vector2)remote.netPos - (Vector2)state.actor.CenterPosition).sqrMagnitude > 4096f
                || !PickupObjectDatabase.HasInstance)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            PickupObject item = __instance.EnvironmentPickupPrefab(BitConverter.ToInt32(packet, 32));
            string guid = null;
            BulletStatusEffectItem statusItem = item as BulletStatusEffectItem;
            ChaosBulletsItem chaosItem = item as ChaosBulletsItem;
            if (statusItem != null && statusItem.AppliesTransmog) guid = statusItem.TransmogTargetGuid;
            else if (chaosItem != null && chaosItem.TransmogrifyModifierWeight > 0f) guid = chaosItem.TransmogTargetGuid;
            if (!string.IsNullOrEmpty(guid))
            {
                AIActor prefab = EnemyDatabase.GetOrLoadByGuid(guid);
                if (prefab != null)
                {
                    GameObject poof = (GameObject)ResourceCache.Acquire("Global VFX/VFX_Item_Spawn_Poof");
                    int prevSlot = __instance.BeginEffectAttributionScope(slot);
                    try
                    {
                        state.actor.Transmogrify(prefab, poof);
                    }
                    finally
                    {
                        __instance.EndEffectAttributionScope(prevSlot);
                    }
                }
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static bool ClientDejamEnemyPrefix(
            ModifyProjectileSynergyProcessor __instance,
            Projectile __0,
            SpeculativeRigidbody __1)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null || __0 == null || __1 == null || __1.aiActor == null)
            {
                return true;
            }
            AIActor actor = __1.aiActor;
            if (actor.healthHaver == null) return true;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            int enemyId = 0;
            EnemyState enemy;
            if (plugin.TryFindEnemy(actor.healthHaver, out enemyId, out enemy) && enemy.floor != plugin.myFloor)
            {
                enemyId = 0;
            }
            if (MasteryHiddenFloorRules.ShouldSendClientDejamEnemyRequest(
                plugin.IsClient,
                plugin.sessionStarted,
                primary != null && __0.Owner == primary,
                __instance.Dejams,
                actor.IsBlackPhantom,
                enemyId))
            {
                plugin.SendCustomEnvironmentTrapRequest(enemyId, actor.CenterPosition, DejamEnemyTrapAction);
            }
            return true;
        }

        private static bool ApplyDejamEnemyTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsDejamEnemyTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, DejamEnemyTrapAction, id))
            {
                return true;
            }
            Peer remote;
            EnemyState state;
            if (__instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter
                || !__instance.enemyStates.TryGetValue(id, out state) || state == null
                || state.floor != __instance.hostFloorCounter || state.actor == null
                || state.actor.healthHaver == null || state.actor.healthHaver.IsDead
                || ((Vector2)remote.netPos - (Vector2)state.actor.CenterPosition).sqrMagnitude > 4096f)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            if (state.actor.IsBlackPhantom) state.actor.UnbecomeBlackPhantom();
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private void TryTriggerClientKatanaChainExplosion(PlayerController local, HealthHaver target)
        {
            if (local == null || local.passiveItems == null) return;
            ComplexProjectileModifier katanaMod = null;
            for (int i = 0; i < local.passiveItems.Count; i++)
            {
                ComplexProjectileModifier mod = local.passiveItems[i] as ComplexProjectileModifier;
                if (mod != null && mod.AddsLinearChainExplosionOnKill)
                {
                    katanaMod = mod;
                    break;
                }
            }
            if (katanaMod == null || !MasteryHiddenFloorRules.ShouldSendClientKatanaChainRequest(
                IsClient, sessionStarted, true, katanaMod.PickupObjectId))
            {
                return;
            }
            Vector2 startPos = target != null && target.aiActor != null
                ? target.aiActor.CenterPosition
                : (target != null ? target.transform.position.XY() : local.CenterPosition);
            Vector2 dir = target != null && target.lastIncurredDamageDirection.sqrMagnitude > 0.0025f
                ? target.lastIncurredDamageDirection.normalized
                : BraveMathCollege.DegreesToVector(local.FacingDirection);
            int packed = MasteryHiddenFloorRules.PackPickupIdAndAngleDeg(
                EnvironmentWirePickupId(katanaMod.PickupObjectId), BraveMathCollege.Atan2Degrees(dir));
            if (packed > 0)
            {
                SendCustomEnvironmentTrapRequest(packed, startPos, KatanaChainExplosionTrapAction);
            }
        }

        private static bool ApplyKatanaChainExplosionTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsKatanaChainExplosionTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, KatanaChainExplosionTrapAction, id))
            {
                return true;
            }
            int pickupId;
            float angleDeg;
            Peer remote;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (!MasteryHiddenFloorRules.TryUnpackPickupIdAndAngleDeg(id, out pickupId, out angleDeg)
                || __instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter
                || ((Vector2)remote.netPos - position).sqrMagnitude > 4096f
                || gm == null || gm.Dungeon == null || !PickupObjectDatabase.HasInstance)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            ComplexProjectileModifier mod = __instance.EnvironmentPickupPrefab(pickupId) as ComplexProjectileModifier;
            if (mod != null && mod.AddsLinearChainExplosionOnKill && mod.LinearChainExplosionData != null
                && mod.LCEChainNumExplosions > 0 && mod.LCEChainDuration > 0f)
            {
                __instance.StartCoroutine(__instance.HostKatanaChainExplosionRoutine(
                    __instance.hostFloorCounter, slot, position, BraveMathCollege.DegreesToVector(angleDeg), mod));
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private System.Collections.IEnumerator HostKatanaChainExplosionRoutine(
            int startFloor,
            int slot,
            Vector2 startPosition,
            Vector2 direction,
            ComplexProjectileModifier mod)
        {
            int count = mod.LCEChainNumExplosions;
            float duration = mod.LCEChainDuration;
            float perTime = duration / (float)count;
            float[] explosionTimes = new float[count];
            explosionTimes[0] = 0f;
            if (count > 1) explosionTimes[1] = perTime;
            for (int i = 2; i < count; i++) explosionTimes[i] = explosionTimes[i - 1] + perTime;

            Vector2 lastValidPosition = startPosition;
            bool hitWall = false;
            int index = 0;
            float elapsed = 0f;
            Vector2 currentDirection = direction.sqrMagnitude > 0.0001f ? direction.normalized : Vector2.right;
            RoomHandler currentRoom = GameManager.HasInstance && GameManager.Instance.Dungeon != null
                && GameManager.Instance.Dungeon.data != null
                ? GameManager.Instance.Dungeon.data.GetAbsoluteRoomFromPosition(
                    startPosition.ToIntVector2(VectorConversions.Floor))
                : null;
            if (currentRoom != null)
            {
                float enemyDist = -1f;
                AIActor nearest = currentRoom.GetNearestEnemyInDirection(
                    startPosition, currentDirection, 35f, out enemyDist, true, null);
                if (nearest != null && enemyDist < 20f)
                {
                    currentDirection = (nearest.CenterPosition - startPosition).normalized;
                }
            }
            while (elapsed < duration && !IsClient && hosting && sessionStarted
                && hostFloorCounter == startFloor && GameManager.HasInstance
                && GameManager.Instance.Dungeon != null && GameManager.Instance.Dungeon.data != null)
            {
                elapsed += BraveTime.DeltaTime;
                while (index < count && elapsed >= explosionTimes[index])
                {
                    index++;
                    Vector2 targetEnd = startPosition + currentDirection.normalized * mod.LCEChainDistance;
                    Vector2 pt = Vector2.Lerp(startPosition, targetEnd, (float)index / (float)count);
                    IntVector2 cellPos = pt.ToIntVector2(VectorConversions.Floor);
                    if (!GameManager.Instance.Dungeon.data.CheckInBoundsAndValid(cellPos)
                        || GameManager.Instance.Dungeon.data[cellPos].type == CellType.WALL)
                    {
                        hitWall = true;
                    }
                    if (!hitWall) lastValidPosition = pt;
                    int prevSlot = BeginEffectAttributionScope(slot);
                    try
                    {
                        Exploder.Explode(lastValidPosition, mod.LinearChainExplosionData, currentDirection);
                    }
                    finally
                    {
                        EndEffectAttributionScope(prevSlot);
                    }
                }
                yield return null;
            }
        }

        // One native collision spans the damage publication and the projectile's OnHitEnemy delegates.
        private sealed class KillSynergyCollision
        {
            [ThreadStatic] internal static KillSynergyCollision current;
            internal Projectile projectile;
            internal int enemy;
            internal HitTicket hit;
            internal Gun gun;
            internal OnKilledEnemySynergyProcessor processor;
            internal float at;

            public static void Prefix(Projectile __instance, CollisionData __0, out KillSynergyCollision __state)
            {
                __state = current;
                current = null;
                EtgMultiplayerPlugin p = Instance;
                if (p == null || !p.IsClient || !p.sessionStarted || __0 == null || __0.OtherRigidbody == null
                    || __instance.GetComponent<OnKilledEnemySynergyProcessor>() == null) return;
                int id;
                EnemyState enemy;
                if (p.TryFindEnemy(__0.OtherRigidbody.healthHaver, out id, out enemy))
                    current = new KillSynergyCollision { projectile = __instance, enemy = id };
            }

            public static void Finalizer(KillSynergyCollision __state) { current = __state; }
        }

        private static void NoteKillSynergyHitPublished(int enemyId, HitTicket ticket)
        {
            KillSynergyCollision binding = KillSynergyCollision.current;
            if (binding != null && binding.enemy == enemyId && binding.hit.owner == null
                && ticket.owner.poolIndex >= 0) binding.hit = ticket;
        }

        private static void ClientOnKilledSynergyHitPostfix(OnKilledEnemySynergyProcessor __instance,
            Projectile __0, SpeculativeRigidbody __1, bool __2)
        {
            KillSynergyCollision binding = KillSynergyCollision.current;
            EtgMultiplayerPlugin p = Instance;
            PendingEnemyHit hit;
            if (binding == null || binding.projectile != __0 || !p.IsCurrentHit(binding.hit, out hit)) return;
            Gun gun = __0.PossibleSourceGun;
            PlayerController local = GameManager.Instance.PrimaryPlayer;
            if (gun == null || !MasteryHiddenFloorRules.ShouldRecordClientOnKilledSynergyHit(
                p.IsClient, p.sessionStarted, local != null && gun.CurrentOwner == local, __2,
                __instance.TriggersEvenOnJustDamagedEnemy, gun.OwnerHasSynergy(__instance.SynergyToCheck),
                binding.enemy, gun.PickupObjectId)) return;
            binding.gun = gun;
            binding.processor = __instance; // Managed configuration survives the projectile's native destruction.
            binding.at = Time.unscaledTime;
            p.statusMorphKillSynergiesTailState.kills[hit.poolIndex] = binding;
        }

        private void TryTriggerClientOnKilledSynergy(PlayerController local, HealthHaver target, int enemyId, HitTicket sourceHit)
        {
            PendingEnemyHit pending = sourceHit.owner;
            if (pending.poolIndex < 0) return;
            KillSynergyCollision binding = statusMorphKillSynergiesTailState.kills[pending.poolIndex];
            if (binding == null || binding.enemy != enemyId || binding.hit.sequence != sourceHit.sequence
                || binding.hit.generation != sourceHit.generation || binding.hit.lease != sourceHit.lease) return;
            statusMorphKillSynergiesTailState.kills[pending.poolIndex] = null;
            OnKilledEnemySynergyProcessor proc = binding.processor;
            if (binding.gun == null || binding.gun.CurrentOwner != local || !binding.gun.OwnerHasSynergy(proc.SynergyToCheck)) return;
            float hitAt = binding.at;
            float lastActive = OnKilledSynergyLastActiveTimeField != null
                ? (float)OnKilledSynergyLastActiveTimeField.GetValue(null) : -999f;
            if (!MasteryHiddenFloorRules.ShouldTriggerClientOnKilledSynergy(
                true, Time.unscaledTime - hitAt, 2.0f, proc.UsesCooldown, Time.time - lastActive, proc.Cooldown))
            {
                return;
            }
            if (proc.UsesCooldown && OnKilledSynergyLastActiveTimeField != null)
            {
                OnKilledSynergyLastActiveTimeField.SetValue(null, Time.time);
            }
            Vector2 deathPos = target != null && target.specRigidbody != null
                ? target.specRigidbody.UnitCenter
                : (target != null ? target.transform.position.XY() : local.CenterPosition);
            if (proc.DoesRadialBurst && proc.RadialBurst != null)
            {
                proc.RadialBurst.DoBurst(local, deathPos);
            }
            if (proc.DoesRadialSlow && proc.RadialSlow != null)
            {
                RoomHandler room = local.CurrentRoom ?? deathPos.GetAbsoluteRoom();
                proc.RadialSlow.DoRadialSlow(deathPos, room);
            }
            if (proc.AddsDroppedCurrency)
            {
                LootEngine.SpawnCurrency(deathPos, UnityEngine.Random.Range(proc.MinCurrency, proc.MaxCurrency + 1));
            }
            if (proc.SpawnsObject && proc.ObjectToSpawn != null)
            {
                UnityEngine.Object.Instantiate(proc.ObjectToSpawn, deathPos, Quaternion.identity);
            }
        }

        private void ClearMasteryBloodthirstState()
        {
            bloodthirstAccumulator.Reset(int.MinValue);
            clientBloodthirstHitAt.Clear();
        }

        private void ClearMasteryStatusState()
        {
            clientStatusEffectFloor = int.MinValue;
            statusMorphKillSynergiesTailState.clientCharmStatusLastSentAt.Clear();
            clientSpeedStatusLastSentAt.Clear();
            clientBleed.Clear();
            statusMorphKillSynergiesTailState.clientCheeseStatusLastSentAt.Clear();
            clientCheesePartialAccum.Clear();
        }

        private void ClearMasteryStatusEnemyState()
        {
            statusMorphKillSynergiesTailState.clientBeamTransmogFloor = int.MinValue;
            statusMorphKillSynergiesTailState.clientBeamTransmogSentEnemies.Clear();
            Array.Clear(statusMorphKillSynergiesTailState.kills, 0, HitCapacity);
        }
    }
}
