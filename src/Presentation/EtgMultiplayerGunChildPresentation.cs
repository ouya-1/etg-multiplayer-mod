using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    // Ticket #227: receiver-side rebuild of the three gun-attached native children that the
    // single-sprite remote gun visual (EtgMultiplayerWeapons.cs:2421-2453) never reproduced:
    //   * Tachyon 562:  GunIdleVFX.idleVFX idle animation          (decompiled/GunIdleVFX.cs:14-25)
    //   * Gunderfury 732: GunderfuryController.idleVFX tier clip   (decompiled/GunderfuryController.cs:65-113)
    //   * Planet 597:   GunParticleSystemController.TargetSystem   (decompiled/GunParticleSystemController.cs:48-77)
    // Zero wire: everything is cloned from the receiver's own native Gun template (the same
    // PickupObjectDatabase record ResolveGunVisual already uses) and driven from the footer
    // signals that are already consumed every drawn sample.  This file changes no message,
    // field or opcode; the wire revision follows src/EtgMultiplayerProtocol.cs.
    //
    // Attachment points (both are tiny hooks in EtgMultiplayerWeapons.cs, not in the offline
    // extraction surface, so tests/test_weapon_presentation.ps1 stays untouched):
    //   P1: ReplayRemoteGunVfx (Weapons.cs:3485) calls TickRemoteGunChildPresentation(slot)
    //       once per drawn sample after the peer/visual/body guards and before the lease.
    //   P2: RetireRemoteGunVfx  (Weapons.cs:4463) calls RetireRemoteGunChildPresentation(slot)
    //       first; every teardown path funnels through it (DisposeRemoteGunVisual:2455-2477).
    //
    // Frame update: the native controllers above run their own Update/LateUpdate on the local
    // machine; a clone therefore carries EtgmRemoteGunChildFollower, whose LateUpdate mirrors
    // FlipY / local-position Y sign / renderer.enabled from the receiver's remote gun sprite.
    // LateUpdate runs after the presentation layer hides the gun renderer in Update
    // (EtgMultiplayerMod.cs:4797-4807), so no additional visibility seam is needed.
    //
    // Clone pipeline (all three kinds): inactive stage -> Instantiate under the stage ->
    // strip everything except render/animator/particle components (including the native
    // SpriteAnimatorKiller on the Gunderfury idle VFX, whose deparent/despawn hooks would
    // detach or kill our clone) -> copy authored local pose -> activate -> VerifyChildParent.
    public partial class EtgMultiplayerPlugin
    {
        private const int RemoteGunChildLimit = 8;
        private const float RemoteGunChildLogSeconds = 5f;
        private const byte RemoteGunChildKindNone = 0;
        private const byte RemoteGunChildKindIdleVfx = 1;
        private const byte RemoteGunChildKindGunderfury = 2;
        private const byte RemoteGunChildKindParticles = 3;

        // One remote slot's rebuilt gun children.  The record follows the gun visual: a rebuild
        // of the visual (gun switch / body respawn) retires it and attaches fresh clones.
        private sealed class RemoteGunChildPresentation
        {
            internal int slot;
            internal GameObject anchor;
            internal ushort gunId;
            internal byte kind;
            // 模板与种类只在枪 id 变化时解析一次。`GunTemplateFor` 每次都要
            // `PickupObjectDatabase.GetById` + `GetSprite`，`RemoteGunChildKindFor` 还要三次
            // `GetComponent`；本函数是每绘制帧调用，缓存在这里就等于把整段挪到换枪时。
            internal ushort templateGunId;
            internal bool templateKnown;
            internal Gun template;
            internal GameObject root;
            internal bool stageActivated;
            internal int attachFrame;
            internal int destroyedBehaviours;
            internal GunderfuryController gunderfury;
            // Keep the authored inputs separate from the disposable clone.
            internal GunderfuryController sourceController;
            internal tk2dSpriteAnimator sourceAnimator;
            internal GameObject sourceObject;
            internal tk2dBaseSprite sourceSprite;
            internal int failedProbes;
            internal float cloneRetryAt, cloneRetryDelay;
            internal string cloneName;
            internal tk2dSpriteAnimator idleAnimator;
            internal tk2dBaseSprite idleSprite;
            internal string idleClip = "";
            internal int tier = -1;
            internal bool tierKnown;
            internal Dictionary<int, int> tierSpriteMap;
            internal int tierAmbiguous;
            internal long tierUnknown;
            internal ParticleSystem particles;
            internal ParticleSystemRenderer particleRenderer;
            internal Vector3 particleBaseLocal;
            internal bool fireEnabled;
            internal int fireMin;
            internal int fireMax;
            internal bool reloadEnabled;
            internal int reloadMin;
            internal int reloadMax;
            internal ushort lastFireOperationId;
            internal byte lastFireFlags;
            internal uint lastFireOverrideAddress;
            internal ushort lastReloadOperationId;
            internal long ticks;
            internal long fires;
            internal long reloads;
            internal long emits;
            internal long failures;
            internal float logAt;
        }

        private readonly Dictionary<int, RemoteGunChildPresentation> remoteGunChildPresentations =
            new Dictionary<int, RemoteGunChildPresentation>();

        private sealed class GunChildPresentationTailState
        {
            internal readonly List<int> scratchGunChildSlots = new List<int>();
            internal long remoteGunChildFires;
            internal long remoteGunChildReloads;
            internal long remoteGunChildEmits;
        }
        private readonly GunChildPresentationTailState gunChildTail = new GunChildPresentationTailState();

        private long remoteGunChildAttached;
        private long remoteGunChildRetired;
        private long remoteGunChildIneligible;
        private long remoteGunChildFailures;
        private long remoteGunChildTicks;

        private void TickRemoteGunChildPresentation(int slot)
        {
            try
            {
                if (!sessionStarted) return;
                if (weaponsState.remoteGunVisuals.Count == 0 && remoteGunChildPresentations.Count > 0)
                {
                    RetireAllRemoteGunChildPresentations("visuals-gone");
                    return;
                }
                Peer peer = WeaponOwnerForSlot(slot);
                if (peer == null) { RetireRemoteGunChildPresentation(slot); return; }
                RemoteGunVisual visual;
                if (!weaponsState.remoteGunVisuals.TryGetValue(slot, out visual)
                    || visual.go == null || visual.body == null)
                {
                    RetireRemoteGunChildPresentation(slot);
                    return;
                }
                // Same "no gun in hand" surface the other gun consumers use (Weapons.cs:1759-1761).
                if (peer.remoteGunId == NoRemoteGun
                    || (peer.remoteGunState & (16 | 32)) != 0
                    || peer.remotePhase == PhaseThrownOut)
                {
                    RetireRemoteGunChildPresentation(slot);
                    return;
                }
                RemoteGunChildPresentation record;
                remoteGunChildPresentations.TryGetValue(slot, out record);
                if (record != null && record.kind == RemoteGunChildKindGunderfury
                    && record.root == null && record.failures != 0 && record.template != null
                    && record.gunId == peer.remoteGunId && record.anchor == visual.go
                    && GunderfuryAttachmentUnchanged(record, peer))
                {
                    // Missing authored input waits for repair. A failed clone of
                    // valid input gets another chance even with identical assets.
                    if (record.cloneRetryDelay <= 0f || Time.unscaledTime < record.cloneRetryAt) return;
                    AttachRemoteGunChild(peer, visual, record.template, record);
                    if (record.root == null) return;
                }
                Gun template;
                byte kind;
                if (record != null && record.templateKnown && record.templateGunId == peer.remoteGunId
                    && record.template != null
                    && (record.kind != RemoteGunChildKindGunderfury || record.gunderfury != null))
                {
                    template = record.template;
                    kind = record.kind;
                }
                else
                {
                    template = GunTemplateFor(peer);
                    if (template == null)
                    {
                        remoteGunChildIneligible++;
                        RetireRemoteGunChildPresentation(slot);
                        return;
                    }
                    bool classified;
                    kind = RemoteGunChildKindFor(template, out classified);
                    if (kind == RemoteGunChildKindNone)
                    {
                        remoteGunChildIneligible++;
                        RetireRemoteGunChildPresentation(slot);
                        if (classified)
                        {
                            record = RemoteGunChildRecord(slot);
                            if (record != null)
                            {
                                record.templateGunId = peer.remoteGunId;
                                record.templateKnown = true;
                                record.template = template;
                                record.kind = kind;
                            }
                        }
                        return;
                    }
                }
                if (kind == RemoteGunChildKindNone) return;
                bool rebuild = record == null || record.anchor != visual.go
                    || record.gunId != peer.remoteGunId || record.kind != kind || record.template != template
                    || (kind == RemoteGunChildKindGunderfury && record.gunderfury == null);
                if (rebuild)
                {
                    RetireRemoteGunChildPresentation(slot);
                    record = RemoteGunChildRecord(slot);
                    if (record == null) return;
                    record.anchor = visual.go;
                    record.gunId = peer.remoteGunId;
                    record.kind = kind;
                    record.templateGunId = peer.remoteGunId;
                    record.templateKnown = true;
                    record.template = template;
                    AttachRemoteGunChild(peer, visual, template, record);
                }
                if (record == null || record.root == null) return;
                EnsureRemoteGunChildActivated(record, visual);
                if (record.root == null || !record.stageActivated) return;
                if (record.kind == RemoteGunChildKindIdleVfx) TickRemoteGunChildIdleVfx(record);
                else if (record.kind == RemoteGunChildKindGunderfury) TickRemoteGunChildGunderfury(record, template, visual);
                else if (record.kind == RemoteGunChildKindParticles) TickRemoteGunChildParticles(record, peer);
                record.ticks++;
                remoteGunChildTicks++;
            }
            catch (Exception e) { LogGunVfxFailure("child", e); }
        }

        private bool GunderfuryAttachmentUnchanged(RemoteGunChildPresentation record, Peer peer)
        {
            // Source repair is visible even on a live controller. Revalidate the more
            // expensive catalog/component identities periodically, without cloning.
            GunderfuryController controller = record.sourceController;
            tk2dSpriteAnimator source = controller != null ? controller.idleVFX : null;
            if (controller != null && (source != record.sourceAnimator
                || (source != null && source.gameObject != record.sourceObject)))
                return false;
            // Never retry against a stale template merely because its periodic
            // identity probe would have fallen a few ticks after the deadline.
            bool retryDue = record.cloneRetryDelay > 0f && Time.unscaledTime >= record.cloneRetryAt;
            if (++record.failedProbes < 32 && !retryDue) return true;
            record.failedProbes = 0;
            if (GunTemplateFor(peer) != record.template) return false;
            GunderfuryController current = record.template.GetComponent<GunderfuryController>();
            return current == null || (current == controller
                && (source == null || source.gameObject == null || source.sprite == record.sourceSprite));
        }

        private static byte RemoteGunChildKindFor(Gun template, out bool classified)
        {
            classified = false;
            if (template == null) return RemoteGunChildKindNone;
            try
            {
                if (template.GetComponent<GunIdleVFX>() != null) return RemoteGunChildKindIdleVfx;
                if (template.GetComponent<GunderfuryController>() != null) return RemoteGunChildKindGunderfury;
                if (template.GetComponent<GunParticleSystemController>() != null) return RemoteGunChildKindParticles;
                classified = true;
            }
            catch (Exception) { }
            return RemoteGunChildKindNone;
        }

        private RemoteGunChildPresentation RemoteGunChildRecord(int slot)
        {
            RemoteGunChildPresentation record;
            if (remoteGunChildPresentations.TryGetValue(slot, out record) && record != null) return record;
            if (remoteGunChildPresentations.Count >= RemoteGunChildLimit)
            {
                int victim = -1;
                foreach (KeyValuePair<int, RemoteGunChildPresentation> pair in remoteGunChildPresentations)
                {
                    if (!weaponsState.remoteGunVisuals.ContainsKey(pair.Key)) { victim = pair.Key; break; }
                }
                if (victim < 0)
                {
                    foreach (KeyValuePair<int, RemoteGunChildPresentation> pair in remoteGunChildPresentations)
                    {
                        victim = pair.Key;
                        break;
                    }
                }
                if (victim < 0) return null;
                RetireRemoteGunChildPresentation(victim);
            }
            record = new RemoteGunChildPresentation();
            record.slot = slot;
            remoteGunChildPresentations[slot] = record;
            return record;
        }

        private void AttachRemoteGunChild(Peer peer, RemoteGunVisual visual, Gun template, RemoteGunChildPresentation record)
        {
            record.attachFrame = Time.frameCount;
            record.stageActivated = false;
            try
            {
                if (record.kind == RemoteGunChildKindIdleVfx || record.kind == RemoteGunChildKindGunderfury)
                    AttachRemoteGunChildIdle(record, visual, template);
                else if (record.kind == RemoteGunChildKindParticles)
                    AttachRemoteGunChildParticles(record, peer, visual, template);
            }
            catch (Exception)
            {
                remoteGunChildFailures++;
                record.failures++;
                RetireRemoteGunChildRecord(record, "attach-failed");
            }
            if (record.kind != RemoteGunChildKindGunderfury) return;
            if (record.root != null || record.sourceObject == null || record.sourceSprite == null)
            {
                record.cloneRetryDelay = record.cloneRetryAt = 0f;
                return;
            }
            record.cloneRetryDelay = record.cloneRetryDelay == 0f ? 0.25f : Math.Min(4f, record.cloneRetryDelay * 2f);
            record.cloneRetryAt = Time.unscaledTime + record.cloneRetryDelay;
        }

        private void AttachRemoteGunChildIdle(RemoteGunChildPresentation record, RemoteGunVisual visual, Gun template)
        {
            tk2dSpriteAnimator source = null;
            GunderfuryController controller = null;
            try
            {
                if (record.kind == RemoteGunChildKindGunderfury)
                {
                    controller = template.GetComponent<GunderfuryController>();
                    if (controller != null) source = controller.idleVFX;
                    record.sourceController = controller;
                    record.sourceAnimator = source;
                    record.sourceObject = source != null ? source.gameObject : null;
                    record.sourceSprite = record.sourceObject != null ? source.sprite : null;
                }
                else
                {
                    GunIdleVFX idle = template.GetComponent<GunIdleVFX>();
                    if (idle != null) source = idle.idleVFX;
                }
            }
            catch (Exception) { source = null; }
            if (source == null || source.gameObject == null)
            {
                remoteGunChildIneligible++;
                record.failures++;
                RetireRemoteGunChildRecord(record, "idle-source-missing");
                return;
            }
            GameObject root;
            int destroyed;
            if (record.cloneName == null) record.cloneName = "EtgmRemoteGunChild_" + record.slot;
            if (!TryCreateRenderOnlyChild(source.gameObject, visual.go.transform,
                    record.cloneName, out root, out destroyed))
            {
                remoteGunChildFailures++;
                record.failures++;
                RetireRemoteGunChildRecord(record, "idle-clone-failed");
                return;
            }
            record.root = root;
            record.destroyedBehaviours = destroyed;
            record.idleAnimator = root.GetComponentInChildren<tk2dSpriteAnimator>(true);
            record.idleSprite = record.idleAnimator != null ? record.idleAnimator.sprite : null;
            if (record.idleSprite == null) record.idleSprite = root.GetComponentInChildren<tk2dBaseSprite>(true);
            if (record.idleAnimator == null || record.idleSprite == null)
            {
                remoteGunChildFailures++;
                record.failures++;
                RetireRemoteGunChildRecord(record, "idle-clone-incomplete");
                return;
            }
            EtgmRemoteGunChildFollower follower = root.AddComponent<EtgmRemoteGunChildFollower>();
            follower.gunSprite = visual.sprite;
            follower.gunRenderer = visual.sprite != null ? visual.sprite.renderer : null;
            follower.idleRenderer = record.idleSprite.renderer;
            follower.idleAnimator = record.idleAnimator;
            follower.idleSprite = record.idleSprite;
            follower.idleTransform = root.transform;
            follower.mode = record.kind == RemoteGunChildKindGunderfury
                ? EtgmRemoteGunChildFollower.ModeFlipOnly
                : EtgmRemoteGunChildFollower.ModeIdleVfx;
            if (controller != null)
            {
                record.gunderfury = controller;
                // Data-driven tier table: form gun ids come from the controller, frame sprite ids
                // from the shared form animation clips.  No sprite-id constants are hard-coded.
                record.tierSpriteMap = BuildGunderfuryTierSpriteMap(controller, template, record);
            }
            remoteGunChildAttached++;
            LogRemoteGunChild(record, "attached");
        }

        private void AttachRemoteGunChildParticles(RemoteGunChildPresentation record, Peer peer,
            RemoteGunVisual visual, Gun template)
        {
            GunParticleSystemController controller = null;
            try { controller = template.GetComponent<GunParticleSystemController>(); }
            catch (Exception) { controller = null; }
            if (controller == null || controller.TargetSystem == null)
            {
                remoteGunChildIneligible++;
                record.failures++;
                RetireRemoteGunChildRecord(record, "planet-source-missing");
                return;
            }
            GameObject root;
            int destroyed;
            if (!TryCreateRenderOnlyChild(controller.TargetSystem.gameObject, visual.go.transform,
                    "EtgmRemoteGunChild_" + record.slot, out root, out destroyed))
            {
                remoteGunChildFailures++;
                record.failures++;
                RetireRemoteGunChildRecord(record, "planet-clone-failed");
                return;
            }
            record.root = root;
            record.destroyedBehaviours = destroyed;
            record.particles = root.GetComponentInChildren<ParticleSystem>(true);
            record.particleRenderer = root.GetComponentInChildren<ParticleSystemRenderer>(true);
            record.particleBaseLocal = controller.TargetSystem.transform.localPosition;
            record.fireEnabled = controller.DoesParticlesOnFire;
            record.fireMin = controller.MinParticlesOnFire;
            record.fireMax = controller.MaxParticlesOnFire;
            record.reloadEnabled = controller.DoesParticlesOnReload;
            record.reloadMin = controller.MinParticlesOnReload;
            record.reloadMax = controller.MaxParticlesOnReload;
            // Baseline tokens: an event that predates the clone must not be replayed on attach.
            byte flags = peer.remoteOperationFlags;
            record.lastFireOperationId = peer.remoteOperationId;
            record.lastFireFlags = (byte)(flags & (FlagFireCaptured | FlagFinalPool
                | FlagCriticalPool | FlagShotCountMask));
            record.lastFireOverrideAddress = peer.remoteMuzzleOverrideAddress;
            record.lastReloadOperationId = peer.remotePhase == PhaseReload
                ? peer.remoteOperationId : (ushort)0;
            if (record.particles == null)
            {
                remoteGunChildFailures++;
                record.failures++;
                RetireRemoteGunChildRecord(record, "planet-clone-incomplete");
                return;
            }
            EtgmRemoteGunChildFollower follower = root.AddComponent<EtgmRemoteGunChildFollower>();
            follower.gunSprite = visual.sprite;
            follower.gunRenderer = visual.sprite != null ? visual.sprite.renderer : null;
            follower.mode = EtgmRemoteGunChildFollower.ModeParticles;
            follower.particles = record.particles;
            follower.particleRenderer = record.particleRenderer;
            follower.particleTransform = root.transform;
            follower.particleBaseLocal = record.particleBaseLocal;
            remoteGunChildAttached++;
            LogRemoteGunChild(record, "attached");
        }

        private void EnsureRemoteGunChildActivated(RemoteGunChildPresentation record, RemoteGunVisual visual)
        {
            if (record.root == null) return;
            if (!record.stageActivated)
            {
                // Destroy(collected non-render components) is deferred to the end of the frame;
                // activate one frame later so the stripped native behaviours never run (the same
                // two-stage activation the reload-scene clone uses, Weapons.cs:4246-4262).
                if (record.destroyedBehaviours > 0 && Time.frameCount == record.attachFrame) return;
                try
                {
                    record.root.SetActive(true);
                    record.stageActivated = true;
                }
                catch (Exception)
                {
                    remoteGunChildFailures++;
                    record.failures++;
                    return;
                }
                if (!VerifyRemoteGunChildParent(record, visual, true)) return;
                return;
            }
            VerifyRemoteGunChildParent(record, visual, false);
        }

        private bool VerifyRemoteGunChildParent(RemoteGunChildPresentation record, RemoteGunVisual visual, bool initial)
        {
            if (record == null || record.root == null) return false;
            if (visual.go == null) return false;
            Transform parent = visual.go.transform;
            if (record.root.transform.parent == parent) return true;
            // A wild reparent/deparent means the native authoring behaviour changed the clone's
            // parent (Gunderfury SpriteAnimatorKiller is stripped for this reason, but keep the
            // assertion as the native-probe backstop).
            record.failures++;
            remoteGunChildFailures++;
            LogRemoteGunChild(record, initial ? "parent-drift-at-activate" : "parent-drift");
            if (initial)
            {
                RetireRemoteGunChildRecord(record, "parent-drift");
                return false;
            }
            try { record.root.transform.parent = parent; }
            catch (Exception) { RetireRemoteGunChildRecord(record, "parent-repair-failed"); return false; }
            return true;
        }

        private void TickRemoteGunChildIdleVfx(RemoteGunChildPresentation record)
        {
            if (record.root == null || record.idleAnimator == null) return;
            try
            {
                if (!record.root.activeSelf) record.root.SetActive(true);
                if (!record.idleAnimator.enabled) record.idleAnimator.enabled = true;
                if (!record.idleAnimator.IsPlaying(record.idleAnimator.DefaultClip))
                    record.idleAnimator.Play();
            }
            catch (Exception)
            {
                remoteGunChildFailures++;
                record.failures++;
            }
        }

        private void TickRemoteGunChildGunderfury(RemoteGunChildPresentation record, Gun template, RemoteGunVisual visual)
        {
            if (record.root == null || record.idleAnimator == null) return;
            GunderfuryController controller = record.gunderfury;
            if (controller == null) return;
            if (record.tierSpriteMap == null)
                record.tierSpriteMap = BuildGunderfuryTierSpriteMap(controller, template, record);
            int tier = -1;
            bool resolved = record.tierSpriteMap != null
                && record.tierSpriteMap.TryGetValue(visual.spriteId, out tier);
            if (!resolved)
            {
                // Unknown/unmapped frame: keep the last tier (plan §2.4 step 4) and count it.
                record.tierUnknown++;
                if (record.tierUnknown == 1 || record.tierUnknown % 120 == 0)
                    LogRemoteGunChild(record, "tier-unresolved");
                if (!record.tierKnown)
                {
                    try { if (record.root.activeSelf) record.root.SetActive(false); }
                    catch (Exception) { remoteGunChildFailures++; }
                    return;
                }
                tier = record.tier;
            }
            else
            {
                if (!record.tierKnown || record.tier != tier)
                {
                    record.tier = tier;
                    record.tierKnown = true;
                }
            }
            ApplyGunderfuryTier(record, controller, tier);
        }

        private void ApplyGunderfuryTier(RemoteGunChildPresentation record, GunderfuryController controller, int tier)
        {
            if (controller == null || controller.tiers == null) return;
            if (tier < 0 || tier >= controller.tiers.Count) return;
            GunderfuryTier entry = controller.tiers[tier];
            string clip = entry != null && entry.IdleVFX != null ? entry.IdleVFX : "";
            // F-1 (momus evidence review; plan §2.4 step 5): an empty IdleVFX always means the
            // native child stays hidden (tiers 0..2 = LV10/20/30).  The corrective hide runs
            // every sample before the "same clip" fast path, because the clone root may already
            // have been activated by the create pipeline.
            if (clip.Length == 0)
            {
                bool changed = clip != record.idleClip;
                if (changed) record.idleClip = clip;
                try { if (record.root != null && record.root.activeSelf) record.root.SetActive(false); }
                catch (Exception) { remoteGunChildFailures++; }
                if (changed && verboseLogs) LogRemoteGunChild(record, "tier" + tier + "-no-idlevfx");
                return;
            }
            try
            {
                // Check the live values too: animation completion or an external hide
                // must be repaired even if the tier and clip name have not changed.
                if (clip != record.idleClip)
                {
                    if (record.idleAnimator.GetClipByName(clip) == null)
                    {
                        if (record.root.activeSelf) record.root.SetActive(false);
                        record.failures++;
                        remoteGunChildFailures++;
                        if (verboseLogs) LogRemoteGunChild(record, "tier" + tier + "-clip-missing");
                        return;
                    }
                    record.idleClip = clip;
                }
                if (!record.root.activeSelf) record.root.SetActive(true);
                if (!record.idleAnimator.enabled) record.idleAnimator.enabled = true;
                if (!record.idleAnimator.IsPlaying(clip)) record.idleAnimator.Play(clip);
            }
            catch (Exception)
            {
                remoteGunChildFailures++;
                record.failures++;
                if (verboseLogs) LogRemoteGunChild(record, "tier" + tier + "-play-failed");
            }
        }

        private Dictionary<int, int> BuildGunderfuryTierSpriteMap(GunderfuryController controller,
            Gun template, RemoteGunChildPresentation record)
        {
            Dictionary<int, int> map = new Dictionary<int, int>();
            if (controller == null || controller.tiers == null || template == null) return map;
            tk2dSpriteAnimation library = null;
            tk2dSpriteCollectionData collection = null;
            try
            {
                if (template.spriteAnimator != null) library = template.spriteAnimator.Library;
                if (template.sprite != null) collection = template.sprite.Collection;
            }
            catch (Exception) { }
            for (int i = 0; i < controller.tiers.Count; i++)
            {
                GunderfuryTier tier = controller.tiers[i];
                Gun form = null;
                try { if (tier != null) form = PickupObjectDatabase.GetById(tier.GunID) as Gun; }
                catch (Exception) { form = null; }
                if (form == null) continue;
                tk2dSpriteAnimator formAnimator = null;
                try { formAnimator = form.spriteAnimator; }
                catch (Exception) { formAnimator = null; }
                AddGunderfuryTierClipFrames(map, library, formAnimator, collection, form.idleAnimation, i, record);
                AddGunderfuryTierClipFrames(map, library, formAnimator, collection, form.shootAnimation, i, record);
                AddGunderfuryTierClipFrames(map, library, formAnimator, collection, form.reloadAnimation, i, record);
                AddGunderfuryTierClipFrames(map, library, formAnimator, collection, form.emptyReloadAnimation, i, record);
                AddGunderfuryTierClipFrames(map, library, formAnimator, collection, form.finalShootAnimation, i, record);
                AddGunderfuryTierClipFrames(map, library, formAnimator, collection, form.chargeAnimation, i, record);
                AddGunderfuryTierClipFrames(map, library, formAnimator, collection, form.dischargeAnimation, i, record);
                AddGunderfuryTierClipFrames(map, library, formAnimator, collection, form.emptyAnimation, i, record);
                AddGunderfuryTierClipFrames(map, library, formAnimator, collection, form.introAnimation, i, record);
                AddGunderfuryTierClipFrames(map, library, formAnimator, collection, form.dodgeAnimation, i, record);
                AddGunderfuryTierClipFrames(map, library, formAnimator, collection, form.criticalFireAnimation, i, record);
                AddGunderfuryTierClipFrames(map, library, formAnimator, collection, form.outOfAmmoAnimation, i, record);
                AddGunderfuryTierClipFrames(map, library, formAnimator, collection, form.enemyPreFireAnimation, i, record);
                AddGunderfuryTierClipFrames(map, library, formAnimator, collection, form.alternateIdleAnimation, i, record);
                AddGunderfuryTierClipFrames(map, library, formAnimator, collection, form.alternateShootAnimation, i, record);
                AddGunderfuryTierClipFrames(map, library, formAnimator, collection, form.alternateReloadAnimation, i, record);
            }
            return map;
        }

        private static void AddGunderfuryTierClipFrames(Dictionary<int, int> map,
            tk2dSpriteAnimation library, tk2dSpriteAnimator formAnimator,
            tk2dSpriteCollectionData collection, string clipName, int tier,
            RemoteGunChildPresentation record)
        {
            if (map == null || string.IsNullOrEmpty(clipName)) return;
            tk2dSpriteAnimationClip clip = null;
            try
            {
                if (library != null) clip = library.GetClipByName(clipName);
                if (clip == null && formAnimator != null) clip = formAnimator.GetClipByName(clipName);
            }
            catch (Exception) { clip = null; }
            if (clip == null || clip.frames == null) return;
            for (int i = 0; i < clip.frames.Length; i++)
            {
                tk2dSpriteAnimationFrame frame = clip.frames[i];
                if (frame == null || frame.spriteId < 0 || frame.spriteId > 65535) continue;
                if (collection != null && frame.spriteCollection != null
                    && !object.ReferenceEquals(frame.spriteCollection, collection)) continue;
                int existing;
                if (map.TryGetValue(frame.spriteId, out existing))
                {
                    if (existing != tier && record != null) record.tierAmbiguous++;
                    continue;
                }
                map[frame.spriteId] = tier;
            }
        }

        private void TickRemoteGunChildParticles(RemoteGunChildPresentation record, Peer peer)
        {
            if (record.root == null || record.particles == null) return;
            try
            {
                if (!record.root.activeSelf) record.root.SetActive(true);
                if (!record.particles.isPlaying) record.particles.Play();
            }
            catch (Exception)
            {
                remoteGunChildFailures++;
                record.failures++;
                return;
            }
            bool allows = PlanetQualityAllows();
            byte flags = peer.remoteOperationFlags;
            byte fireFlags = (byte)(flags & (FlagFireCaptured | FlagFinalPool
                | FlagCriticalPool | FlagShotCountMask));
            if ((flags & FlagFireCaptured) != 0
                && (peer.remoteOperationId != record.lastFireOperationId
                    || fireFlags != record.lastFireFlags
                    || peer.remoteMuzzleOverrideAddress != record.lastFireOverrideAddress))
            {
                record.lastFireOperationId = peer.remoteOperationId;
                record.lastFireFlags = fireFlags;
                record.lastFireOverrideAddress = peer.remoteMuzzleOverrideAddress;
                if (record.fireEnabled && allows)
                {
                    int shots = ((flags & FlagShotCountMask) >> 6) + 1;
                    if (shots < 1) shots = 1;
                    if (shots > GunVfxEventsPerSample) shots = GunVfxEventsPerSample;
                    for (int i = 0; i < shots; i++)
                    {
                        EmitPlanetParticles(record, record.fireMin, record.fireMax);
                        record.fires++;
                        gunChildTail.remoteGunChildFires++;
                    }
                }
            }
            if (peer.remotePhase == PhaseReload && peer.remoteOperationId != 0
                && peer.remoteOperationId != record.lastReloadOperationId)
            {
                record.lastReloadOperationId = peer.remoteOperationId;
                if (record.reloadEnabled && allows)
                {
                    EmitPlanetParticles(record, record.reloadMin, record.reloadMax);
                    record.reloads++;
                    gunChildTail.remoteGunChildReloads++;
                }
            }
        }

        private void EmitPlanetParticles(RemoteGunChildPresentation record, int min, int max)
        {
            if (record == null || record.particles == null) return;
            try
            {
                // decompiled/GunParticleSystemController.cs:63-77: Random.Range(min, max + 1).
                int count = UnityEngine.Random.Range(min, max + 1);
                if (count <= 0) return;
                record.particles.Emit(count);
                record.emits += count;
                gunChildTail.remoteGunChildEmits += count;
            }
            catch (Exception)
            {
                remoteGunChildFailures++;
                record.failures++;
            }
        }

        private static bool PlanetQualityAllows()
        {
            // Same local-machine gate as the native controller (GunParticleSystemController.cs:65/:73):
            // quality is a local visual option and is not carried across the wire.
            try
            {
                if (GameManager.Options == null) return false;
                GameOptions.GenericHighMedLowOption quality = GameManager.Options.ShaderQuality;
                return quality == GameOptions.GenericHighMedLowOption.HIGH
                    || quality == GameOptions.GenericHighMedLowOption.MEDIUM;
            }
            catch (Exception) { return false; }
        }

        private void RetireRemoteGunChildPresentation(int slot)
        {
            RemoteGunChildPresentation record;
            if (!remoteGunChildPresentations.TryGetValue(slot, out record)) return;
            remoteGunChildPresentations.Remove(slot);
            RetireRemoteGunChildRecord(record, "retired");
        }

        private void RetireRemoteGunChildRecord(RemoteGunChildPresentation record, string reason)
        {
            if (record == null) return;
            if (record.root != null)
            {
                try { UnityEngine.Object.Destroy(record.root); }
                catch (Exception) { }
            }
            record.root = null;
            record.stageActivated = false;
            record.idleAnimator = null;
            record.gunderfury = null;
            record.idleSprite = null;
            record.particles = null;
            record.particleRenderer = null;
            record.tierSpriteMap = null;
            remoteGunChildRetired++;
            LogRemoteGunChild(record, reason);
        }

        private void RetireAllRemoteGunChildPresentations(string reason)
        {
            if (remoteGunChildPresentations.Count == 0) return;
            gunChildTail.scratchGunChildSlots.Clear();
            foreach (KeyValuePair<int, RemoteGunChildPresentation> pair in remoteGunChildPresentations)
                gunChildTail.scratchGunChildSlots.Add(pair.Key);
            for (int i = 0; i < gunChildTail.scratchGunChildSlots.Count; i++)
                RetireRemoteGunChildPresentation(gunChildTail.scratchGunChildSlots[i]);
            if (verboseLogs) LogBoth("REMOTE-GUN-CHILD retire-all " + reason);
        }

        // Inactive stage -> clone -> strip non-render components -> authored local pose copied to
        // the stage (the clone itself is reset to identity).  Activation is deferred by the
        // caller when a component had to be destroyed.
        private bool TryCreateRenderOnlyChild(GameObject source, Transform parent, string name,
            out GameObject stage, out int destroyed)
        {
            stage = null;
            destroyed = 0;
            if (source == null || parent == null) return false;
            GameObject created = null;
            try
            {
                Transform sourceTransform = source.transform;
                created = new GameObject(name);
                created.transform.parent = parent;
                created.transform.localPosition = sourceTransform.localPosition;
                created.transform.localRotation = sourceTransform.localRotation;
                created.transform.localScale = sourceTransform.localScale;
                created.SetActive(false);
                GameObject clone = UnityEngine.Object.Instantiate(source, created.transform) as GameObject;
                if (clone == null)
                {
                    UnityEngine.Object.Destroy(created);
                    return false;
                }
                clone.name = name;
                clone.transform.localPosition = Vector3.zero;
                clone.transform.localRotation = Quaternion.identity;
                clone.transform.localScale = Vector3.one;
                destroyed = StripNativeKillerComponents(clone);
                stage = created;
                return true;
            }
            catch (Exception)
            {
                if (created != null)
                {
                    try { UnityEngine.Object.Destroy(created); }
                    catch (Exception) { }
                }
                stage = null;
                return false;
            }
        }

        // Only visual components survive: gameplay/authoring behaviours (notably
        // SpriteAnimatorKiller on the Gunderfury idle VFX: its deparentOnStart reparents to
        // SpawnManager.VFX and its completion handler would despawn our clone) are disabled and
        // destroyed.  Mirrors the reload-scene keep list (EtgMultiplayerWeapons.cs:4264-4301).
        private static int StripNativeKillerComponents(GameObject root)
        {
            if (root == null) return 0;
            int destroyed = 0;
            Component[] components = root.GetComponentsInChildren<Component>(true);
            for (int i = 0; i < components.Length; i++)
            {
                Component component = components[i];
                if (component == null || RenderOnlyChildComponentKept(component)) continue;
                try
                {
                    Behaviour behaviour = component as Behaviour;
                    if (behaviour != null) behaviour.enabled = false;
                    UnityEngine.Object.Destroy(component);
                    destroyed++;
                }
                catch (Exception) { }
            }
            return destroyed;
        }

        private static bool RenderOnlyChildComponentKept(Component component)
        {
            if (component == null) return false;
            if (component is Transform) return true;
            if (component is Renderer) return true;
            if (component is MeshFilter) return true;
            if (component is ParticleSystem) return true;
            if (component is tk2dSpriteAnimator) return true;
            if (component is tk2dBaseSprite) return true;
            if (component is tk2dSpriteAttachPoint) return true;
            return false;
        }

        private string DescribeRemoteGunChild(int slot)
        {
            RemoteGunChildPresentation record;
            if (!remoteGunChildPresentations.TryGetValue(slot, out record) || record == null)
                return "child=none";
            return "child=k" + record.kind + ":gun" + record.gunId
                + ":stage" + (record.stageActivated ? 1 : 0)
                + ":vis" + (record.root != null && record.root.activeSelf ? 1 : 0)
                + ":tier" + (record.tierKnown ? record.tier.ToString() : "-")
                + ":clip" + (string.IsNullOrEmpty(record.idleClip) ? "-" : record.idleClip)
                + ":tk" + record.ticks + ":unk" + record.tierUnknown + ":amb" + record.tierAmbiguous
                + ":fire" + record.fires + ":rel" + record.reloads + ":emit" + record.emits
                + ":fail" + record.failures;
        }

        private void LogRemoteGunChild(RemoteGunChildPresentation record, string reason)
        {
            if (record == null || !verboseLogs) return;
            try
            {
                float now = Time.unscaledTime;
                if (record.logAt > 0f && now - record.logAt < RemoteGunChildLogSeconds) return;
                record.logAt = now;
                LogBoth("REMOTE-GUN-CHILD slot" + record.slot + " " + reason + " "
                    + DescribeRemoteGunChild(record.slot));
            }
            catch (Exception) { }
        }
    }

    // Per-frame follower for the three cloned child kinds.  It only mirrors what the native
    // controllers do in Update/LateUpdate against the receiver's own remote gun sprite; the
    // sample tick in EtgMultiplayerPlugin owns creation/retirement and Gunderfury tier/clip
    // selection (GunderfuryController.cs:108-112, GunIdleVFX.cs:14-25,
    // GunParticleSystemController.cs:48-60).
    internal sealed class EtgmRemoteGunChildFollower : MonoBehaviour
    {
        internal const byte ModeIdleVfx = 1;
        internal const byte ModeFlipOnly = 2;
        internal const byte ModeParticles = 3;

        internal tk2dBaseSprite gunSprite;
        internal Renderer gunRenderer, idleRenderer;
        internal byte mode;
        internal tk2dSpriteAnimator idleAnimator;
        internal tk2dBaseSprite idleSprite;
        internal Transform idleTransform;
        internal ParticleSystem particles;
        internal ParticleSystemRenderer particleRenderer;
        internal Transform particleTransform;
        internal Vector3 particleBaseLocal;

        private void LateUpdate()
        {
            try
            {
                if (gunSprite == null || gunRenderer == null) return;
                bool visible = gunRenderer.enabled;
                bool flip = gunSprite.FlipY;
                if ((mode == ModeIdleVfx || mode == ModeFlipOnly) && idleSprite != null)
                {
                    if (idleSprite.FlipY != flip) idleSprite.FlipY = flip;
                    if (mode == ModeIdleVfx && idleTransform != null)
                    {
                        Vector3 local = idleTransform.localPosition;
                        float y = Mathf.Abs(local.y) * (flip ? -1f : 1f);
                        if (local.y != y)
                        {
                            local.y = y;
                            idleTransform.localPosition = local;
                        }
                    }
                    if (idleRenderer != null && idleRenderer.enabled != visible) idleRenderer.enabled = visible;
                }
                else if (mode == ModeParticles && particleTransform != null)
                {
                    Vector3 local = particleBaseLocal;
                    if (flip) local.y = -local.y;
                    Vector3 current = particleTransform.localPosition;
                    if (current.x != local.x || current.y != local.y || current.z != local.z)
                        particleTransform.localPosition = local;
                    if (particleRenderer != null && particleRenderer.enabled != visible) particleRenderer.enabled = visible;
                }
            }
            catch (Exception) { }
        }
    }
}
