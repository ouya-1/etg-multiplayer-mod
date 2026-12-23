using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class ReinforcementVfxSource
        {
            public tk2dBaseSprite sprite;
            public tk2dSpriteAnimator animator;
            public ReinforcementVfxWire.Record record;
        }
        private sealed class ReinforcementVfxState
        {
            internal readonly Dictionary<AIActor, ulong> reinforcementAudioCaptures = new Dictionary<AIActor, ulong>();
            internal readonly Dictionary<ulong, ReinforcementVfxSource> reinforcementSources = new Dictionary<ulong, ReinforcementVfxSource>();
            internal readonly Dictionary<ulong, ReinforcementVfxView> reinforcementViews = new Dictionary<ulong, ReinforcementVfxView>();
            internal readonly List<ulong> reinforcementEndedSources = new List<ulong>();
            internal readonly HashSet<ulong> reinforcementLiveSequences = new HashSet<ulong>();
            internal readonly List<ulong> reinforcementViewKeys = new List<ulong>();
            internal ReinforcementVfxWire.Receiver reinforcementReceiver = new ReinforcementVfxWire.Receiver();
            internal uint reinforcementSnapshotSequence;
            internal int reinforcementSnapshotFrame = -1;
            internal bool reinforcementClockSeeded;
            internal uint reinforcementSnapshotLocalMs;
            internal float reinforcementSnapshotAge, reinforcementSnapshotArrived;
        }
        private readonly ReinforcementVfxState reinforcementState = new ReinforcementVfxState();
        private readonly List<ReinforcementVfxWire.Record> reinforcementSnapshotRecords
            = new List<ReinforcementVfxWire.Record>();
        private IdleBroadcastCadence reinforcementBroadcast;
        private bool reinforcementAudioWake;
        // The retained send buffer also holds the last published discrete state.
        private readonly ReinforcementVfxWire.Snapshot reinforcementOutgoing =
            new ReinforcementVfxWire.Snapshot { Records = new ReinforcementVfxWire.Record[0] };
        private int reinforcementPublishedCount;
        private float reinforcementNextActive;

        private bool PrepareReinforcementSnapshot(float now, float timeScale)
        {
            List<ReinforcementVfxWire.Record> records = reinforcementSnapshotRecords;
            bool wake = reinforcementAudioWake;
            reinforcementAudioWake = false;
            bool due = reinforcementBroadcast.ShouldSend(now, records.Count != 0 || wake);
            ReinforcementVfxWire.Snapshot snapshot = reinforcementOutgoing;
            if (!wake && records.Count == reinforcementPublishedCount)
            {
                if (records.Count == 0 && !due) return false;
                if (records.Count != 0 && now < reinforcementNextActive && timeScale == snapshot.TimeScale)
                {
                    int i = 0;
                    for (; i < records.Count; i++)
                    {
                        ReinforcementVfxWire.Record a = records[i], b = snapshot.Records[i];
                        if (a.AudioSequence != b.AudioSequence || a.Paused != b.Paused ||
                            a.RoomX != b.RoomX || a.RoomY != b.RoomY || a.Kind != b.Kind ||
                            a.Enemy != b.Enemy || a.Frames != b.Frames || a.Fps != b.Fps ||
                            a.X != b.X || a.Y != b.Y || a.Z != b.Z || a.Height != b.Height ||
                            a.ScaleX != b.ScaleX || a.ScaleY != b.ScaleY || a.ScaleZ != b.ScaleZ) break;
                    }
                    if (i == records.Count) return false;
                }
            }
            if (records.Count > snapshot.Records.Length)
                snapshot.Records = new ReinforcementVfxWire.Record[records.Capacity];
            records.CopyTo(snapshot.Records);
            snapshot.TimeScale = timeScale;
            reinforcementPublishedCount = records.Count;
            reinforcementNextActive = now + 0.05f;
            return true;
        }
        private double reinforcementClockOffset;

        private sealed class ReinforcementVfxView
        {
            public tk2dSpriteAnimator animator;
            public bool created;
        }

        private void InstallReinforcementVfx(Harmony harmony)
        {
            try
            {
                MethodInfo iterator = AccessTools.Method(typeof(AIActor), "HandleReinforcementFall_CR", new[] { typeof(float) });
                MethodInfo moveNext = (iterator == null ? null : AccessTools.EnumeratorMoveNext(iterator))
                    ?? AccessTools.Method(AccessTools.Inner(typeof(AIActor), "<HandleReinforcementFall_CR>c__Iterator1"), "MoveNext");
                if (moveNext == null) throw new MissingMethodException("AIActor.HandleReinforcementFall_CR.MoveNext");
                harmony.Patch(moveNext, transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ObserveReinforcementVfxTranspiler"));
            }
            catch (Exception error) { LogBoth("Reinforcement VFX hook failed: " + error.Message); }
        }

        public static IEnumerable<CodeInstruction> ObserveReinforcementVfxTranspiler(
            IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod)
        {
            List<CodeInstruction> body = new List<CodeInstruction>(instructions);
            FieldInfo owner = __originalMethod.DeclaringType.GetField("$this", BindingFlags.Instance | BindingFlags.NonPublic);
            MethodInfo depth = AccessTools.Method(typeof(tk2dBaseSprite), "UpdateZDepth", Type.EmptyTypes);
            MethodInfo observe = AccessTools.Method(typeof(EtgMultiplayerPlugin), "ObserveNativeReinforcementVfx");
            CodeInstruction spriteLoad = null;
            int kind = 0;
            for (int index = 0; index < body.Count; index++)
            {
                CodeInstruction instruction = body[index];
                yield return instruction;
                MethodInfo component = instruction.operand as MethodInfo;
                if (component != null && component.Name == "GetComponent" && component.IsGenericMethod
                    && component.GetGenericArguments()[0] == typeof(tk2dBaseSprite))
                {
                    if (index + 1 >= body.Count) throw new MissingMemberException("AIActor reinforcement sprite local");
                    CodeInstruction store = body[index + 1];
                    if (store.opcode == OpCodes.Stloc_0) spriteLoad = new CodeInstruction(OpCodes.Ldloc_0);
                    else if (store.opcode == OpCodes.Stloc_1) spriteLoad = new CodeInstruction(OpCodes.Ldloc_1);
                    else if (store.opcode == OpCodes.Stloc_2) spriteLoad = new CodeInstruction(OpCodes.Ldloc_2);
                    else if (store.opcode == OpCodes.Stloc_3) spriteLoad = new CodeInstruction(OpCodes.Ldloc_3);
                    else if (store.opcode == OpCodes.Stloc_S) spriteLoad = new CodeInstruction(OpCodes.Ldloc_S, store.operand);
                    else if (store.opcode == OpCodes.Stloc) spriteLoad = new CodeInstruction(OpCodes.Ldloc, store.operand);
                    else throw new MissingMemberException("AIActor reinforcement sprite local");
                }
                if (!instruction.Calls(depth)) continue;
                if (spriteLoad == null) throw new MissingMemberException("AIActor reinforcement sprite local before UpdateZDepth");
                yield return new CodeInstruction(OpCodes.Ldarg_0);
                yield return new CodeInstruction(OpCodes.Ldfld, owner);
                yield return new CodeInstruction(spriteLoad.opcode, spriteLoad.operand);
                yield return new CodeInstruction(OpCodes.Ldc_I4, kind++);
                yield return new CodeInstruction(OpCodes.Call, observe);
            }
            if (kind != 2) throw new MissingMemberException("AIActor reinforcement VFX observation sites");
        }

        private static bool ReinforcementAudioName(AIActor actor, string name)
        {
            return name == (string.IsNullOrEmpty(actor.OverrideSpawnReticleAudio)
                ? "Play_ENM_spawn_reticle_01" : actor.OverrideSpawnReticleAudio)
                || name == (string.IsNullOrEmpty(actor.OverrideSpawnAppearAudio)
                    ? "Play_ENM_spawn_appear_01" : actor.OverrideSpawnAppearAudio);
        }

        private void RememberReinforcementAudio(AIActor actor, string name, ulong sequence)
        {
            if (actor.reinforceType == AIActor.ReinforceType.FullVfx && actor.IsInReinforcementLayer
                && ReinforcementAudioName(actor, name))
            {
                reinforcementState.reinforcementAudioCaptures[actor] = sequence;
                reinforcementAudioWake = true;
            }
        }

        public static void ObserveNativeReinforcementVfx(AIActor actor, tk2dBaseSprite sprite, int kind)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.hosting || !plugin.sessionStarted) return;
            ulong sequence;
            if (!plugin.reinforcementState.reinforcementAudioCaptures.TryGetValue(actor, out sequence)) return;
            plugin.reinforcementState.reinforcementAudioCaptures.Remove(actor);
            int id = plugin.EnemyIdForActor(actor);
            RoomHandler room = actor.ParentRoom;
            if (id < 0 || room == null) return;
            plugin.reinforcementState.reinforcementSources[sequence] = new ReinforcementVfxSource {
                sprite = sprite, animator = sprite.GetComponent<tk2dSpriteAnimator>(),
                record = new ReinforcementVfxWire.Record { AudioSequence = sequence,
                    Enemy = (ushort)id, Kind = (byte)kind,
                    RoomX = room.area.basePosition.x, RoomY = room.area.basePosition.y } };
        }

        private void TickReinforcementVfx()
        {
            if (IsClient)
            {
                ApplyReinforcementVfx();
                return;
            }
            if (!hosting || !sessionStarted || hostFloorCounter <= 0) return;
            if (Time.frameCount == reinforcementState.reinforcementSnapshotFrame) return;
            reinforcementState.reinforcementSnapshotFrame = Time.frameCount;
            List<ReinforcementVfxWire.Record> records = reinforcementSnapshotRecords;
            List<ulong> ended = reinforcementState.reinforcementEndedSources;
            records.Clear(); ended.Clear();
            foreach (KeyValuePair<ulong, ReinforcementVfxSource> pair in reinforcementState.reinforcementSources)
            {
                ReinforcementVfxSource source = pair.Value;
                if (source.sprite == null || !source.sprite.gameObject.activeInHierarchy)
                { ended.Add(pair.Key); continue; }
                tk2dSpriteAnimationClip clip = source.animator.CurrentClip ?? source.animator.DefaultClip;
                Vector3 position = source.sprite.transform.position, scale = source.sprite.transform.localScale;
                ReinforcementVfxWire.Record record = source.record;
                record.Phase = source.animator.clipTime;
                record.Fps = source.animator.ClipFps > 0 ? source.animator.ClipFps : clip.fps;
                record.Frames = clip.frames.Length;
                record.Paused = source.animator.Paused || tk2dSpriteAnimator.g_Paused || !source.animator.enabled;
                record.X = position.x; record.Y = position.y; record.Z = position.z;
                record.Height = source.sprite.HeightOffGround;
                record.ScaleX = scale.x; record.ScaleY = scale.y; record.ScaleZ = scale.z;
                records.Add(record);
            }
            foreach (ulong sequence in ended) reinforcementState.reinforcementSources.Remove(sequence);
            ended.Clear();
            if (!PrepareReinforcementSnapshot(Time.unscaledTime, Time.timeScale)) return;
            uint snapshotSequence = ++reinforcementState.reinforcementSnapshotSequence;
            if (snapshotSequence == 0) snapshotSequence = ++reinforcementState.reinforcementSnapshotSequence;
            ReinforcementVfxWire.Snapshot snapshot = reinforcementOutgoing;
            snapshot.Sequence = snapshotSequence;
            snapshot.HostMs = unchecked((uint)Environment.TickCount);
            snapshot.ScaledTime = BraveTime.ScaledTimeSinceStartup;
            int start = 0;
            do
            {
                BroadcastWorldPacket(ReinforcementVfxWire.Encode(snapshot, records.Count, start, ProtocolRevision));
                start += ReinforcementVfxWire.MaxRecords;
            } while (start < records.Count);
            records.Clear();
        }

        private void HandleReinforcementVfx(byte[] packet)
        {
            ReinforcementVfxWire.Snapshot chunk; int start;
            if (!ReinforcementVfxWire.TryRead(packet, ProtocolRevision, out chunk, out start)
                || !reinforcementState.reinforcementReceiver.Accept(chunk, start, BitConverter.ToUInt16(packet, 12))) return;
            reinforcementState.reinforcementSnapshotLocalMs = unchecked((uint)Environment.TickCount);
            reinforcementState.reinforcementSnapshotArrived = Time.unscaledTime;
            double offset = unchecked((int)(reinforcementState.reinforcementSnapshotLocalMs - chunk.HostMs));
            if (reinforcementState.reinforcementClockSeeded && offset < reinforcementClockOffset)
                reinforcementClockOffset = offset;
        }

        private void ApplyReinforcementVfx()
        {
            ReinforcementVfxWire.Snapshot snapshot = reinforcementState.reinforcementReceiver.Current;
            if (snapshot == null) return;
            if (!reinforcementState.reinforcementClockSeeded)
            {
                Peer peer;
                if (!peers.TryGetValue(manualPeer, out peer) || peer.rttMs < 0) return;
                reinforcementClockOffset = unchecked((int)(reinforcementState.reinforcementSnapshotLocalMs - snapshot.HostMs))
                    - peer.rttMs * 0.5;
                reinforcementState.reinforcementClockSeeded = true;
            }
            reinforcementState.reinforcementSnapshotAge = (float)Math.Max(0,
                unchecked((int)(reinforcementState.reinforcementSnapshotLocalMs - snapshot.HostMs)) - reinforcementClockOffset) * 0.001f;
            float age = reinforcementState.reinforcementSnapshotAge + Time.unscaledTime - reinforcementState.reinforcementSnapshotArrived;
            HashSet<ulong> live = reinforcementState.reinforcementLiveSequences;
            live.Clear();
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            RoomHandler room = player == null ? null : player.CurrentRoom;
            foreach (ReinforcementVfxWire.Record record in snapshot.Records)
            {
                live.Add(record.AudioSequence);
                ReinforcementVfxView view;
                if (!reinforcementState.reinforcementViews.TryGetValue(record.AudioSequence, out view))
                { view = new ReinforcementVfxView(); reinforcementState.reinforcementViews.Add(record.AudioSequence, view); }
                float phase = ReinforcementVfxWire.PhaseSeconds(record, age, snapshot.TimeScale);
                if (room == null || room.area.basePosition.x != record.RoomX || room.area.basePosition.y != record.RoomY
                    || phase >= record.Frames / record.Fps) continue;
                if (!view.created)
                {
                    GameObject effect = (GameObject)UnityEngine.Object.Instantiate(ResourceCache.Acquire(record.Kind == 0
                        ? "Global VFX/VFX_SpawnEnemy_Reticle" : "Global VFX/VFX_Bullet_Spawn"));
                    effect.transform.parent = room.hierarchyParent;
                    view.animator = effect.GetComponent<tk2dSpriteAnimator>();
                    view.animator.ignoreTimeScale = true;
                    view.created = true;
                }
                if (view.animator == null) continue;
                tk2dBaseSprite sprite = view.animator.Sprite;
                sprite.transform.position = new Vector3(record.X, record.Y, record.Z);
                sprite.transform.localScale = new Vector3(record.ScaleX, record.ScaleY, record.ScaleZ);
                sprite.HeightOffGround = record.Height;
                sprite.UpdateZDepth();
                float rate = record.Paused ? 0 : snapshot.TimeScale;
                view.animator.deferNextStartClip = true;
                view.animator.Play(view.animator.DefaultClip, 0, record.Fps * (rate > 0 ? rate : 1), true);
                view.animator.SetFrame((int)(phase * record.Fps), false);
                view.animator.clipTime = phase * record.Fps;
                view.animator.Paused = rate == 0;
            }
            List<ulong> viewKeys = reinforcementState.reinforcementViewKeys;
            viewKeys.Clear(); viewKeys.AddRange(reinforcementState.reinforcementViews.Keys);
            foreach (ulong sequence in viewKeys)
            {
                if (live.Contains(sequence)) continue;
                ReinforcementVfxView view = reinforcementState.reinforcementViews[sequence];
                if (view.animator != null) UnityEngine.Object.Destroy(view.animator.gameObject);
                reinforcementState.reinforcementViews.Remove(sequence);
            }
            live.Clear(); viewKeys.Clear();
        }

        private int ReinforcementAudioDisposition(AuthoredAudioDeliveryWire.Frame frame)
        {
            if (frame.Kind != AuthoredAudioDeliveryWire.Event || frame.Site != 3) return 0;
            AIActor prefab = ResolveEnemyResourcePrefab(frame.Guid);
            if (prefab == null || prefab.reinforceType != AIActor.ReinforceType.FullVfx
                || !ReinforcementAudioName(prefab, frame.Name)) return 0;
            ReinforcementVfxWire.Snapshot snapshot = reinforcementState.reinforcementReceiver.Current;
            if (snapshot == null || !reinforcementState.reinforcementClockSeeded) return -1;
            foreach (ReinforcementVfxWire.Record record in snapshot.Records)
            {
                if (record.AudioSequence != frame.CaptureSequence) continue;
                float age = reinforcementState.reinforcementSnapshotAge + Time.unscaledTime - reinforcementState.reinforcementSnapshotArrived;
                float phase = ReinforcementVfxWire.PhaseSeconds(record, age, snapshot.TimeScale);
                PlayerController player = GameManager.Instance.PrimaryPlayer;
                RoomHandler room = player == null ? null : player.CurrentRoom;
                if (room == null) return -1;
                if (phase >= record.Frames / record.Fps || room.area.basePosition.x != record.RoomX
                    || room.area.basePosition.y != record.RoomY) return 2;
                ReinforcementVfxView view;
                return reinforcementState.reinforcementViews.TryGetValue(record.AudioSequence, out view)
                    && view.animator != null ? 1 : -1;
            }
            return unchecked((int)(snapshot.HostMs - frame.CreatedMs)) > 0 ? 2 : -1;
        }

        private void ClearReinforcementVfx()
        {
            foreach (ReinforcementVfxView view in reinforcementState.reinforcementViews.Values)
                if (view.animator != null) UnityEngine.Object.Destroy(view.animator.gameObject);
            reinforcementState.reinforcementViews.Clear(); reinforcementState.reinforcementSources.Clear(); reinforcementState.reinforcementAudioCaptures.Clear();
            reinforcementSnapshotRecords.Clear(); reinforcementState.reinforcementEndedSources.Clear();
            reinforcementState.reinforcementLiveSequences.Clear(); reinforcementState.reinforcementViewKeys.Clear();
            reinforcementState.reinforcementReceiver = new ReinforcementVfxWire.Receiver();
            reinforcementState.reinforcementClockSeeded = false; reinforcementState.reinforcementSnapshotFrame = -1;
            reinforcementBroadcast = default(IdleBroadcastCadence);
            reinforcementPublishedCount = 0;
            reinforcementNextActive = 0f;
            reinforcementAudioWake = false;
        }
    }
}
