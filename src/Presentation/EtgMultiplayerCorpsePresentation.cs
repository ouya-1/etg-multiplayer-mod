using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    internal sealed class NativeCorpsePolicy : MonoBehaviour
    {
        public bool allowCorpse;
        public Vector2 direction;
    }

    public partial class EtgMultiplayerPlugin : DemonWallDeathTransport.IHost
    {
        private const byte DeathFlagBlackPhantom = 8;
        private const byte DeathFlagEffectTint = 16;
        private const byte DeathFlagZeroCorpseDirection = 32;
        private static readonly FieldInfo CorpseActiveEffects = AccessTools.Field(typeof(GameActor), "m_activeEffects");

        private void InstallCorpsePresentationHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(AIActor), "ForceDeath", new[] { typeof(Vector2), typeof(bool) }),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NativeCorpsePolicyPrefix"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NativeCorpsePolicyPostfix"));
        }

        public static void NativeCorpsePolicyPrefix(AIActor __instance, Vector2 finalDamageDirection, bool allowCorpse)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.hosting || plugin.IsClient || __instance == null) return;
            NativeCorpsePolicy policy = __instance.GetComponent<NativeCorpsePolicy>();
            if (policy == null) policy = __instance.gameObject.AddComponent<NativeCorpsePolicy>();
            policy.allowCorpse = allowCorpse;
            policy.direction = finalDamageDirection;
        }

        public static void NativeCorpsePolicyPostfix(AIActor __instance, bool allowCorpse)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (allowCorpse || plugin == null || !plugin.hosting || plugin.IsClient || __instance == null) return;
            plugin.CaptureFinalizedDeath(__instance.healthHaver);
        }

        private static void CaptureCorpsePresentation(AIActor actor, ref EnemyDeathDescriptor death)
        {
            NativeCorpsePolicy policy = actor.GetComponent<NativeCorpsePolicy>();
            if (actor.IsBlackPhantom && actor.CorpseObject != null && !actor.IsFalling && !actor.StealthDeath
                && (policy == null || policy.allowCorpse) && death.variant != EnemyDeathProfiles.VariantDissolve)
                death.flags |= DeathFlagBlackPhantom;
            Vector2 direction = policy != null ? policy.direction : actor.healthHaver.lastIncurredDamageDirection;
            if (direction == Vector2.zero) death.flags |= DeathFlagZeroCorpseDirection;
            if ((death.tintFlags & EnemyDeathProfiles.TintDeathTint) == 0) return;
            List<GameActorEffect> effects = (List<GameActorEffect>)CorpseActiveEffects.GetValue(actor);
            foreach (GameActorEffect effect in effects)
                if (effect.AppliesDeathTint)
                {
                    death.flags |= DeathFlagEffectTint;
                    break;
                }
        }

        private void PresentBlackPhantomDeath(AIActor actor, EnemyDeathDescriptor? descriptor)
        {
            if (!descriptor.HasValue || (descriptor.Value.flags & DeathFlagBlackPhantom) == 0) return;
            if (GameManager.Options.ShaderQuality != GameOptions.GenericHighMedLowOption.LOW
                && GameManager.Options.ShaderQuality != GameOptions.GenericHighMedLowOption.VERY_LOW && actor.sprite != null)
            {
                Vector3 minimum = actor.sprite.WorldBottomLeft.ToVector3ZisY();
                Vector3 maximum = actor.sprite.WorldTopRight.ToVector3ZisY();
                Vector3 inset = (maximum - minimum) * .15f;
                minimum += inset;
                maximum -= inset;
                int particles = Mathf.CeilToInt(40f * (maximum.x - minimum.x) * (maximum.y - minimum.y));
                GlobalSparksDoer.DoRandomParticleBurst(particles, minimum, maximum, Vector3.up / 2f,
                    120f, .2f, null, UnityEngine.Random.Range(1f, 1.65f), null,
                    GlobalSparksDoer.SparksType.BLACK_PHANTOM_SMOKE);
            }
            actor.PlayEffectOnActor(ResourceCache.Acquire("Global VFX/VFX_BlackPhantomDeath") as GameObject,
                Vector3.zero, false);
        }

        bool DemonWallDeathTransport.IHost.IsClient { get { return IsClient; } }
        bool DemonWallDeathTransport.IHost.SessionStarted { get { return sessionStarted; } }
        uint DemonWallDeathTransport.IHost.SessionEpoch { get { return sessionEpoch; } }
        System.Guid DemonWallDeathTransport.IHost.WireSessionId { get { return wireSessionId; } }
        int DemonWallDeathTransport.IHost.Floor { get { return myFloor; } }
        byte DemonWallDeathTransport.IHost.Revision { get { return ProtocolRevision; } }
        bool DemonWallDeathTransport.IHost.CanCreateEnemyDummies() { return CanCreateEnemyDummies(); }
        bool DemonWallDeathTransport.IHost.IsEnemyTombstoned(int id) { return IsEnemyTombstoned(id); }
        AIActor DemonWallDeathTransport.IHost.ResolveEnemyResourcePrefab(string identity) { return ResolveEnemyResourcePrefab(identity); }
        void DemonWallDeathTransport.IHost.LogBoth(string message) { LogBoth(message); }

        private static DemonWallDeathTransport.Replica ReadDemonWallReplica(EnemyState state)
        {
            return state == null ? new DemonWallDeathTransport.Replica()
                : new DemonWallDeathTransport.Replica { Identity = state, Floor = state.floor, Actor = state.actor, Net = state.net };
        }

        bool DemonWallDeathTransport.IHost.TryGetReplica(int id, out DemonWallDeathTransport.Replica replica)
        {
            EnemyState state;
            bool found = enemyStates.TryGetValue(id, out state);
            replica = ReadDemonWallReplica(state);
            return found;
        }

        private void HandleDemonWallDeath(byte[] data) { demonWallDeathHostState.Binding.Receive(this, data); }
        private bool TryRetainDemonWallDeath(int id, EnemyState state)
        {
            return demonWallDeathHostState.Binding.TryRetain(this, id, ReadDemonWallReplica(state));
        }
        private void TickDemonWallDeathStreams() { demonWallDeathHostState.Binding.TickStreams(this); }
        private void ClearDemonWallDeathStreams() { demonWallDeathHostState.Binding.ClearStreams(); }

        // Cache census looks up this exact holder and its actual scratch list by name.
        private sealed class DemonWallDeathHostState
        {
            internal readonly List<DemonWallDeathCapture> demonWallSendOrder = new List<DemonWallDeathCapture>(32);
            internal readonly DemonWallDeathBinding<DemonWallDeathCapture> Binding;

            internal DemonWallDeathHostState()
            {
                Binding = new DemonWallDeathBinding<DemonWallDeathCapture>(demonWallSendOrder);
            }
        }

        private readonly DemonWallDeathHostState demonWallDeathHostState = new DemonWallDeathHostState();

        private struct DemonWallDeathSendAdapter : DemonWallDeathHost<DemonWallDeathCapture>.IAdapter
        {
            private readonly EtgMultiplayerPlugin plugin;

            internal DemonWallDeathSendAdapter(EtgMultiplayerPlugin plugin) { this.plugin = plugin; }

            public void CollectPeers(PeerHandle[] slots)
            {
                foreach (var pair in plugin.peers)
                    if (pair.Key.IsValid && pair.Value.assignedSlot > 0 && pair.Value.assignedSlot <= 3
                        && pair.Value.lastRx < PeerTimeout)
                        slots[pair.Value.assignedSlot - 1] = pair.Key;
            }

            public DemonWallDeathHost<DemonWallDeathCapture>.Capture ReadCapture(DemonWallDeathCapture capture)
            {
                return new DemonWallDeathHost<DemonWallDeathCapture>.Capture
                {
                    id = capture.id, frame = capture.frame, materialKey = capture.materialKey,
                    sequence = capture.sequence, updatedAt = capture.updatedAt, packet = capture.packet,
                    encodedSequence = capture.encodedSequence, encodedAt = capture.encodedAt,
                    sentSequence = capture.sentSequence, attemptedSequence = capture.attemptedSequence
                };
            }

            public void StorePacket(DemonWallDeathCapture capture, byte[] packet)
            {
                capture.packet = packet;
                if (packet == null) return;
                capture.encodedSequence = capture.sequence;
                capture.encodedAt = capture.updatedAt;
            }

            public void ResetSent(DemonWallDeathCapture capture, int peer) { capture.sentSequence[peer] = 0; }

            public void ResetAttempts(DemonWallDeathCapture capture)
            {
                System.Array.Clear(capture.attemptedSequence, 0, capture.attemptedSequence.Length);
            }

            public SendResult Send(byte[] packet, PeerHandle peer) { return plugin.TrySendWorldPacketToPeer(packet, peer); }
            public void EndCapture(DemonWallDeathCapture capture) { EndDemonWallDeathCapture(capture); }
            public void LogFailure(System.Exception error) { plugin.LogBoth("DemonWall death send failed: " + error); }
        }

        private void TickDemonWallDeathSender()
        {
            demonWallDeathHostState.Binding.TickSender(EnsureDemonWallCaptureScope(), demonWallDeathCaptures, workGovernor,
                ProtocolRevision, new DemonWallDeathSendAdapter(this));
        }

        private void ClearDemonWallDeathSender()
        {
            demonWallDeathHostState.Binding.ClearSender();
        }
    }
}
