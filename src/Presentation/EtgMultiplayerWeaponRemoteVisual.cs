using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Text;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin : RemoteGunPresentationService.IHost
    {
        private readonly RemoteGunPresentationService gunPresentation = new RemoteGunPresentationService();

        WireSessionKey RemoteGunPresentationService.IHost.Run { get { return new WireSessionKey(wireSessionId, sessionEpoch); } }
        bool RemoteGunPresentationService.IHost.Verbose { get { return verboseLogs; } }
        Peer RemoteGunPresentationService.IHost.OwnerForSlot(int slot) { return WeaponOwnerForSlot(slot); }
        bool RemoteGunPresentationService.IHost.OriginCurrent(Peer peer, RemoteWeaponDescriptor origin)
        {
            return WeaponDescriptorOriginCurrent(peer, origin);
        }
        GunVisualResource RemoteGunPresentationService.IHost.ResolveGun(ushort gunId) { return ResolveGunVisual(gunId); }
        float RemoteGunPresentationService.IHost.SignedAngle(float angle) { return BrakeAngle180(angle); }
        void RemoteGunPresentationService.IHost.Log(string message) { LogBoth(message); }

        private void TickRemoteGunPresentation(int slot, Peer peer, RemoteWeaponDescriptor descriptor, RemoteGunVisual visual)
        {
            gunPresentation.Tick(this, slot, peer, descriptor, visual, weaponsState.gunVisualResources, PhaseFire, FlagFireCaptured);
        }

        private void RetireRemoteGunPresentation(int slot, string reason) { gunPresentation.Retire(this, slot, reason); }
        private void RetireAllRemoteGunPresentations(string reason) { gunPresentation.RetireAll(this, reason); }

        // Existing probe entry point; the service owns the record and its counters.
        internal string DescribeRemoteGunPresentation(int slot) { return gunPresentation.DescribeRemoteGunPresentation(slot); }

        internal struct RemoteGunVisual
        {
            public GameObject go;
            public GameObject body;
            public RemoteWeaponDescriptor origin;
            public tk2dBaseSprite sprite;
            public ushort gunId;
            public ushort spriteId;
            public ushort aimAngle;
            public byte stateFlags;
            public bool drawReady;
            // The native gun mirror: the game flips the gun sprite vertically (not horizontally)
            // and rotates it to the aim, with hysteresis at 75/105 degrees.  Mirroring the other
            // way round draws a left-aiming gun as its own upside-down twin.
            public bool mirrored;
            // 最新 footer 的镜像迟滞独立于身体旧样本的绘制镜像；新 visual 两者均从 false 起步。
            public bool footerMirrored;
            public long created;
            // #225: each hand keeps its own operation bookkeeping; the receiver never infers the
            // second gun's operation state from the primary hand's slot.
            public ushort lastOperationId;
            public byte lastPhase;
            public uint lastFirePoseSequence;
            // Batch 2 (#5): 60ms opposite-flip ping-pong debounce state.
            public float lastMirrorFlipAt;
            public float lastAppliedAngle;
        }

        internal sealed class GunVisualResource
        {
            public Gun spriteSource; // May supply an atlas without permission to run native effects.
            public Gun nativeGun;
            public tk2dSpriteCollectionData collection;
            public int spriteId;
            // A record resolved from the atlas hash rather than from a gun the database knows:
            // there is no native gun to take an idle sprite from, so the descriptor's own base
            // sprite is the picture (plan 11.3: "mod 资产走协商 descriptor").
            public bool fromHash;
            // 原生只给没声明 PreventOutlines 的枪加描边；这条是从本进程自己那份 Gun 上读的。
            public bool preventOutlines;
            // Batch 2 (#5): native gun orientation flags cached from the template.
            public bool preventRotation;
            public bool usesDirectionalIdleAnimations;
            public bool forceFlat;
        }

        internal struct ChargePoolKey : IEquatable<ChargePoolKey>
        {
            public int slot;
            public ushort gunId;
            public int level;

            public ChargePoolKey(int slot, ushort gunId, int level)
            {
                this.slot = slot;
                this.gunId = gunId;
                this.level = level;
            }

            public bool Equals(ChargePoolKey other)
            {
                return slot == other.slot && gunId == other.gunId && level == other.level;
            }

            public override bool Equals(object obj)
            {
                return obj is ChargePoolKey && Equals((ChargePoolKey)obj);
            }

            public override int GetHashCode()
            {
                return (slot * 397) ^ (gunId * 31) ^ level;
            }
        }

        // One charge level currently playing for this slot: the clone that owns its objects.
        internal struct RemoteChargeLevel
        {
            public int level;
            public VFXPool clone;
        }

        // What the receiver believes about one slot's current charge operation.  The identity is the
        // footer's own operation key (slot, gunId, operationId); the phase leaving 3 retires it.
        internal sealed class RemoteChargeState
        {
            public int slot;
            public ushort gunId;
            public ushort operationId;
            public float elapsed;
            public int level = -1;
            public bool active, anchorReady;
            public GameObject anchor;
            public bool lastMirrored;
            public bool unresolvedCounted;
            public Vector2 anchorOffset;
            public readonly List<RemoteChargeLevel> levels = new List<RemoteChargeLevel>(4);
        }

        // Called from the ghost drive with the body the receiver already interpolates, so the guns
        // use the same sample time as the body they belong to.  Both hands are driven from here;
        // the secondary runs after the primary's own returns so neither hand can suppress the other.
        private void UpdateRemoteGunVisual(Peer peer, GameObject ghost)
        {
            if (peer == null) return;
            int slot = peer.assignedSlot;
            if (ghost == null)
            {
                RetireRemoteCharge(slot, "ghost-missing");
                RetireRemoteGunPresentation(slot, "ghost-missing");
                return;
            }
            UpdateRemotePrimaryGunVisual(peer, ghost, slot);
            UpdateRemoteSecondaryGunVisual(peer, ghost, slot);
        }

        // R8.2/R8.3 primary gun drive; the pre-#225 primary path with #215's operation bookkeeping
        // (ConsumeRemoteGunOperation) kept exactly where #215 placed it.
        private void UpdateRemotePrimaryGunVisual(Peer peer, GameObject ghost, int slot)
        {
            // Lane #221 primary retirement judge: the footer phase leaving 3 (release, cancel,
            // fire, throw, transform, holster) retires the charge VFX unconditionally before any
            // branch below can keep drawing the gun.  The start/stop flags are diagnostic only.
            if (peer.remotePhase != PhaseCharge) RetireRemoteCharge(slot, "phase-left");
            RemoteGunVisual visual;
            bool exists = weaponsState.remoteGunVisuals.TryGetValue(slot, out visual) && visual.go != null;
            bool wasDrawReady = exists && visual.drawReady;
            if (exists)
            {
                // Presentation must not undo a failed sprite or placement update.
                visual.drawReady = false;
                weaponsState.remoteGunVisuals[slot] = visual;
            }
            // 16 = nothing in hand, 32 = the gun left the hand, and phase 5 = the sender's own
            // reading that this gun is out of its hand (in the world, or prepped and ownerless).
            // Any of them means this player must not be drawn holding a gun; the world object is a
            // separate channel.
            //
            // The phase is the one that actually carries it: the footer is written *from* the gun
            // that is in hand, so bits 16/32 can never be set in a footer (a footer cannot name a
            // gun that is not the current one), and a real throw was measured with the thrower's
            // own game reading inWorld=True for 247 of 294 frames while every receiver still had
            // gun 38 with state=0 and drew it glued to the ghost for the whole flight.  Phase 5 is
            // gated here instead, which is what the plan's held/air exclusivity clause needs.
            if (peer.remoteGunId == NoRemoteGun || (peer.remoteGunState & (16 | 32)) != 0
                || peer.remotePhase == PhaseThrownOut)
            {
                bool byPhase = peer.remoteGunId != NoRemoteGun && (peer.remoteGunState & (16 | 32)) == 0;
                if (byPhase) weaponsState.remoteGunOutOfHandFrames++;
                RetireRemoteCharge(slot, byPhase ? "out-of-hand-phase" : "no-gun");
                if (exists) DisposeRemoteGunVisual(slot, byPhase ? "out-of-hand-phase" : "no-gun");
                RetireRemoteGunPresentation(slot, byPhase ? "out-of-hand-phase" : "no-gun");
                LogRemoteGun(slot, peer, byPhase ? "out-of-hand-phase" : "no-gun");
                return;
            }
            // Plan 11.4.4: a gun is drawn only once the descriptor for it has arrived.  Drawing
            // first and correcting later is what puts a wrong gun on screen for a frame, and the
            // plan asks for the opposite: gate, request, then draw what was vouched for.
            RemoteWeaponDescriptor descriptor = DescriptorFor(slot);
            if (descriptor == null || !descriptor.present || descriptor.kind != WeaponDescriptorKindGun
                || descriptor.gunId != peer.remoteGunId)
            {
                RetireRemoteCharge(slot, "no-descriptor");
                if (exists) DisposeRemoteGunVisual(slot, "no-descriptor");
                RetireRemoteGunPresentation(slot, "no-descriptor");
                if (!peer.remoteGunGated)
                {
                    peer.remoteGunGated = true;
                    if (IsWorldSessionEnvelopeReady()) weaponsState.descriptorGated++;
                }
                RequestWeaponDescriptor(peer);
                LogRemoteGun(slot, peer, "no-descriptor");
                return;
            }
            peer.remoteGunGated = false;
            // Plan #215 C2.3: consume the operation this accepted sample described (reload
            // window bookkeeping and the diagnostic fire check only; the sprite chain below is
            // untouched and no shot is produced).
            ConsumeRemoteGunOperation(peer);
            // What to draw is decided in one place: the gun the id names if this process has it,
            // otherwise the atlas the descriptor vouched for (a mod asset, plan 11.3).  Nothing is
            // drawn from an id the database resolves to a different atlas than the shooter named.
            GunVisualResource resource = ResolveGunVisual(peer.remoteGunId);
            if (resource == null || resource.collection == null)
            {
                resource = ResolveGunVisualByHash(descriptor.collectionHash, descriptor.baseSpriteId);
                if (resource != null && resource.collection != null) weaponsState.descriptorDrawnFromHash++;
            }
            if (resource == null || resource.collection == null)
            {
                weaponsState.RefusePrimaryDrawCollection(peer.remoteGunId, descriptor.collectionHash);
                RetireRemoteCharge(slot, "resource-missing");
                if (exists) DisposeRemoteGunVisual(slot, "resource-missing");
                RetireRemoteGunPresentation(slot, "resource-missing");
                LogRemoteGun(slot, peer, "resource-missing");
                return;
            }
            // The descriptor names the atlas it was drawn from: if this process resolves a
            // different one for that gun id, the picture would be a different gun's, so the gun is
            // not drawn from it and the mismatch is counted instead of hidden.
            ushort localCollectionHash = CollectionHash(resource.collection);
            if (descriptor.collectionHash != localCollectionHash)
            {
                GunVisualResource form = ResolveProvenFormGunVisual(peer.remoteGunId,
                    descriptor.collectionHash, descriptor.baseSpriteId);
                if (form == null)
                {
                    weaponsState.RefusePrimaryDrawHash(peer.remoteGunId, descriptor.collectionHash,
                        localCollectionHash, descriptor.baseSpriteId);
                    RetireRemoteCharge(slot, "collection-mismatch");
                    if (exists) DisposeRemoteGunVisual(slot, "collection-mismatch");
                    RetireRemoteGunPresentation(slot, "collection-mismatch");
                    LogRemoteGun(slot, peer, "collection-mismatch");
                    return;
                }
                resource = form;
            }
            if (!GunSpriteDrawable(resource, peer.remoteGunSprite))
            {
                weaponsState.remoteGunSpriteFallbacks++;
                RetireRemoteCharge(slot, "sprite-unavailable");
                if (exists) DisposeRemoteGunVisual(slot, "sprite-unavailable");
                RetireRemoteGunPresentation(slot, "sprite-unavailable");
                LogRemoteGun(slot, peer, "sprite-unavailable");
                return;
            }
            if (!exists || visual.gunId != peer.remoteGunId
                || !object.ReferenceEquals(visual.body, ghost)
                || !WeaponDescriptorOriginCurrent(peer, visual.origin))
            {
                if (exists) DisposeRemoteGunVisual(slot, "switch");
                visual = CreateRemoteGunVisual(slot, peer, resource, ghost, descriptor);
                wasDrawReady = false;
                if (visual.go == null)
                {
                    RetireRemoteCharge(slot, "create-failed");
                    RetireRemoteGunPresentation(slot, "create-failed");
                    LogRemoteGun(slot, peer, "create-failed");
                    return;
                }
            }
            else if (visual.sprite == null || visual.spriteId != peer.remoteGunSprite
                || !object.ReferenceEquals(visual.sprite.Collection, resource.collection))
            {
                // Same gun, a different sprite: the shooter's own gun is drawing a new form
                // (recoil frame, muzzle flash, or a morph).  Re-sprite the object that already
                // exists - building one per animation frame is what produced thousands of objects
                // a minute and a slow frame inside the soak.
                if (!ApplyRemoteGunSprite(slot, ref visual, resource, peer.remoteGunSprite))
                {
                    RetireRemoteCharge(slot, "sprite-unavailable");
                    return;
                }
            }
            // The gun is placed against the ghost root (the pose's own transform), not the body
            // sprite: the sampled offset above is relative to the character root, and mixing the two
            // frames is what moves a remote gun off the hand.
            Vector2 centre = ghost.transform.position;
            // 身体选了旧样本时，首枪几何也选同拍；当前身份/descriptor/资源和操作门保持即时。
            bool playedGeometry = peer.presGunPlayed && peer.presGunId == peer.remoteGunId;
            float footerAngle = peer.remoteGunAngle * 360f / 65535f;
            bool footerMirrored = resource.usesDirectionalIdleAnimations
                ? false
                : MirrorGun(visual.footerMirrored, footerAngle);
            float angle = playedGeometry ? peer.presGunAngle * 360f / 65535f : footerAngle;
            // The offset is the hand the shooter's own game is drawing at this sample, measured
            // against the same character root the ghost is positioned with, so it is applied as
            // it arrives - no re-mirroring, which would double the shooter's own facing.
            Vector2 offset = playedGeometry ? peer.presGunOffset : peer.remoteGunOffset;
            // A sample that carries no hand of its own (the very first after a switch) falls back
            // to the anchor the descriptor published, so the gun never appears at the body centre.
            if (offset.sqrMagnitude < 1e-6f) offset = descriptor.handAnchor;
            bool mirrored = resource.usesDirectionalIdleAnimations
                ? false
                : MirrorGun(visual.mirrored, angle);
            ushort appliedAimAngle = peer.remoteGunAngle;
            if (!resource.usesDirectionalIdleAnimations && wasDrawReady && mirrored != visual.mirrored)
            {
                float now = Time.unscaledTime;
                if (Mathf.Abs(Mathf.DeltaAngle(visual.lastAppliedAngle, angle)) > 150f
                    && now - visual.lastMirrorFlipAt < RemoteAimFlipDebounceSeconds)
                {
                    mirrored = visual.mirrored;
                    angle = visual.lastAppliedAngle;
                    footerMirrored = visual.footerMirrored;
                    footerAngle = visual.lastAppliedAngle;
                    appliedAimAngle = visual.aimAngle;
                }
                else
                {
                    visual.lastMirrorFlipAt = now;
                }
            }
            try
            {
                visual.go.transform.position = new Vector3(centre.x + offset.x, centre.y + offset.y,
                    ghost.transform.position.z - 0.01f);
                // The game's own rule: the gun's attach point rotates to the aim and the sprite is
                // mirrored vertically past 105 degrees (back below 75), so a left-aiming gun is
                // drawn as the same sprite rather than as its upside-down twin.
                visual.go.transform.localRotation = resource.preventRotation
                    ? Quaternion.identity
                    : Quaternion.Euler(0f, 0f, angle);
                tk2dBaseSprite gunSprite = visual.sprite;
                if (gunSprite != null)
                {
                    bool flipChanged = gunSprite.FlipY != mirrored;
                    if (flipChanged) gunSprite.FlipY = mirrored;
                    if (gunSprite.renderer != null && !gunSprite.renderer.enabled)
                        gunSprite.renderer.enabled = true;
                    if (!resource.forceFlat) gunSprite.UpdateZDepth();
                }
            }
            catch (Exception e)
            {
                if (visual.sprite != null && visual.sprite.renderer != null) visual.sprite.renderer.enabled = false;
                if (++weaponsState.remoteGunSpriteFallbacks <= 8) LogBoth("remote gun placement failed: " + e.Message);
                RetireRemoteCharge(slot, "placement-failed");
                RetireRemoteGunPresentation(slot, "placement-failed");
                LogRemoteGun(slot, peer, "placement-failed");
                return;
            }
            visual.mirrored = mirrored;
            visual.footerMirrored = footerMirrored;
            visual.lastAppliedAngle = angle;
            visual.aimAngle = appliedAimAngle;
            visual.stateFlags = peer.remoteGunState;
            visual.lastOperationId = peer.remoteOperationId;
            visual.lastPhase = peer.remotePhase;
            visual.drawReady = true;
            weaponsState.remoteGunVisuals[slot] = visual;
            // lane #217: replay this sample's captured native pool calls now that the gun this
            // process draws is placed (plan §6 names this consumption point).  Only a fully
            // placed visual gets here, so a pool event can never invent a gun object; the native
            // spawn work itself lives in ReplayRemoteGunVfx, wired by InstallGunPresentationHooks.
            weaponsState.operationReplay.Replay(slot);
            // Lane #221: the charge VFX consumer runs only after the gun this process draws is
            // placed, so its anchor rides the same sample and aim as the gun.  It is the merged
            // file's only charge consumer and shares no mutable state with the #217/#222/#228
            // pool replay above.
            // Charge/VFX 仍读最新 footer 的角度，不跟随身体播放延迟。
            UpdateRemoteChargeVisual(slot, peer, visual.go, resource, descriptor, footerAngle, footerMirrored);
            LogRemoteGun(slot, peer, "drawn");
            TickRemoteGunPresentation(slot, peer, descriptor, visual);
        }

        // ---- #225 secondary gun drive -----------------------------------------------------
        // The second gun is created from the descriptor's own secondary identity (never the primary
        // gun's resource), updated from its own sample block and retired on its own conditions.  It
        // is deliberately not gated by the primary path: a refused/lost primary footer must not
        // leave a stale second gun, and the primary no-gun phase must not delete a gun the shooter
        // is still drawing.
        private void UpdateRemoteSecondaryGunVisual(Peer peer, GameObject ghost, int slot)
        {
            RemoteGunVisual visual;
            bool exists = weaponsState.remoteSecondaryGunVisuals.TryGetValue(slot, out visual) && visual.go != null;
            bool wasDrawReady = exists && visual.drawReady;
            if (exists)
            {
                visual.drawReady = false;
                weaponsState.remoteSecondaryGunVisuals[slot] = visual;
            }
            RemoteSecondarySample sample;
            bool sampled = weaponsState.remoteSecondarySamples.TryGetValue(slot, out sample) && sample.present;
            RemoteWeaponDescriptor descriptor = DescriptorFor(slot);
            if (!sampled || !sample.Matches(descriptor))
            {
                // A sample that names a second gun without a current descriptor naming it is waited
                // for, counted, and never drawn from a guess.
                if (sampled && IsWorldSessionEnvelopeReady())
                {
                    weaponsState.remoteSecondaryAwaitingDescriptor++;
                    RequestWeaponDescriptor(peer);
                }
                if (exists) DisposeRemoteSecondaryGunVisual(slot, sampled ? "no-descriptor" : "sample-absent");
                return;
            }
            GunVisualResource resource = ResolveGunVisual(descriptor.secondaryGunId);
            if (resource == null || resource.collection == null)
            {
                resource = ResolveGunVisualByHash(descriptor.secondaryCollectionHash,
                    descriptor.secondaryBaseSpriteId);
                if (resource != null && resource.collection != null) weaponsState.descriptorDrawnFromHash++;
            }
            if (resource == null || resource.collection == null)
            {
                weaponsState.remoteSecondaryAwaitingDescriptor++;
                if (exists) DisposeRemoteSecondaryGunVisual(slot, "resource-missing");
                return;
            }
            ushort localCollectionHash = CollectionHash(resource.collection);
            if (descriptor.secondaryCollectionHash != localCollectionHash)
            {
                GunVisualResource form = ResolveProvenFormGunVisual(descriptor.secondaryGunId,
                    descriptor.secondaryCollectionHash, descriptor.secondaryBaseSpriteId);
                if (form == null)
                {
                    weaponsState.RefuseSecondaryDrawHash(descriptor.secondaryGunId, descriptor.secondaryCollectionHash,
                        localCollectionHash, descriptor.secondaryBaseSpriteId);
                    if (exists) DisposeRemoteSecondaryGunVisual(slot, "collection-mismatch");
                    return;
                }
                resource = form;
            }
            if (!GunSpriteDrawable(resource, sample.spriteId))
            {
                weaponsState.remoteSecondarySpriteFallbacks++;
                if (exists) DisposeRemoteSecondaryGunVisual(slot, "sprite-unavailable");
                return;
            }
            if (!exists || visual.gunId != descriptor.secondaryGunId
                || !object.ReferenceEquals(visual.body, ghost) || !WeaponDescriptorOriginCurrent(peer, visual.origin)
                || visual.origin.equipmentRevision != descriptor.equipmentRevision)
            {
                if (exists) DisposeRemoteSecondaryGunVisual(slot, "switch");
                visual = CreateRemoteSecondaryGunVisual(slot, ghost, descriptor, resource, sample.spriteId);
                wasDrawReady = false;
                if (visual.go == null) return;
            }
            else if (visual.sprite == null || visual.spriteId != sample.spriteId
                || !object.ReferenceEquals(visual.sprite.Collection, resource.collection))
            {
                if (!ApplyRemoteSecondaryGunSprite(slot, ref visual, resource, sample.spriteId)) return;
            }
            Vector2 centre = ghost.transform.position;
            float angle = sample.angle * 360f / 65535f;
            Vector2 offset = sample.offset;
            if (offset.sqrMagnitude < 1e-6f) offset = descriptor.secondaryHandAnchor;
            bool mirrored = resource.usesDirectionalIdleAnimations
                ? false
                : MirrorGun(visual.mirrored, angle);
            ushort appliedAimAngle = sample.angle;
            if (!resource.usesDirectionalIdleAnimations && wasDrawReady && mirrored != visual.mirrored)
            {
                float now = Time.unscaledTime;
                if (Mathf.Abs(Mathf.DeltaAngle(visual.lastAppliedAngle, angle)) > 150f
                    && now - visual.lastMirrorFlipAt < RemoteAimFlipDebounceSeconds)
                {
                    mirrored = visual.mirrored;
                    angle = visual.lastAppliedAngle;
                    appliedAimAngle = visual.aimAngle;
                }
                else
                {
                    visual.lastMirrorFlipAt = now;
                }
            }
            try
            {
                visual.go.transform.position = new Vector3(centre.x + offset.x, centre.y + offset.y,
                    ghost.transform.position.z - 0.01f);
                visual.go.transform.localRotation = resource.preventRotation
                    ? Quaternion.identity
                    : Quaternion.Euler(0f, 0f, angle);
                tk2dBaseSprite gunSprite = visual.sprite;
                if (gunSprite != null)
                {
                    if (gunSprite.FlipY != mirrored) gunSprite.FlipY = mirrored;
                    if (gunSprite.renderer != null && !gunSprite.renderer.enabled)
                        gunSprite.renderer.enabled = true;
                    if (!resource.forceFlat) gunSprite.UpdateZDepth();
                }
            }
            catch (Exception e)
            {
                if (visual.sprite != null && visual.sprite.renderer != null) visual.sprite.renderer.enabled = false;
                if (++weaponsState.remoteSecondarySpriteFallbacks <= 8)
                    LogBoth("remote secondary gun placement failed: " + e.Message);
                return;
            }
            visual.mirrored = mirrored;
            visual.lastAppliedAngle = angle;
            visual.aimAngle = appliedAimAngle;
            visual.stateFlags = sample.state;
            visual.lastOperationId = sample.operationId;
            visual.lastPhase = sample.phase;
            visual.drawReady = true;
            weaponsState.remoteSecondaryGunVisuals[slot] = visual;
            // #1512: replay the secondary gun's own fire/reload VFX and reload casings using its
            // own negative lease key (~slot), separate from the primary hand's slot lease.
            weaponsState.operationReplay.Replay(~slot);
        }

        private RemoteGunVisual CreateRemoteSecondaryGunVisual(int slot, GameObject body,
            RemoteWeaponDescriptor origin, GunVisualResource resource, ushort spriteId)
        {
            RemoteGunVisual visual = new RemoteGunVisual { body = body, origin = origin };
            try
            {
                GameObject go = new GameObject("EtgmRemoteSecondaryGun_" + slot);
                visual.go = go;
                go.transform.parent = null;
                tk2dSprite sprite = go.AddComponent<tk2dSprite>();
                visual.sprite = sprite;
                sprite.renderer.enabled = false;
                if (!GunSpriteDrawable(resource, spriteId))
                    throw new InvalidOperationException("remote secondary gun sprite unavailable");
                sprite.SetSprite(resource.collection, spriteId);
                visual.gunId = origin.secondaryGunId;
                visual.spriteId = spriteId;
                visual.created = (long)(Time.unscaledTime * 1000f);
                weaponsState.remoteSecondaryVisualsCreated++;
            }
            catch (Exception e)
            {
                LogBoth("remote secondary gun visual failed for gun " + origin.secondaryGunId + ": " + e.Message);
                if (visual.sprite != null && visual.sprite.renderer != null) visual.sprite.renderer.enabled = false;
                if (visual.go != null) UnityEngine.Object.Destroy(visual.go);
                visual.go = null;
            }
            weaponsState.remoteSecondaryGunVisuals[slot] = visual;
            return visual;
        }

        private bool ApplyRemoteSecondaryGunSprite(int slot, ref RemoteGunVisual visual,
            GunVisualResource resource, ushort spriteId)
        {
            try
            {
                if (visual.sprite == null || !GunSpriteDrawable(resource, spriteId)) return false;
                visual.sprite.renderer.enabled = false;
                visual.sprite.SetSprite(resource.collection, spriteId);
                visual.spriteId = spriteId;
                weaponsState.remoteSecondarySpriteUpdates++;
                weaponsState.remoteSecondaryGunVisuals[slot] = visual;
                return true;
            }
            catch (Exception e)
            {
                if (visual.sprite != null && visual.sprite.renderer != null) visual.sprite.renderer.enabled = false;
                if (++weaponsState.remoteSecondarySpriteFallbacks <= 8)
                    LogBoth("remote secondary gun sprite failed: " + e.Message);
                weaponsState.remoteSecondaryGunVisuals[slot] = visual;
                return false;
            }
        }

        private void DisposeRemoteSecondaryGunVisual(int slot, string reason)
        {
            RemoteGunVisual visual;
            if (!weaponsState.remoteSecondaryGunVisuals.TryGetValue(slot, out visual)) return;
            if (weaponsState.remoteGunVfxRetire != null) { try { weaponsState.remoteGunVfxRetire(~slot); } catch (Exception) { } }
            if (visual.go != null)
            {
                if (visual.sprite != null && visual.sprite.renderer != null) visual.sprite.renderer.enabled = false;
                UnityEngine.Object.Destroy(visual.go);
                weaponsState.remoteSecondaryVisualsDisposed++;
            }
            weaponsState.remoteSecondaryGunVisuals.Remove(slot);
            weaponsState.remoteSecondaryRetired++;
        }

        // #225: one visibility decision for both guns (called from PlayerPresentation), so a hidden
        // or downed body can never be left holding one visible gun of the pair.  Private because
        // the peer record it takes is a private nested type (Mod.cs Peer) and both files are the
        // same partial class; the plan's "internal" wording cannot expose a private parameter type.
        private bool SetRemoteGunVisualsVisible(Peer peer, GameObject ghost, bool visible)
        {
            if (peer == null) return false;
            int slot = peer.assignedSlot;
            bool changed = false;
            RemoteGunVisual visual;
            if (weaponsState.remoteGunVisuals.TryGetValue(slot, out visual))
                changed |= SetRemoteGunRendererVisible(peer, ghost, visual, visible);
            if (weaponsState.remoteSecondaryGunVisuals.TryGetValue(slot, out visual))
                changed |= SetRemoteGunRendererVisible(peer, ghost, visual, visible);
            return changed;
        }

        private bool SetRemoteGunRendererVisible(Peer peer, GameObject ghost, RemoteGunVisual visual, bool visible)
        {
            if (visual.sprite == null) return false;
            visible = visible && visual.go != null && visual.drawReady
                && object.ReferenceEquals(visual.body, ghost)
                && WeaponDescriptorOriginCurrent(peer, visual.origin);
            Renderer renderer = visual.sprite.renderer;
            if (renderer == null || renderer.enabled == visible) return false;
            renderer.enabled = visible;
            return true;
        }

        // ---- charge VFX receive side (lane #221) -------------------------------------------

        // Called after the gun visual is placed for the frame.  The footer's phase is the primary
        // retirement signal: release, cancel, fire, throw and transform all leave phase 3, so the
        // old operation's effects go away before a new operation can start.  A changed operation id
        // is the defensive second trigger (a new charge whose phase edge was never sampled).
        private void UpdateRemoteChargeVisual(int slot, Peer peer, GameObject go,
            GunVisualResource resource, RemoteWeaponDescriptor descriptor, float angle, bool mirrored)
        {
            if (peer == null || go == null) return;
            try
            {
                weaponsState.remoteChargeLastFlags = peer.remoteOperationFlags;
                if (peer.remotePhase != PhaseCharge)
                {
                    RetireRemoteCharge(slot, "phase-left");
                    return;
                }
                RemoteChargeState state;
                if (!weaponsState.remoteChargeStates.TryGetValue(slot, out state) || state == null)
                {
                    state = new RemoteChargeState { slot = slot };
                    weaponsState.remoteChargeStates[slot] = state;
                }
                if (!state.active || state.gunId != peer.remoteGunId
                    || state.operationId != peer.remoteOperationId)
                {
                    if (state.active) RetireRemoteCharge(slot, "operation-changed");
                    state.gunId = peer.remoteGunId;
                    state.operationId = peer.remoteOperationId;
                    state.active = true;
                    weaponsState.remoteChargeStarts++;
                }
                else
                {
                    // The native gun scales BraveTime.DeltaTime by the owner's final charge stat
                    // (Gun.cs:4131); the existing stats table supplies the corresponding remote slot.
                    state.elapsed += BraveTime.DeltaTime
                        * statsTable.ValueFor(slot, PlayerStatsWire.ChargeAmountPosition, 1f);
                }
                ProjectileModule module = ResolveChargedModule(resource != null ? resource.nativeGun : null);
                if (module == null)
                {
                    // No local template for this gun (a mod asset resolved by atlas hash only) or no
                    // charged module: recorded as N/A, never faked.
                    if (!state.unresolvedCounted)
                    {
                        state.unresolvedCounted = true;
                        weaponsState.remoteChargeUnresolved++;
                    }
                    return;
                }
                ProjectileModule.ChargeProjectile charge = module.GetChargeProjectile(state.elapsed);
                int level = LevelIndexOf(module, charge);
                int previous = state.level;
                if (level == previous)
                {
                    if (level >= 0) EnsureRemoteChargeAnchor(state, go, descriptor, angle, mirrored);
                    return;
                }
                ProjectileModule.ChargeProjectile previousCharge = previous >= 0
                    && previous < module.chargeProjectiles.Count
                    ? module.chargeProjectiles[previous] : null;
                if (previousCharge != null && (charge == null || !previousCharge.DelayedVFXDestruction))
                {
                    // Native keeps the previous level's effect across a switch only when that level
                    // asks for delayed destruction; otherwise it is destroyed before the new effect
                    // spawns (Gun.cs:3369-3388).  Retained chain entries die with the whole state.
                    DestroyRemoteChargeLevel(state, previous);
                }
                state.level = level;
                if (previous >= 0) weaponsState.remoteChargeLevelChanges++;
                if (level < 0) return;
                Transform anchor = EnsureRemoteChargeAnchor(state, go, descriptor, angle, mirrored);
                if (anchor == null) return;
                if (!SpawnRemoteChargeLevel(state, level, module.chargeProjectiles[level], anchor, angle))
                    weaponsState.remoteChargeUnresolved++;
            }
            catch (Exception e)
            {
                if (++weaponsState.remoteChargeErrors <= 8) LogBoth("remote charge vfx failed: " + e.Message);
                RetireRemoteCharge(slot, "charge-error");
            }
        }

        private static int LevelIndexOf(ProjectileModule module, ProjectileModule.ChargeProjectile charge)
        {
            if (module == null || charge == null || module.chargeProjectiles == null) return -1;
            for (int i = 0; i < module.chargeProjectiles.Count; i++)
                if (object.ReferenceEquals(module.chargeProjectiles[i], charge)) return i;
            return -1;
        }

        private bool SpawnRemoteChargeLevel(RemoteChargeState state, int level,
            ProjectileModule.ChargeProjectile charge, Transform anchor, float angle)
        {
            if (state == null || anchor == null || charge == null) return false;
            if (!charge.UsesVfx || charge.VfxPool == null) return false;
            VFXPool clone = GetRemoteChargeClone(state.slot, state.gunId, level, charge.VfxPool);
            if (clone == null) return false;
            // The native call shape at Gun.cs:3391: world position at the anchor minus the native
            // 0.1 z nudge, the aim as z rotation, the gun's own transform as parent, both source
            // vectors explicitly zero (null would take a different VFXComplex path) and
            // keepReferences so the clone can despawn exactly the objects it spawned.  The native
            // gunAngle is signed (-180..180], and VFXComplex flips the effect only when
            // |zRotation| > 90, so the netted value is passed instead of the footer's 0..360 form.
            Vector3 position = anchor.position - new Vector3(0f, 0f, 0.1f);
            clone.SpawnAtPosition(position, BrakeAngle180(angle), anchor, Vector2.zero, Vector2.zero, 2f, true);
            try { clone.ToggleRenderers(true); } catch (Exception) { }
            state.levels.Add(new RemoteChargeLevel { level = level, clone = clone });
            weaponsState.remoteChargeSpawns++;
            return true;
        }

        private void DestroyRemoteChargeLevel(RemoteChargeState state, int level)
        {
            if (state == null) return;
            for (int i = state.levels.Count - 1; i >= 0; i--)
            {
                RemoteChargeLevel playback = state.levels[i];
                if (playback.level != level) continue;
                state.levels.RemoveAt(i);
                if (playback.clone == null) continue;
                try { playback.clone.DestroyAll(); } catch (Exception) { }
            }
        }

        private void RetireRemoteCharge(int slot, string reason)
        {
            RemoteChargeState state;
            if (!weaponsState.remoteChargeStates.TryGetValue(slot, out state) || state == null || !state.active) return;
            state.active = false;
            weaponsState.remoteChargeRetires++;
            weaponsState.remoteChargeLastRetire = reason;
            for (int i = 0; i < state.levels.Count; i++)
            {
                RemoteChargeLevel playback = state.levels[i];
                if (playback.clone == null) continue;
                // The clone belongs to this slot alone: DestroyAll only despawns objects this slot
                // spawned; the template pool (and other slots' clones) is never touched.
                try { playback.clone.DestroyAll(); } catch (Exception) { }
            }
            state.levels.Clear();
            state.level = -1;
            state.elapsed = 0f;
            state.gunId = state.operationId = 0;
            state.unresolvedCounted = state.anchorReady = state.lastMirrored = false;
            state.anchorOffset = Vector2.zero;
            if (state.anchor != null && state.anchor.activeSelf) state.anchor.SetActive(false);
        }

        // Only the visual lease owns the reusable anchor. Never carry it to another body.
        private void ReleaseRemoteCharge(int slot, string reason)
        {
            RemoteChargeState state;
            if (!weaponsState.remoteChargeStates.TryGetValue(slot, out state)) return;
            RetireRemoteCharge(slot, reason);
            weaponsState.remoteChargeStates.Remove(slot);
            if (state != null && state.anchor != null)
            {
                try { UnityEngine.Object.Destroy(state.anchor); } catch (Exception) { }
                state.anchor = null;
            }
        }

        private void RetireAllRemoteCharges(string reason)
        {
            weaponsState.scratchChargeSlots.Clear();
            foreach (KeyValuePair<int, RemoteChargeState> kv in weaponsState.remoteChargeStates)
                weaponsState.scratchChargeSlots.Add(kv.Key);
            for (int i = 0; i < weaponsState.scratchChargeSlots.Count; i++)
                ReleaseRemoteCharge(weaponsState.scratchChargeSlots[i], reason);
        }

        // The module selection the fixture and PlayerShots use for a runtime gun
        // (tests/GunSyncFixtureActions.cs:369-373, src/EtgMultiplayerPlayerShots.cs:201-202):
        // Volley.projectiles when a volley exists, otherwise the single module; the first Charged
        // module with charge projectiles is the one whose levels the sender is running.
        private static ProjectileModule ResolveChargedModule(Gun gun)
        {
            if (gun == null) return null;
            ProjectileVolleyData volley = gun.Volley;
            List<ProjectileModule> modules = volley != null ? volley.projectiles : null;
            int count = modules != null ? modules.Count : 1;
            for (int index = 0; index < count; index++)
            {
                ProjectileModule module = modules != null ? modules[index] : gun.DefaultModule;
                if (module == null || module.shootStyle != ProjectileModule.ShootStyle.Charged
                    || module.chargeProjectiles == null || module.chargeProjectiles.Count == 0) continue;
                return module;
            }
            return null;
        }

        // One clone per (slot, gunId, level).  The cache is bounded; when it is full the clone is
        // still created and owned by the active state, so retirement never depends on the cache.
        private VFXPool GetRemoteChargeClone(int slot, ushort gunId, int level, VFXPool template)
        {
            ChargePoolKey key = new ChargePoolKey(slot, gunId, level);
            VFXPool clone;
            if (weaponsState.remoteChargePools.TryGetValue(key, out clone) && clone != null) return clone;
            clone = CloneChargePool(template);
            if (clone == null) return null;
            if (weaponsState.remoteChargePools.Count < ChargeCloneCapacity) weaponsState.remoteChargePools[key] = clone;
            return clone;
        }

        // Shallow clone: new wrappers (VFXComplex keeps its own m_spawnedObjects list) over the
        // template's prefab array.  This is the ownership boundary - no template pool is ever
        // ForEach'd or DestroyAll'd for charge effects.
        private static VFXPool CloneChargePool(VFXPool template)
        {
            if (template == null || template.effects == null || template.effects.Length == 0) return null;
            List<VFXComplex> complexes = new List<VFXComplex>(template.effects.Length);
            for (int i = 0; i < template.effects.Length; i++)
            {
                VFXComplex source = template.effects[i];
                if (source == null) continue;
                complexes.Add(new VFXComplex { effects = source.effects });
            }
            if (complexes.Count == 0) return null;
            return new VFXPool { type = template.type, effects = complexes.ToArray() };
        }

        // The effect is parented to a child of the remote gun root, mirroring the native chargeOffset
        // (a gun child).  The descriptor publishes barrel and gun-origin anchors, so barrel-minus-gun
        // rotated back by the current aim recovers the local offset; chargeOffset itself is not on
        // the wire, which is this plan's accepted approximation and residual.
        private Transform EnsureRemoteChargeAnchor(RemoteChargeState state, GameObject go,
            RemoteWeaponDescriptor descriptor, float angle, bool mirrored)
        {
            if (state == null || go == null) return null;
            GameObject anchor = state.anchor;
            if (state.anchorReady && anchor != null && anchor.transform.parent == go.transform)
            {
                if (state.lastMirrored != mirrored) FlipRemoteChargeAnchor(state, mirrored);
                return anchor.transform;
            }
            // Recompute the local offset on every start, even if the mirror bit is unchanged.
            if (anchor == null) state.anchor = anchor = new GameObject("EtgmRemoteChargeAnchor_" + state.slot);
            if (anchor.transform.parent != go.transform) anchor.transform.parent = go.transform;
            anchor.transform.localRotation = Quaternion.identity;
            anchor.transform.localScale = Vector3.one;
            Vector2 local = Vector2.zero;
            if (descriptor != null)
            {
                Vector2 delta = descriptor.muzzleAnchor - descriptor.handAnchor;
                // A descriptor without a barrel anchor has no usable offset; falling back to the gun
                // root is the plan's stated fallback.
                if (delta.sqrMagnitude > 1e-6f)
                {
                    float radians = angle * Mathf.Deg2Rad;
                    float cos = Mathf.Cos(radians);
                    float sin = Mathf.Sin(radians);
                    // R(-angle) * delta: the published delta in the gun's own frame.
                    local = new Vector2(cos * delta.x + sin * delta.y, -sin * delta.x + cos * delta.y);
                }
            }
            anchor.transform.localPosition = new Vector3(local.x, local.y, 0f);
            if (!anchor.activeSelf) anchor.SetActive(true);
            state.anchorReady = true;
            state.lastMirrored = mirrored;
            state.anchorOffset = local;
            weaponsState.remoteChargeLastAnchorOffset = local;
            return anchor.transform;
        }

        // The native gun flips its chargeOffset y together with the sprite's vertical mirror
        // (Gun.cs:1862-1916); the anchor follows the same rule so the effect stays at the barrel
        // the receiver draws.
        private void FlipRemoteChargeAnchor(RemoteChargeState state, bool mirrored)
        {
            state.lastMirrored = mirrored;
            if (state.anchor == null) return;
            Vector3 local = state.anchor.transform.localPosition;
            local.y = -local.y;
            state.anchor.transform.localPosition = local;
            state.anchorOffset = new Vector2(local.x, local.y);
            weaponsState.remoteChargeLastAnchorOffset = state.anchorOffset;
        }

        private static bool GunSpriteDrawable(GunVisualResource resource, int spriteId)
        {
            if (resource == null || resource.collection == null || resource.collection.spriteDefinitions == null
                || spriteId < 0 || spriteId >= resource.collection.spriteDefinitions.Length) return false;
            tk2dSpriteDefinition definition = resource.collection.spriteDefinitions[spriteId];
            // SetSprite can create/re-enable a BoxCollider2D. Never build it even
            // temporarily on a presentation-only gun.
            return definition != null && !(definition.physicsEngine == tk2dSpriteDefinition.PhysicsEngine.Physics2D
                && definition.colliderType != tk2dSpriteDefinition.ColliderType.None);
        }

        private bool ApplyRemoteGunSprite(int slot, ref RemoteGunVisual visual, GunVisualResource resource, ushort spriteId)
        {
            try
            {
                if (visual.sprite == null || !GunSpriteDrawable(resource, spriteId)) return false;
                visual.sprite.renderer.enabled = false;
                visual.sprite.SetSprite(resource.collection, spriteId);
                visual.spriteId = spriteId;
                weaponsState.remoteGunSpriteUpdates++;
                weaponsState.remoteGunVisuals[slot] = visual;
                return true;
            }
            catch (Exception e)
            {
                if (visual.sprite != null && visual.sprite.renderer != null) visual.sprite.renderer.enabled = false;
                if (++weaponsState.remoteGunSpriteFallbacks <= 8) LogBoth("remote gun sprite failed: " + e.Message);
                weaponsState.remoteGunVisuals[slot] = visual;
                return false;
            }
        }

        private RemoteGunVisual CreateRemoteGunVisual(int slot, Peer peer, GunVisualResource resource,
            GameObject body, RemoteWeaponDescriptor origin)
        {
            RemoteGunVisual visual = new RemoteGunVisual { body = body, origin = origin };
            try
            {
                GameObject go = new GameObject("EtgmRemoteGun_" + slot);
                visual.go = go;
                go.transform.parent = null;
                tk2dSprite sprite = go.AddComponent<tk2dSprite>();
                visual.sprite = sprite;
                sprite.renderer.enabled = false;
                if (!GunSpriteDrawable(resource, peer.remoteGunSprite))
                    throw new InvalidOperationException("remote gun sprite unavailable");
                sprite.SetSprite(resource.collection, peer.remoteGunSprite);
                // 产品所有者要求（2026-09-16）：**只给角色描边，武器不描边**。原生 `PlayerController`
                // 会给本地玩家手里的枪加描边（decompiled/PlayerController.cs:7855），§11.48 当时按原生
                // 补了这条；现在按所有者口径去掉，夹具的判据也改成"任何一端画的远端枪都没有描边"。
                visual.gunId = peer.remoteGunId;
                visual.spriteId = peer.remoteGunSprite;
                visual.created = (long)(Time.unscaledTime * 1000f);
                weaponsState.remoteGunVisualsCreated++;
            }
            catch (Exception e)
            {
                LogBoth("remote gun visual failed for gun " + peer.remoteGunId + ": " + e.Message);
                if (visual.sprite != null && visual.sprite.renderer != null) visual.sprite.renderer.enabled = false;
                if (visual.go != null) UnityEngine.Object.Destroy(visual.go);
                visual.go = null;
            }
            weaponsState.remoteGunVisuals[slot] = visual;
            return visual;
        }

        private void DisposeRemoteGunVisual(int slot, string reason)
        {
            // Plan #215 C2.5: the operation record is part of the slot lease, so the one path
            // every retirement (gate refusal, gun switch, body gone) goes through clears it too.
            if (weaponsState.remoteGunOperations.Remove(slot)) weaponsState.operationReplay.RecordOperationReset();
            // Lane #221: the charge VFX state belongs to that same lease; this one funnel retires
            // it even when the visual record itself is already gone.
            ReleaseRemoteCharge(slot, reason);
            // A temporary loss of the sprite/descriptor is not a change of slot owner.
            gunPresentation.RetireVisual(this, slot, reason);
            RemoteGunVisual visual;
            if (!weaponsState.remoteGunVisuals.TryGetValue(slot, out visual)) return;
            // lane #217: every existing teardown path (gun switch, no gun, out of hand, no
            // descriptor, body gone, all) retires the VFX this slot's gun produced, so an old
            // gun's flash/reload effect never follows the new gun.
            if (weaponsState.remoteGunVfxRetire != null) { try { weaponsState.remoteGunVfxRetire(slot); } catch (Exception) { } }
            if (visual.go != null)
            {
                if (visual.sprite != null && visual.sprite.renderer != null) visual.sprite.renderer.enabled = false;
                UnityEngine.Object.Destroy(visual.go);
                weaponsState.remoteGunVisualsDisposed++;
            }
            weaponsState.remoteGunVisuals.Remove(slot);
        }

        private void DisposeAllRemoteGunVisuals(string reason)
        {
            RetireAllRemoteGunPresentations(reason);
            weaponsState.scratchGunSlots.Clear();
            foreach (int slot in weaponsState.remoteGunVisuals.Keys) weaponsState.scratchGunSlots.Add(slot);
            for (int i = 0; i < weaponsState.scratchGunSlots.Count; i++) DisposeRemoteGunVisual(weaponsState.scratchGunSlots[i], reason);
            // #225: the secondary visuals and their per-sample state die with the primary ones.
            // Ghost clearing, peer exit and floor changes all route through here, so no second gun
            // object or stale sample can outlive the body it was drawn for.
            weaponsState.scratchSecondaryGunSlots.Clear();
            foreach (int slot in weaponsState.remoteSecondaryGunVisuals.Keys) weaponsState.scratchSecondaryGunSlots.Add(slot);
            for (int i = 0; i < weaponsState.scratchSecondaryGunSlots.Count; i++)
                DisposeRemoteSecondaryGunVisual(weaponsState.scratchSecondaryGunSlots[i], reason);
            weaponsState.remoteSecondarySamples.Clear();
            // Lane #221: charge VFX state is part of the same slot lease as the gun visuals;
            // retire it before the resource swap below clears the clone cache.
            RetireAllRemoteCharges(reason);
            InvalidateGunVisualResources();
            weaponsState.remoteGunLogAt.Clear();
            weaponsState.remoteGunDescriptors.Clear();
            weaponsState.remoteWeaponDescriptorHeads.Clear();
            weaponsState.remoteGunOperations.Clear();
            Array.Clear(weaponsState.remoteReloadOrigins, 0, weaponsState.remoteReloadOrigins.Length);
            ClearLocalGunVfxQueues();
            InvalidateLocalWeaponDescriptorPublication();
        }

        private void ClearLocalGunVfxQueues()
        {
            weaponsState.gunVfxEvents.Clear();
            weaponsState.secondaryGunVfxEvents.Clear();
            weaponsState.operationReplay.ClearLocalVfx();
            ResetLocalAimDeadzoneState();
        }

        private void InvalidateGunVisualResources()
        {
            // Lane #221: the charge clones were copied from the catalog being invalidated; their
            // states were retired by the Dispose funnel, and a leftover clone is despawned here.
            foreach (KeyValuePair<ChargePoolKey, VFXPool> pair in weaponsState.remoteChargePools)
            {
                if (pair.Value == null) continue;
                try { pair.Value.DestroyAll(); } catch (Exception) { }
            }
            weaponsState.remoteChargePools.Clear();
            weaponsState.gunVisualResources.Clear();
            weaponsState.gunVisualResourcesByHash.Clear();
            weaponsState.provenFormGunVisuals.Clear();
            weaponsState.provenFormGunVisualMisses.Clear();
            weaponsState.collectionIndex.Clear();
            weaponsState.collectionIndexReady = false;
            weaponsState.gunAtlasRetryAt = 0f;
            weaponsState.gunAtlasPositiveRecheckAt = 0f;
        }

        // Database access is a typed lookup, not a component scan. Validate the
        // native reference so pooled/replaced templates cannot keep an old atlas.
        private GunVisualResource ResolveGunVisual(ushort gunId)
        {
            if (gunId == NoRemoteGun) return null;
            try
            {
                Gun gun = PickupObjectDatabase.GetById(gunId) as Gun;
                tk2dBaseSprite gunSprite = gun != null ? gun.GetSprite() : null;
                if (gun != null && gunSprite != null && gunSprite.Collection != null)
                {
                    Gun approved = pickupWireMap != null ? pickupWireMap.ShadowGun(gunId) : null;
                    GunVisualResource cached;
                    if (weaponsState.gunVisualResources.TryGetValue(gunId, out cached) && cached != null
                        && object.ReferenceEquals(cached.spriteSource, gun)
                        && object.ReferenceEquals(cached.collection, gunSprite.Collection))
                    {
                        cached.nativeGun = approved == gun ? gun : null;
                        return cached;
                    }
                    GunVisualResource resource = new GunVisualResource {
                        spriteSource = gun, nativeGun = approved == gun ? gun : null, collection = gunSprite.Collection };
                    // 与原版死亡页和本机运行时路径保持一致；模板刚载入时 DefaultSpriteID
                    // 可能仍是 0，此时才退回模板 sprite id，不能把它当成当前枪的唯一来源。
                    resource.spriteId = gun.DefaultSpriteID;
                    if (resource.spriteId <= 0 && gunSprite.spriteId > 0)
                        resource.spriteId = gunSprite.spriteId;
                    resource.preventOutlines = gun.PreventOutlines;
                    resource.preventRotation = gun.preventRotation;
                    resource.usesDirectionalIdleAnimations = gun.usesDirectionalIdleAnimations;
                    resource.forceFlat = gun.forceFlat;
                    if (weaponsState.gunVisualResources.Count >= GunVisualCacheCapacity) weaponsState.gunVisualResources.Clear();
                    weaponsState.gunVisualResources[gunId] = resource;
                    return resource;
                }
            }
            catch (Exception) { }
            weaponsState.gunVisualResources.Remove(gunId);
            return null;
        }

        // Retry the loaded catalog at a bounded interval, including prior misses.
        // A short hash collision must not silently select the first loaded atlas.
        // 2026-10-27（长局卡顿）：原来每次调用只要距上次重建满 1 秒，就先 Resources.FindObjectsOfTypeAll
        // 全量重建索引并清空缓存——远端枪按 id 解析不出时每个姿态样本都会进来，于是变成每秒一次、
        // 随已加载图集数增长的全量扫描（连已命中的也要重扫）。现在已验证有效的正向命中直接返回，
        // 只在 GunAtlasPositiveRecheckSeconds 到期时随重扫复核一次碰撞；未命中仍按原 1 秒节拍重扫。
        private GunVisualResource ResolveGunVisualByHash(ushort hash, ushort baseSprite)
        {
            if (hash == 0) return null;
            try
            {
                GunVisualResource cached;
                if (weaponsState.collectionIndexReady && Time.unscaledTime < weaponsState.gunAtlasPositiveRecheckAt
                    && weaponsState.gunVisualResourcesByHash.TryGetValue(hash, out cached) && cached != null
                    && GunHashResourceUsable(cached, hash, baseSprite))
                {
                    cached.spriteId = baseSprite;
                    return cached;
                }
                if (!weaponsState.collectionIndexReady || Time.unscaledTime >= weaponsState.gunAtlasRetryAt)
                {
                    weaponsState.collectionIndexReady = true;
                    weaponsState.gunAtlasRetryAt = Time.unscaledTime + GunAtlasRetrySeconds;
                    weaponsState.gunAtlasPositiveRecheckAt = Time.unscaledTime + GunAtlasPositiveRecheckSeconds;
                    weaponsState.collectionIndex.Clear();
                    weaponsState.gunVisualResourcesByHash.Clear();
                    weaponsState.collectionIndexBuilds++;
                    UnityEngine.Object[] all = Resources.FindObjectsOfTypeAll(typeof(tk2dSpriteCollectionData));
                    for (int i = 0; i < all.Length; i++)
                    {
                        tk2dSpriteCollectionData data = all[i] as tk2dSpriteCollectionData;
                        if (data != null && data.spriteDefinitions != null && data.spriteDefinitions.Length > 0)
                            weaponsState.collectionIndex.Add(data);
                    }
                }
                if (weaponsState.gunVisualResourcesByHash.TryGetValue(hash, out cached))
                {
                    if (cached == null) return null;
                    if (GunHashResourceUsable(cached, hash, baseSprite))
                    {
                        cached.spriteId = baseSprite;
                        return cached;
                    }
                    weaponsState.gunVisualResourcesByHash.Remove(hash);
                }
                tk2dSpriteCollectionData match = null;
                for (int i = 0; i < weaponsState.collectionIndex.Count; i++)
                {
                    tk2dSpriteCollectionData data = weaponsState.collectionIndex[i];
                    if (data == null || CollectionHash(data) != hash) continue;
                    if (match != null && !object.ReferenceEquals(match, data))
                    {
                        if (weaponsState.gunVisualResourcesByHash.Count >= GunVisualCacheCapacity) weaponsState.gunVisualResourcesByHash.Clear();
                        weaponsState.gunVisualResourcesByHash[hash] = null;
                        return null;
                    }
                    match = data;
                }
                if (match != null && match.spriteDefinitions != null && baseSprite < match.spriteDefinitions.Length
                    && match.spriteDefinitions[baseSprite] != null)
                {
                    GunVisualResource found = new GunVisualResource {
                        collection = match, spriteId = baseSprite, fromHash = true };
                    if (weaponsState.gunVisualResourcesByHash.Count >= GunVisualCacheCapacity) weaponsState.gunVisualResourcesByHash.Clear();
                    weaponsState.gunVisualResourcesByHash[hash] = found;
                    weaponsState.descriptorResolvedByHash++;
                    return found;
                }
            }
            catch (Exception e)
            {
                LogBoth("atlas lookup for hash " + hash + " failed: " + e.Message);
            }
            if (weaponsState.gunVisualResourcesByHash.Count >= GunVisualCacheCapacity) weaponsState.gunVisualResourcesByHash.Clear();
            weaponsState.gunVisualResourcesByHash[hash] = null;
            return null;
        }

        private static bool GunHashResourceUsable(GunVisualResource resource, ushort hash, ushort baseSprite)
        {
            return resource.collection != null && CollectionHash(resource.collection) == hash
                && resource.collection.spriteDefinitions != null
                && baseSprite < resource.collection.spriteDefinitions.Length
                && resource.collection.spriteDefinitions[baseSprite] != null;
        }

        // A native gun can be drawn from another atlas without its pickup id changing:
        // TransformGunSynergyProcessor switches the live gun's sprite collection to the target gun's
        // atlas and back (decompiled/TransformGunSynergyProcessor.cs:44-61; Gun.TransformToTargetGun
        // keeps the id, decompiled/Gun.cs:1032-1057).  The shooter's descriptor already names the
        // atlas it is really drawing, so the missing receiver-side step is *proof* that this atlas is
        // one of the same gun's own native transform edges.  The proof reads only that gun's own
        // processors - never the global catalog - so an unrelated atlas (or a 16-bit CollectionHash
        // collision with one) can never be selected by this path; two of the gun's own edges that
        // would both explain the hash are ambiguous and refused, matching ResolveGunVisualByHash.
        // A missing type/member (offline stand-ins) or any exception is a refusal, never a crash.
        private GunVisualResource ResolveProvenFormGunVisual(ushort gunId, ushort atlasHash, ushort baseSprite)
        {
            if (gunId == NoRemoteGun || atlasHash == 0) return null;
            ulong key = ((ulong)gunId << 16) | atlasHash;
            if (weaponsState.provenFormGunVisualMisses.Contains(key)) return null;
            try
            {
                GunVisualResource cached;
                if (weaponsState.provenFormGunVisuals.TryGetValue(key, out cached))
                {
                    if (cached != null && cached.collection != null
                        && CollectionHash(cached.collection) == atlasHash
                        && cached.collection.spriteDefinitions != null
                        && baseSprite < cached.collection.spriteDefinitions.Length
                        && cached.collection.spriteDefinitions[baseSprite] != null)
                    {
                        cached.spriteId = baseSprite;
                        return cached;
                    }
                    weaponsState.provenFormGunVisuals.Remove(key);
                }
                Gun template = PickupObjectDatabase.GetById(gunId) as Gun;
                // The offline extraction compiles against a Gun stand-in that is not a
                // UnityEngine.Component; going through object keeps the native downcast and
                // still compiles there (the guard below then refuses).
                object templateObject = template;
                UnityEngine.Component templateComponent = templateObject as UnityEngine.Component;
                if (templateComponent == null) return null;
                System.Reflection.MethodInfo getComponents = typeof(UnityEngine.Component).GetMethod(
                    "GetComponents", new System.Type[] { typeof(System.Type) });
                if (getComponents == null) return null;
                UnityEngine.Component[] components =
                    getComponents.Invoke(templateComponent, new object[] { typeof(UnityEngine.Component) })
                        as UnityEngine.Component[];
                if (components == null) return null;
                // Visit every transform-capable component attached to the template gun:
                // TransformGunSynergyProcessor (only edges starting at gunId), EvolverGunController,
                // GunderfuryController, ChamberGunProcessor, GunFormeSynergyProcessor,
                // ArmoredGunModifier (may hold -1 pre-Awake on one side) and TransformingGunModifier.
                List<int> candidateIds = new List<int>();
                string[] directIntFields = null;
                string listFieldName = null;
                string itemIntFieldName = null;
                for (int i = 0; i < components.Length; i++)
                {
                    object component = components[i];
                    if (component == null) continue;
                    System.Type compType = component.GetType();
                    string typeName = compType.Name;
                    if (typeName == "TransformGunSynergyProcessor")
                    {
                        System.Reflection.FieldInfo nonSynergyField = compType.GetField("NonSynergyGunId");
                        System.Reflection.FieldInfo synergyField = compType.GetField("SynergyGunId");
                        if (nonSynergyField == null || synergyField == null) continue;
                        object nonSynergyValue = nonSynergyField.GetValue(component);
                        object synergyValue = synergyField.GetValue(component);
                        if (!(nonSynergyValue is int) || !(synergyValue is int)) continue;
                        int nonSynergyId = (int)nonSynergyValue;
                        int synergyId = (int)synergyValue;
                        if (nonSynergyId == gunId && synergyId > 0 && synergyId != gunId
                            && !candidateIds.Contains(synergyId))
                            candidateIds.Add(synergyId);
                        continue;
                    }
                    directIntFields = null;
                    listFieldName = null;
                    itemIntFieldName = null;
                    if (typeName == "EvolverGunController")
                        directIntFields = new string[] { "Form01ID", "Form02ID", "Form03ID", "Form04ID", "Form05ID", "Form06ID" };
                    else if (typeName == "ChamberGunProcessor")
                        directIntFields = new string[] {
                            "CastleGunID", "GungeonGunID", "MinesGunID", "HollowGunID", "ForgeGunID",
                            "HellGunID", "OublietteGunID", "AbbeyGunID", "RatgeonGunID", "OfficeGunID"
                        };
                    else if (typeName == "ArmoredGunModifier")
                        directIntFields = new string[] { "ArmoredId", "UnarmoredId" };
                    else if (typeName == "GunderfuryController")
                    {
                        listFieldName = "tiers";
                        itemIntFieldName = "GunID";
                    }
                    else if (typeName == "GunFormeSynergyProcessor")
                    {
                        listFieldName = "Formes";
                        itemIntFieldName = "FormeID";
                    }
                    else if (typeName == "TransformingGunModifier")
                    {
                        directIntFields = new string[] { "BaseGunID" };
                        listFieldName = "AmmoThresholdTransformations";
                        itemIntFieldName = "TargetGunID";
                    }
                    else
                    {
                        continue;
                    }
                    if (directIntFields != null)
                    {
                        for (int f = 0; f < directIntFields.Length; f++)
                        {
                            System.Reflection.FieldInfo idField = compType.GetField(directIntFields[f]);
                            if (idField == null) continue;
                            object val = idField.GetValue(component);
                            if (!(val is int)) continue;
                            int targetId = (int)val;
                            if (targetId >= 0 && targetId != gunId && !candidateIds.Contains(targetId))
                                candidateIds.Add(targetId);
                        }
                    }
                    if (listFieldName != null && itemIntFieldName != null)
                    {
                        System.Reflection.FieldInfo listField = compType.GetField(listFieldName);
                        if (listField == null) continue;
                        System.Collections.IEnumerable entries = listField.GetValue(component) as System.Collections.IEnumerable;
                        if (entries == null) continue;
                        System.Reflection.FieldInfo itemField = null;
                        System.Type lastItemType = null;
                        foreach (object entry in entries)
                        {
                            if (entry == null) continue;
                            System.Type entryType = entry.GetType();
                            if (entryType != lastItemType)
                            {
                                lastItemType = entryType;
                                itemField = entryType.GetField(itemIntFieldName);
                            }
                            if (itemField == null) continue;
                            object val = itemField.GetValue(entry);
                            if (!(val is int)) continue;
                            int targetId = (int)val;
                            if (targetId >= 0 && targetId != gunId && !candidateIds.Contains(targetId))
                                candidateIds.Add(targetId);
                        }
                    }
                }
                tk2dSpriteCollectionData formCollection = null;
                Gun formGun = null;
                for (int i = 0; i < candidateIds.Count; i++)
                {
                    Gun candidate = PickupObjectDatabase.GetById(candidateIds[i]) as Gun;
                    tk2dBaseSprite candidateSprite = candidate != null ? candidate.GetSprite() : null;
                    tk2dSpriteCollectionData collection = candidateSprite != null ? candidateSprite.Collection : null;
                    if (collection == null || CollectionHash(collection) != atlasHash
                        || collection.spriteDefinitions == null
                        || baseSprite >= collection.spriteDefinitions.Length
                        || collection.spriteDefinitions[baseSprite] == null) continue;
                    if (formCollection != null && !object.ReferenceEquals(formCollection, collection))
                        return null;
                    formCollection = collection;
                    if (formGun == null || candidate.DefaultSpriteID == baseSprite)
                        formGun = candidate;
                }
                if (formCollection == null)
                {
                    if (weaponsState.provenFormGunVisualMisses.Count >= GunVisualCacheCapacity)
                        weaponsState.provenFormGunVisualMisses.Clear();
                    weaponsState.provenFormGunVisualMisses.Add(key);
                    return null;
                }
                GunVisualResource resource = new GunVisualResource {
                    spriteSource = formGun,
                    nativeGun = pickupWireMap != null && pickupWireMap.ShadowGun(gunId) == template
                        && pickupWireMap.ShadowGun(formGun.PickupObjectId) == formGun ? formGun : null,
                    collection = formCollection, spriteId = baseSprite };
                if (weaponsState.provenFormGunVisuals.Count >= GunVisualCacheCapacity) weaponsState.provenFormGunVisuals.Clear();
                weaponsState.provenFormGunVisuals[key] = resource;
                return resource;
            }
            catch (Exception)
            {
                return null;
            }
        }

        // Bodies are rebuilt or destroyed from several paths (identity change, timeout, floor
        // change, ghost clear).  This sweep is the one place that guarantees a gun never outlives
        // the body it was drawn for, whatever removed that body.
        private void PruneRemoteGunVisuals()
        {
            weaponsState.scratchGunSlots.Clear();
            foreach (KeyValuePair<int, RemoteGunVisual> kv in weaponsState.remoteGunVisuals)
            {
                GameObject ghost;
                if (!ghosts.TryGetValue(kv.Key, out ghost) || ghost == null
                    || !ReferenceEquals(kv.Value.body, ghost)
                    || !WeaponDescriptorOriginCurrent(WeaponOwnerForSlot(kv.Key), kv.Value.origin))
                    weaponsState.scratchGunSlots.Add(kv.Key);
            }
            for (int i = 0; i < weaponsState.scratchGunSlots.Count; i++)
                DisposeRemoteGunVisual(weaponsState.scratchGunSlots[i], "body-gone");
            // The visual may already be gone while the ordering record still belongs to a departed peer.
            gunPresentation.Prune(this, weaponsState.scratchGunSlots);
            // #225: the secondary visuals and their samples are pruned by the same body rule.  A
            // peer that left, or a ghost that was rebuilt, must not leave a second gun behind.
            weaponsState.scratchSecondaryGunSlots.Clear();
            foreach (KeyValuePair<int, RemoteGunVisual> kv in weaponsState.remoteSecondaryGunVisuals)
            {
                GameObject ghost;
                if (!ghosts.TryGetValue(kv.Key, out ghost) || ghost == null
                    || !ReferenceEquals(kv.Value.body, ghost)
                    || !WeaponDescriptorOriginCurrent(WeaponOwnerForSlot(kv.Key), kv.Value.origin))
                    weaponsState.scratchSecondaryGunSlots.Add(kv.Key);
            }
            for (int i = 0; i < weaponsState.scratchSecondaryGunSlots.Count; i++)
            {
                DisposeRemoteSecondaryGunVisual(weaponsState.scratchSecondaryGunSlots[i], "body-gone");
                weaponsState.remoteSecondarySamples.Remove(weaponsState.scratchSecondaryGunSlots[i]);
            }
            // Lane #221: body-gone also retires a charge state whose visual record is already gone.
            weaponsState.scratchChargeSlots.Clear();
            foreach (KeyValuePair<int, RemoteChargeState> kv in weaponsState.remoteChargeStates)
                if (!weaponsState.remoteGunVisuals.ContainsKey(kv.Key)) weaponsState.scratchChargeSlots.Add(kv.Key);
            for (int i = 0; i < weaponsState.scratchChargeSlots.Count; i++)
                ReleaseRemoteCharge(weaponsState.scratchChargeSlots[i], "body-gone");
            PruneRemoteGunOperations();
        }

        private string DescribeRemoteGuns()
        {
            int visible = 0;
            foreach (KeyValuePair<int, RemoteGunVisual> kv in weaponsState.remoteGunVisuals)
                if (kv.Value.go != null) visible++;
            int secondaryVisible = 0;
            foreach (KeyValuePair<int, RemoteGunVisual> kv in weaponsState.remoteSecondaryGunVisuals)
                if (kv.Value.go != null) secondaryVisible++;
            return "guns=vis" + visible + "/made" + weaponsState.remoteGunVisualsCreated + ":dis" + weaponsState.remoteGunVisualsDisposed
                + ":miss" + weaponsState.remoteGunFooterMisses + ":spr" + weaponsState.remoteGunSpriteUpdates + ":fb" + weaponsState.remoteGunSpriteFallbacks
                + ":sw" + weaponsState.localGunSwitches + ":ooh" + weaponsState.remoteGunOutOfHandFrames
                + ":ops" + weaponsState.remoteGunOperations.Count + ":seg" + weaponsState.remoteGunOperationSegments
                + ":rst" + weaponsState.operationReplay.OperationResets + ":stale" + weaponsState.remoteGunOperationStale
                + ":rld" + weaponsState.remoteGunReloadWindows + ":empty" + weaponsState.remoteGunEmptyGuardedSamples
                + ":outline0"
                + ":sec=vis" + secondaryVisible + "/made" + weaponsState.remoteSecondaryVisualsCreated
                + ":dis" + weaponsState.remoteSecondaryVisualsDisposed + ":await" + weaponsState.remoteSecondaryAwaitingDescriptor
                + ":ret" + weaponsState.remoteSecondaryRetired + ":sw2" + weaponsState.localSecondarySwitches
                + ":smp" + weaponsState.secondaryPresenceSamples + "/" + weaponsState.remoteSecondarySamplesReceived
                + ":sfb" + weaponsState.remoteSecondarySpriteFallbacks + ":smis" + weaponsState.remoteSecondaryCollectionMismatches
                + ":smiss" + weaponsState.secondaryFooterMisses
                + " desc=ok" + weaponsState.descriptorAccepted + ":stale" + weaponsState.descriptorStale + ":hash"
                + weaponsState.descriptorHashMismatch + ":gate" + weaponsState.descriptorGated + ":req" + weaponsState.descriptorRequestsSent
                + "/" + weaponsState.descriptorRequestsAnswered + ":ref" + weaponsState.descriptorRefused
                + ":unres" + weaponsState.descriptorCollectionUnresolved + ":byhash" + weaponsState.descriptorResolvedByHash
                + ":drawnhash" + weaponsState.descriptorDrawnFromHash + ":idx" + weaponsState.collectionIndexBuilds
                + " gvfx=cap" + weaponsState.gunVfxCaptured + ":sp" + weaponsState.gunVfxSpawned + ":fin" + weaponsState.gunVfxFinalSpawned
                + ":crit" + weaponsState.gunVfxCriticalSpawned + ":rel" + weaponsState.gunVfxReloadSpawned
                + ":emp" + weaponsState.gunVfxEmptySpawned + ":ret" + weaponsState.gunVfxRetired + ":drop" + weaponsState.gunVfxDropped
                + ":over" + weaponsState.gunVfxOverCap
                // #228 reload-scene evidence (sender capture + receiver rebuild counters; the
                // pending pair shows an event still waiting for a non-fire sample).
                + " rscene=cap" + weaponsState.reloadSceneCaptured + ":coa" + weaponsState.reloadSceneCoalesced
                + ":def" + weaponsState.reloadSceneDeferred + ":pend" + weaponsState.operationReplay.PendingBits
                + ":pd" + weaponsState.reloadScenePendingDropped
                + ":recv" + weaponsState.reloadSceneRecv + ":sp" + weaponsState.reloadSceneSpawned
                + ":repl" + weaponsState.reloadSceneReplaced + ":keep" + weaponsState.reloadSceneKept
                + ":ho" + weaponsState.reloadSceneHandoff + ":noref" + weaponsState.reloadSceneNoRef
                + ":dedup" + weaponsState.reloadSceneDedup + ":drop" + weaponsState.reloadSceneDropped
                + ":ret" + weaponsState.reloadSceneRetired
                // lane #229: the LifeOrb diag rides on the same bounded report line, once.
                + ":last[" + weaponsState.descriptorLastRefusal.ToString() + "]" + weaponsState.lifeOrb.DescribeLifeOrb()
                // lane #221 charge consumer diagnostics: starts / level changes / spawns /
                // retires / N-A resources, last flags seen, and the last anchor local offset
                // (the descriptor-anchor residual for the native chargeOffset).
                + " chg=st" + weaponsState.remoteChargeStarts + ":lvl" + weaponsState.remoteChargeLevelChanges
                + ":spawn" + weaponsState.remoteChargeSpawns + ":ret" + weaponsState.remoteChargeRetires
                + ":na" + weaponsState.remoteChargeUnresolved + ":flags" + weaponsState.remoteChargeLastFlags
                + ":aoff" + weaponsState.remoteChargeLastAnchorOffset.x.ToString("F2", CultureInfo.InvariantCulture)
                + "," + weaponsState.remoteChargeLastAnchorOffset.y.ToString("F2", CultureInfo.InvariantCulture)
                + ":err" + weaponsState.remoteChargeErrors + ":last[" + weaponsState.remoteChargeLastRetire + "]";
        }
    }
}
