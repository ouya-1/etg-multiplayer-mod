using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    internal static class GhostShotReplication
    {
        private const int GhostShotGunId = 197;
        private const float GhostShotDamage = 0.1f;
        private const float GhostShotInterval = 0.2f;
        private const float GhostShotSpeed = 18f;
        private const float GhostShotLifetime = GhostShotWire.MaxAge;
        private const float GhostShotScale = 0.7f;
        private const float GhostShotAlpha = 0.7f;
        private static readonly MethodInfo GhostShotAimMethod = AccessTools.Method(typeof(PlayerController), "DetermineAimPointInWorld");

        internal sealed class GhostShot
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

        internal sealed class GhostShotEmitter
        {
            public Guid identity;
            public int episode;
            public uint originBinding, requestSequence;
        }

        internal sealed class GhostShotReceiveSequenceCore
        {
            private uint receivedGhostShotSequence;
            internal uint Current { get { return receivedGhostShotSequence; } }

            internal bool TryReceiveState(uint sequence, EtgMultiplayerPlugin.GhostShotState state)
            {
                if (sequence != receivedGhostShotSequence && !SourceTickCodec.IsNewer(sequence, receivedGhostShotSequence)) return false;
                if (sequence != receivedGhostShotSequence) state.clientEndedGhostShotSeq.Clear();
                receivedGhostShotSequence = sequence;
                state.receivedGhostShotSequenceKnown = true;
                return true;
            }

            internal void ObserveEnd(uint sequence, EtgMultiplayerPlugin.GhostShotState state)
            {
                if (!SourceTickCodec.IsNewer(sequence, receivedGhostShotSequence)) return;
                state.clientEndedGhostShotSeq.Clear();
                receivedGhostShotSequence = sequence;
                state.receivedGhostShotSequenceKnown = true;
            }

            // Floor cleanup forgets which samples were seen, but retains the run watermark.
            internal void ResetForNewRun() { receivedGhostShotSequence = 0; }
        }

        internal static void TickGhostShots(EtgMultiplayerPlugin host, float deltaTime)
        {
            GameManager manager = GameManager.Instance;
            if (!host.GhostShotSessionStarted || manager == null || manager.IsLoadingLevel || manager.IsFoyer
                || host.GhostShotGameOver || host.GhostShotSettlementPending || host.GhostShotSettlementFinalized)
            {
                ClearGhostShots(host);
                return;
            }
            float gameDelta = BraveTime.DeltaTime;
            host.GhostShotData.ghostShotTime += gameDelta;
            host.GhostShotData.scratchGhostShots.Clear();
            // Framework List.AddRange(ValueCollection) allocates a temporary reference array.
            foreach (GhostShot active in host.GhostShotData.ghostShots.Values) host.GhostShotData.scratchGhostShots.Add(active);
            int floor = host.GhostShotClient ? host.GhostShotClientFloor : host.GhostShotHostFloor;
            foreach (GhostShot shot in host.GhostShotData.scratchGhostShots)
            {
                if (!host.GhostShotOwnerContinues(shot.frame.Slot, shot.identity, shot.frame.Episode)
                    || shot.floor != floor)
                {
                    EndGhostShot(host, shot, GhostShotWire.Cleared);
                    continue;
                }
                shot.frame.Age += gameDelta;
                if (shot.frame.Age >= GhostShotLifetime || shot.view == null)
                {
                    EndGhostShot(host, shot, GhostShotWire.Expired);
                    continue;
                }
                if (host.GhostShotClient)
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
            host.GhostShotData.scratchGhostShots.Clear();
            // Receive and local input both make the next snapshot due in this tick.
            if (!host.GhostShotClient && host.GhostShotHosting) host.GhostShotData.ghostShotSendTimer -= deltaTime;
            PlayerController player = manager.PrimaryPlayer;
            BraveInput input;
            if (player != null && host.GhostShotLocalDowned && player.IsGhost && player.AcceptingNonMotionInput && host.GhostShotVitalsReady()
                && !manager.IsPaused && !host.GhostShotCheckpointBlocked && Time.timeScale > 0f
                && !host.GhostShotBackgroundBlocked() && host.GhostShotInput(player, out input))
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
                else if (host.GhostShotDeaths > 0 && host.GhostShotData.ghostShotTime >= host.GhostShotData.nextLocalGhostShotAt
                    && (input.GetButtonDown(GungeonActions.GungeonActionType.Shoot)
                        || input.GetButton(GungeonActions.GungeonActionType.Shoot)))
                {
                    if (input.GetButtonDown(GungeonActions.GungeonActionType.Shoot))
                        input.ConsumeButtonDown(GungeonActions.GungeonActionType.Shoot);
                    Vector3 aim = (Vector3)GhostShotAimMethod.Invoke(player, null);
                    Vector2 center = player.specRigidbody.GetUnitCenter(ColliderType.HitBox);
                    GhostShotIntent intent = new GhostShotIntent {
                        Episode = host.GhostShotDeaths,
                        RequestSequence = ++host.GhostShotData.localGhostShotSequence,
                        Angle = ((Vector2)aim - center).ToAngle()
                    };
                    host.GhostShotData.nextLocalGhostShotAt = host.GhostShotData.ghostShotTime + GhostShotInterval;
                    host.GhostShotData.ghostShotIntents++;
                    if (host.GhostShotClient) host.SendGhostShotIntent(GhostShotWire.BuildIntent(WireProtocol.Revision, intent));
                    else AcceptGhostShotIntent(host, 0, intent, host.GhostShotBinding());
                }
            }
            if (!host.GhostShotClient && host.GhostShotHosting && host.GhostShotData.ghostShotSendTimer <= 0f && host.GhostShotData.ghostShots.Count > 0
                && host.GhostShotData.ghostShotStateFrame != Time.frameCount)
            {
                host.GhostShotData.ghostShotStateFrame = Time.frameCount;
                BroadcastGhostShotState(host);
            }
        }

        internal static void AcceptGhostShotIntent(EtgMultiplayerPlugin host, int slot, GhostShotIntent intent, uint originBinding)
        {
            Guid identity;
            Vector2 position;
            if (!host.GhostShotHosting || host.GhostShotClient || host.GhostShotSettlementPending || host.GhostShotSettlementFinalized
                || host.GhostShotGameOver || GameManager.Instance.IsLoadingLevel || GameManager.Instance.IsPaused || Time.timeScale <= 0f
                || !host.GhostShotAcceptOwner(slot, intent.Episode, out identity)
                || !host.GhostShotTryPosition(slot, out position)) return;
            GhostShotEmitter emitter;
            if (!host.GhostShotData.ghostShotEmitters.TryGetValue(slot, out emitter)
                || emitter.originBinding != originBinding || emitter.identity != identity || emitter.episode != intent.Episode)
            {
                emitter = new GhostShotEmitter { identity = identity, episode = intent.Episode, originBinding = originBinding };
                host.GhostShotData.ghostShotEmitters[slot] = emitter;
            }
            if (!SourceTickCodec.IsNewer(intent.RequestSequence, emitter.requestSequence)) return;
            emitter.requestSequence = intent.RequestSequence;
            GhostShot shot = new GhostShot {
                identity = identity, floor = host.GhostShotHostFloor,
                frame = new GhostShotFrame { Id = ++host.GhostShotData.nextGhostShotId, Slot = slot, Episode = intent.Episode,
                    RequestSequence = intent.RequestSequence, X = position.x, Y = position.y, Angle = intent.Angle }
            };
            CreateGhostShotView(host, shot, true);
            host.GhostShotData.ghostShots.Add(shot.frame.Id, shot);
            host.GhostShotData.ghostShotBodies.Add(shot.body, shot);
            host.GhostShotData.ghostShotSendTimer = 0f; // Dirty: flush once after the receive burst, not once per birth.
        }

        internal static void CreateGhostShotView(EtgMultiplayerPlugin host, GhostShot shot, bool physical)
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
            shot.material.SetColor("_FlatColor", host.GhostShotColor);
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
                host.BindGhostShotCollision(shot.body);
                shot.body.Velocity = shot.velocity;
                shot.body.Reinitialize();
            }
            shot.sprite.UpdateZDepth();
            shot.view.SetActive(true);
        }

        internal static void GhostShotCollision(EtgMultiplayerPlugin host, CollisionData collision)
        {
            GhostShot shot;
            if (!host.GhostShotData.ghostShotBodies.TryGetValue(collision.MyRigidbody, out shot)) return;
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
                    host.ApplyGhostShotDamage(health, GhostShotDamage, shot.velocity, collision);
                    if (health.GetCurrentHealth() < before) outcome = GhostShotWire.Hit;
                }
                if (outcome == GhostShotWire.Hit) host.GhostShotData.ghostShotHits++;
                else host.GhostShotData.ghostShotBlocked++;
            }
            Vector2 terminal = collision.MyRigidbody.Position.UnitPosition
                + PhysicsEngine.PixelToUnit(collision.NewPixelsToMove);
            shot.frame.X = terminal.x;
            shot.frame.Y = terminal.y;
            PhysicsEngine.CollisionHaltsVelocity = true;
            PhysicsEngine.HaltRemainingMovement = true;
            EndGhostShot(host, shot, outcome);
        }

        internal static void BroadcastGhostShotState(EtgMultiplayerPlugin host)
        {
            uint sequence = ++host.GhostShotData.ghostShotSampleSequence;
            host.GhostShotData.ghostShotSendTimer = 0.05f;
            host.GhostShotData.scratchGhostShotFrames.Clear();
            foreach (GhostShot shot in host.GhostShotData.ghostShots.Values) host.GhostShotData.scratchGhostShotFrames.Add(shot.frame);
            for (int start = 0; start < host.GhostShotData.scratchGhostShotFrames.Count; start += GhostShotWire.MaxStateRecords)
            {
                int count = Math.Min(GhostShotWire.MaxStateRecords, host.GhostShotData.scratchGhostShotFrames.Count - start);
                byte[] packet = host.GhostShotData.ghostShotStatePackets[count];
                if (packet == null)
                    host.GhostShotData.ghostShotStatePackets[count] = packet = new byte[GhostShotWire.StateHeaderSize + count * GhostShotWire.StateRecordSize];
                GhostShotWire.WriteState(packet, WireProtocol.Revision, sequence, host.GhostShotData.scratchGhostShotFrames, start, count);
                // The world path copies into the coalescer, reset queue or envelope before returning.
                host.BroadcastGhostShotPacket(packet);
            }
            host.GhostShotData.scratchGhostShotFrames.Clear();
        }

        internal static void HandleGhostShotState(EtgMultiplayerPlugin host, byte[] packet)
        {
            uint sequence = BitConverter.ToUInt32(packet, 8);
            if (!host.GhostShotSequence.TryReceiveState(sequence, host.GhostShotData)) return;
            int count = BitConverter.ToUInt16(packet, 6);
            for (int index = 0; index < count; index++)
            {
                GhostShotFrame frame = GhostShotWire.ReadStateFrame(packet, index);
                GhostShot shot;
                if (!host.GhostShotData.ghostShots.TryGetValue(frame.Id, out shot))
                {
                    uint clearedSeq;
                    if (host.GhostShotData.clientSlotClearedSeq.TryGetValue(frame.Slot, out clearedSeq))
                    {
                        if (!SourceTickCodec.IsNewer(sequence, clearedSeq)) continue;
                        host.GhostShotData.clientSlotClearedSeq.Remove(frame.Slot);
                    }
                    uint endedSeq;
                    if (host.GhostShotData.clientEndedGhostShotSeq.TryGetValue(frame.Id, out endedSeq)
                        && !SourceTickCodec.IsNewer(sequence, endedSeq)) continue;
                    Guid identity;
                    if (!host.GhostShotClientOwner(frame.Slot, frame.Episode, out identity)) continue;
                    shot = new GhostShot { frame = frame, identity = identity, floor = host.GhostShotClientFloor };
                    CreateGhostShotView(host, shot, false);
                    host.GhostShotData.ghostShots.Add(frame.Id, shot);
                }
                else if (!SourceTickCodec.IsNewer(sequence, shot.sampleSequence)) continue;
                shot.frame = frame;
                shot.sampleSequence = sequence;
                shot.view.transform.position = new Vector3(frame.X, frame.Y, shot.view.transform.position.z);
                shot.sprite.UpdateZDepth();
            }
        }

        internal static void HandleGhostShotEnd(EtgMultiplayerPlugin host, byte[] packet)
        {
            GhostShotTerminal terminal = GhostShotWire.ReadEnd(packet);
            host.GhostShotSequence.ObserveEnd(terminal.SampleSequence, host.GhostShotData);
            if (host.GhostShotClient && terminal.SampleSequence == host.GhostShotSequence.Current)
            {
                host.GhostShotData.receivedGhostShotSequenceKnown = true;
                host.GhostShotData.clientEndedGhostShotSeq[terminal.Id] = terminal.SampleSequence;
            }
            GhostShot shot;
            if (!host.GhostShotData.ghostShots.TryGetValue(terminal.Id, out shot)) return;
            shot.frame.X = terminal.X;
            shot.frame.Y = terminal.Y;
            EndGhostShot(host, shot, terminal.Outcome);
        }

        internal static void EndGhostShot(EtgMultiplayerPlugin host, GhostShot shot, byte outcome)
        {
            if (shot.body != null)
            {
                host.GhostShotData.ghostShotBodies.Remove(shot.body);
                shot.body.Velocity = Vector2.zero;
                shot.body.enabled = false;
            }
            if (shot.view != null)
            {
                shot.view.SetActive(false);
                UnityEngine.Object.Destroy(shot.view);
            }
            UnityEngine.Object.Destroy(shot.material);
            host.GhostShotData.ghostShots.Remove(shot.frame.Id);
            if (host.GhostShotClient) host.GhostShotData.clientEndedGhostShotSeq[shot.frame.Id] = host.GhostShotSequence.Current;
            if (host.GhostShotHosting && !host.GhostShotClient && host.GhostShotSessionStarted)
                host.BroadcastGhostShotPacket(GhostShotWire.BuildEnd(WireProtocol.Revision, new GhostShotTerminal {
                    SampleSequence = ++host.GhostShotData.ghostShotSampleSequence, Id = shot.frame.Id, Outcome = outcome,
                    Slot = shot.frame.Slot, X = shot.frame.X, Y = shot.frame.Y
                }));
            else if (host.GhostShotClient && outcome == GhostShotWire.Hit) host.GhostShotData.ghostShotHits++;
            else if (host.GhostShotClient && outcome == GhostShotWire.Blocked) host.GhostShotData.ghostShotBlocked++;
        }

        internal static void ClearGhostShots(EtgMultiplayerPlugin host, int slot = -1)
        {
            host.GhostShotData.scratchGhostShotClear.Clear();
            foreach (GhostShot shot in host.GhostShotData.ghostShots.Values) host.GhostShotData.scratchGhostShotClear.Add(shot);
            for (int i = 0; i < host.GhostShotData.scratchGhostShotClear.Count; i++)
                if (slot < 0 || host.GhostShotData.scratchGhostShotClear[i].frame.Slot == slot) EndGhostShot(host, host.GhostShotData.scratchGhostShotClear[i], GhostShotWire.Cleared);
            host.GhostShotData.scratchGhostShotClear.Clear();
            if (slot < 0)
            {
                host.GhostShotData.ghostShotEmitters.Clear();
                host.GhostShotData.ghostShotStateFrame = -1;
                host.GhostShotData.scratchGhostShots.Clear();
                host.GhostShotData.clientEndedGhostShotSeq.Clear();
                host.GhostShotData.clientSlotClearedSeq.Clear();
                host.GhostShotData.receivedGhostShotSequenceKnown = false;
            }
            else
            {
                // A pose/seat refresh alone is not a new stream. Keep one watermark per
                // remote seat until its binding, identity or episode changes (or full reset).
                if (slot == 0 || host.GhostShotClient) host.GhostShotData.ghostShotEmitters.Remove(slot);
                if (host.GhostShotClient && host.GhostShotData.receivedGhostShotSequenceKnown) host.GhostShotData.clientSlotClearedSeq[slot] = host.GhostShotSequence.Current;
            }
            if (slot < 0 || slot == (host.GhostShotClient ? host.GhostShotLocalSlot : 0)) host.GhostShotData.nextLocalGhostShotAt = 0f;
            if (slot < 0 || host.GhostShotData.ghostShots.Count == 0) host.GhostShotData.ghostShotSendTimer = 0f;
        }
    }
}
