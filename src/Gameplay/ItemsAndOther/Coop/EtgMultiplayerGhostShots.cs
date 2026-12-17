using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const int GhostShotGunId = 197;
        private const float GhostShotDamage = 0.1f;
        private const float GhostShotInterval = 0.2f;
        private const float GhostShotSpeed = 18f;
        private const float GhostShotLifetime = GhostShotWire.MaxAge;
        private const float GhostShotScale = 0.7f;
        private const float GhostShotAlpha = 0.7f;
        private static readonly MethodInfo GhostShotAimMethod = AccessTools.Method(typeof(PlayerController), "DetermineAimPointInWorld");

        private sealed class GhostShot
        {
            public GhostShotFrame frame;
            public Guid identity;
            public int floor;
            public GameObject view;
            public tk2dBaseSprite sprite;
            public Material material;
            public SpeculativeRigidbody body;
            public Vector2 velocity;
            public uint sampleSequence;
        }

        private sealed class GhostShotEmitter
        {
            public Guid identity;
            public int episode;
            public uint originBinding, requestSequence;
        }

        private sealed class GhostShotState
        {
            public readonly Dictionary<uint, GhostShot> ghostShots = new Dictionary<uint, GhostShot>();
            public readonly Dictionary<uint, uint> clientEndedGhostShotSeq = new Dictionary<uint, uint>();
            public readonly Dictionary<int, uint> clientSlotClearedSeq = new Dictionary<int, uint>();
            public readonly Dictionary<SpeculativeRigidbody, GhostShot> ghostShotBodies = new Dictionary<SpeculativeRigidbody, GhostShot>();
            public readonly Dictionary<int, GhostShotEmitter> ghostShotEmitters = new Dictionary<int, GhostShotEmitter>();
            public readonly List<GhostShot> scratchGhostShots = new List<GhostShot>();
            public readonly List<GhostShotFrame> scratchGhostShotFrames = new List<GhostShotFrame>();
            public readonly byte[][] ghostShotStatePackets = new byte[GhostShotWire.MaxStateRecords + 1][];
            public readonly List<GhostShot> scratchGhostShotClear = new List<GhostShot>();
            public uint nextGhostShotId, localGhostShotSequence, ghostShotSampleSequence;
            public bool receivedGhostShotSequenceKnown;
            public float ghostShotTime, nextLocalGhostShotAt, ghostShotSendTimer;
            public int ghostShotStateFrame = -1;
            public long ghostShotIntents, ghostShotHits, ghostShotBlocked;
        }

        private readonly GhostShotState ghostShotState = new GhostShotState();
        private readonly GhostShotReceiveSequenceCore ghostShotReceiveSequence = new GhostShotReceiveSequenceCore();

        private sealed class GhostShotReceiveSequenceCore
        {
            private uint receivedGhostShotSequence;
            internal uint Current { get { return receivedGhostShotSequence; } }

            internal bool TryReceiveState(uint sequence, GhostShotState state)
            {
                if (sequence != receivedGhostShotSequence && !SourceTickCodec.IsNewer(sequence, receivedGhostShotSequence)) return false;
                if (sequence != receivedGhostShotSequence) state.clientEndedGhostShotSeq.Clear();
                receivedGhostShotSequence = sequence;
                state.receivedGhostShotSequenceKnown = true;
                return true;
            }

            internal void ObserveEnd(uint sequence, GhostShotState state)
            {
                if (!SourceTickCodec.IsNewer(sequence, receivedGhostShotSequence)) return;
                state.clientEndedGhostShotSeq.Clear();
                receivedGhostShotSequence = sequence;
                state.receivedGhostShotSequenceKnown = true;
            }

            // Floor cleanup forgets which samples were seen, but retains the run watermark.
            internal void ResetForNewRun() { receivedGhostShotSequence = 0; }
        }

        private void TickGhostShots(float deltaTime)
        {
            GameManager manager = GameManager.Instance;
            if (!sessionStarted || manager == null || manager.IsLoadingLevel || manager.IsFoyer
                || gameOverRequested || settlementPending || settlementFinalized)
            {
                ClearGhostShots();
                return;
            }
            float gameDelta = BraveTime.DeltaTime;
            ghostShotState.ghostShotTime += gameDelta;
            ghostShotState.scratchGhostShots.Clear();
            // Framework List.AddRange(ValueCollection) allocates a temporary reference array.
            foreach (GhostShot active in ghostShotState.ghostShots.Values) ghostShotState.scratchGhostShots.Add(active);
            int floor = IsClient ? myFloor : hostFloorCounter;
            foreach (GhostShot shot in ghostShotState.scratchGhostShots)
            {
                CoopLife life;
                if (!CoopSlotConnected(shot.frame.Slot) || !coopLives.TryGetValue(shot.frame.Slot, out life)
                    || !life.downed || life.identity != shot.identity || life.deaths != shot.frame.Episode
                    || shot.floor != floor)
                {
                    EndGhostShot(shot, GhostShotWire.Cleared);
                    continue;
                }
                shot.frame.Age += gameDelta;
                if (shot.frame.Age >= GhostShotLifetime || shot.view == null)
                {
                    EndGhostShot(shot, GhostShotWire.Expired);
                    continue;
                }
                if (IsClient)
                {
                    shot.frame.X += shot.velocity.x * gameDelta;
                    shot.frame.Y += shot.velocity.y * gameDelta;
                    shot.view.transform.position = new Vector3(shot.frame.X, shot.frame.Y, shot.view.transform.position.z);
                }
                else
                {
                    Vector2 position = shot.view.transform.position;
                    shot.frame.X = position.x;
                    shot.frame.Y = position.y;
                    shot.body.Velocity = shot.velocity;
                }
                shot.sprite.UpdateZDepth();
            }
            ghostShotState.scratchGhostShots.Clear();
            // Receive and local input both make the next snapshot due in this tick.
            if (!IsClient && hosting) ghostShotState.ghostShotSendTimer -= deltaTime;
            PlayerController player = manager.PrimaryPlayer;
            BraveInput input;
            if (player != null && localDowned && player.IsGhost && player.AcceptingNonMotionInput && LocalVitalsReady()
                && !manager.IsPaused && !CheckpointLocalBlocked && Time.timeScale > 0f
                && !BackgroundInputGuardActive() && TryGetBraveInput(player, out input))
            {
                if (input.GetButtonUp(GungeonActions.GungeonActionType.Shoot))
                    input.ConsumeButtonUp(GungeonActions.GungeonActionType.Shoot);
                if (player.SuppressThisClick)
                {
                    if (input.GetButtonDown(GungeonActions.GungeonActionType.Shoot))
                        input.ConsumeButtonDown(GungeonActions.GungeonActionType.Shoot);
                    if (input.ActiveActions != null && !input.ActiveActions.ShootAction.IsPressed)
                        player.SuppressThisClick = false;
                }
                else if (localVitals.deaths > 0 && ghostShotState.ghostShotTime >= ghostShotState.nextLocalGhostShotAt
                    && (input.GetButtonDown(GungeonActions.GungeonActionType.Shoot)
                        || input.GetButton(GungeonActions.GungeonActionType.Shoot)))
                {
                    if (input.GetButtonDown(GungeonActions.GungeonActionType.Shoot))
                        input.ConsumeButtonDown(GungeonActions.GungeonActionType.Shoot);
                    Vector3 aim = (Vector3)GhostShotAimMethod.Invoke(player, null);
                    Vector2 center = player.specRigidbody.GetUnitCenter(ColliderType.HitBox);
                    GhostShotIntent intent = new GhostShotIntent {
                        Episode = localVitals.deaths,
                        RequestSequence = ++ghostShotState.localGhostShotSequence,
                        Angle = ((Vector2)aim - center).ToAngle()
                    };
                    ghostShotState.nextLocalGhostShotAt = ghostShotState.ghostShotTime + GhostShotInterval;
                    ghostShotState.ghostShotIntents++;
                    if (IsClient) SendWorldPacket(GhostShotWire.BuildIntent(ProtocolRevision, intent), manualPeer);
                    else AcceptGhostShotIntent(0, intent, LocalOriginBinding());
                }
            }
            if (!IsClient && hosting && ghostShotState.ghostShotSendTimer <= 0f && ghostShotState.ghostShots.Count > 0
                && ghostShotState.ghostShotStateFrame != Time.frameCount)
            {
                ghostShotState.ghostShotStateFrame = Time.frameCount;
                BroadcastGhostShotState();
            }
        }

        private void AcceptGhostShotIntent(int slot, GhostShotIntent intent, uint originBinding)
        {
            CoopLife life;
            Vector2 position;
            if (!hosting || IsClient || settlementPending || settlementFinalized
                || gameOverRequested || GameManager.Instance.IsLoadingLevel || GameManager.Instance.IsPaused || Time.timeScale <= 0f
                || !coopLives.TryGetValue(slot, out life) || !life.downed
                || life.identity != ParticipantForSlot(slot) || life.deaths != intent.Episode
                || life.anchorFloor != hostFloorCounter || !TryCoopPosition(slot, out position)) return;
            GhostShotEmitter emitter;
            if (!ghostShotState.ghostShotEmitters.TryGetValue(slot, out emitter)
                || emitter.originBinding != originBinding || emitter.identity != life.identity || emitter.episode != intent.Episode)
            {
                emitter = new GhostShotEmitter { identity = life.identity, episode = intent.Episode, originBinding = originBinding };
                ghostShotState.ghostShotEmitters[slot] = emitter;
            }
            if (!SourceTickCodec.IsNewer(intent.RequestSequence, emitter.requestSequence)) return;
            emitter.requestSequence = intent.RequestSequence;
            GhostShot shot = new GhostShot {
                identity = life.identity, floor = hostFloorCounter,
                frame = new GhostShotFrame { Id = ++ghostShotState.nextGhostShotId, Slot = slot, Episode = intent.Episode,
                    RequestSequence = intent.RequestSequence, X = position.x, Y = position.y, Angle = intent.Angle }
            };
            CreateGhostShotView(shot, true);
            ghostShotState.ghostShots.Add(shot.frame.Id, shot);
            ghostShotState.ghostShotBodies.Add(shot.body, shot);
            ghostShotState.ghostShotSendTimer = 0f; // Dirty: flush once after the receive burst, not once per birth.
        }

        private void CreateGhostShotView(GhostShot shot, bool physical)
        {
            Gun gun = (Gun)PickupObjectDatabase.GetById(GhostShotGunId);
            Projectile prefab = gun.DefaultModule.projectiles[0];
            Quaternion rotation = Quaternion.Euler(0f, 0f, shot.frame.Angle);
            Vector3 position = new Vector3(shot.frame.X, shot.frame.Y, 0f);
            if (physical) shot.view = UnityEngine.Object.Instantiate(prefab.gameObject, position, rotation);
            else
            {
                shot.view = new GameObject();
                shot.view.transform.position = position;
                shot.view.transform.rotation = rotation;
                shot.view.transform.localScale = prefab.transform.localScale;
                tk2dBaseSprite sourceSprite = prefab.GetComponentInChildren<tk2dBaseSprite>(true);
                GameObject spriteView = UnityEngine.Object.Instantiate(sourceSprite.gameObject);
                spriteView.transform.SetParent(shot.view.transform, false);
                spriteView.transform.localPosition = sourceSprite.transform.localPosition;
                spriteView.transform.localRotation = sourceSprite.transform.localRotation;
                spriteView.transform.localScale = sourceSprite.transform.localScale;
                spriteView.SetActive(true);
            }
            shot.view.name = "EtgmGhostShot_" + shot.frame.Id;
            shot.sprite = shot.view.GetComponentInChildren<tk2dSprite>();
            UnityEngine.Object.DestroyImmediate(shot.sprite.transform.Find("light").gameObject);
            shot.sprite.scale *= GhostShotScale;
            shot.sprite.HeightOffGround = Projectile.CurrentProjectileDepth;
            shot.sprite.usesOverrideMaterial = true;
            shot.material = new Material(shot.sprite.renderer.sharedMaterial);
            shot.material.shader = ShaderCache.Acquire("Brave/PlayerShader");
            shot.material.SetColor("_FlatColor", GhostFormColor);
            shot.material.SetColor("_OverrideColor", Color.clear);
            shot.material.SetVector("_SpecialFlags", new Vector4(1f, 0f, 0f, 0f));
            shot.sprite.renderer.material = shot.material;
            shot.sprite.color = new Color(1f, 1f, 1f, GhostShotAlpha);
            DepthLookupManager.ProcessRenderer(shot.sprite.renderer);
            shot.velocity = BraveMathCollege.DegreesToVector(shot.frame.Angle, GhostShotSpeed);
            if (physical)
            {
                Projectile native = shot.view.GetComponent<Projectile>();
                native.enabled = false;
                shot.body = shot.view.GetComponent<SpeculativeRigidbody>();
                shot.body.OnPreRigidbodyCollision = delegate(SpeculativeRigidbody self, PixelCollider ownCollider,
                    SpeculativeRigidbody other, PixelCollider otherCollider) {
                    if (other.aiActor != null && (!other.aiActor.IsNormalEnemy || other.aiActor.CompanionOwner != null))
                        PhysicsEngine.SkipCollision = true;
                };
                shot.body.OnPreTileCollision = null;
                shot.body.OnRigidbodyCollision = null;
                shot.body.OnTileCollision = null;
                UnityEngine.Object.DestroyImmediate(native);
                shot.body.sprite = shot.sprite;
                shot.body.TK2DSprite = shot.sprite;
                shot.body.CollideWithTileMap = true;
                shot.body.CollideWithOthers = true;
                shot.body.CanPush = false;
                shot.body.CanBePushed = false;
                shot.body.UpdateCollidersOnRotation = true;
                shot.body.UpdateCollidersOnScale = true;
                foreach (PixelCollider collider in shot.body.PixelColliders)
                {
                    collider.IsTrigger = false;
                    collider.CollisionLayerIgnoreOverride |= CollisionMask.LayerToMask(CollisionLayer.PlayerHitBox);
                }
                shot.body.OnCollision = GhostShotCollision;
                shot.body.OnTriggerCollision = delegate(SpeculativeRigidbody other, SpeculativeRigidbody self, CollisionData collision) {
                    GhostShotCollision(collision);
                };
                shot.body.Velocity = shot.velocity;
                shot.body.Reinitialize();
            }
            shot.sprite.UpdateZDepth();
            shot.view.SetActive(true);
        }

        private void GhostShotCollision(CollisionData collision)
        {
            GhostShot shot;
            if (!ghostShotState.ghostShotBodies.TryGetValue(collision.MyRigidbody, out shot)) return;
            byte outcome = GhostShotWire.Wall;
            HealthHaver health = collision.OtherRigidbody == null ? null : collision.OtherRigidbody.healthHaver;
            if (health != null && health.aiActor != null)
            {
                outcome = GhostShotWire.Blocked;
                float before = health.GetCurrentHealth();
                if (before > 0f && !collision.OtherRigidbody.ReflectProjectiles
                    && (collision.OtherRigidbody.spriteAnimator == null
                        || !collision.OtherRigidbody.spriteAnimator.QueryInvulnerabilityFrame()))
                {
                    ghostDamageTarget = health;
                    try
                    {
                        health.ApplyDamage(GhostShotDamage, shot.velocity.normalized, GhostDamageSource,
                            CoreDamageTypes.None, DamageCategory.Normal, false, collision.OtherPixelCollider, false);
                    }
                    finally { ghostDamageTarget = null; }
                    if (health.GetCurrentHealth() < before) outcome = GhostShotWire.Hit;
                }
                if (outcome == GhostShotWire.Hit) ghostShotState.ghostShotHits++;
                else ghostShotState.ghostShotBlocked++;
            }
            Vector2 terminal = collision.MyRigidbody.Position.UnitPosition
                + PhysicsEngine.PixelToUnit(collision.NewPixelsToMove);
            shot.frame.X = terminal.x;
            shot.frame.Y = terminal.y;
            PhysicsEngine.CollisionHaltsVelocity = true;
            PhysicsEngine.HaltRemainingMovement = true;
            EndGhostShot(shot, outcome);
        }

        private void BroadcastGhostShotState()
        {
            uint sequence = ++ghostShotState.ghostShotSampleSequence;
            ghostShotState.ghostShotSendTimer = 0.05f;
            ghostShotState.scratchGhostShotFrames.Clear();
            foreach (GhostShot shot in ghostShotState.ghostShots.Values) ghostShotState.scratchGhostShotFrames.Add(shot.frame);
            for (int start = 0; start < ghostShotState.scratchGhostShotFrames.Count; start += GhostShotWire.MaxStateRecords)
            {
                int count = Math.Min(GhostShotWire.MaxStateRecords, ghostShotState.scratchGhostShotFrames.Count - start);
                byte[] packet = ghostShotState.ghostShotStatePackets[count];
                if (packet == null)
                    ghostShotState.ghostShotStatePackets[count] = packet = new byte[GhostShotWire.StateHeaderSize + count * GhostShotWire.StateRecordSize];
                GhostShotWire.WriteState(packet, ProtocolRevision, sequence, ghostShotState.scratchGhostShotFrames, start, count);
                // The world path copies into the coalescer, reset queue or envelope before returning.
                BroadcastWorldPacket(packet);
            }
            ghostShotState.scratchGhostShotFrames.Clear();
        }

        private void HandleGhostShotState(byte[] packet)
        {
            uint sequence = BitConverter.ToUInt32(packet, 8);
            if (!ghostShotReceiveSequence.TryReceiveState(sequence, ghostShotState)) return;
            int count = BitConverter.ToUInt16(packet, 6);
            for (int index = 0; index < count; index++)
            {
                GhostShotFrame frame = GhostShotWire.ReadStateFrame(packet, index);
                GhostShot shot;
                if (!ghostShotState.ghostShots.TryGetValue(frame.Id, out shot))
                {
                    uint clearedSeq;
                    if (ghostShotState.clientSlotClearedSeq.TryGetValue(frame.Slot, out clearedSeq))
                    {
                        if (!SourceTickCodec.IsNewer(sequence, clearedSeq)) continue;
                        ghostShotState.clientSlotClearedSeq.Remove(frame.Slot);
                    }
                    uint endedSeq;
                    if (ghostShotState.clientEndedGhostShotSeq.TryGetValue(frame.Id, out endedSeq)
                        && !SourceTickCodec.IsNewer(sequence, endedSeq)) continue;
                    CoopLife life;
                    if (!coopLives.TryGetValue(frame.Slot, out life) || !life.downed || life.deaths != frame.Episode) continue;
                    shot = new GhostShot { frame = frame, identity = life.identity, floor = myFloor };
                    CreateGhostShotView(shot, false);
                    ghostShotState.ghostShots.Add(frame.Id, shot);
                }
                else if (!SourceTickCodec.IsNewer(sequence, shot.sampleSequence)) continue;
                shot.frame = frame;
                shot.sampleSequence = sequence;
                shot.view.transform.position = new Vector3(frame.X, frame.Y, shot.view.transform.position.z);
                shot.sprite.UpdateZDepth();
            }
        }

        private void HandleGhostShotEnd(byte[] packet)
        {
            GhostShotTerminal terminal = GhostShotWire.ReadEnd(packet);
            ghostShotReceiveSequence.ObserveEnd(terminal.SampleSequence, ghostShotState);
            if (IsClient && terminal.SampleSequence == ghostShotReceiveSequence.Current)
            {
                ghostShotState.receivedGhostShotSequenceKnown = true;
                ghostShotState.clientEndedGhostShotSeq[terminal.Id] = terminal.SampleSequence;
            }
            GhostShot shot;
            if (!ghostShotState.ghostShots.TryGetValue(terminal.Id, out shot)) return;
            shot.frame.X = terminal.X;
            shot.frame.Y = terminal.Y;
            EndGhostShot(shot, terminal.Outcome);
        }

        private void EndGhostShot(GhostShot shot, byte outcome)
        {
            if (shot.body != null)
            {
                ghostShotState.ghostShotBodies.Remove(shot.body);
                shot.body.Velocity = Vector2.zero;
                shot.body.enabled = false;
            }
            if (shot.view != null)
            {
                shot.view.SetActive(false);
                UnityEngine.Object.Destroy(shot.view);
            }
            UnityEngine.Object.Destroy(shot.material);
            ghostShotState.ghostShots.Remove(shot.frame.Id);
            if (IsClient) ghostShotState.clientEndedGhostShotSeq[shot.frame.Id] = ghostShotReceiveSequence.Current;
            if (hosting && !IsClient && sessionStarted)
                BroadcastWorldPacket(GhostShotWire.BuildEnd(ProtocolRevision, new GhostShotTerminal {
                    SampleSequence = ++ghostShotState.ghostShotSampleSequence, Id = shot.frame.Id, Outcome = outcome,
                    Slot = shot.frame.Slot, X = shot.frame.X, Y = shot.frame.Y
                }));
            else if (IsClient && outcome == GhostShotWire.Hit) ghostShotState.ghostShotHits++;
            else if (IsClient && outcome == GhostShotWire.Blocked) ghostShotState.ghostShotBlocked++;
        }

        private void ClearGhostShots(int slot = -1)
        {
            ghostShotState.scratchGhostShotClear.Clear();
            foreach (GhostShot shot in ghostShotState.ghostShots.Values) ghostShotState.scratchGhostShotClear.Add(shot);
            for (int i = 0; i < ghostShotState.scratchGhostShotClear.Count; i++)
                if (slot < 0 || ghostShotState.scratchGhostShotClear[i].frame.Slot == slot) EndGhostShot(ghostShotState.scratchGhostShotClear[i], GhostShotWire.Cleared);
            ghostShotState.scratchGhostShotClear.Clear();
            if (slot < 0)
            {
                ghostShotState.ghostShotEmitters.Clear();
                ghostShotState.ghostShotStateFrame = -1;
                ghostShotState.scratchGhostShots.Clear();
                ghostShotState.clientEndedGhostShotSeq.Clear();
                ghostShotState.clientSlotClearedSeq.Clear();
                ghostShotState.receivedGhostShotSequenceKnown = false;
            }
            else
            {
                // A pose/seat refresh alone is not a new stream. Keep one watermark per
                // remote seat until its binding, identity or episode changes (or full reset).
                if (slot == 0 || IsClient) ghostShotState.ghostShotEmitters.Remove(slot);
                if (IsClient && ghostShotState.receivedGhostShotSequenceKnown) ghostShotState.clientSlotClearedSeq[slot] = ghostShotReceiveSequence.Current;
            }
            if (slot < 0 || slot == (IsClient ? mySlot : 0)) ghostShotState.nextLocalGhostShotAt = 0f;
            if (slot < 0 || ghostShotState.ghostShots.Count == 0) ghostShotState.ghostShotSendTimer = 0f;
        }
    }
}
