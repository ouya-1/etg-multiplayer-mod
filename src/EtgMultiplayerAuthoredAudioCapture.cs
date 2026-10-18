using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // Observation only: this ring is not a reliable outbox or a playback baseline.
        private const int AuthoredAudioObservationCapacity = 256;
        private const int AuthoredAudioNameLimit = 256;
        private struct AuthoredAudioObservation
        {
            public ulong sequence;
            public byte site;
            public uint playingId, epoch;
            public uint createdMs;
            public float x, y, z;
            public bool positionKnown;
            public int floor;
            public Guid wire;
            public string eventName;
            public UnityEngine.Object source;
            public GameObject emitter;
            public AuthoredAudioEnemyOwner owner;
            public AuthoredAudioEmitterOwner emitterOwner;
        }

        private struct AuthoredAudioEmitterOwner
        {
            public GameObject emitter;
            public AuthoredAudioEmitterLease tracker;
            public object lease;
        }

        private struct AuthoredAudioEnemyOwner
        {
            public int id, floor;
            public string guid;
            public AIActor actor;
            public EnemyState state;
            public object lease;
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

        private static readonly MethodInfo AuthoredAudioNativePost = AccessTools.Method(
            typeof(AkSoundEngine), "PostEvent", new Type[] { typeof(string), typeof(GameObject) });
        private AuthoredAudioObservation[] authoredAudioObservations;
        private AuthoredAudioJournal<AuthoredAudioObservation> authoredAudioJournal
            = new AuthoredAudioJournal<AuthoredAudioObservation>();
        private int authoredAudioObservationHead, authoredAudioObservationCount;
        private int authoredAudioPostsInFlight;
        private ulong authoredAudioSequence;
        private long authoredAudioObserved, authoredAudioReplaced, authoredAudioRefused;
        private object authoredAudioCaptureLease = new object();
        private uint authoredAudioCaptureEpoch;
        private int authoredAudioCaptureFloor;
        private Guid authoredAudioCaptureWire;
        private bool authoredAudioCaptureReady;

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
            if (!authoredAudioCaptureReady || !sessionStarted || IsClient
                || !hosting || !object.ReferenceEquals(Instance, this)
                || sessionEpoch == 0 || hostFloorCounter <= 0 || wireSessionId == Guid.Empty)
                return default(AuthoredAudioOrigin);
            if (authoredAudioCaptureEpoch != sessionEpoch || authoredAudioCaptureFloor != hostFloorCounter
                || authoredAudioCaptureWire != wireSessionId)
            {
                ClearAuthoredAudioCapture();
                authoredAudioCaptureEpoch = sessionEpoch;
                authoredAudioCaptureFloor = hostFloorCounter;
                authoredAudioCaptureWire = wireSessionId;
            }
            return new AuthoredAudioOrigin { plugin = this, lease = authoredAudioCaptureLease,
                epoch = sessionEpoch, floor = hostFloorCounter, wire = wireSessionId };
        }

        public static uint PostAuthoredAudio(string eventName, GameObject emitter, UnityEngine.Object source, int site)
        {
            // 用户 2026-10-19 观察：怪物砸可破坏物、近距离多弹幕命中角色时会"突然卡一下"。
            // 这两个事件都是**同帧大量 PostEvent**。这里的计时就是判定"音效捕获钩子本身占多少"。
            long audioHookStart = System.Diagnostics.Stopwatch.GetTimestamp();
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.IsClient && IsQuarantinedAuthoredAudioSource(source))
                return 0;
            // 客机不产生 authored audio，CaptureAuthoredAudioOrigin() 在客机上恒为 default。
            // 原实现仍继续跑 CaptureAuthoredAudioEnemyOwner（遍历全部 enemyStates）、
            // CaptureAuthoredAudioEmitterOwner（必要时 AddComponent）和 journal Reserve——
            // 每个 PostEvent 都付一次；受击/密集弹幕时同帧几十次 PostEvent，正好对应用户
            // "客机受击明显掉帧"。客机只需要原生播放（隔离源仍返回 0）。
            if (plugin != null && plugin.IsClient
                && Environment.GetEnvironmentVariable("ETGM_AUDIO_FAST") != "0")
            {
                uint clientPlayingId = AkSoundEngine.PostEvent(eventName, emitter);
                plugin.aaHookTicks += System.Diagnostics.Stopwatch.GetTimestamp() - audioHookStart;
                plugin.aaHookCalls++;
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
            ulong sequence = origin.plugin == null || plugin.authoredAudioSequence == ulong.MaxValue
                ? 0UL : ++plugin.authoredAudioSequence;
            AuthoredAudioJournal<AuthoredAudioObservation> journal = origin.plugin == null
                ? null : origin.plugin.authoredAudioJournal;
            if (journal != null && owner.state != null && emitterOwner.lease != null)
                journal.Reserve(sequence);
            if (origin.plugin != null) origin.plugin.authoredAudioPostsInFlight++;
            try
            {
                uint playingId = AkSoundEngine.PostEvent(eventName, emitter);
                if (origin.plugin != null) origin.plugin.ObserveAuthoredAudio(origin, eventName, emitter, source, site, playingId, owner, emitterOwner, sequence);
                return playingId;
            }
            finally
            {
                if (origin.plugin != null) origin.plugin.authoredAudioPostsInFlight--;
                if (journal != null) journal.Cancel(sequence);
                if (plugin != null)
                {
                    plugin.aaHookTicks += System.Diagnostics.Stopwatch.GetTimestamp() - audioHookStart;
                    plugin.aaHookCalls++;
                }
            }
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

        private static AIActor AuthoredAudioSourceActor(UnityEngine.Object source, int site)
        {
            if (source == null) return null;
            if (site == 3) return source as AIActor;
            if (site == 4)
            {
                AudioAnimatorListener listener = source as AudioAnimatorListener;
                return listener != null ? listener.aiActor : null;
            }
            tk2dSpriteAnimator animator = source as tk2dSpriteAnimator;
            return site >= 1 && site <= 2 && animator != null ? animator.aiActor : null;
        }

        private AuthoredAudioEnemyOwner CaptureAuthoredAudioEnemyOwner(UnityEngine.Object source, int site)
        {
            AIActor actor = AuthoredAudioSourceActor(source, site);
            if (actor == null || actor.CompanionOwner != null) return default(AuthoredAudioEnemyOwner);
            AuthoredAudioEnemyOwner owner = default(AuthoredAudioEnemyOwner);
            foreach (KeyValuePair<int, EnemyState> pair in enemyStates)
            {
                EnemyState state = pair.Value;
                if (!object.ReferenceEquals(state.actor, actor) || state.floor != hostFloorCounter) continue;
                // A duplicate roster association is ambiguous, not permission to choose one.
                if (owner.state != null || pair.Key < 0 || pair.Key > ushort.MaxValue
                    || string.IsNullOrEmpty(state.guid)) return default(AuthoredAudioEnemyOwner);
                owner = new AuthoredAudioEnemyOwner { id = pair.Key, floor = state.floor,
                    guid = state.guid, actor = actor, state = state, lease = state.authoredAudioLease };
            }
            return owner;
        }

        private bool AuthoredAudioEnemyOwnerCurrent(AuthoredAudioEnemyOwner owner, UnityEngine.Object source, int site)
        {
            if (owner.state == null || owner.actor == null || owner.actor.CompanionOwner != null
                || !object.ReferenceEquals(AuthoredAudioSourceActor(source, site), owner.actor)) return false;
            AuthoredAudioEnemyOwner current = CaptureAuthoredAudioEnemyOwner(source, site);
            return current.id == owner.id && current.floor == owner.floor && current.guid == owner.guid
                && object.ReferenceEquals(current.state, owner.state)
                && object.ReferenceEquals(current.lease, owner.lease);
        }

        private void RenewAuthoredAudioEnemyLease(AIActor actor)
        {
            if (actor == null) return;
            foreach (KeyValuePair<int, EnemyState> pair in enemyStates)
                if (object.ReferenceEquals(pair.Value.actor, actor))
                    pair.Value.authoredAudioLease = new object();
        }

        private void ObserveAuthoredAudio(AuthoredAudioOrigin origin, string eventName, GameObject emitter,
            UnityEngine.Object source, int site, uint playingId, AuthoredAudioEnemyOwner owner,
            AuthoredAudioEmitterOwner emitterOwner, ulong sequence)
        {
            if (!object.ReferenceEquals(Instance, this) || !sessionStarted || IsClient || !hosting
                || !object.ReferenceEquals(origin.lease, authoredAudioCaptureLease)
                || sessionEpoch != origin.epoch || hostFloorCounter != origin.floor || wireSessionId != origin.wire
                || emitter == null || source == null || string.IsNullOrEmpty(eventName)
                || eventName.Length > AuthoredAudioNameLimit || site < 1 || site > 4
                || (site < 3 ? !(source is tk2dSpriteAnimator)
                    : site == 3 ? !(source is AIActor) : !(source is AudioAnimatorListener))
                || (owner.state != null && !AuthoredAudioEnemyOwnerCurrent(owner, source, site))
                || (emitterOwner.lease != null && !AuthoredAudioEmitterOwnerCurrent(emitterOwner, emitter))
                || sequence == 0)
            {
                authoredAudioRefused++;
                return;
            }
            if (authoredAudioObservations == null)
                authoredAudioObservations = new AuthoredAudioObservation[AuthoredAudioObservationCapacity];
            authoredAudioObserved++;
            AuthoredAudioObservation observation = new AuthoredAudioObservation { sequence = sequence,
                site = (byte)site, playingId = playingId, epoch = origin.epoch, floor = origin.floor,
                wire = origin.wire, eventName = eventName, source = source, emitter = emitter, owner = owner,
                emitterOwner = emitterOwner, createdMs = origin.createdMs,
                x = origin.x, y = origin.y, z = origin.z, positionKnown = origin.positionKnown };
            if (owner.state != null && emitterOwner.lease != null)
                authoredAudioJournal.Complete(sequence, observation);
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

        private AuthoredAudioObservation[] CopyAuthoredAudioObservations()
        {
            if (CaptureAuthoredAudioOrigin().plugin == null)
            {
                ClearAuthoredAudioCapture();
                return new AuthoredAudioObservation[0];
            }
            if (authoredAudioPostsInFlight != 0) return new AuthoredAudioObservation[0];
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
                if (AuthoredAudioEmitterOwnerCurrent(copy[i].emitterOwner, copy[i].emitter)
                    && AuthoredAudioEnemyOwnerCurrent(copy[i].owner, copy[i].source, copy[i].site))
                    copy[count++] = copy[i];
            Array.Resize(ref copy, count);
            return copy;
        }

        private void ClearAuthoredAudioCapture()
        {
            authoredAudioJournal.Invalidate();
            authoredAudioJournal = new AuthoredAudioJournal<AuthoredAudioObservation>();
            if (authoredAudioObservations != null)
                Array.Clear(authoredAudioObservations, 0, authoredAudioObservations.Length);
            authoredAudioObservationHead = authoredAudioObservationCount = 0;
            authoredAudioCaptureEpoch = 0;
            authoredAudioCaptureFloor = 0;
            authoredAudioCaptureWire = Guid.Empty;
            authoredAudioCaptureLease = new object();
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
                + "/" + authoredAudioJournal.SequenceExhausted;
        }
    }
}
