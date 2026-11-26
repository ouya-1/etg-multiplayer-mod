using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Dungeonator;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const byte EnemyHitBlackHoleNova = 0x38;
        private readonly Dictionary<BlackHoleDoer, BlackHoleView> blackHoleNativeFields = new Dictionary<BlackHoleDoer, BlackHoleView>();
        private static readonly FieldInfo blackHoleRadiusSquared = AccessTools.Field(typeof(BlackHoleDoer), "m_radiusSquared");
        private static readonly FieldInfo blackHolePlanetsEaten = AccessTools.Field(typeof(BlackHoleDoer), "m_planetsEaten");
        private static readonly FieldInfo blackHoleOuterLimits = AccessTools.Field(typeof(BlackHoleDoer), "m_cachedOuterLimitsSynergy");
        private static Func<BlackHoleDoer, SpeculativeRigidbody, bool> blackHoleAdjustBody;
        private static Func<BlackHoleDoer, DebrisObject, bool> blackHoleAdjustDebris;

        private void InstallBlackHoleAuthorityHooks(Harmony harmony)
        {
            foreach (string method in new[] { "GetFrameAccelerationForRigidbody", "AdjustRigidbodyVelocity", "AdjustDebrisVelocity" })
                harmony.Patch(AccessTools.Method(typeof(BlackHoleDoer), method),
                    transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "BlackHoleCenterTranspiler"));
            MethodInfo adjust = AccessTools.Method(typeof(BlackHoleDoer), "AdjustRigidbodyVelocity");
            harmony.Patch(adjust, prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "BlackHoleBodyPrefix"),
                finalizer: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "BlackHoleBodyFinalizer"));
            harmony.Patch(AccessTools.Method(typeof(BlackHoleDoer), "OuterLimitsProcessEnemy"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "BlackHoleNovaDamageTranspiler"));
            blackHoleAdjustBody = (Func<BlackHoleDoer, SpeculativeRigidbody, bool>)Delegate.CreateDelegate(
                typeof(Func<BlackHoleDoer, SpeculativeRigidbody, bool>), adjust);
            blackHoleAdjustDebris = (Func<BlackHoleDoer, DebrisObject, bool>)Delegate.CreateDelegate(
                typeof(Func<BlackHoleDoer, DebrisObject, bool>), AccessTools.Method(typeof(BlackHoleDoer), "AdjustDebrisVelocity"));
        }

        public static IEnumerable<CodeInstruction> BlackHoleCenterTranspiler(IEnumerable<CodeInstruction> original)
        {
            List<CodeInstruction> instructions = new List<CodeInstruction>(original);
            MethodInfo body = AccessTools.PropertyGetter(typeof(BraveBehaviour), "specRigidbody");
            MethodInfo center = AccessTools.PropertyGetter(typeof(SpeculativeRigidbody), "UnitCenter");
            MethodInfo replacement = AccessTools.Method(typeof(EtgMultiplayerPlugin), "BlackHolePhysicsCenter");
            MethodInfo planets = AccessTools.Method(typeof(EtgMultiplayerPlugin), "BlackHoleNativeNovaCount");
            for (int index = 0; index < instructions.Count; index++)
            {
                CodeInstruction instruction = instructions[index];
                if (instruction.opcode == OpCodes.Ldfld && Equals(instruction.operand, blackHolePlanetsEaten)
                    && index + 1 < instructions.Count && instructions[index + 1].opcode == OpCodes.Ldc_I4_2)
                { instruction.opcode = OpCodes.Call; instruction.operand = planets; }
                if (instruction.Calls(body) && index + 1 < instructions.Count && instructions[index + 1].Calls(center))
                {
                    instruction.opcode = OpCodes.Call; instruction.operand = replacement;
                    instruction.labels.AddRange(instructions[index + 1].labels);
                    instruction.blocks.AddRange(instructions[index + 1].blocks);
                    index++;
                }
                yield return instruction;
            }
        }

        public static Vector2 BlackHolePhysicsCenter(BlackHoleDoer source)
        {
            EtgMultiplayerPlugin plugin = Instance;
            BlackHoleView view;
            return plugin != null && plugin.blackHoleNativeFields.TryGetValue(source, out view)
                ? view.Frame.PhysicsCenter : source.specRigidbody.UnitCenter;
        }

        public static bool BlackHoleBodyPrefix(BlackHoleDoer __instance, SpeculativeRigidbody other, out int __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            __state = plugin != null ? plugin.applyingEffectAttributionSlot : -1;
            if (plugin == null || !plugin.sessionStarted) return true;
            BlackHoleView view;
            bool remote = plugin.blackHoleNativeFields.TryGetValue(__instance, out view);
            PlayerController owner = __instance.projectile != null ? __instance.projectile.Owner as PlayerController : __instance.SpawningPlayer;
            if (!remote && (owner == null || owner != GameManager.Instance.PrimaryPlayer)) return true;
            if (plugin.IsClient)
            {
                Projectile projectile = other.projectile;
                if (other.aiActor != null || (projectile != null && plugin.remoteProjectileIds.ContainsKey(projectile))) return false;
                if (remote && (projectile == null || projectile.Owner != GameManager.Instance.PrimaryPlayer)) return false;
            }
            else plugin.applyingEffectAttributionSlot = remote ? view.Frame.Slot : 0;
            return true;
        }

        public static void BlackHoleBodyFinalizer(int __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null) plugin.applyingEffectAttributionSlot = __state;
        }

        public static int BlackHoleNativeNovaCount(BlackHoleDoer source)
        {
            EtgMultiplayerPlugin plugin = Instance;
            int planets = (int)blackHolePlanetsEaten.GetValue(source);
            if (plugin == null || !plugin.sessionStarted) return planets;
            BlackHoleView view;
            if (plugin.blackHoleNativeFields.TryGetValue(source, out view))
            {
                if (planets > view.Planets)
                {
                    view.Planets = planets;
                    plugin.ReportBlackHolePlanets(view);
                }
                return 0;
            }
            PlayerController owner = source.projectile != null ? source.projectile.Owner as PlayerController : source.SpawningPlayer;
            if (owner == null || owner != GameManager.Instance.PrimaryPlayer) return planets;
            plugin.CheckBlackHoleNova(source);
            return 0;
        }

        private void ReportBlackHolePlanets(BlackHoleView view)
        {
            BlackHolePresentationWire.Frame report = new BlackHolePresentationWire.Frame {
                Slot = IsClient ? mySlot : (byte)0, Instance = view.Frame.Instance, Sequence = ++blackHoleSequence,
                PlanetReport = true, OwnerSlot = view.Frame.Slot, OwnerBinding = view.Binding, Planets = (uint)view.Planets };
            byte[] packet = BlackHolePresentationWire.Encode(report, ProtocolRevision);
            if (IsClient) SendWorldPacket(packet, manualPeer);
            else
            {
                Peer target = PlayerShotPeer(report.OwnerSlot);
                if (target != null) SendWorldPacket(packet, target.handle);
            }
            view.NextPlanetReport = Time.unscaledTime + GameplayHeartbeatInterval;
        }

        private bool ReceiveBlackHolePlanetReport(BlackHolePresentationWire.Frame report)
        {
            Peer reporter = PlayerShotPeer(report.Slot);
            if (report.OwnerSlot != (IsClient ? mySlot : 0) || report.OwnerBinding != LocalOriginBinding()
                || reporter == null || reporter.originBinding != currentEnvelopeBinding) return false;
            BlackHoleDoer source = null;
            foreach (var pair in blackHoleSources)
                if (pair.Value.Instance == report.Instance)
                {
                    uint previous;
                    if (pair.Value.RemotePlanets.TryGetValue(currentEnvelopeBinding, out previous) && previous >= report.Planets) return false;
                    pair.Value.RemotePlanets[currentEnvelopeBinding] = report.Planets;
                    source = pair.Key;
                    break;
                }
            if (source == null) return false;
            CheckBlackHoleNova(source);
            return true;
        }

        private void CheckBlackHoleNova(BlackHoleDoer source)
        {
            BlackHoleSource tracked;
            if (!blackHoleSources.TryGetValue(source, out tracked) || tracked.NovaTriggered) return;
            long planets = (int)blackHolePlanetsEaten.GetValue(source);
            foreach (uint count in tracked.RemotePlanets.Values) planets += count;
            if (planets <= 2) return;
            tracked.NovaTriggered = true;
            if (source.OuterLimitsVFX != null)
            {
                GameObject effect = SpawnManager.SpawnVFX(source.OuterLimitsVFX);
                effect.GetComponent<tk2dBaseSprite>().PlaceAtPositionByAnchor(source.transform.position.XY(), tk2dBaseSprite.Anchor.MiddleCenter);
            }
            RoomHandler room = source.transform.position.GetAbsoluteRoom();
            if (IsClient)
            {
                foreach (AIActor actor in PlayerReplicaRoomTargets(room, playerProjectileTargets))
                {
                    float distance = (actor.CenterPosition - source.transform.position.XY()).magnitude;
                    if (distance < 100f) source.OuterLimitsProcessEnemy(actor, distance);
                }
            }
            else room.ApplyActionToNearbyEnemies(source.transform.position.XY(), 100f, source.OuterLimitsProcessEnemy);
            AkSoundEngine.PostEvent("Stop_SND_OBJ", source.gameObject);
            AkSoundEngine.PostEvent("Play_WPN_blackhole_impact_01", source.gameObject);
            AkSoundEngine.PostEvent("Play_OBJ_lightning_flash_01", source.gameObject);
            UnityEngine.Object.Destroy(source.gameObject);
        }

        public static IEnumerable<CodeInstruction> BlackHoleNovaDamageTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo damage = AccessTools.Method(typeof(HealthHaver), "ApplyDamage", new[] { typeof(float), typeof(Vector2),
                typeof(string), typeof(CoreDamageTypes), typeof(DamageCategory), typeof(bool), typeof(PixelCollider), typeof(bool) });
            MethodInfo replacement = AccessTools.Method(typeof(EtgMultiplayerPlugin), "BlackHoleNovaDamage");
            foreach (CodeInstruction instruction in instructions)
            {
                if (instruction.Calls(damage))
                {
                    CodeInstruction source = new CodeInstruction(OpCodes.Ldarg_0);
                    source.labels.AddRange(instruction.labels); source.blocks.AddRange(instruction.blocks);
                    yield return source;
                    yield return new CodeInstruction(OpCodes.Call, replacement);
                }
                else yield return instruction;
            }
        }

        public static void BlackHoleNovaDamage(HealthHaver health, float damage, Vector2 direction, string sourceName,
            CoreDamageTypes types, DamageCategory category, bool ignoreFrames, PixelCollider collider, bool ignoreCaps,
            BlackHoleDoer source)
        {
            EtgMultiplayerPlugin plugin = Instance;
            PlayerController owner = source.projectile != null ? source.projectile.Owner as PlayerController : source.SpawningPlayer;
            if (plugin == null || !plugin.sessionStarted || owner != GameManager.Instance.PrimaryPlayer)
            { health.ApplyDamage(damage, direction, sourceName, types, category, ignoreFrames, collider, ignoreCaps); return; }
            object observation = null;
            if (plugin.IsClient && !plugin.BeforeEnemyDamage(health, damage, direction, sourceName, types, category,
                ignoreFrames, collider, ignoreCaps, EnemyHitBlackHoleNova, ref observation)) return;
            int previous = plugin.applyingEffectAttributionSlot;
            plugin.applyingEffectAttributionSlot = 0;
            try { health.ApplyDamage(damage, direction, sourceName, types, category, ignoreFrames, collider, ignoreCaps); }
            finally { plugin.applyingEffectAttributionSlot = previous; }
        }

        private void TickBlackHoleAuthority()
        {
            if (!sessionStarted || ClientRecoveryBlocked || GameManager.Instance.IsLoadingLevel) return;
            foreach (BlackHoleView view in blackHoleViews.Values)
            {
                BlackHolePresentationWire.Frame frame = view.Frame;
                Peer owner = PlayerShotPeer(frame.Slot);
                if (view.Ended || Time.unscaledTime - view.LastReceived > BlackHoleLeaseSeconds
                    || owner == null || owner.originBinding != view.Binding || owner.floor != (IsClient ? myFloor : hostFloorCounter)) continue;
                if (view.Planets > 0 && Time.unscaledTime >= view.NextPlanetReport) ReportBlackHolePlanets(view);
                if (!frame.CoreActive) continue;
                BlackHoleDoer native = view.NativeField;
                bool created = native == null;
                if (created)
                {
                    GameObject root = new GameObject("EtgmBlackHoleField_" + frame.Slot + "_" + frame.Instance);
                    native = root.AddComponent<BlackHoleDoer>();
                    native.enabled = false;
                    view.NativeField = native;
                    blackHoleNativeFields.Add(native, view);
                    blackHolePlanetsEaten.SetValue(native, view.Planets);
                }
                if (created || view.AppliedPhysicsSequence != view.Sequence)
                {
                    native.transform.position = frame.PhysicsCenter.ToVector3ZUp();
                    native.radius = frame.Radius; native.damageRadius = frame.DamageRadius;
                    native.gravitationalForce = frame.Gravity; native.gravitationalForceActors = frame.ActorGravity;
                    native.damageToEnemiesPerSecond = frame.EnemyDps; native.destroysBullets = frame.DestroysBullets;
                    blackHoleRadiusSquared.SetValue(native, frame.RadiusSquared);
                    blackHoleOuterLimits.SetValue(native, frame.OuterLimits);
                    view.AppliedPhysicsSequence = view.Sequence;
                }
                for (int index = 0; index < PhysicsEngine.Instance.AllRigidbodies.Count; index++)
                {
                    SpeculativeRigidbody body = PhysicsEngine.Instance.AllRigidbodies[index];
                    if (body.gameObject.activeSelf && body.enabled) blackHoleAdjustBody(native, body);
                }
                for (int index = 0; index < StaticReferenceManager.AllDebris.Count; index++)
                    blackHoleAdjustDebris(native, StaticReferenceManager.AllDebris[index]);
            }
        }

        private void ClearBlackHoleView(BlackHoleView view)
        {
            view.Visual.Clear();
            if (view.NativeField != null)
            {
                blackHoleNativeFields.Remove(view.NativeField);
                UnityEngine.Object.Destroy(view.NativeField.gameObject);
                view.NativeField = null;
            }
        }
    }
}
