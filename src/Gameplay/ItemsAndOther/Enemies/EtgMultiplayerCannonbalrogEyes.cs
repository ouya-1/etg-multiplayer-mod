using System;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin : CannonbalrogSmokeTransport.IHost, CannonbalrogSmokeCaptureService.IHost, CannonbalrogSmokeHostFlow.IHost
    {
        private const string CannonbalrogEyeGuid = "5e0af7f7d9de4755a68d2fd3bbc15df4";

        private static VFXPool CannonbalrogEyePool(AIActor actor, byte kind)
        {
            if (actor == null || actor.EnemyGuid != CannonbalrogEyeGuid || actor.aiAnimator == null
                || actor.aiAnimator.OtherVFX == null) return null;
            string name = kind == BeholsterChargeWire.CannonEyeFlash ? "eyeflash"
                : (kind == BeholsterChargeWire.CannonEyeLoop ? "shoot_vfx" : null);
            if (name == null) return null;
            VFXPool result = null;
            bool found = false;
            foreach (AIAnimator.NamedVFXPool entry in actor.aiAnimator.OtherVFX)
            {
                if (entry == null || entry.name != name) continue;
                if (found) return null;
                found = true;
                result = entry.vfxPool;
            }
            return result;
        }

        private ChargeOwner TrackCannonbalrogEyeOwner(int id, AIActor actor)
        {
            EnemyState state;
            if (IsClient || !hosting || !sessionStarted || !CanCreateEnemyDummies()
                || actor == null || actor.EnemyGuid != CannonbalrogEyeGuid || actor.CompanionOwner != null
                || actor.IsGone || actor.healthHaver == null || actor.healthHaver.IsDead
                || id < 0 || id > ushort.MaxValue || IsEnemyTombstoned(id)
                || !enemyStates.TryGetValue(id, out state) || !object.ReferenceEquals(state.actor, actor)
                || state.floor != hostFloorCounter) return null;
            ChargeOwner owner;
            bool known = chargeOwners.TryGetValue(id, out owner);
            VFXPool flash = CannonbalrogEyePool(actor, BeholsterChargeWire.CannonEyeFlash);
            VFXPool loop = CannonbalrogEyePool(actor, BeholsterChargeWire.CannonEyeLoop);
            if (known && object.ReferenceEquals(owner.actor, actor)
                && object.ReferenceEquals(owner.cannonEyeFlashPool, flash)
                && object.ReferenceEquals(owner.cannonEyeLoopPool, loop)) return owner;
            if (!known && flash == null && loop == null) return null;
            if (!chargeOwners.ContainsKey(id) && chargeOwners.Count >= BeholsterChargeWire.MaxOwners) return null;
            uint nextId = known ? owner.nextId : 0;
            float visibleAt = known ? owner.visibleAt : -1000f;
            chargeOwners[id] = owner = new ChargeOwner {
                actor = actor, cannonEyeFlashPool = flash, cannonEyeLoopPool = loop,
                nextId = nextId, visibleAt = visibleAt };
            return owner;
        }

        private void InstallCannonbalrogEyeHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(AIAnimator), "PlayVfx",
                new[] { typeof(string), typeof(Vector2?), typeof(Vector2?), typeof(Vector2?) }),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "CannonbalrogEyePostfix"));
        }

        public static void CannonbalrogEyePostfix(AIAnimator __instance, string name)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.hosting || !plugin.sessionStarted
                || !plugin.CanCreateEnemyDummies() || __instance == null
                || (name != "eyeflash" && name != "shoot_vfx" && name != "intro_shoot")) return;
            try
            {
                AIActor actor = __instance.aiActor;
                int id;
                if (actor == null || !object.ReferenceEquals(actor.aiAnimator, __instance)
                    || !plugin.TryFindEnemyActor(actor, out id)) return;
                if (name == "intro_shoot") { plugin.ObserveMimicIntro(id, actor); return; }
                ChargeOwner owner = plugin.TrackCannonbalrogEyeOwner(id, actor);
                if (owner != null) plugin.SampleBeholsterCharge(id, owner, true);
            }
            catch (Exception e) { plugin.ChargeObservationFailed(e); }
        }

        // W16-02: native smoke ports and per-instance storage.
        // CacheCensus enumerates this exact nested holder and its real dictionary.
        private sealed class CannonbalrogSmokeTransportState
        {
            internal readonly System.Collections.Generic.Dictionary<ushort, CannonbalrogSmokeTransport.CannonbalrogSmokeStream> cannonbalrogSmokeStreams =
                new System.Collections.Generic.Dictionary<ushort, CannonbalrogSmokeTransport.CannonbalrogSmokeStream>();
            internal readonly CannonbalrogSmokeTransport Receiver;
            internal CannonbalrogSmokeTransportState()
            {
                Receiver = new CannonbalrogSmokeTransport(cannonbalrogSmokeStreams);
            }
        }

        private readonly CannonbalrogSmokeTransportState cannonbalrogSmokeTransportState = new CannonbalrogSmokeTransportState();
        private CannonbalrogSmokeTransport cannonbalrogSmokeTransport { get { return cannonbalrogSmokeTransportState.Receiver; } }

        bool CannonbalrogSmokeTransport.IHost.IsClient { get { return IsClient; } }
        bool CannonbalrogSmokeTransport.IHost.SessionStarted { get { return sessionStarted; } }
        int CannonbalrogSmokeTransport.IHost.MyFloor { get { return myFloor; } }
        bool CannonbalrogSmokeTransport.IHost.CanCreateEnemyDummies() { return CanCreateEnemyDummies(); }
        bool CannonbalrogSmokeTransport.IHost.IsEnemyTombstoned(ushort id) { return IsEnemyTombstoned(id); }
        AIActor CannonbalrogSmokeTransport.IHost.ResolveTemplate() { return ResolveEnemyResourcePrefab(CannonbalrogSmokeResources.Guid) as AIActor; }
        void CannonbalrogSmokeTransport.IHost.LogBoth(string message) { LogBoth(message); }

        bool CannonbalrogSmokeTransport.IHost.TryGetReplica(ushort id, out CannonbalrogSmokeTransport.Replica replica)
        {
            EnemyState state;
            bool found = enemyStates.TryGetValue(id, out state);
            replica = state == null ? new CannonbalrogSmokeTransport.Replica()
                : new CannonbalrogSmokeTransport.Replica(state.actor, state.floor, state.net);
            return found;
        }

        private void HandleCannonbalrogSmoke(byte[] data) { cannonbalrogSmokeTransport.HandleCannonbalrogSmoke(this, ProtocolRevision, data); }
        private void TickCannonbalrogSmokeStreams() { cannonbalrogSmokeTransport.TickCannonbalrogSmokeStreams(this); }
        private void ClearCannonbalrogSmokeStreams() { cannonbalrogSmokeTransport.ClearCannonbalrogSmokeStreams(); }

        private bool CanCaptureCannonbalrogSmoke()
        {
            return !IsClient && hosting && sessionStarted && CanCreateEnemyDummies();
        }

        private CannonbalrogSmokeCaptureService SmokeCaptureService { get { return cannonbalrogSmokeHostState.Capture; } }
        private void TickCannonbalrogSmokeCaptures() { SmokeCaptureService.TickCannonbalrogSmokeCaptures(this); }
        private void ClearCannonbalrogSmokeCaptures() { SmokeCaptureService.ClearCannonbalrogSmokeCaptures(this); }

        bool CannonbalrogSmokeCaptureService.IHost.CanCapture() { return CanCaptureCannonbalrogSmoke(); }
        bool CannonbalrogSmokeCaptureService.IHost.HasLiveBosses { get { return HasLiveBosses; } }
        int CannonbalrogSmokeCaptureService.IHost.Floor { get { return hostFloorCounter; } }
        bool CannonbalrogSmokeCaptureService.IHost.IsTombstoned(int id) { return IsEnemyTombstoned(id); }
        Coroutine CannonbalrogSmokeCaptureService.IHost.Start(System.Collections.IEnumerator routine) { return StartCoroutine(routine); }
        void CannonbalrogSmokeCaptureService.IHost.Stop(Coroutine routine) { StopCoroutine(routine); }
        void CannonbalrogSmokeCaptureService.IHost.Log(string message) { LogBoth(message); }
        private static CannonbalrogSmokeCaptureService.Owner SmokeCaptureOwner(EnemyState state)
        {
            return state == null ? new CannonbalrogSmokeCaptureService.Owner()
                : new CannonbalrogSmokeCaptureService.Owner(state.floor, state.actor);
        }
        bool CannonbalrogSmokeCaptureService.IHost.TryGetOwner(int id, out CannonbalrogSmokeCaptureService.Owner owner)
        {
            EnemyState state;
            bool found = enemyStates.TryGetValue(id, out state);
            owner = SmokeCaptureOwner(state);
            return found;
        }
        void CannonbalrogSmokeCaptureService.IHost.SampleOwners(CannonbalrogSmokeCaptureService service)
        {
            foreach (var pair in enemyStates) service.SampleOwner(this, pair.Key, SmokeCaptureOwner(pair.Value));
        }

        internal sealed class CannonbalrogSmokeHostState
        {
            // Keep the live map visible to the one-level CacheCensus holder walk.
            private readonly System.Collections.Generic.Dictionary<int, CannonbalrogSmokeCaptureService.CannonbalrogSmokeCapture> cannonbalrogSmokeCaptures =
                new System.Collections.Generic.Dictionary<int, CannonbalrogSmokeCaptureService.CannonbalrogSmokeCapture>();
            internal readonly CannonbalrogSmokeCaptureService Capture;
            internal CannonbalrogSmokeHostState()
            {
                Capture = new CannonbalrogSmokeCaptureService(cannonbalrogSmokeCaptures);
            }
            public readonly CannonbalrogSmokeSender cannonbalrogSmokeSender = new CannonbalrogSmokeSender();
            public readonly System.Collections.Generic.List<PeerHandle> cannonbalrogSmokePeers = new System.Collections.Generic.List<PeerHandle>();
            public object cannonbalrogSmokeWorld;
            public Guid cannonbalrogSmokeSession;
            public uint cannonbalrogSmokeEpoch, cannonbalrogSmokePumpFrame;
            public int cannonbalrogSmokeFloor, cannonbalrogSmokeHostErrors;
            public bool cannonbalrogSmokeHostBound, cannonbalrogSmokePumped;
            public float cannonbalrogSmokeHostClock;
            public float cannonbalrogSmokeHostDiagAt;
            public double cannonbalrogSmokeBatchStart;
            public bool cannonbalrogSmokeFirstPacket;
            public Func<PeerHandle, byte[], SendResult> cannonbalrogSmokeSend;
        }

        private readonly CannonbalrogSmokeHostState cannonbalrogSmokeHostState = new CannonbalrogSmokeHostState();

        object CannonbalrogSmokeHostFlow.IHost.CaptureWorld()
        {
            var gm = GameManager.Instance;
            return CanCaptureCannonbalrogSmoke() && gm != null && !gm.IsLoadingLevel && gm.Dungeon != null ? gm.Dungeon : null;
        }
        float CannonbalrogSmokeHostFlow.IHost.Now { get { return Time.unscaledTime; } }
        uint CannonbalrogSmokeHostFlow.IHost.FrameId { get { return workGovernor.FrameId; } }
        uint CannonbalrogSmokeHostFlow.IHost.Epoch { get { return sessionEpoch; } }
        Guid CannonbalrogSmokeHostFlow.IHost.Session { get { return wireSessionId; } }
        int CannonbalrogSmokeHostFlow.IHost.Floor { get { return hostFloorCounter; } }
        byte CannonbalrogSmokeHostFlow.IHost.Revision { get { return ProtocolRevision; } }
        void CannonbalrogSmokeHostFlow.IHost.ClearCaptures() { ClearCannonbalrogSmokeCaptures(); }
        void CannonbalrogSmokeHostFlow.IHost.CollectPeers(System.Collections.Generic.List<PeerHandle> result)
        {
            foreach (var pair in peers)
                if (pair.Value.assignedSlot > 0 && pair.Value.assignedSlot <= CannonbalrogSmokeSender.MaxPeers
                    && pair.Value.lastRx < PeerTimeout)
                    result.Add(pair.Key);
        }
        void CannonbalrogSmokeHostFlow.IHost.Enter() { workGovernor.Enter(FrameWorkGovernor.PhaseMesh, (System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency)); }
        void CannonbalrogSmokeHostFlow.IHost.Exit() { workGovernor.Exit((System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency)); }
        bool CannonbalrogSmokeHostFlow.IHost.Reserve(out double estimate, out double start) { return ReserveCannonbalrogSmokeWork(out estimate, out start); }
        void CannonbalrogSmokeHostFlow.IHost.Settle(double estimate, double start) { SettleCannonbalrogSmokeWork(estimate, start); }
        SendResult CannonbalrogSmokeHostFlow.IHost.Send(PeerHandle peer, byte[] packet) { return SendCannonbalrogSmokePacket(peer, packet); }
        void CannonbalrogSmokeHostFlow.IHost.Log(string text) { LogBoth(text); }

        private void TickCannonbalrogSmokeSender() { CannonbalrogSmokeHostFlow.Tick(this, cannonbalrogSmokeHostState); }
        private void ClearCannonbalrogSmokeSender() { CannonbalrogSmokeHostFlow.Clear(cannonbalrogSmokeHostState); }
        private void LogCannonbalrogSmokeHost(float now) { CannonbalrogSmokeHostFlow.Log(this, cannonbalrogSmokeHostState, now); }
        private bool ReserveCannonbalrogSmokeWork(out double estimate, out double start)
        {
            start = (System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency);
            estimate = workGovernor.WorkEstimateMs(FrameWorkGovernor.WorkClassBulk);
            if (workGovernor.TryReserveWork(FrameWorkGovernor.WorkClassBulk, estimate, start)) return true;
            workGovernor.NoteWorkDeferred(FrameWorkGovernor.WorkClassBulk);
            return false;
        }

        private void SettleCannonbalrogSmokeWork(double estimate, double start)
        {
            workGovernor.SettleWork(FrameWorkGovernor.WorkClassBulk, estimate,
                (System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency) - start);
        }

        private SendResult SendCannonbalrogSmokePacket(PeerHandle peer, byte[] packet)
        {
            const double batchMs = 0.30;
            if (cannonbalrogSmokeHostState.cannonbalrogSmokeFirstPacket)
                cannonbalrogSmokeHostState.cannonbalrogSmokeFirstPacket = false;
            else
            {
                double now = (System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency);
                if (now - cannonbalrogSmokeHostState.cannonbalrogSmokeBatchStart >= batchMs
                    || workGovernor.RemainingMsAt(now) - workGovernor.RemainingControlReserveMs
                        < workGovernor.WorkEstimateMs(FrameWorkGovernor.WorkClassBulk))
                {
                    workGovernor.NoteWorkDeferred(FrameWorkGovernor.WorkClassBulk);
                    return SendResult.WouldBlock;
                }
            }
            return TrySendWorldPacketToPeer(packet, peer);
        }
    }
}
