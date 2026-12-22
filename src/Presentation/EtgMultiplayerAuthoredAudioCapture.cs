using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin : EtgMultiplayer.KickableKickAudio.IHost, EtgMultiplayer.AuthoredAudioPlaybackRuntime.IHost
    {
        private readonly EtgMultiplayer.AuthoredAudioPlaybackRuntime authoredPlayback = new EtgMultiplayer.AuthoredAudioPlaybackRuntime();
        private EtgMultiplayer.KickableKickAudio.KickAudioState kickAudio { get { return authoredPlayback.Kick; } }
        private KickableAudioPendingDeliveryCore kickableAudioDelivery { get { return kickAudio.Delivery; } }
        private System.Collections.Generic.Dictionary<int, uint> kickableKickAudioSeen { get { return kickAudio.Seen; } }
        private GameObject[] kickableKickAudioEmitters { get { return kickAudio.Emitters; } }

        private void CaptureKickableKickAudio(KickableBinding binding, int requesterSlot)
        {
            KickableKickAudio.Capture(kickAudio, this, sessionEpoch, wireSessionId, hostFloorCounter,
                binding == null ? 0 : binding.id, requesterSlot);
        }

        private void TickKickableKickAudio()
        {
            KickableKickAudio.Tick(kickAudio, this, sessionEpoch, wireSessionId, hostFloorCounter);
        }

        private void HandleKickableKickAudio(byte[] data)
        {
            KickableKickAudio.Handle(kickAudio, this, IsClient, ProtocolRevision, data);
        }

        bool KickableKickAudio.IHost.CanPublish { get { return hosting && !IsClient && sessionStarted; } }
        bool KickableKickAudio.IHost.Buffering
        {
            get { return gunSoulReset != null && gunSoulReset.worldStarted && gunSoulReset.frame.phase < 3; }
        }

        bool KickableKickAudio.IHost.TryGetReplayEmitter(out GameObject emitter, out Vector3 at)
        {
            emitter = null;
            at = default(Vector3);
            Peer primary;
            if (!remotePlayers.TryGetValue(0, out primary) || !primary.hasPos) return false;
            emitter = KickableKickAudio.GetEmitter(kickAudio);
            if (emitter == null) return false;
            at = primary.netPos;
            return true;
        }

        void KickableAudioPendingDeliveryCore.IHost.CountBuildFailure(int count)
        {
            kickAudio.kickableKickAudioSendFailed += count;
        }

        bool KickableAudioPendingDeliveryCore.IHost.Buffer(byte[] packet, int count)
        {
            if (!BroadcastWorldPacket(packet)) return false;
            kickAudio.kickableKickAudioBuffered += count;
            return true;
        }

        System.Collections.Generic.List<EtgMultiplayer.PeerHandle> KickableAudioPendingDeliveryCore.IHost.CollectTargets()
        {
            System.Collections.Generic.List<EtgMultiplayer.PeerHandle> targets = new System.Collections.Generic.List<EtgMultiplayer.PeerHandle>();
            if (TransportReady)
                foreach (System.Collections.Generic.KeyValuePair<EtgMultiplayer.PeerHandle, Peer> pair in peers)
                    if (pair.Value.assignedSlot > 0 && pair.Value.lastRx < PeerTimeout && PeerSendable(pair.Key))
                        targets.Add(pair.Key);
            return targets;
        }

        bool KickableAudioPendingDeliveryCore.IHost.IsTargetGone(PeerHandle target)
        {
            Peer peer;
            return !peers.TryGetValue(target, out peer) || peer.assignedSlot <= 0 || peer.lastRx >= PeerTimeout;
        }

        bool KickableAudioPendingDeliveryCore.IHost.TrySend(byte[] packet, PeerHandle target, int count)
        {
            if (!TransportReady || !PeerSendable(target)) return false;
            kickAudio.kickableKickAudioSendAttempts += count;
            SendResult result = TrySendWorldPacketToPeer(packet, target);
            if (result == SendResult.Sent || result == SendResult.BufferConsumed)
            {
                kickAudio.kickableKickAudioSent += count;
                return true;
            }
            if (result != SendResult.WouldBlock && result != SendResult.NotConnected)
                kickAudio.kickableKickAudioSendFailed += count;
            return false;
        }

        partial void MarkOwnedAudioEmitterRegistered(GameObject target, bool value);

        bool EtgMultiplayer.AuthoredAudioPlaybackRuntime.IHost.EnsureScope() { return EnsureAuthoredAudioDeliveryScope(); }
        bool EtgMultiplayer.AuthoredAudioPlaybackRuntime.IHost.Client { get { return IsClient; } }
        bool EtgMultiplayer.AuthoredAudioPlaybackRuntime.IHost.Current { get { return object.ReferenceEquals(Instance, this); } }
        byte EtgMultiplayer.AuthoredAudioPlaybackRuntime.IHost.Revision { get { return ProtocolRevision; } }
        EtgMultiplayer.AuthoredAudioDeliveryInbox EtgMultiplayer.AuthoredAudioPlaybackRuntime.IHost.Inbox { get { return authoredAudioInbox; } }
        void EtgMultiplayer.AuthoredAudioPlaybackRuntime.IHost.Baseline() { authoredAudioBaselineDebt.RequireBaseline(); }
        int EtgMultiplayer.AuthoredAudioPlaybackRuntime.IHost.Disposition(EtgMultiplayer.AuthoredAudioDeliveryWire.Frame frame) { return ReinforcementAudioDisposition(frame); }
        uint EtgMultiplayer.AuthoredAudioPlaybackRuntime.IHost.ProjectileBinding(int slot)
        {
            Peer peer;
            return remotePlayers.TryGetValue(slot,out peer) && peer!=null && RemoteIdentityAdmitted(slot,peer.originBinding,peer)
                ? peer.originBinding:0u;
        }
        int EtgMultiplayer.AuthoredAudioPlaybackRuntime.IHost.LocalSlot() { return AuthoredAudioPluginLocalSlot(); }
        void EtgMultiplayer.AuthoredAudioPlaybackRuntime.IHost.Mark(UnityEngine.GameObject target, bool value) { MarkOwnedAudioEmitterRegistered(target, value); }
        void EtgMultiplayer.AuthoredAudioPlaybackRuntime.IHost.BeginNative() { AuthoredAudioBeginNativePlayback(); }
        void EtgMultiplayer.AuthoredAudioPlaybackRuntime.IHost.EndNative() { AuthoredAudioEndNativePlayback(); }
        bool EtgMultiplayer.AuthoredAudioPlaybackRuntime.IHost.SetSwitch(string state, UnityEngine.GameObject target) { return AuthoredAudioNativeSetSwitch(AuthoredAudioSwitchGroup, state, target); }
        UnityEngine.GameObject EtgMultiplayer.AuthoredAudioPlaybackRuntime.IHost.Manager() { return AuthoredAudioGameManagerObject(); }
        void EtgMultiplayer.AuthoredAudioPlaybackRuntime.IHost.Log(string message) { LogBoth(message); }
        string EtgMultiplayer.AuthoredAudioPlaybackRuntime.IHost.LiveSwitch(EtgMultiplayer.AuthoredAudioDeliveryWire.Frame frame)
        {
            EnemyState owner;
            return enemyStates.TryGetValue(frame.OwnerId, out owner) && owner.floor == myFloor
                && owner.guid == frame.Guid && owner.actor != null ? owner.actor.EnemySwitchState : null;
        }
        int EtgMultiplayer.AuthoredAudioPlaybackRuntime.IHost.UplinkTotal()
        {
            int total = 0;
            foreach (AuthoredAudioUplinkEndpoint endpoint in authoredAudioUplinks.Values)
                total += endpoint.lane.emitters.Count + endpoint.lane.cleanup.Count;
            return total;
        }
        private void StopClientAuthoredAudioForEnemy(ushort ownerId, string stopEvent, string stopEvent2) { authoredPlayback.StopClientAuthoredAudioForEnemy(ownerId, stopEvent, stopEvent2); }
        private void ClearAuthoredAudioPlayback() { authoredPlayback.ClearAuthoredAudioPlayback(this); }
        private void DrainAuthoredAudioPlaybackCleanup() { authoredPlayback.DrainAuthoredAudioPlaybackCleanup(this); }
        private void TickAuthoredAudioPlayback() { authoredPlayback.TickAuthoredAudioPlayback(this); }
        private void ClearAuthoredAudioUplinkLane(EtgMultiplayer.AuthoredAudioUplinkLane lane) { authoredPlayback.ClearAuthoredAudioUplinkLane(this, lane); }
        private bool ApplyAuthoredAudioUplinkHead(AuthoredAudioUplinkEndpoint endpoint, EtgMultiplayer.AuthoredAudioDeliveryWire.Frame frame, byte[] packet, out bool consumed, out bool held) { return authoredPlayback.ApplyAuthoredAudioUplinkHead(this, endpoint.lane, endpoint.slot, frame, packet, out consumed, out held); }
        private const int AuthoredAudioPlaybackEmitterLimit = EtgMultiplayer.AuthoredAudioPlaybackRuntime.AuthoredAudioPlaybackEmitterLimit;
        private const int AuthoredAudioPlaybackBudget = EtgMultiplayer.AuthoredAudioPlaybackRuntime.AuthoredAudioPlaybackBudget;
        private const int AuthoredAudioPlaybackHoldBudget = EtgMultiplayer.AuthoredAudioPlaybackRuntime.AuthoredAudioPlaybackHoldBudget;
        private const int AuthoredAudioPlaybackRetryLimit = EtgMultiplayer.AuthoredAudioPlaybackRuntime.AuthoredAudioPlaybackRetryLimit;

        // Observation only: this ring is not a reliable outbox or a playback baseline.
        private const int AuthoredAudioObservationCapacity = 256;
        private static readonly bool authoredAudioFastClient = Environment.GetEnvironmentVariable("ETGM_AUDIO_FAST") != "0";
        private const int AuthoredAudioNameLimit = 256;
        // SourceKind distinguishes the legacy enemy sites (0) from the gun channel added for
        // #220: one local-player gun tenure (1) and its duck (global GameManager) events (2).
        private const byte AuthoredAudioSourceEnemy = 0, AuthoredAudioSourceGun = 1, AuthoredAudioSourceDuck = 2;
        // Frame kinds are transport-local constants; Capture never references the wire codec so
        // the journal/capture fixtures keep compiling without the delivery files.
        private const byte AuthoredAudioObservationEvent = 1, AuthoredAudioObservationSwitch = 5;
        private const string AuthoredAudioSwitchGroup = "WPN_Guns";
        private const string AuthoredAudioDuckLower = "play_state_volume_lower_01";
        private const string AuthoredAudioDuckStop = "stop_state_volume_lower_01";
        private struct AuthoredAudioObservation
        {
            public ulong sequence;
            public byte site;
            public uint playingId, epoch;
            public uint createdMs;
            public float x, y, z;
            public bool positionKnown;
            public bool terminalAtCapture;
            public int floor;
            public Guid wire;
            public string eventName;
            public UnityEngine.Object source;
            public GameObject emitter;
            public AuthoredAudioEnemyOwner owner;
            public AuthoredAudioEmitterOwner emitterOwner;
            // #220: a Site 5/6 record carries the local gun tenure identity instead of an
            // enemy roster entry, and its frame kind (Event or Switch) so switch ordering is
            // reproduced from the same single journal.
            public byte sourceKind, frameKind;
            public AuthoredAudioGunSource gunSource;
        }

        private struct AuthoredAudioEmitterOwner
        {
            public GameObject emitter;
            public AuthoredAudioEmitterLease tracker;
            public object lease;
        }

        private struct AuthoredAudioEnemyOwner
        {
            public UnityEngine.Object source;
            public int site;
            public Transform sourceParent;
            public string childSlot;
            public int id, floor, rosterCount;
            public string guid;
            public AIActor actor;
            public EnemyState state;
            public object lease;
        }

        private struct AuthoredAudioGunSource
        {
            public int slot;
            public ushort gunId;
            public long tenureToken;
            public UnityEngine.Object player, gun;
            public object ownerLease, emitterLease;
            public string guid;
        }

        // One local-player gun holding tenure. A change of gun/owner/floor/session retires the
        // lease keys, which is what makes the transport emit End for the old tenure.
        private sealed class AuthoredAudioGunTenure
        {
            internal int slot;
            internal ushort gunId;
            internal long token;
            internal PlayerController player;
            internal Gun gun;
            internal object ownerLeaseKey = new object();
            internal object emitterLeaseKey = new object();
            internal string guid, lastSwitch;
        }

        private struct AuthoredAudioOrigin
        {
            public uint createdMs;
            public float x, y, z;
            public bool positionKnown;
            public EtgMultiplayerPlugin plugin;
            public object lease;
            public uint epoch;
            public int floor;
            public Guid wire;
        }

        private sealed class AuthoredAudioPostScopeCore
        {
            private int authoredAudioPostsInFlight;
            private ulong authoredAudioSequence;
            private uint authoredAudioUplinkBinding;

            internal bool HasPostsInFlight { get { return authoredAudioPostsInFlight != 0; } }
            internal void BeginPost() { authoredAudioPostsInFlight++; }
            internal void EndPost() { authoredAudioPostsInFlight--; }

            internal ulong NextSequence()
            {
                // Zero signals exhaustion; never wrap back to a previously issued sequence.
                return authoredAudioSequence == ulong.MaxValue ? 0UL : ++authoredAudioSequence;
            }

            internal bool MatchesUplinkBinding(uint originBinding) { return authoredAudioUplinkBinding == originBinding; }
            internal void BindUplink(uint originBinding) { authoredAudioUplinkBinding = originBinding; }
            internal void ClearUplinkBinding() { authoredAudioUplinkBinding = 0; }
        }

        private static readonly MethodInfo AuthoredAudioNativePost = AccessTools.Method(
            typeof(AkSoundEngine), "PostEvent", new Type[] { typeof(string), typeof(GameObject) });
        private AuthoredAudioObservation[] authoredAudioObservations;
        private AuthoredAudioJournal<AuthoredAudioObservation> authoredAudioJournal
            = new AuthoredAudioJournal<AuthoredAudioObservation>();
        private int authoredAudioObservationHead, authoredAudioObservationCount;
        private readonly AuthoredAudioPostScopeCore authoredAudioPostScope = new AuthoredAudioPostScopeCore();
        private long authoredAudioObserved, authoredAudioReplaced, authoredAudioRefused;
        private object authoredAudioCaptureLease = new object();
        private uint authoredAudioCaptureEpoch;
        private int authoredAudioCaptureFloor;
        private Guid authoredAudioCaptureWire;
        private bool authoredAudioCaptureReady;
        private readonly Dictionary<UnityEngine.Object, AuthoredAudioGunTenure> authoredAudioGunTenures
            = new Dictionary<UnityEngine.Object, AuthoredAudioGunTenure>();

        private sealed class AuthoredAudioCaptureTailState
        {
            internal uint authoredAudioCaptureBinding;
            internal int authoredAudioCaptureSlot;
            internal readonly List<UnityEngine.Object> authoredAudioExpiredGunTenures = new List<UnityEngine.Object>();
            internal long authoredAudioGunTenureCounter;
        }
        private readonly AuthoredAudioCaptureTailState audioCaptureTail = new AuthoredAudioCaptureTailState();

        private AuthoredAudioGunTenure authoredAudioDuckLowerTenure;
        private static bool authoredAudioGunHooksReady, authoredAudioGunEventReady;
        private static bool authoredAudioGunSwitchReady, authoredAudioDuckReady;
        [ThreadStatic] private static int authoredAudioNativePlaybackDepth;

        private static MethodInfo AuthoredAudioSite(byte site)
        {
            if (site == 1) return AccessTools.Method(typeof(tk2dSpriteAnimator), "ProcessEvents",
                new Type[] { typeof(int), typeof(int), typeof(int) });
            if (site == 2) return AccessTools.Method(typeof(tk2dSpriteAnimator), "WarpClipToLocalTime",
                new Type[] { typeof(tk2dSpriteAnimationClip), typeof(float), typeof(bool) });
            if (site == 3) return AccessTools.Method(typeof(AIActor), "HandleAnimationEvent",
                new Type[] { typeof(tk2dSpriteAnimator), typeof(tk2dSpriteAnimationClip), typeof(int) });
            if (site == 4) return AccessTools.Method(typeof(AudioAnimatorListener), "HandleAnimationEvent",
                new Type[] { typeof(tk2dSpriteAnimator), typeof(tk2dSpriteAnimationClip), typeof(int) });
            return null;
        }

        private void InstallAuthoredAudioCaptureHooks(Harmony harmony)
        {
            if (AuthoredAudioNativePost == null || !AuthoredAudioNativePost.IsStatic
                || AuthoredAudioNativePost.ReturnType != typeof(uint))
                throw new MissingMemberException("Authored audio PostEvent signature");
            for (byte site = 1; site <= 4; site++)
            {
                MethodInfo method = AuthoredAudioSite(site);
                if (method == null || method.IsStatic || method.ReturnType != typeof(void))
                    throw new MissingMemberException("Authored audio site " + site);
            }
            for (byte site = 1; site <= 4; site++)
                harmony.Patch(AuthoredAudioSite(site), transpiler:
                    new HarmonyMethod(typeof(EtgMultiplayerPlugin), "AuthoredAudioSiteTranspiler"));
            authoredAudioCaptureReady = true;
        }

        // #220 native: the gun/duck capture hooks are installed against the real game assembly, but
        // every shape probe is diagnostic and degrades only the affected capture path instead of
        // aborting Awake. A missing shape must never stop the game from starting.
        private void InstallAuthoredAudioGunCaptureHooks(Harmony harmony)
        {
            if (AuthoredAudioNativePost == null || !AuthoredAudioNativePost.IsStatic
                || AuthoredAudioNativePost.ReturnType != typeof(uint))
            {
                AuthoredAudioGunDiagnostic("gun-capture disabled: PostEvent(string,GameObject)->uint missing");
                AuthoredAudioEmitGunCapabilities(false, false, false);
                return;
            }
            MethodInfo setSwitch = AccessTools.Method(typeof(AkSoundEngine), "SetSwitch",
                new Type[] { typeof(string), typeof(string), typeof(GameObject) });
            // The duck IL probe stays a diagnostic: the duck channel is identified by the event name
            // contract, so Gun.Attack/CeaseAttack are never patched and the duck stack stays empty.
            MethodInfo duckAttack = AuthoredAudioFindDuckMethod(typeof(Gun), "Attack", AuthoredAudioDuckLower);
            MethodInfo duckCease = AuthoredAudioFindDuckMethod(typeof(Gun), "CeaseAttack", AuthoredAudioDuckStop);
            AuthoredAudioGunDiagnostic("duck-il Attack=" + (duckAttack == null ? "missing" : "found")
                + " CeaseAttack=" + (duckCease == null ? "missing" : "found")
                + " (probe only; Attack/CeaseAttack are not patched)");
            bool switchReady = setSwitch != null && setSwitch.IsStatic;
            authoredAudioGunEventReady = true;
            authoredAudioGunSwitchReady = switchReady;
            authoredAudioDuckReady = true;
            if (!switchReady)
                AuthoredAudioGunDiagnostic("gun-switch capture disabled: SetSwitch(string,string,GameObject) missing");
            harmony.Patch(AuthoredAudioNativePost,
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "AuthoredAudioGunPostPrefix"));
            if (switchReady)
                harmony.Patch(setSwitch,
                    prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "AuthoredAudioGunSwitchPrefix"));
            authoredAudioGunHooksReady = true;
            AuthoredAudioGunDiagnostic("gun capture hooks: postEvent=1 gun=1 switch=" + (switchReady ? 1 : 0) + " duck=1");
            AuthoredAudioEmitGunCapabilities(true, switchReady, true);
        }

        private static MethodInfo AuthoredAudioFindDuckMethod(Type type, string name, string literal)
        {
            if (type == null || string.IsNullOrEmpty(name)) return null;
            foreach (MethodInfo method in type.GetMethods(BindingFlags.Instance | BindingFlags.Public
                | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                if (method.Name == name && !method.IsAbstract && AuthoredAudioMethodContainsString(method, literal))
                    return method;
            return null;
        }

        // Install-time diagnostics only: resolves the method (if any) that ldstrs the given duck
        // event, so the log can say whether this build's Gun.Attack/CeaseAttack really post it.
        // The result is diagnostic; the duck channel is driven by the event name contract instead.
        private static readonly Dictionary<short, OpCode> AuthoredAudioOpcodes = AuthoredAudioBuildOpcodes();
        private static Dictionary<short, OpCode> AuthoredAudioBuildOpcodes()
        {
            Dictionary<short, OpCode> map = new Dictionary<short, OpCode>();
            foreach (FieldInfo field in typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static))
            {
                OpCode opcode = (OpCode)field.GetValue(null);
                map[opcode.Value] = opcode;
            }
            return map;
        }
        private static bool AuthoredAudioMethodContainsString(MethodInfo method, string literal)
        {
            try
            {
                MethodBody body = method.GetMethodBody();
                if (body == null) return false;
                byte[] il = body.GetILAsByteArray();
                if (il == null) return false;
                int index = 0;
                while (index < il.Length)
                {
                    short value = il[index];
                    if (value == 0xFE && index + 1 < il.Length)
                    {
                        value = (short)(0xFE00 | il[index + 1]);
                        index += 2;
                    }
                    else index++;
                    OpCode opcode;
                    if (!AuthoredAudioOpcodes.TryGetValue(value, out opcode)) return false;
                    int operand = AuthoredAudioOperandSize(opcode, il, index);
                    if (opcode == OpCodes.Ldstr && operand == 4)
                    {
                        int token = BitConverter.ToInt32(il, index);
                        string text = null;
                        try { text = method.Module.ResolveString(token); }
                        catch (Exception) { text = null; }
                        if (text == literal) return true;
                    }
                    if (operand < 0) return false;
                    index += operand;
                }
                return false;
            }
            catch (Exception) { return false; }
        }
        private static int AuthoredAudioOperandSize(OpCode opcode, byte[] il, int index)
        {
            switch (opcode.OperandType)
            {
                case OperandType.InlineNone: return 0;
                case OperandType.ShortInlineI:
                case OperandType.ShortInlineBrTarget:
                case OperandType.ShortInlineVar: return 1;
                // ldc.r4: a 4-byte float operand. The native220 probe bailed here because this case
                // was missing, so Gun.Attack/CeaseAttack looked "missing" though the real IL posts
                // the duck events (IL offsets 858/147). Diagnostic accuracy only; not a gate.
                case OperandType.ShortInlineR: return 4;
                case OperandType.InlineVar: return 2;
                case OperandType.InlineBrTarget:
                case OperandType.InlineField:
                case OperandType.InlineI:
                case OperandType.InlineMethod:
                case OperandType.InlineSig:
                case OperandType.InlineString:
                case OperandType.InlineTok:
                case OperandType.InlineType: return 4;
                case OperandType.InlineI8:
                case OperandType.InlineR: return 8;
                case OperandType.InlineSwitch:
                    if (index + 4 > il.Length) return -1;
                    return 4 + 4 * BitConverter.ToInt32(il, index);
                default: return -1;
            }
        }

        // --- native observation prefixes -------------------------------------------------------
        private static void AuthoredAudioGunPostPrefix(string __0, GameObject __1, bool __runOriginal)
        {
            if (!__runOriginal || authoredAudioNativePlaybackDepth != 0) return;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !authoredAudioGunHooksReady || plugin.authoredAudioPostScope.HasPostsInFlight) return;
            string eventName = __0;
            GameObject emitter = __1;
            if (string.IsNullOrEmpty(eventName) || emitter == null || eventName.Length > AuthoredAudioNameLimit) return;
            plugin.AuthoredAudioObserveGunPost(eventName, emitter);
        }

        private static void AuthoredAudioGunSwitchPrefix(string __0, string __1, GameObject __2)
        {
            if (authoredAudioNativePlaybackDepth != 0) return;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !authoredAudioGunHooksReady || plugin.authoredAudioPostScope.HasPostsInFlight) return;
            string group = __0;
            string state = __1;
            GameObject emitter = __2;
            if (group != AuthoredAudioSwitchGroup || string.IsNullOrEmpty(state) || state.Length > AuthoredAudioNameLimit
                || emitter == null) return;
            plugin.AuthoredAudioObserveGunSwitch(state, emitter);
        }

        // --- gun observations ------------------------------------------------------------------
        private void AuthoredAudioObserveGunPost(string eventName, GameObject emitter)
        {
            AuthoredAudioOrigin origin;
            if (eventName.StartsWith("Play_WPN_", StringComparison.Ordinal)
                || eventName.StartsWith("Stop_WPN_", StringComparison.Ordinal))
            {
                if (!authoredAudioGunEventReady) return;
                AuthoredAudioGunTenure tenure = AuthoredAudioTenureForEmitter(emitter, out origin);
                if (tenure == null) return;
                AuthoredAudioPublishGunEvent(tenure, origin, eventName, emitter, 5, AuthoredAudioObservationEvent, false);
                return;
            }
            if (eventName != AuthoredAudioDuckLower && eventName != AuthoredAudioDuckStop) return;
            if (!authoredAudioDuckReady) return;
            GameObject manager = AuthoredAudioGameManagerObject();
            if (!object.ReferenceEquals(emitter, manager)) return;
            AuthoredAudioGunTenure duckTenure = AuthoredAudioDuckTenure(eventName, out origin);
            if (duckTenure == null) return;
            AuthoredAudioPublishGunEvent(duckTenure, origin, eventName, emitter, 6, AuthoredAudioObservationEvent, false);
        }

        private void AuthoredAudioObserveGunSwitch(string state, GameObject emitter)
        {
            AuthoredAudioOrigin origin;
            AuthoredAudioGunTenure tenure = AuthoredAudioTenureForEmitter(emitter, out origin);
            if (tenure == null || tenure.lastSwitch == state) return;
            AuthoredAudioPublishGunEvent(tenure, origin, state, emitter, 5, AuthoredAudioObservationSwitch, true);
        }

        private void AuthoredAudioPublishGunEvent(AuthoredAudioGunTenure tenure, AuthoredAudioOrigin origin,
            string eventName, GameObject emitter, int site, byte frameKind, bool usesStateAsName)
        {
            if (origin.plugin == null) return;
            GameObject gunObject = AuthoredAudioGunObject(tenure.gun);
            if (gunObject == null) return;
            float x = 0f, y = 0f, z = 0f;
            bool positionKnown = false;
            try
            {
                Vector3 position = gunObject.transform.position;
                x = position.x; y = position.y; z = position.z;
                positionKnown = true;
            }
            catch (Exception) { positionKnown = false; }
            if (!positionKnown) return;
            ulong sequence = authoredAudioPostScope.NextSequence();
            AuthoredAudioGunSource source = AuthoredAudioGunSourceOf(tenure);
            bool admitted = source.gun != null && source.emitterLease != null && sequence != 0
                && authoredAudioJournal.Reserve(sequence);
            AuthoredAudioObservation observation = new AuthoredAudioObservation {
                sequence = sequence, site = (byte)site, playingId = 0u, epoch = origin.epoch,
                floor = origin.floor, wire = origin.wire, eventName = eventName, source = null,
                emitter = emitter, owner = default(AuthoredAudioEnemyOwner),
                emitterOwner = new AuthoredAudioEmitterOwner {
                    emitter = emitter, tracker = null, lease = tenure.emitterLeaseKey },
                createdMs = unchecked((uint)Environment.TickCount), x = x, y = y, z = z,
                positionKnown = positionKnown, sourceKind = site == 6 ? AuthoredAudioSourceDuck : AuthoredAudioSourceGun,
                frameKind = frameKind, gunSource = source };
            if (!AuthoredAudioGunObservationValid(observation, emitter, eventName, sequence, usesStateAsName))
            {
                // A reserved-but-never-completed slot would pin the journal head forever.
                if (admitted) authoredAudioJournal.Cancel(sequence);
                authoredAudioRefused++;
                return;
            }
            // A failed sample or full journal must not suppress a later retry of the same switch.
            bool completed = admitted && authoredAudioJournal.Complete(sequence, observation);
            if (completed && usesStateAsName) tenure.lastSwitch = eventName;
            PublishAuthoredAudioObservation(observation);
        }

        private static AuthoredAudioGunSource AuthoredAudioGunSourceOf(AuthoredAudioGunTenure tenure)
        {
            return new AuthoredAudioGunSource {
                slot = tenure.slot, gunId = tenure.gunId, tenureToken = tenure.token,
                player = tenure.player, gun = tenure.gun,
                ownerLease = tenure.ownerLeaseKey, emitterLease = tenure.emitterLeaseKey,
                guid = tenure.guid };
        }

        // #220 native: the duck channel is identified by the event name and the GameManager emitter
        // instead of patching Gun.Attack/CeaseAttack. The lower event binds the local primary
        // player's current gun; the stop event prefers that recorded tenure while it is current.
        private static Gun AuthoredAudioLocalPlayerGun()
        {
            PlayerController player = AuthoredAudioPrimaryPlayer();
            return player == null ? null : player.CurrentGun;
        }

        private AuthoredAudioGunTenure AuthoredAudioDuckTenure(string eventName, out AuthoredAudioOrigin origin)
        {
            origin = default(AuthoredAudioOrigin);
            if (eventName == AuthoredAudioDuckLower)
            {
                AuthoredAudioGunTenure lower = AuthoredAudioTenureForGun(AuthoredAudioLocalPlayerGun(), out origin);
                authoredAudioDuckLowerTenure = lower;
                return lower;
            }
            AuthoredAudioGunTenure recorded = authoredAudioDuckLowerTenure;
            authoredAudioDuckLowerTenure = null;
            if (recorded != null && AuthoredAudioGunSourceCurrent(AuthoredAudioGunSourceOf(recorded)))
            {
                origin = CaptureAuthoredAudioOrigin();
                if (origin.plugin == null) return null;
                // A scope refresh retires the saved tenure; only a still-current one owns this stop.
                if (AuthoredAudioGunSourceCurrent(AuthoredAudioGunSourceOf(recorded))) return recorded;
            }
            return AuthoredAudioTenureForGun(AuthoredAudioLocalPlayerGun(), out origin);
        }

        // Install/probe diagnostics must be present in the native log. LogBoth is resolved through
        // reflection so the capture fixture can compile this partial without the plugin's logging
        // members; a missing logger degrades to silence, never to an exception.
        private static void AuthoredAudioGunDiagnostic(string message)
        {
            AuthoredAudioGunLog("AUDIO-HOOK " + message);
        }

        // Machine-readable capability line for native evidence: one line per install, host/client
        // role plus the three capture ability bits. The raw diagnostic lines above stay as they are.
        private static void AuthoredAudioEmitGunCapabilities(bool gun, bool switchReady, bool duck)
        {
            EtgMultiplayerPlugin plugin = Instance;
            AuthoredAudioGunLog("AUDIO-CAPS role=" + (plugin != null && plugin.IsClient ? "client" : "host")
                + " gun=" + (gun ? 1 : 0) + " switch=" + (switchReady ? 1 : 0)
                + " duck=" + (duck ? 1 : 0));
        }

        private static void AuthoredAudioGunLog(string message)
        {
            try
            {
                EtgMultiplayerPlugin plugin = Instance;
                if (plugin == null) return;
                MethodInfo log = typeof(EtgMultiplayerPlugin).GetMethod("LogBoth",
                    BindingFlags.Instance | BindingFlags.NonPublic, null, new Type[] { typeof(string) }, null);
                if (log != null) log.Invoke(plugin, new object[] { message });
            }
            catch (Exception) { }
        }

        private bool AuthoredAudioGunObservationValid(AuthoredAudioObservation observation, GameObject emitter,
            string eventName, ulong sequence, bool usesStateAsName)
        {
            return object.ReferenceEquals(Instance, this) && sessionStarted && sequence != 0
                && emitter != null && !string.IsNullOrEmpty(eventName) && eventName.Length <= AuthoredAudioNameLimit
                && (observation.site == 5 || observation.site == 6)
                && (observation.epoch == sessionEpoch) && (observation.floor == AuthoredAudioOriginFloor())
                && (observation.wire == wireSessionId)
                && AuthoredAudioGunSourceCurrent(observation.gunSource)
                && (usesStateAsName || observation.site != 6
                    || observation.eventName == AuthoredAudioDuckLower || observation.eventName == AuthoredAudioDuckStop);
        }

        private void PublishAuthoredAudioObservation(AuthoredAudioObservation observation)
        {
            if (authoredAudioObservations == null)
                authoredAudioObservations = new AuthoredAudioObservation[AuthoredAudioObservationCapacity];
            authoredAudioObserved++;
            ulong sequence = observation.sequence;
            if (authoredAudioObservationCount == AuthoredAudioObservationCapacity)
            {
                authoredAudioReplaced++;
                // A late outer completion must not displace newer invocations.
                if (sequence < authoredAudioObservations[authoredAudioObservationHead].sequence) return;
                authoredAudioObservationHead = (authoredAudioObservationHead + 1) % AuthoredAudioObservationCapacity;
                authoredAudioObservationCount--;
            }
            int position = authoredAudioObservationCount;
            while (position > 0)
            {
                int previous = (authoredAudioObservationHead + position - 1) % AuthoredAudioObservationCapacity;
                if (authoredAudioObservations[previous].sequence < sequence) break;
                authoredAudioObservations[(authoredAudioObservationHead + position) % AuthoredAudioObservationCapacity]
                    = authoredAudioObservations[previous];
                position--;
            }
            int index = (authoredAudioObservationHead + position) % AuthoredAudioObservationCapacity;
            authoredAudioObservations[index] = observation;
            authoredAudioObservationCount++;
        }

        private static GameObject AuthoredAudioGunObject(UnityEngine.Object gun)
        {
            Component component = gun as Component;
            return component == null ? null : component.gameObject;
        }

        private AuthoredAudioGunTenure AuthoredAudioTenureForEmitter(GameObject emitter, out AuthoredAudioOrigin origin)
        {
            return AuthoredAudioTenureForGun(emitter.GetComponent<Gun>(), out origin);
        }

        private AuthoredAudioGunTenure AuthoredAudioTenureForGun(Gun gun, out AuthoredAudioOrigin origin)
        {
            origin = default(AuthoredAudioOrigin);
            if (gun == null) return null;
            PlayerController owner = gun.CurrentOwner as PlayerController;
            if (owner == null || !object.ReferenceEquals(owner, AuthoredAudioPrimaryPlayer())) return null;
            int slot = IsClient ? mySlot : 0;
            if (IsClient && (slot <= 0 || slot > 3)) return null;
            int gunId = gun.PickupObjectId;
            if (gunId < 0 || gunId > ushort.MaxValue) return null;
            // Refresh only an eligible source, before looking up a tenure or its switch state.
            origin = CaptureAuthoredAudioOrigin();
            if (origin.plugin == null) return null;
            AuthoredAudioGunTenure current;
            if (authoredAudioGunTenures.TryGetValue(gun, out current)
                && current.slot == slot && object.ReferenceEquals(current.gun, gun)
                && object.ReferenceEquals(current.player, owner)
                && current.gunId == (ushort)gunId) return current;
            long token = ++audioCaptureTail.authoredAudioGunTenureCounter;
            current = new AuthoredAudioGunTenure {
                slot = slot, gunId = (ushort)gunId, token = token,
                player = owner, gun = gun,
                guid = "s" + slot.ToString() + ":g" + gunId.ToString() + ":t" + token.ToString() };
            authoredAudioGunTenures[gun] = current;
            return current;
        }

        private static PlayerController AuthoredAudioPrimaryPlayer()
        {
            GameManager manager = GameManager.HasInstance ? GameManager.Instance : null;
            return manager == null ? null : manager.PrimaryPlayer;
        }

        private static GameObject AuthoredAudioGameManagerObject()
        {
            GameManager manager = GameManager.HasInstance ? GameManager.Instance : null;
            return manager == null ? null : manager.gameObject;
        }

        private static int AuthoredAudioPluginLocalSlot()
        {
            EtgMultiplayerPlugin plugin = Instance;
            return plugin == null ? 0 : plugin.mySlot;
        }

        private int AuthoredAudioOriginFloor()
        {
            return IsClient ? myFloor : hostFloorCounter;
        }

        private bool AuthoredAudioGunSourceCurrent(AuthoredAudioGunSource source)
        {
            if (source.gun == null || source.player == null) return false;
            AuthoredAudioGunTenure tenure;
            if (!authoredAudioGunTenures.TryGetValue(source.gun, out tenure)) return false;
            return tenure.slot == source.slot && tenure.token == source.tenureToken && tenure.gunId == source.gunId
                && object.ReferenceEquals(tenure.gun, source.gun) && tenure.gun.PickupObjectId == source.gunId
                && object.ReferenceEquals(tenure.player, source.player);
        }

        // A gun tenure retires when the local player no longer owns that gun (switch, confiscation,
        // death, floor/session change). The transport sees the retired tenure on its next tick and
        // emits End, so retirement does not wait for the next capture event.
        private void AuthoredAudioValidateGunTenures()
        {
            if (IsClient)
            {
                // The uplink can Open before the first capture. A new binding, even on the
                // same slot, must retire its retries without resetting a normal cold Open.
                if (!authoredAudioPostScope.MatchesUplinkBinding(localOriginBinding))
                {
                    ClearAuthoredAudioUplinkSend();
                    authoredAudioPostScope.BindUplink(localOriginBinding);
                }
                // Only the host refreshes capture in EnsureAuthoredAudioDeliveryScope.
                // Fence pending records before the client pump, even on ticks without posts.
                if (authoredAudioCaptureEpoch != 0 && CaptureAuthoredAudioOrigin().plugin == null)
                    ClearAuthoredAudioCapture();
                // Uplink frames use the same bounded wire lease tables as host delivery.
                PruneAuthoredAudioLeaseIdentities();
            }
            if (authoredAudioGunTenures.Count == 0) return;
            PlayerController primary = AuthoredAudioPrimaryPlayer();
            List<UnityEngine.Object> expired = audioCaptureTail.authoredAudioExpiredGunTenures;
            foreach (KeyValuePair<UnityEngine.Object, AuthoredAudioGunTenure> pair in authoredAudioGunTenures)
            {
                Gun gun = pair.Value.gun;
                if (gun != null && gun.PickupObjectId == pair.Value.gunId && primary != null
                    && object.ReferenceEquals(gun.CurrentOwner, primary)
                    && object.ReferenceEquals(primary, pair.Value.player)) continue;
                if (object.ReferenceEquals(pair.Value, authoredAudioDuckLowerTenure)) authoredAudioDuckLowerTenure = null;
                expired.Add(pair.Key);
            }
            if (expired.Count == 0) return;
            foreach (UnityEngine.Object gun in expired) authoredAudioGunTenures.Remove(gun);
            expired.Clear();
        }

        private bool AuthoredAudioObservationAdmitted(AuthoredAudioObservation observation)
        {
            if (observation.sourceKind == AuthoredAudioSourceEnemy)
                return observation.owner.state != null && observation.emitterOwner.lease != null;
            return observation.gunSource.gun != null && observation.gunSource.emitterLease != null;
        }

        private bool AuthoredAudioObservationCurrent(AuthoredAudioObservation observation)
        {
            if (observation.sourceKind == AuthoredAudioSourceEnemy)
                return (observation.terminalAtCapture
                    ? observation.owner.floor == hostFloorCounter
                        && object.ReferenceEquals(observation.owner.state.authoredAudioLease, observation.owner.lease)
                    : AuthoredAudioEnemyOwnerCurrent(observation.owner, observation.source, observation.site))
                    && AuthoredAudioEmitterOwnerCurrent(observation.emitterOwner, observation.emitter);
            if (observation.sourceKind != AuthoredAudioSourceGun && observation.sourceKind != AuthoredAudioSourceDuck)
                return false;
            return AuthoredAudioGunSourceCurrent(observation.gunSource)
                && (observation.site == 5 || observation.site == 6);
        }

        // #220 native playback helpers (also used by the playback lane): the real AkSoundEngine
        // SetSwitch is resolved at install time, and posting playback sounds must not be captured
        // back into the journal (that would echo remote events as local ones).
        private static bool AuthoredAudioNativeSetSwitch(string group, string state, GameObject emitter)
        {
            if (!authoredAudioGunSwitchReady || emitter == null) return false;
            int depth = authoredAudioNativePlaybackDepth;
            authoredAudioNativePlaybackDepth = depth + 1;
            try
            {
                return AkSoundEngine.SetSwitch(group, state, emitter) == AKRESULT.AK_Success;
            }
            catch (Exception) { return false; }
            finally { authoredAudioNativePlaybackDepth = depth; }
        }

        private static void AuthoredAudioBeginNativePlayback()
        {
            authoredAudioNativePlaybackDepth++;
        }

        private static void AuthoredAudioEndNativePlayback()
        {
            if (authoredAudioNativePlaybackDepth > 0) authoredAudioNativePlaybackDepth--;
        }

        public static IEnumerable<CodeInstruction> AuthoredAudioSiteTranspiler(
            IEnumerable<CodeInstruction> original, MethodBase __originalMethod)
        {
            byte site = 0;
            for (byte candidate = 1; candidate <= 4; candidate++)
                if (Equals(__originalMethod, AuthoredAudioSite(candidate))) site = candidate;
            if (site == 0) throw new InvalidOperationException("Unrecognized authored audio callsite");
            List<CodeInstruction> body = new List<CodeInstruction>();
            int calls = 0;
            foreach (CodeInstruction instruction in original)
            {
                body.Add(new CodeInstruction(instruction));
                if (instruction.opcode == OpCodes.Call && Equals(instruction.operand, AuthoredAudioNativePost))
                    calls++;
            }
            if (calls != 1) throw new InvalidOperationException("Authored audio requires exactly one native PostEvent call");
            for (int i = 0; i < body.Count; i++)
            {
                CodeInstruction call = body[i];
                if (call.opcode != OpCodes.Call || !Equals(call.operand, AuthoredAudioNativePost)) continue;
                CodeInstruction owner = new CodeInstruction(OpCodes.Ldarg_0);
                owner.labels.AddRange(call.labels);
                call.labels.Clear();
                for (int b = call.blocks.Count - 1; b >= 0; b--)
                    if (call.blocks[b].blockType != ExceptionBlockType.EndExceptionBlock)
                    {
                        owner.blocks.Insert(0, call.blocks[b]);
                        call.blocks.RemoveAt(b);
                    }
                call.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), "PostAuthoredAudio");
                body.Insert(i, owner);
                body.Insert(i + 1, new CodeInstruction(OpCodes.Ldc_I4, (int)site));
                break;
            }
            return body;
        }

        private AuthoredAudioOrigin CaptureAuthoredAudioOrigin()
        {
            if (!authoredAudioCaptureReady || !sessionStarted
                || !object.ReferenceEquals(Instance, this) || sessionEpoch == 0 || wireSessionId == Guid.Empty)
                return default(AuthoredAudioOrigin);
            if (!IsClient && !hosting) return default(AuthoredAudioOrigin);
            int floor = AuthoredAudioOriginFloor();
            if (floor <= 0) return default(AuthoredAudioOrigin);
            int slot = IsClient ? mySlot : 0;
            uint binding = IsClient ? localOriginBinding : 0u;
            if (IsClient && (slot <= 0 || slot > 3)) return default(AuthoredAudioOrigin);
            if (authoredAudioCaptureEpoch != sessionEpoch || authoredAudioCaptureFloor != floor
                || authoredAudioCaptureWire != wireSessionId || audioCaptureTail.authoredAudioCaptureSlot != slot
                || audioCaptureTail.authoredAudioCaptureBinding != binding)
            {
                ClearAuthoredAudioCapture();
                authoredAudioCaptureEpoch = sessionEpoch;
                authoredAudioCaptureFloor = floor;
                authoredAudioCaptureWire = wireSessionId;
                audioCaptureTail.authoredAudioCaptureSlot = slot;
                audioCaptureTail.authoredAudioCaptureBinding = binding;
            }
            return new AuthoredAudioOrigin { plugin = this, lease = authoredAudioCaptureLease,
                epoch = sessionEpoch, floor = floor, wire = wireSessionId };
        }

        // One stack-scoped invocation, not a general exception to the replay guard.
        private struct ProjectileAnimationCall
        {
            internal bool active, eligible, consumed;
            internal string name;
            internal GameObject emitter;
            internal tk2dSpriteAnimator animator;
            internal int depth;
        }
        [ThreadStatic] private static ProjectileAnimationCall projectileAnimationCall;
        private static uint PostAuthoredAudioNative(string name, GameObject emitter, UnityEngine.Object source, int site, bool mark)
        {
            ProjectileAnimationCall previous = projectileAnimationCall;
            bool eligible = !previous.active && authoredAudioNativePlaybackDepth == 0 && (site == 1 || site == 2);
            if (mark) AuthoredAudioBeginNativePlayback();
            try
            {
                projectileAnimationCall = new ProjectileAnimationCall { active = true, eligible = eligible,
                    name = name, emitter = emitter, animator = source as tk2dSpriteAnimator, depth = authoredAudioNativePlaybackDepth };
                return AkSoundEngine.PostEvent(name, emitter);
            }
            finally
            {
                projectileAnimationCall = previous;
                if (mark) AuthoredAudioEndNativePlayback();
            }
        }

        public static uint PostAuthoredAudio(string eventName, GameObject emitter, UnityEngine.Object source, int site)
        {
            // 用户 2026-10-19 观察：怪物砸可破坏物、近距离多弹幕命中角色时会"突然卡一下"。
            // 这两个事件都是**同帧大量 PostEvent**。这里的计时就是判定"音效捕获钩子本身占多少"。
            long audioHookStart = System.Diagnostics.Stopwatch.GetTimestamp();
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.IsClient && IsQuarantinedAuthoredAudioSource(source))
            {
                plugin.authoredAudioHookSample.RecordCall(System.Diagnostics.Stopwatch.GetTimestamp() - audioHookStart);
                return 0;
            }
            // 客机不产生 authored audio，CaptureAuthoredAudioOrigin() 在客机上恒为 default。
            // 原实现仍继续跑 CaptureAuthoredAudioEnemyOwner（遍历全部 enemyStates）、
            // CaptureAuthoredAudioEmitterOwner（必要时 AddComponent）和 journal Reserve——
            // 每个 PostEvent 都付一次；受击/密集弹幕时同帧几十次 PostEvent，正好对应用户
            // "客机受击明显掉帧"。客机只需要原生播放（隔离源仍返回 0）。
            if (plugin != null && plugin.IsClient && authoredAudioFastClient)
            {
                uint clientPlayingId = PostAuthoredAudioNative(eventName, emitter, source, site, false);
                plugin.authoredAudioHookSample.RecordCall(System.Diagnostics.Stopwatch.GetTimestamp() - audioHookStart);
                return clientPlayingId;
            }
            AuthoredAudioOrigin origin = plugin == null ? default(AuthoredAudioOrigin) : plugin.CaptureAuthoredAudioOrigin();
            AuthoredAudioEnemyOwner owner = origin.plugin == null ? default(AuthoredAudioEnemyOwner)
                : plugin.CaptureAuthoredAudioEnemyOwner(source, site);
            AuthoredAudioEmitterOwner emitterOwner = owner.state == null ? default(AuthoredAudioEmitterOwner)
                : CaptureAuthoredAudioEmitterOwner(emitter);
            origin.createdMs = unchecked((uint)Environment.TickCount);
            if (emitterOwner.lease != null)
                try
                {
                    Vector3 position = emitter.transform.position;
                    origin.x = position.x; origin.y = position.y; origin.z = position.z;
                    origin.positionKnown = true;
                }
                catch (Exception) { origin.positionKnown = false; }
            // Native callbacks can post another event before this call returns.
            ulong sequence = origin.plugin == null ? 0UL : plugin.authoredAudioPostScope.NextSequence();
            AuthoredAudioJournal<AuthoredAudioObservation> journal = origin.plugin == null
                ? null : plugin.authoredAudioJournal;
            if (journal != null && owner.state != null && emitterOwner.lease != null)
                journal.Reserve(sequence);
            if (origin.plugin != null) origin.plugin.authoredAudioPostScope.BeginPost();
            uint playingId;
            try
            {
                // #372：站点 1..4 的 transpiler 把原生 `PostEvent` **替换**成这里，而这里最后仍要
                // 调真的 `PostEvent`。全局 enemies-script 捕获（`EnemyScriptAudioPrefix`）看的正是
                // 那个真调用，所以这里必须标成"已经在站点路径里处理过"，否则同一次事件会被记两条。
                // 复用的是既有的 `authoredAudioNativePlaybackDepth`（客机重放也用它挡住回环）。
                playingId = PostAuthoredAudioNative(eventName, emitter, source, site, true);
                if (origin.plugin != null) origin.plugin.ObserveAuthoredAudio(origin, eventName, emitter, source, site, playingId, owner, emitterOwner, sequence);
            }
            finally
            {
                if (origin.plugin != null) origin.plugin.authoredAudioPostScope.EndPost();
                if (journal != null) journal.Cancel(sequence);
                if (plugin != null)
                {
                    plugin.authoredAudioHookSample.RecordCall(System.Diagnostics.Stopwatch.GetTimestamp() - audioHookStart);
                }
            }
            if (plugin != null && owner.state == null && authoredAudioNativePlaybackDepth == 0
                && authoredAudioGunHooksReady && !plugin.authoredAudioPostScope.HasPostsInFlight
                && !string.IsNullOrEmpty(eventName) && emitter != null && eventName.Length <= AuthoredAudioNameLimit)
                plugin.AuthoredAudioObserveGunPost(eventName, emitter);
            return playingId;
        }

        private static bool IsQuarantinedAuthoredAudioSource(UnityEngine.Object source)
        {
            Component component = source as Component;
            if (component == null) return false;
            // The source owns the event. A custom/shared audio emitter is not its authority.
            for (Transform owner = component.transform; owner != null; owner = owner.parent)
                if (owner.GetComponent<NativeEnemyQuarantine>() != null) return true;
            return false;
        }

        private static AuthoredAudioEmitterOwner CaptureAuthoredAudioEmitterOwner(GameObject emitter)
        {
            // Instrumentation failure must not prevent the original native PostEvent.
            try
            {
                if (emitter == null || !emitter.activeInHierarchy) return default(AuthoredAudioEmitterOwner);
                AuthoredAudioEmitterLease tracker = emitter.GetComponent<AuthoredAudioEmitterLease>();
                if (tracker == null) tracker = emitter.AddComponent<AuthoredAudioEmitterLease>();
                object lease = tracker == null ? null : tracker.CurrentLease;
                if (lease == null) return default(AuthoredAudioEmitterOwner);
                return new AuthoredAudioEmitterOwner { emitter = emitter, tracker = tracker, lease = lease };
            }
            catch (Exception) { return default(AuthoredAudioEmitterOwner); }
        }

        private static bool AuthoredAudioEmitterOwnerCurrent(AuthoredAudioEmitterOwner owner, GameObject emitter)
        {
            return emitter != null && owner.tracker != null && owner.lease != null
                && object.ReferenceEquals(owner.emitter, emitter)
                && object.ReferenceEquals(owner.tracker.gameObject, emitter)
                && object.ReferenceEquals(owner.tracker.CurrentLease, owner.lease);
        }

        private static AIActor AuthoredAudioSourceActor(UnityEngine.Object source, int site,
            out Transform sourceParent, out string childSlot)
        {
            sourceParent = null;
            childSlot = null;
            if (source == null) return null;
            if (site == 3) return source as AIActor;
            if (site == 4)
            {
                AudioAnimatorListener listener = source as AudioAnimatorListener;
                if (listener != null) return listener.aiActor;
                AIBulletBank bank = source as AIBulletBank;
                if (bank != null) return bank.aiActor;
                GenericIntroDoer intro = source as GenericIntroDoer;
                return intro != null ? intro.aiActor : null;
            }
            tk2dSpriteAnimator animator = source as tk2dSpriteAnimator;
            if (site < 1 || site > 2 || animator == null) return null;
            AIActor assigned = animator.aiActor;
            if (assigned != null && assigned.gameObject == animator.gameObject) return assigned;
            sourceParent = animator.transform.parent;
            AIActor actor = animator.GetComponentInParent<AIActor>();
            if (assigned != null && actor != null && assigned != actor) return null;
            if (actor == null || (actor.healthHaver != null && actor.healthHaver.HasHealthBar)
                || animator.GetComponentInParent<Gun>() != null) return assigned;
            EnemyChildSlotTable table = Instance.EnemyChildTableFor(actor.EnemyGuid);
            if (table != null && table.paths.Length != 0)
            {
                string path = EnemyChildPath(actor.transform, animator.transform);
                if (Array.IndexOf(table.paths, path) >= 0 && animator.GetComponent<tk2dSpriteAnimator>() == animator)
                {
                    childSlot = path;
                    return actor;
                }
            }
            return assigned;
        }

        private AuthoredAudioEnemyOwner CaptureAuthoredAudioEnemyOwner(UnityEngine.Object source, int site)
        {
            // Skip source hierarchy resolution when there cannot be an owner. Never cache
            // actor associations: the roster can change without its count changing.
            if (enemyStates.Count == 0) return default(AuthoredAudioEnemyOwner);
            Transform sourceParent;
            string childSlot;
            AIActor actor = AuthoredAudioSourceActor(source, site, out sourceParent, out childSlot);
            if (actor == null || actor.CompanionOwner != null) return default(AuthoredAudioEnemyOwner);
            AuthoredAudioEnemyOwner owner = default(AuthoredAudioEnemyOwner);
            EnemyState state;
            if (TryGetUniqueAudioEnemy(actor, out state))
            {
                if (state == null || state.floor != hostFloorCounter || string.IsNullOrEmpty(state.guid)) return owner;
                owner.id = state.wireId;
            }
            else
            {
                state = null;
                foreach (KeyValuePair<int, EnemyState> pair in enemyStates)
                {
                    EnemyState candidate = pair.Value;
                    if (!object.ReferenceEquals(candidate.actor, actor) || candidate.floor != hostFloorCounter) continue;
                    if (state != null || pair.Key < 0 || pair.Key > ushort.MaxValue
                        || string.IsNullOrEmpty(candidate.guid)) return default(AuthoredAudioEnemyOwner);
                    owner.id = pair.Key;
                    state = candidate;
                }
                if (state == null) return owner;
            }
            owner.floor = state.floor;
            owner.guid = state.guid;
            owner.actor = actor;
            owner.state = state;
            owner.lease = state.authoredAudioLease;
            owner.source = source;
            owner.site = site;
            owner.sourceParent = sourceParent;
            owner.childSlot = childSlot;
            owner.rosterCount = enemyStates.Count;
            return owner;
        }

        private bool AuthoredAudioEnemyOwnerCurrent(AuthoredAudioEnemyOwner owner, UnityEngine.Object source, int site)
        {
            if (owner.state == null || owner.actor == null || owner.actor.CompanionOwner != null
                || owner.floor != hostFloorCounter || owner.state.floor != owner.floor
                || owner.state.guid != owner.guid || !object.ReferenceEquals(owner.state.actor, owner.actor)
                || !object.ReferenceEquals(owner.state.authoredAudioLease, owner.lease)) return false;
            EnemyState current;
            if (enemyStates.TryGetValue(owner.id, out current))
            {
                if (!object.ReferenceEquals(current, owner.state)) return false;
            }
            // 死亡当帧：`TickEnemySync` 先于 `TickAuthoredAudioTransport` 跑，并在同一帧把死者移出
            // `enemyStates`。窗口 `native91phase1`/`audiofix1`/`phase2` 曾因此漏掉同帧的
            // `Play_ENM_death` / `Play_CHR_general_death_01`；保留同一身体和租约上已捕获的声音。
            else if (owner.actor.healthHaver == null || !owner.actor.healthHaver.IsDead) return false;
            Transform sourceParent;
            string childSlot;
            return object.ReferenceEquals(AuthoredAudioSourceActor(source, site, out sourceParent, out childSlot), owner.actor)
                && object.ReferenceEquals(owner.sourceParent, sourceParent) && childSlot == owner.childSlot;
        }

        // Bind/Rebind/Remove/Clear maintain at most one index entry per roster state.
        // A complete index also proves absence (true with null), e.g. OnEnable before
        // registration. Only an incomplete or inconsistent index needs a roster scan.
        private bool TryGetUniqueAudioEnemy(AIActor actor, out EnemyState state)
        {
            state = null;
            if (enemyStatesByActor.Count != enemyStates.Count) return false;
            if (!TryGetEnemyStateByActor(actor, out state)) return true;
            EnemyState current;
            return state != null
                && object.ReferenceEquals(state.actor, actor)
                && enemyStates.TryGetValue(state.wireId, out current)
                && object.ReferenceEquals(current, state);
        }

        private bool AuthoredAudioEnemyOwnerConflictedDuringPost(AuthoredAudioEnemyOwner owner)
        {
            EnemyState indexed;
            if (TryGetUniqueAudioEnemy(owner.actor, out indexed))
                return indexed != null && indexed.wireId != owner.id && indexed.floor == owner.floor;
            if (enemyStates.Count == owner.rosterCount && enemyStatesByActor.Count == enemyStates.Count)
                return false;
            foreach (KeyValuePair<int, EnemyState> pair in enemyStates)
                if (pair.Key != owner.id && pair.Value.floor == owner.floor
                    && object.ReferenceEquals(pair.Value.actor, owner.actor)) return true;
            return false;
        }

        private void RenewAuthoredAudioEnemyLease(AIActor actor)
        {
            if (actor == null) return;
            EnemyState indexed;
            if (TryGetUniqueAudioEnemy(actor, out indexed))
            {
                if (indexed != null) indexed.authoredAudioLease = new object();
                return;
            }
            foreach (KeyValuePair<int, EnemyState> pair in enemyStates)
                if (object.ReferenceEquals(pair.Value.actor, actor))
                    pair.Value.authoredAudioLease = new object();
        }

        private void ObserveAuthoredAudio(AuthoredAudioOrigin origin, string eventName, GameObject emitter,
            UnityEngine.Object source, int site, uint playingId, AuthoredAudioEnemyOwner owner,
            AuthoredAudioEmitterOwner emitterOwner, ulong sequence, byte frameKind = AuthoredAudioObservationEvent)
        {
            if (!object.ReferenceEquals(Instance, this) || !sessionStarted || IsClient || !hosting
                || !object.ReferenceEquals(origin.lease, authoredAudioCaptureLease)
                || sessionEpoch != origin.epoch || hostFloorCounter != origin.floor || wireSessionId != origin.wire
                || emitter == null || source == null || string.IsNullOrEmpty(eventName)
                || eventName.Length > AuthoredAudioNameLimit || site < 1 || site > 4
                || (site < 3 ? !(source is tk2dSpriteAnimator)
                    : site == 3 ? !(source is AIActor)
                    : !(source is AudioAnimatorListener || source is AIBulletBank || source is GenericIntroDoer))
                || (owner.state != null && (!AuthoredAudioEnemyOwnerCurrent(owner, source, site)
                    || AuthoredAudioEnemyOwnerConflictedDuringPost(owner)))
                || (emitterOwner.lease != null && !AuthoredAudioEmitterOwnerCurrent(emitterOwner, emitter))
                || sequence == 0)
            {
                authoredAudioRefused++;
                return;
            }
            AuthoredAudioObservation observation = new AuthoredAudioObservation { sequence = sequence,
                site = (byte)site, playingId = playingId, epoch = origin.epoch, floor = origin.floor,
                wire = origin.wire, eventName = eventName, source = source, emitter = emitter, owner = owner,
                emitterOwner = emitterOwner, frameKind = frameKind, createdMs = origin.createdMs,
                x = origin.x, y = origin.y, z = origin.z, positionKnown = origin.positionKnown,
                terminalAtCapture = site == 3 && eventName == "Play_OBJ_crystal_shatter_01"
                    && owner.actor != null && owner.actor.healthHaver.IsDead };
            if (AuthoredAudioObservationAdmitted(observation))
                authoredAudioJournal.Complete(sequence, observation);
            PublishAuthoredAudioObservation(observation);
        }

        private AuthoredAudioObservation[] CopyAuthoredAudioObservations()
        {
            if (CaptureAuthoredAudioOrigin().plugin == null)
            {
                ClearAuthoredAudioCapture();
                return new AuthoredAudioObservation[0];
            }
            if (authoredAudioPostScope.HasPostsInFlight) return new AuthoredAudioObservation[0];
            AuthoredAudioObservation[] copy = new AuthoredAudioObservation[authoredAudioObservationCount];
            for (int i = 0; i < copy.Length; i++)
                copy[i] = authoredAudioObservations[(authoredAudioObservationHead + i) % AuthoredAudioObservationCapacity];
            return copy;
        }

        // Roster and emitter leases are admission prerequisites, not a reliable
        // stream, a live-playing baseline, or a remote emitter mapping.
        private AuthoredAudioObservation[] CopyAuthoredAudioEnemyObservations()
        {
            AuthoredAudioObservation[] copy = CopyAuthoredAudioObservations();
            int count = 0;
            for (int i = 0; i < copy.Length; i++)
                if (copy[i].sourceKind == AuthoredAudioSourceEnemy && copy[i].owner.state != null
                    && AuthoredAudioObservationCurrent(copy[i]))
                    copy[count++] = copy[i];
            Array.Resize(ref copy, count);
            return copy;
        }

        partial void ClearProjectileAudioScope();
        private void ClearAuthoredAudioCapture()
        {
            authoredAudioJournal.Invalidate();
            authoredAudioJournal = new AuthoredAudioJournal<AuthoredAudioObservation>();
            if (authoredAudioObservations != null)
                Array.Clear(authoredAudioObservations, 0, authoredAudioObservations.Length);
            authoredAudioObservationHead = authoredAudioObservationCount = 0;
            authoredAudioCaptureEpoch = 0;
            authoredAudioCaptureFloor = audioCaptureTail.authoredAudioCaptureSlot = 0;
            audioCaptureTail.authoredAudioCaptureBinding = 0;
            authoredAudioCaptureWire = Guid.Empty;
            authoredAudioCaptureLease = new object();
            ClearProjectileAudioScope();
            authoredAudioGunTenures.Clear();
            authoredAudioDuckLowerTenure = null;
        }

        private string AuthoredAudioCaptureDiagnostics()
        {
            return ":authAudioCapture=" + (authoredAudioCaptureReady ? "ready" : "unready")
                + "/" + authoredAudioObservationCount + "/" + authoredAudioObserved
                + "/" + authoredAudioReplaced + "/" + authoredAudioRefused
                + ":authAudioJournal=" + authoredAudioJournal.Count
                + "/" + authoredAudioJournal.CapacityRefusals
                + "/" + authoredAudioJournal.NeedsBaseline
                + "/" + authoredAudioJournal.FirstMissingSequence
                + "/" + authoredAudioJournal.SequenceExhausted
                + ":audioCaps=gun" + (authoredAudioGunEventReady ? 1 : 0)
                + "switch" + (authoredAudioGunSwitchReady ? 1 : 0)
                + "duck" + (authoredAudioDuckReady ? 1 : 0);
        }
    }
}
