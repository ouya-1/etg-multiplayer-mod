using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const byte MsgBlackHoleState = BlackHolePresentationWire.StateMessage;
        private const byte MsgBlackHoleEnd = BlackHolePresentationWire.EndMessage;
        private const float BlackHoleLeaseSeconds = 0.75f;

        private sealed class BlackHoleSource
        {
            internal uint Instance;
            internal float NextSample;
            internal bool CoreActive;
            internal bool NovaTriggered;
            internal readonly Dictionary<uint, uint> RemotePlanets = new Dictionary<uint, uint>();
        }

        private sealed class BlackHoleView
        {
            internal uint Binding, Sequence;
            internal bool Ended;
            internal float LastReceived;
            internal readonly BlackHolePresentationVisual Visual = new BlackHolePresentationVisual();
            internal BlackHolePresentationWire.Frame Frame;
            internal BlackHoleDoer NativeField;
            internal uint AppliedPhysicsSequence;
            internal int Planets;
            internal float NextPlanetReport;
        }

        private readonly Dictionary<BlackHoleDoer, BlackHoleSource> blackHoleSources = new Dictionary<BlackHoleDoer, BlackHoleSource>();
        private readonly Dictionary<ulong, BlackHoleView> blackHoleViews = new Dictionary<ulong, BlackHoleView>();
        private readonly List<BlackHoleDoer> blackHoleRetiredSources = new List<BlackHoleDoer>();
        private readonly List<ulong> blackHoleRetiredViews = new List<ulong>();
        private uint blackHoleInstance, blackHoleSequence;

        private void InstallBlackHolePresentationHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(BlackHoleDoer), "LateUpdate"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "BlackHoleLateUpdatePrefix"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "BlackHoleLateUpdatePostfix"));
            harmony.Patch(AccessTools.Method(typeof(BlackHoleDoer), "OnDestroy"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "BlackHoleDestroyedPrefix"));
            harmony.Patch(AccessTools.Method(typeof(Pixelator), "OnRenderImage"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "BlackHoleBeforeRender"));
            InstallBlackHoleAuthorityHooks(harmony);
        }

        public static void BlackHoleLateUpdatePrefix(int ___m_currentPhase, bool ___m_currentPhaseInitiated,
            float ___m_currentPhaseTimer, out bool __state)
        { __state = ___m_currentPhase == 1 && ___m_currentPhaseInitiated && ___m_currentPhaseTimer > 0f; }

        public static void BlackHoleLateUpdatePostfix(BlackHoleDoer __instance, Material ___m_distortMaterial,
            float ___m_radiusSquared, bool ___m_cachedOuterLimitsSynergy, bool __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || plugin.ClientRecoveryBlocked || GameManager.Instance.IsLoadingLevel
                || !__instance.gameObject.activeInHierarchy || ___m_distortMaterial == null) return;
            PlayerController owner = __instance.projectile != null ? __instance.projectile.Owner as PlayerController : __instance.SpawningPlayer;
            if (owner == null || owner != GameManager.Instance.PrimaryPlayer) return;
            BlackHoleSource source;
            if (!plugin.blackHoleSources.TryGetValue(__instance, out source))
            {
                source = new BlackHoleSource { Instance = ++plugin.blackHoleInstance };
                plugin.blackHoleSources.Add(__instance, source);
            }
            bool coreActive = __state;
            if (coreActive == source.CoreActive && Time.unscaledTime < source.NextSample) return;
            BlackHolePresentationWire.Frame frame = new BlackHolePresentationWire.Frame {
                Slot = plugin.IsClient ? plugin.mySlot : (byte)0, Instance = source.Instance,
                Sequence = ++plugin.blackHoleSequence, Center = __instance.sprite.WorldCenter,
                Strength = ___m_distortMaterial.GetFloat("_Strength"), TimePulse = ___m_distortMaterial.GetFloat("_TimePulse"),
                RadiusFactor = ___m_distortMaterial.GetFloat("_RadiusFactor"),
                CoreActive = coreActive, PhysicsCenter = __instance.specRigidbody.UnitCenter,
                Radius = __instance.radius, RadiusSquared = ___m_radiusSquared, Gravity = __instance.gravitationalForce,
                ActorGravity = __instance.gravitationalForceActors, DamageRadius = __instance.damageRadius,
                EnemyDps = __instance.damageToEnemiesPerSecond, DestroysBullets = __instance.destroysBullets,
                OuterLimits = ___m_cachedOuterLimitsSynergy };
            byte[] packet = BlackHolePresentationWire.Encode(frame, ProtocolRevision);
            if (plugin.IsClient) plugin.SendWorldPacket(packet, plugin.manualPeer); else plugin.BroadcastWorldPacket(packet);
            source.NextSample = Time.unscaledTime + ProjectileSnapshotInterval;
            source.CoreActive = coreActive;
        }

        public static void BlackHoleDestroyedPrefix(BlackHoleDoer __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null) plugin.EndBlackHoleSource(__instance);
        }

        private void EndBlackHoleSource(BlackHoleDoer source)
        {
            BlackHoleSource tracked;
            if (!blackHoleSources.TryGetValue(source, out tracked)) return;
            BlackHolePresentationWire.Frame frame = new BlackHolePresentationWire.Frame { Slot = IsClient ? mySlot : (byte)0,
                Instance = tracked.Instance, Sequence = ++blackHoleSequence, Ended = true };
            byte[] packet = BlackHolePresentationWire.Encode(frame, ProtocolRevision);
            if (IsClient) SendWorldPacket(packet, manualPeer); else BroadcastWorldPacket(packet);
            blackHoleSources.Remove(source);
        }

        private void HandleBlackHoleUplink(byte[] packet, Peer connection)
        {
            if (packet[5] != connection.assignedSlot || currentEnvelopeBinding != connection.originBinding) return;
            if (packet[4] == MsgBlackHoleEnd && packet[7] == 1)
            {
                BlackHolePresentationWire.Frame report = BlackHolePresentationWire.ReadValidated(packet);
                if (report.OwnerSlot == 0) ReceiveBlackHolePlanetReport(report);
                else
                {
                    Peer target = PlayerShotPeer(report.OwnerSlot);
                    if (target != null && target.originBinding == report.OwnerBinding)
                        SendTo(WrapPoseForOrigin(packet, (ushort)hostFloorCounter, connection.originBinding), target.handle);
                }
                return;
            }
            if (!ReceiveBlackHole(packet)) return;
            byte[] wrapped = WrapPoseForOrigin(packet, (ushort)hostFloorCounter, connection.originBinding);
            foreach (Peer recipient in peers.Values)
                if (recipient != connection && recipient.assignedSlot > 0) SendTo(wrapped, recipient.handle);
        }

        private bool ReceiveBlackHole(byte[] packet)
        {
            BlackHolePresentationWire.Frame frame = BlackHolePresentationWire.ReadValidated(packet);
            if (frame.PlanetReport) return ReceiveBlackHolePlanetReport(frame);
            Peer owner = PlayerShotPeer(frame.Slot);
            if (frame.Slot == (IsClient ? mySlot : 0) || owner == null || owner.originBinding != currentEnvelopeBinding) return false;
            ulong key = PlayerShotKey(frame.Slot, frame.Instance);
            BlackHoleView view;
            if (!blackHoleViews.TryGetValue(key, out view) || view.Binding != currentEnvelopeBinding)
            {
                if (view != null) ClearBlackHoleView(view);
                view = new BlackHoleView { Binding = currentEnvelopeBinding };
                blackHoleViews[key] = view;
            }
            else if (view.Ended || unchecked((int)(frame.Sequence - view.Sequence)) <= 0) return false;
            view.Sequence = frame.Sequence; view.Ended = frame.Ended; view.LastReceived = Time.unscaledTime;
            view.Frame = frame;
            if (frame.Ended) ClearBlackHoleView(view);
            view.Visual.Apply(frame);
            return true;
        }

        public static void BlackHoleBeforeRender()
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            foreach (BlackHoleView view in plugin.blackHoleViews.Values) view.Visual.RefreshCenter();
        }

        private void TickBlackHolePresentation()
        {
            if (!sessionStarted || ClientRecoveryBlocked || GameManager.Instance.IsLoadingLevel)
            {
                ClearBlackHolePresentation();
                return;
            }
            blackHoleRetiredSources.Clear();
            foreach (var pair in blackHoleSources)
                if (pair.Key == null || !pair.Key.enabled || !pair.Key.gameObject.activeInHierarchy)
                    blackHoleRetiredSources.Add(pair.Key);
            foreach (BlackHoleDoer source in blackHoleRetiredSources) EndBlackHoleSource(source);
            blackHoleRetiredViews.Clear();
            foreach (var pair in blackHoleViews)
            {
                Peer owner = PlayerShotPeer((int)(pair.Key >> 32));
                BlackHoleView view = pair.Value;
                if (owner == null || owner.originBinding != view.Binding)
                {
                    ClearBlackHoleView(view);
                    blackHoleRetiredViews.Add(pair.Key);
                }
                else if (owner.floor != (IsClient ? myFloor : hostFloorCounter)
                    || (!view.Ended && Time.unscaledTime - view.LastReceived > BlackHoleLeaseSeconds)) ClearBlackHoleView(view);
            }
            foreach (ulong key in blackHoleRetiredViews) blackHoleViews.Remove(key);
        }

        private void ClearBlackHolePresentationSlot(int slot)
        {
            blackHoleRetiredViews.Clear();
            foreach (var pair in blackHoleViews)
                if ((int)(pair.Key >> 32) == slot) { ClearBlackHoleView(pair.Value); blackHoleRetiredViews.Add(pair.Key); }
            foreach (ulong key in blackHoleRetiredViews) blackHoleViews.Remove(key);
        }

        private void ClearBlackHolePresentation()
        {
            foreach (BlackHoleView view in blackHoleViews.Values) ClearBlackHoleView(view);
            blackHoleViews.Clear(); blackHoleSources.Clear(); blackHoleRetiredSources.Clear(); blackHoleRetiredViews.Clear();
            blackHoleNativeFields.Clear();
        }
    }
}
