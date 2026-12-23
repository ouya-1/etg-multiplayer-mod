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

        // Instance is monotonic per sender. Keep holes for out-of-order births;
        // older-than-window births stay closed, but already-live fields still update.
        private struct BlackHoleTerminals
        {
            private uint binding, newest;
            private ulong ended;

            internal bool Closed(uint origin, uint instance)
            {
                if (ended == 0 || binding != origin) return false;
                int age = unchecked((int)(newest - instance));
                return age >= 64 || (age >= 0 && (ended & (1UL << age)) != 0);
            }

            internal void Close(uint origin, uint instance)
            {
                int delta = unchecked((int)(instance - newest));
                if (ended == 0 || binding != origin || delta > 0)
                {
                    ended = binding == origin && delta > 0 && delta < 64 ? (ended << delta) | 1UL : 1UL;
                    binding = origin;
                    newest = instance;
                }
                else if (delta > -64) ended |= 1UL << -delta;
            }
        }

        private readonly BlackHoleTerminals[] blackHoleTerminals = new BlackHoleTerminals[MaxPeers + 1];

        // The host may relay End ahead of the roster or the replacement identity.
        // Keep only value data, not the borrowed packet. Slot teardown can precede
        // installing the new binding, so it must not discard those future Ends.
        private struct PendingBlackHoleEnd
        {
            internal System.Guid Wire;
            internal uint Epoch, Binding, Instance, Sequence;
            internal int Floor;
            internal byte Slot;
        }

        private const int PendingBlackHoleLimit = 64;
        private readonly List<PendingBlackHoleEnd> pendingBlackHoleEnds =
            new List<PendingBlackHoleEnd>(PendingBlackHoleLimit);

        private void DeferBlackHoleEnd(BlackHolePresentationWire.Frame frame)
        {
            for (int i = 0; i < pendingBlackHoleEnds.Count; i++)
            {
                PendingBlackHoleEnd prior = pendingBlackHoleEnds[i];
                if (prior.Slot != frame.Slot || prior.Binding != currentEnvelopeBinding
                    || prior.Instance != frame.Instance || prior.Floor != myFloor
                    || prior.Epoch != sessionEpoch || prior.Wire != wireSessionId) continue;
                if (unchecked((int)(frame.Sequence - prior.Sequence)) <= 0) return;
                pendingBlackHoleEnds.RemoveAt(i);
                break;
            }
            if (pendingBlackHoleEnds.Count == PendingBlackHoleLimit) pendingBlackHoleEnds.RemoveAt(0);
            pendingBlackHoleEnds.Add(new PendingBlackHoleEnd { Wire = wireSessionId, Epoch = sessionEpoch,
                Floor = myFloor, Slot = frame.Slot, Binding = currentEnvelopeBinding,
                Instance = frame.Instance, Sequence = frame.Sequence });
        }

        private void MergeBlackHoleEnds()
        {
            for (int i = pendingBlackHoleEnds.Count - 1; i >= 0; i--)
            {
                PendingBlackHoleEnd end = pendingBlackHoleEnds[i];
                if (end.Wire != wireSessionId || end.Epoch != sessionEpoch || end.Floor != myFloor
                    || end.Slot == mySlot) { pendingBlackHoleEnds.RemoveAt(i); continue; }
                Peer owner = PlayerShotPeer(end.Slot);
                // Bindings increase monotonically within a wire session.
                if (owner == null || owner.originBinding < end.Binding) continue;
                pendingBlackHoleEnds.RemoveAt(i);
                if (owner.originBinding != end.Binding) continue;
                BlackHoleView view;
                if (blackHoleViews.TryGetValue(PlayerShotKey(end.Slot, end.Instance), out view)
                    && view.Binding == end.Binding)
                {
                    if (unchecked((int)(end.Sequence - view.Sequence)) > 0) RetireBlackHole(view, true);
                }
                else blackHoleTerminals[end.Slot].Close(end.Binding, end.Instance);
            }
        }

        private sealed class BlackHoleView
        {
            internal uint Binding, Sequence;
            internal float LastReceived;
            internal bool Retired;
            internal readonly BlackHolePresentationVisual Visual = new BlackHolePresentationVisual();
            internal BlackHolePresentationWire.Frame Frame;
            internal BlackHoleDoer NativeField;
            internal uint AppliedPhysicsSequence;
            internal int Planets;
            internal float NextPlanetReport;
            internal readonly List<int> Bodies = new List<int>(), Debris = new List<int>();
        }

        private readonly Dictionary<BlackHoleDoer, BlackHoleSource> blackHoleSources = new Dictionary<BlackHoleDoer, BlackHoleSource>();
        private readonly Dictionary<ulong, BlackHoleView> blackHoleViews = new Dictionary<ulong, BlackHoleView>();
        private readonly List<BlackHoleDoer> blackHoleRetiredSources = new List<BlackHoleDoer>();
        // Keep original field order even when Dictionary reuses a removed slot.
        private readonly List<BlackHoleView> blackHoleActive = new List<BlackHoleView>();
        private uint blackHoleInstance;
        private readonly BlackHolePresentationSequenceCore blackHoleFrames = new BlackHolePresentationSequenceCore();

        private sealed class BlackHolePresentationSequenceCore
        {
            private uint blackHoleSequence;

            // Samples, Ends and planet reports share a sequence at frame construction.
            internal uint NextFrame() { return ++blackHoleSequence; }
        }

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
                Sequence = plugin.blackHoleFrames.NextFrame(), Center = __instance.sprite.WorldCenter,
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
                Instance = tracked.Instance, Sequence = blackHoleFrames.NextFrame(), Ended = true };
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
                        SendWrappedPoseForOrigin(packet, (ushort)hostFloorCounter, connection.originBinding, target.handle);
                }
                return;
            }
            if (!ReceiveBlackHole(packet)) return;
            RelayWrappedPoseForOrigin(packet, (ushort)hostFloorCounter, connection);
        }

        // PlayerShotPeer returns a connection on the host and a pose on a client.
        private bool BlackHoleOwnerOnFloor(Peer owner)
        {
            return IsClient ? owner.floor == myFloor : owner.loadedFloor == hostFloorCounter;
        }

        private bool ReceiveBlackHole(byte[] packet)
        {
            BlackHolePresentationWire.Frame frame = BlackHolePresentationWire.ReadValidated(packet);
            if (frame.PlanetReport) return ReceiveBlackHolePlanetReport(frame);
            if (frame.Slot == (IsClient ? mySlot : 0) || currentEnvelopeBinding == 0) return false;
            Peer owner = PlayerShotPeer(frame.Slot);
            if (owner == null || owner.originBinding != currentEnvelopeBinding)
            {
                if (IsClient && frame.Ended && (owner == null || owner.originBinding < currentEnvelopeBinding))
                    DeferBlackHoleEnd(frame);
                return false;
            }
            if (IsClient && pendingBlackHoleEnds.Count != 0) MergeBlackHoleEnds();
            // The envelope already matched this floor. End can precede FloorReady or the owner's pose.
            if (!frame.Ended && !BlackHoleOwnerOnFloor(owner)) return false;
            ulong key = PlayerShotKey(frame.Slot, frame.Instance);
            BlackHoleView view;
            if (blackHoleViews.TryGetValue(key, out view) && view.Binding != currentEnvelopeBinding)
            {
                RetireBlackHole(view, false);
                view = null;
            }

            // The wire has no source clock. Expiry is terminal on the receiver's
            // clock, including when the next receive runs before this frame's Tick.
            float now = Time.unscaledTime;
            if (view == null)
            {
                if (blackHoleTerminals[frame.Slot].Closed(currentEnvelopeBinding, frame.Instance)) return false;
            }
            else if (now - view.LastReceived > BlackHoleLeaseSeconds)
            {
                RetireBlackHole(view, true);
                return frame.Ended && unchecked((int)(frame.Sequence - view.Sequence)) > 0;
            }
            else if (unchecked((int)(frame.Sequence - view.Sequence)) <= 0) return false;

            if (frame.Ended)
            {
                if (view != null) RetireBlackHole(view, true);
                else blackHoleTerminals[frame.Slot].Close(currentEnvelopeBinding, frame.Instance);
                return true;
            }
            if (view == null)
            {
                view = new BlackHoleView { Binding = currentEnvelopeBinding };
                blackHoleViews.Add(key, view);
                blackHoleActive.Add(view);
            }
            view.Sequence = frame.Sequence;
            view.LastReceived = now;
            view.Frame = frame;
            view.Visual.Apply(frame);
            return true;
        }

        private void RetireBlackHole(BlackHoleView view, bool terminal)
        {
            if (terminal) blackHoleTerminals[view.Frame.Slot].Close(view.Binding, view.Frame.Instance);
            blackHoleViews.Remove(PlayerShotKey(view.Frame.Slot, view.Frame.Instance));
            blackHoleActive.Remove(view);
            ClearBlackHoleView(view);
        }

        public static void BlackHoleBeforeRender()
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            foreach (BlackHoleView view in plugin.blackHoleActive) view.Visual.RefreshCenter();
        }

        private void TickBlackHolePresentation()
        {
            if (!sessionStarted || ClientRecoveryBlocked || GameManager.Instance.IsLoadingLevel)
            {
                ClearBlackHolePresentation(!sessionStarted);
                return;
            }
            if (IsClient && pendingBlackHoleEnds.Count != 0) MergeBlackHoleEnds();
            blackHoleRetiredSources.Clear();
            foreach (var pair in blackHoleSources)
                if (pair.Key == null || !pair.Key.enabled || !pair.Key.gameObject.activeInHierarchy)
                    blackHoleRetiredSources.Add(pair.Key);
            foreach (BlackHoleDoer source in blackHoleRetiredSources) EndBlackHoleSource(source);
            for (int i = blackHoleActive.Count - 1; i >= 0; i--)
            {
                BlackHoleView view = blackHoleActive[i];
                Peer owner = PlayerShotPeer(view.Frame.Slot);
                if (owner == null || owner.originBinding != view.Binding) RetireBlackHole(view, false);
                else if (!BlackHoleOwnerOnFloor(owner)
                    || Time.unscaledTime - view.LastReceived > BlackHoleLeaseSeconds) RetireBlackHole(view, true);
            }
        }

        private void ClearBlackHolePresentationSlot(int slot)
        {
            if (slot >= 0 && slot < blackHoleTerminals.Length) blackHoleTerminals[slot] = new BlackHoleTerminals();
            for (int i = blackHoleActive.Count - 1; i >= 0; i--)
                if (blackHoleActive[i].Frame.Slot == slot) RetireBlackHole(blackHoleActive[i], false);
        }

        private void ClearBlackHolePresentation(bool reset = true)
        {
            if (reset)
            {
                System.Array.Clear(blackHoleTerminals, 0, blackHoleTerminals.Length);
                pendingBlackHoleEnds.Clear();
            }
            foreach (BlackHoleView view in blackHoleActive)
            {
                if (!reset) blackHoleTerminals[view.Frame.Slot].Close(view.Binding, view.Frame.Instance);
                ClearBlackHoleView(view);
            }
            blackHoleViews.Clear(); blackHoleActive.Clear(); blackHoleSources.Clear(); blackHoleRetiredSources.Clear();
            blackHoleNativeFields.Clear();
        }
    }
}
