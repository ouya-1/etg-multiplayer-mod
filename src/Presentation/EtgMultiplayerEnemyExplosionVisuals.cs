using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class ExplosionSend
        {
            public EnemyExplosionWire.Frame frame;
            public float next, expires, createdGameTime;
        }
        private sealed class ExplosionView
        {
            public GameObject go;
            public GameObject[] owned;
            public int roomX, roomY;
            public float expires;
            // Deferred default-blast sound state. PresentNativeExplosionVisual fills this
            // (that member is extracted by the offline lifecycle fixture, whose stub has no
            // AkSoundEngine and whose ExplosionData has no playDefaultSFX). Only field types
            // known to that fixture are used here; the native gate is evaluated in Tick.
            public ExplosionData data;
            public float soundX, soundY;
            // soundAgeMs = Replay-corrected receive age (ms); soundFrame is assigned by the
            // non-extracted Tick (the fixture's Time stand-in has no frameCount, so Present
            // must not read it).
            public uint soundSequence, soundCreatedMs, soundSentMs, soundAgeMs;
            public byte soundKind;
            public bool soundDefault, soundPending;
            public int soundFrame;
        }
        private readonly List<ExplosionSend> explosionSends = new List<ExplosionSend>();
        private readonly Dictionary<uint, ExplosionView> explosionViews = new Dictionary<uint, ExplosionView>();
        private readonly EnemyExplosionWire.Replay explosionReplay = new EnemyExplosionWire.Replay();
        private struct PendingExplosionVisual
        {
            public EnemyExplosionWire.Frame frame;
            public Dungeonator.RoomHandler room;
            public float receivedAt, age;
        }
        private struct ExplosionPrefabSafety
        {
            public GameObject prefab;
            public string rejection;
        }
        private readonly PendingCreationQueue<uint, PendingExplosionVisual> pendingExplosionVisuals =
            new PendingCreationQueue<uint, PendingExplosionVisual>();
        private readonly Dictionary<int, ExplosionPrefabSafety> explosionPrefabSafety = new Dictionary<int, ExplosionPrefabSafety>();
        private float explosionPulseAt, explosionDiagAt;
        private long explosionReceived, explosionRendered, explosionExpired, explosionResourceMissing, explosionSendOverflow;
        // Deliberately placed OUTSIDE the offline lifecycle fixture's field Span (its span
        // ends on the line above): only non-extracted members (Tick/helper) reference these.
        private long explosionSoundPlayed, explosionSoundSkipped, explosionSoundErrors, explosionSoundTicks;
        private long explosionSoundTicksMax;

        private void QueueEnemyExplosionVisual(EnemyExplosionWire.Frame frame)
        {
            if (IsClient || !hosting || !sessionStarted || !EnemyExplosionWire.ValidFrame(frame)) return;
            if (explosionSends.Count >= 256) { explosionSendOverflow++; return; }
            BroadcastWorldPacket(EnemyExplosionWire.Encode(frame, ProtocolRevision));
            explosionSends.Add(new ExplosionSend { frame = frame, next = Time.unscaledTime + 0.10f,
                expires = Time.unscaledTime + 0.75f, createdGameTime = BraveTime.ScaledTimeSinceStartup });
        }
        private List<uint> explosionViewIdsScratch;
        private void TickEnemyExplosionVisuals()
        {
            float now = Time.unscaledTime;
            if (!IsClient && hosting && sessionStarted && CanCreateEnemyDummies())
            {
                for (int i = explosionSends.Count - 1; i >= 0; i--)
                {
                    ExplosionSend send = explosionSends[i];
                    if (now > send.expires) { explosionSends.RemoveAt(i); continue; }
                    if (now < send.next) continue;
                    send.next = now + 0.20f;
                    send.frame.SentMs = unchecked((uint)Environment.TickCount);
                    if (send.frame.Kind != EnemyExplosionWire.End)
                        send.frame.PhaseSeconds = BraveTime.ScaledTimeSinceStartup - send.createdGameTime;
                    BroadcastWorldPacket(EnemyExplosionWire.Encode(send.frame, ProtocolRevision));
                }
                if (now >= explosionPulseAt)
                {
                    explosionPulseAt = now + 0.2f;
                    uint tick = unchecked((uint)Environment.TickCount);
                    BroadcastWorldPacket(EnemyExplosionWire.Encode(new EnemyExplosionWire.Frame {
                        Kind = EnemyExplosionWire.Pulse, CreatedMs = tick, SentMs = tick }, ProtocolRevision));
                }
            }
            if (verboseLogs && now >= explosionDiagAt && (explosionObserved != 0 || explosionReceived != 0))
            {
                explosionDiagAt = now + 10f;
                LogBoth("Native explosion sync observed=" + explosionObserved + " warnings=" + explosionWarningsObserved
                    + " rx=" + explosionReceived + " rendered=" + explosionRendered + " expired=" + explosionExpired
                    + " resourceMissing=" + explosionResourceMissing + " observerErrors=" + explosionObservationErrors
                    + " overflow=" + explosionSendOverflow + " views=" + explosionViews.Count
                    + " soundPlayed=" + explosionSoundPlayed + " soundSkipped=" + explosionSoundSkipped
                    + " soundErrors=" + explosionSoundErrors + " soundTicks=" + explosionSoundTicks
                    + " soundTicksMax=" + explosionSoundTicksMax);
            }
            DrainPendingEnemyExplosionVisuals(now);
            if (explosionViews.Count == 0) return;
            PlayerController player = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            Dungeonator.RoomHandler room = player == null ? null : player.CurrentRoom;
            // Detach while sound/destruction callbacks run: a nested tick needs its own snapshot.
            List<uint> ids = explosionViewIdsScratch ?? new List<uint>(explosionViews.Count);
            explosionViewIdsScratch = null;
            try
            {
                ids.AddRange(explosionViews.Keys);
                foreach (uint id in ids)
                {
                    ExplosionView view = explosionViews[id];
                    // The 0xB5 blast is already accepted and unique for this Sequence. Play its
                    // default sound once even if the visual view is retired later in this same
                    // sweep; the sound is fire-and-forget and independent of the view lifetime.
                    // Host never enters here: pending is only set by the client presentation path.
                    if (view.soundPending)
                    {
                        view.soundPending = false;
                        view.soundFrame = Time.frameCount;
                        // Outer catch is defensive only; the helper owns skip/error/perf counters.
                        try { PresentNativeExplosionDefaultSound(view); }
                        catch (Exception error)
                        {
                            explosionSoundErrors++;
                            if (explosionSoundErrors <= 8) LogBoth("native explosion default sound failed: " + error);
                        }
                    }
                    if (!IsClient || !sessionStarted || !CanCreateEnemyDummies() || view.go == null
                        || BraveTime.ScaledTimeSinceStartup >= view.expires
                        || room == null || room.area.basePosition.x != view.roomX || room.area.basePosition.y != view.roomY)
                        DestroyExplosionView(id);
                }
            }
            finally
            {
                ids.Clear();
                explosionViewIdsScratch = ids;
            }
        }
        private void PresentNativeExplosionDefaultSound(ExplosionView view)
        {
            // Defensive native gate: data.effect is already a view-creation precondition, so
            // this only protects future callers. No native PostEvent means no observer sound.
            if (view.data == null || !view.data.playDefaultSFX || view.data.effect == null)
            { explosionSoundSkipped++; return; }
            GameObject soundSource = null;
            try
            {
                // Mirror decompiled/Exploder.cs:519-526: a bare "SoundSource" object at the
                // accepted explosion position with z replaced by y, the same hard-coded
                // default blast event, and the same 5 second self-retirement. Never attached
                // to the staging/view hierarchy and never stopped by room/session teardown.
                soundSource = new GameObject("EtgmExplosionSound");
                soundSource.transform.position = new Vector3(view.soundX, view.soundY, view.soundY);
                // P6: only this client product call is timed (host native call has no probe).
                Stopwatch soundWatch = Stopwatch.StartNew();
                uint playingId = AkSoundEngine.PostEvent("Play_WPN_grenade_blast_01", soundSource);
                soundWatch.Stop();
                long soundTicks = soundWatch.ElapsedTicks;
                explosionSoundPlayed++;
                explosionSoundTicks += soundTicks;
                if (soundTicks > explosionSoundTicksMax) explosionSoundTicksMax = soundTicks;
                if (explosionSoundPlayed <= 32)
                    LogBoth("EXPLOSION SOUND side=" + (IsClient ? "client" : "host")
                        + " seq=" + view.soundSequence + " kind=" + view.soundKind
                        + " default=" + view.soundDefault + " playingId=" + playingId
                        + " x=" + view.soundX + " y=" + view.soundY + " z=" + view.soundY
                        + " frame=" + view.soundFrame + " created=" + view.soundCreatedMs
                        + " sent=" + view.soundSentMs + " ageMs=" + view.soundAgeMs
                        + " delayFrames=" + (Time.frameCount - view.soundFrame)
                        + " ticks=" + soundTicks + " ms="
                        + (soundTicks * 1000.0 / Stopwatch.Frequency));
            }
            catch (Exception error)
            {
                explosionSoundErrors++;
                if (explosionSoundErrors <= 8) LogBoth("native explosion default sound failed: " + error);
            }
            finally
            {
                if (soundSource != null) UnityEngine.Object.Destroy(soundSource, 5f);
            }
        }
        private void HandleEnemyExplosionVisual(byte[] packet)
        {
            if (!IsClient) return;
            EnemyExplosionWire.Frame frame;
            uint age;
            if (!EnemyExplosionWire.TryRead(packet, ProtocolRevision, out frame)
                || !explosionReplay.Accept(frame, unchecked((uint)Environment.TickCount), out age)) return;
            explosionReceived++;
            if (frame.Kind == EnemyExplosionWire.End)
            {
                pendingExplosionVisuals.Remove(frame.Target);
                DestroyExplosionView(frame.Target);
                return;
            }
            PlayerController player = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            Dungeonator.RoomHandler room = player == null ? null : player.CurrentRoom;
            // Consumption happens BEFORE the visibility gate. Returning to this room
            // must not resurrect an old warning through a redundant packet.
            if (!sessionStarted || !CanCreateEnemyDummies() || room == null
                || room.area.basePosition.x != frame.RoomX || room.area.basePosition.y != frame.RoomY)
            { explosionExpired++; return; }
            if (pendingExplosionVisuals.Count >= 256) { explosionExpired++; return; }
            pendingExplosionVisuals.Set(frame.Sequence, new PendingExplosionVisual { frame = frame,
                room = room, receivedAt = Time.unscaledTime, age = age * 0.001f });
        }
        private void DrainPendingEnemyExplosionVisuals(float now)
        {
            if (pendingExplosionVisuals.Count == 0) return;
            PlayerController player = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            Dungeonator.RoomHandler room = IsClient && sessionStarted && CanCreateEnemyDummies() && player != null
                ? player.CurrentRoom : null;
            KeyValuePair<uint, PendingExplosionVisual> queued;
            int remaining = 16;
            while (remaining-- > 0 && pendingExplosionVisuals.TryPeek(out queued))
            {
                pendingExplosionVisuals.Remove(queued.Key);
                PendingExplosionVisual visual = queued.Value;
                float age = visual.age + (now - visual.receivedAt);
                if (room != visual.room || age > EnemyExplosionWire.MaxAgeMs * 0.001f)
                { explosionExpired++; continue; }
                try { PresentNativeExplosionVisual(visual.frame, age); }
                catch (Exception error)
                {
                    explosionResourceMissing++;
                    if (explosionResourceMissing <= 8) LogBoth("native explosion visual failed: " + error);
                }
            }
        }
        private static bool ExplosionVisualPrefabSafe(GameObject prefab, int depth)
        {
            if (prefab == null || depth > 3) return false;
            // Fail closed BEFORE Instantiate/Awake. A resource change must not quietly
            // introduce an Exploder, actor, projectile or autonomous gameplay script.
            foreach (MonoBehaviour behaviour in prefab.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (behaviour == null) return false;
                if (behaviour is tk2dBaseSprite || behaviour is tk2dSpriteAnimator
                    || behaviour is tk2dSpriteAnimation || behaviour is tk2dSpriteCollectionData) continue;
                ExplosionDebrisLauncher debris = behaviour as ExplosionDebrisLauncher;
                if (debris != null)
                {
                    if (debris.LaunchOnActorDeath || debris.LaunchOnActorPreDeath || debris.LaunchOnAnimationEvent) return false;
                    if (debris.debrisSources != null)
                        foreach (DebrisObject source in debris.debrisSources)
                            if (source != null && !ExplosionVisualPrefabSafe(source.gameObject, depth + 1)) return false;
                    continue;
                }
                DebrisObject fragment = behaviour as DebrisObject;
                if (fragment != null)
                {
                    if (fragment.collisionStopsBullets || (fragment.optionalBounceVFX != null
                        && !ExplosionVisualPrefabSafe(fragment.optionalBounceVFX, depth + 1))) return false;
                    continue;
                }
                string type = behaviour.GetType().Name;
                if (type != "SpriteAnimatorKiller" && type != "ParticleKiller"
                    && type != "TimedObjectKiller" && type != "ExplosionRadiusDefiner" && type != "EmissionSettings"
                    && type != "TileSpriteClipper" && type != "DecalObject" && type != "ObjectHeightController") return false;
            }
            return prefab.GetComponentInChildren<SpeculativeRigidbody>(true) == null;
        }
        private string ExplosionVisualPrefabRejection(GameObject prefab)
        {
            if (prefab == null) return "null";
            int id = prefab.GetInstanceID();
            ExplosionPrefabSafety entry;
            if (explosionPrefabSafety.TryGetValue(id, out entry) && ReferenceEquals(entry.prefab, prefab))
                return entry.rejection;
            string rejection = null;
            if (!ExplosionVisualPrefabSafe(prefab, 0))
            {
                List<string> types = new List<string>();
                foreach (MonoBehaviour component in prefab.GetComponentsInChildren<MonoBehaviour>(true))
                    types.Add(component == null ? "missing-script" : component.GetType().Name);
                rejection = prefab.name + " components=" + string.Join(",", types.ToArray());
            }
            explosionPrefabSafety[id] = new ExplosionPrefabSafety { prefab = prefab, rejection = rejection };
            return rejection;
        }
        private void PresentNativeExplosionVisual(EnemyExplosionWire.Frame frame, float age)
        {
            AIActor prefabActor = ResolveEnemyResourcePrefab(frame.Enemy.ToString("N"));
            if (prefabActor == null) throw new InvalidOperationException("missing enemy " + frame.Enemy);
            ExplosionData data = null;
            GameObject prefab;
            if (frame.Kind == EnemyExplosionWire.MechDeath)
            {
                MetalGearRatDeathController mech = prefabActor.GetComponent<MetalGearRatDeathController>();
                if (mech == null || frame.Component >= mech.explosionVfx.Count)
                    throw new InvalidOperationException("missing mech death effect " + frame.Enemy);
                prefab = mech.explosionVfx[frame.Component];
            }
            else
            {
                ExplodeOnDeath[] sources = prefabActor.GetComponentsInChildren<ExplodeOnDeath>(true);
                if (frame.Component >= sources.Length) throw new InvalidOperationException("missing explosion component " + frame.Enemy);
                ExplodeOnDeath source = sources[frame.Component];
                data = frame.Kind == EnemyExplosionWire.ChainBlast ? source.LinearChainExplosionData : source.explosionData;
                if (frame.DefaultEffect) data = GameManager.Instance.Dungeon.sharedSettingsPrefab.DefaultExplosionData;
                prefab = frame.Kind == EnemyExplosionWire.Warning ? source.ChainTargetSprite : data == null ? null : data.effect;
            }
            string rejection = ExplosionVisualPrefabRejection(prefab);
            if (rejection != null)
                throw new InvalidOperationException("unreviewed explosion resource " + frame.Enemy + " kind=" + frame.Kind
                    + " prefab=" + rejection);
            // Instantiate under an inactive owned root: capture ALL child ownership
            // before ParticleKiller.Awake can deparent particles into SpawnManager.VFX.
            // This also avoids touching the native pool. Audited components below only
            // animate/clip/position visual geometry; no Exploder or gameplay behaviour.
            GameObject staging = new GameObject("EtgmExplosion_" + frame.Sequence);
            staging.SetActive(false);
            ExplosionView view = new ExplosionView { go = staging, roomX = frame.RoomX,
                roomY = frame.RoomY, expires = BraveTime.ScaledTimeSinceStartup + 6f };
            explosionViews[frame.Sequence] = view;
            GameObject go = UnityEngine.Object.Instantiate(prefab, new Vector3(frame.X, frame.Y, frame.Z),
                Quaternion.Euler(0, 0, frame.Angle), staging.transform);
            if (go == null) throw new InvalidOperationException("explosion VFX spawn returned null");
            Transform[] children = go.GetComponentsInChildren<Transform>(true);
            view.owned = new GameObject[children.Length];
            for (int i = 0; i < children.Length; i++) view.owned[i] = children[i].gameObject;
            go.transform.localScale = new Vector3(frame.ScaleX, frame.ScaleY, frame.ScaleZ);
            foreach (Collider collider in go.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
            foreach (Collider2D collider in go.GetComponentsInChildren<Collider2D>(true)) collider.enabled = false;
            staging.SetActive(true);
            tk2dBaseSprite sprite = go.GetComponentInChildren<tk2dBaseSprite>();
            if (sprite != null)
            {
                sprite.HeightOffGround = frame.Height;
                if (frame.Kind == EnemyExplosionWire.MechDeath)
                {
                    sprite.automaticallyManagesDepth = false;
                    Vector3 position = sprite.transform.position;
                    position.z = frame.Z;
                    sprite.transform.position = position;
                }
                else sprite.UpdateZDepth();
            }
            tk2dSpriteAnimator animator = go.GetComponentInChildren<tk2dSpriteAnimator>();
            if (animator != null && animator.DefaultClip != null)
            {
                float fps = frame.Fps > 0 ? frame.Fps : animator.DefaultClip.fps;
                animator.Play(animator.DefaultClip, frame.PhaseSeconds, fps, true);
                float remaining = animator.DefaultClip.frames.Length / Mathf.Max(0.01f, fps) - frame.PhaseSeconds;
                if (frame.Kind == EnemyExplosionWire.Warning)
                    view.expires = BraveTime.ScaledTimeSinceStartup + Mathf.Clamp(remaining + 0.15f, 0.05f, 6f);
            }
            if (frame.Kind != EnemyExplosionWire.Warning && frame.Kind != EnemyExplosionWire.MechDeath)
            {
                Vector2 normal = new Vector2(frame.NormalX, frame.NormalY);
                foreach (ExplosionDebrisLauncher launcher in go.GetComponentsInChildren<ExplosionDebrisLauncher>())
                    if (normal == Vector2.zero) launcher.Launch(); else launcher.Launch(normal);
                Transform scorch = go.transform.Find("scorch");
                if (scorch != null) scorch.gameObject.SetLayerRecursively(LayerMask.NameToLayer("BG_Critical"));
                // Stage only the data identity here; this member is extracted by the offline
                // lifecycle fixture, so it must not reference AkSoundEngine or read
                // playDefaultSFX. The non-extracted helper evaluates the native gate.
                view.data = data;
                view.soundKind = (byte)frame.Kind;
                view.soundDefault = frame.DefaultEffect;
                view.soundX = frame.X;
                view.soundY = frame.Y;
                view.soundSequence = frame.Sequence;
                view.soundCreatedMs = frame.CreatedMs;
                view.soundSentMs = frame.SentMs;
                // Replay-corrected receive age (accepted frames are <= 800ms). The receiver
                // frame number is assigned by the non-extracted Tick instead.
                view.soundAgeMs = (uint)(age > 0f ? age * 1000f : 0f);
                view.soundPending = true;
            }
            explosionRendered++;
        }
        private void DestroyExplosionView(uint id)
        {
            ExplosionView view;
            if (!explosionViews.TryGetValue(id, out view)) return;
            explosionViews.Remove(id);
            if (view.owned != null)
                foreach (GameObject child in view.owned)
                    if (child != null) { child.SetActive(false); UnityEngine.Object.Destroy(child); }
            if (view.go == null) return;
            view.go.SetActive(false);
            UnityEngine.Object.Destroy(view.go);
        }
        private void ClearEnemyExplosionVisuals()
        {
            explosionGeneration++;
            foreach (uint id in new List<uint>(explosionViews.Keys)) DestroyExplosionView(id);
            pendingExplosionVisuals.Clear();
            explosionPrefabSafety.Clear();
            explosionReplay.Clear(); explosionSends.Clear(); nativeExplosionWarnings.Clear(); nativeMechDeathEffects.Clear();
            // Keep event identity monotonic even across asymmetric recovery clears.
            explosionPulseAt = 0;
        }
    }
}
