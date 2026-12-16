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
    public partial class EtgMultiplayerPlugin
    {
        internal sealed class RemoteLifeOrbState
        {
            public bool level;
            public GameObject overhead;
            public tk2dBaseSprite overheadSprite;
            public Transform barrelAnchor;
            public long samples;
            public long shown;
            public long released;
            public long retired;
            public long missed;
        }

        private LifeOrbGunModifier LifeOrbTemplateFor(Peer peer)
        {
            Gun template = GunTemplateFor(peer);
            if (template == null) return null;
            try { return template.GetComponent<LifeOrbGunModifier>(); }
            catch (Exception) { return null; }
        }

        private RemoteLifeOrbState LifeOrbStateFor(int slot)
        {
            RemoteLifeOrbState state;
            if (weaponsState.remoteLifeOrbStates.TryGetValue(slot, out state) && state != null) return state;
            if (weaponsState.remoteLifeOrbStates.Count > MaxPeers)
            {
                List<int> stale = new List<int>(weaponsState.remoteLifeOrbStates.Keys);
                for (int i = 0; i < stale.Count; i++)
                {
                    RemoteLifeOrbState old;
                    if (!weaponsState.remoteLifeOrbStates.TryGetValue(stale[i], out old)) continue;
                    RetireLifeOrbState(old);
                    weaponsState.remoteLifeOrbStates.Remove(stale[i]);
                }
            }
            state = new RemoteLifeOrbState();
            weaponsState.remoteLifeOrbStates[slot] = state;
            return state;
        }

        // Local reconstruction of the two Life Orb effects: the template gun of the same id owns the
        // same modifier and therefore the same OverheadVFX/OnBurstGunVFX prefab references (no name
        // is hardcoded), exactly like #217 rebuilds the gun's own muzzle/reload pools.
        private void ReplayRemoteLifeOrb(int slot, Peer peer, RemoteGunVisual visual)
        {
            if (peer == null || peer.remoteGunId != LifeOrbGunId || visual.go == null || visual.body == null) return;
            RemoteLifeOrbState state = LifeOrbStateFor(slot);
            bool level = (peer.remoteGunState & LifeOrbSoulStateBit) != 0;
            bool release = peer.remotePhase != PhaseFire && (peer.remoteOperationFlags & FlagFireCaptured) == 0
                && (peer.remoteOperationFlags & FlagLifeOrbRelease) != 0 && peer.poseGate.Watermark.HasPoseSeq
                && (!peer.hasLifeOrbReleasePose || peer.lastLifeOrbReleasePose != peer.poseGate.Watermark.PoseSeq);
            state.samples++;
            weaponsState.lifeOrbSamples++;
            if (release)
            {
                peer.hasLifeOrbReleasePose = true;
                peer.lastLifeOrbReleasePose = peer.poseGate.Watermark.PoseSeq;
                ReleaseRemoteLifeOrb(slot, peer, visual, state);
            }
            if (level && state.overhead == null)
                ShowRemoteLifeOrb(slot, peer, visual, state);
            else if (!level && state.overhead != null)
            {
                RetireLifeOrbOverhead(state);
                LogLifeOrb("retire", slot, state);
            }
            state.level = level;
        }

        private void ShowRemoteLifeOrb(int slot, Peer peer, RemoteGunVisual visual, RemoteLifeOrbState state)
        {
            LifeOrbGunModifier modifier = LifeOrbTemplateFor(peer);
            if (modifier == null || modifier.OverheadVFX == null)
            {
                state.missed++;
                weaponsState.lifeOrbMissed++;
                if (!weaponsState.lifeOrbTemplateMissingLogged)
                {
                    weaponsState.lifeOrbTemplateMissingLogged = true;
                    LogBoth("lifeorb template unavailable: gun=" + peer.remoteGunId
                        + " modifier=" + (modifier != null)
                        + " (template prefab/modifier not resolved on this process)");
                }
                return;
            }
            tk2dBaseSprite body = BodySpriteFor(slot, visual.body);
            if (body == null) { state.missed++; weaponsState.lifeOrbMissed++; return; }
            GameObject spawned = null;
            try
            {
                // decompiled/GameActor.cs:920-952 (PlayEffectOnActor with attached: true): spawn
                // from the pool, place the sprite by the MiddleCenter anchor at the body's world
                // center plus the offset, parent it to the actor, lift it 0.2, attach the renderer
                // to the body sprite for depth and quantise the local position to 1/16.
                spawned = SpawnManager.SpawnVFX(modifier.OverheadVFX);
                if (spawned == null) { state.missed++; weaponsState.lifeOrbMissed++; return; }
                tk2dBaseSprite vfx = spawned.GetComponent<tk2dBaseSprite>();
                Vector3 position = body.WorldCenter.ToVector3ZUp() + Vector3.up;
                if (vfx != null) vfx.PlaceAtPositionByAnchor(position, tk2dBaseSprite.Anchor.MiddleCenter);
                else spawned.transform.position = position;
                spawned.transform.parent = visual.body.transform;
                if (vfx != null) vfx.HeightOffGround = 0.2f;
                if (vfx != null) body.AttachRenderer(vfx);
                spawned.transform.localPosition =
                    spawned.transform.localPosition.QuantizeFloor(0.0625f);
                // The native call also hands a SmartOverheadVFXController its real PlayerController.
                // A ghost is a sprite-only object with no PlayerController, so that initialisation is
                // N/A on this side (recorded as an uncovered boundary, never faked with the wrong
                // player).  Its Update only works once initialised (decompiled/
                // SmartOverheadVFXController.cs:27-33), so without it the component is a no-op and
                // the lease's own placement stands; the component is left untouched so the pooled
                // instance returns to SpawnManager exactly as it was despawned.
                state.overhead = spawned;
                state.overheadSprite = vfx;
                state.shown++;
                weaponsState.lifeOrbShown++;
                LogLifeOrb("show", slot, state);
            }
            catch (Exception error)
            {
                if (spawned != null) DespawnLifeOrbVfx(spawned);
                state.missed++;
                weaponsState.lifeOrbMissed++;
                if (++weaponsState.lifeOrbLogs <= 20)
                    LogBoth("lifeorb show failed: " + (error != null ? error.Message : "unknown"));
            }
        }

        private void ReleaseRemoteLifeOrb(int slot, Peer peer, RemoteGunVisual visual,
            RemoteLifeOrbState state)
        {
            LifeOrbGunModifier modifier = LifeOrbTemplateFor(peer);
            if (modifier != null && modifier.OnBurstGunVFX != null)
            {
                Gun template = GunTemplateFor(peer);
                Transform anchor = RemoteLifeOrbBarrelAnchor(state, visual, template);
                if (anchor == null)
                {
                    state.missed++;
                    weaponsState.lifeOrbMissed++;
                }
                else
                {
                    try
                    {
                        // decompiled/LifeOrbGunModifier.cs:39-46: the native burst is
                        // SpawnManager.SpawnVFX(OnBurstGunVFX, owner.CurrentGun.barrelOffset.position,
                        // Quaternion.identity) - unparented, unrotated, and always the *barrel*
                        // offset (never the muzzle offset #217's fire anchor prefers).
                        SpawnManager.SpawnVFX(modifier.OnBurstGunVFX, anchor.position, Quaternion.identity);
                        state.released++;
                        weaponsState.lifeOrbReleased++;
                    }
                    catch (Exception error)
                    {
                        state.missed++;
                        weaponsState.lifeOrbMissed++;
                        if (++weaponsState.lifeOrbLogs <= 20)
                            LogBoth("lifeorb burst failed: " + (error != null ? error.Message : "unknown"));
                    }
                }
            }
            RetireLifeOrbOverhead(state);
            LogLifeOrb("release", slot, state);
        }

        // A dedicated barrel anchor on the remote gun visual, built from the template gun's own
        // barrelOffset with the same mirroring rule #217 uses for its offsets
        // (Gun.HandleSpriteFlip:1876-1880 flips the local y when the sprite is mirrored).
        private Transform RemoteLifeOrbBarrelAnchor(RemoteLifeOrbState state, RemoteGunVisual visual,
            Gun template)
        {
            if (state == null || visual.go == null || template == null
                || template.barrelOffset == null)
                return null;
            try
            {
                Transform anchor = state.barrelAnchor;
                if (anchor == null || anchor.parent == null)
                {
                    GameObject go = new GameObject("EtgmRemoteGunBarrel");
                    anchor = go.transform;
                    anchor.parent = visual.go.transform;
                    state.barrelAnchor = anchor;
                }
                Vector3 local = template.barrelOffset.localPosition;
                if (visual.mirrored) local.y = 0f - local.y;
                anchor.localPosition = local;
                anchor.localRotation = template.barrelOffset.localRotation;
                anchor.localScale = template.barrelOffset.localScale;
                return anchor;
            }
            catch (Exception) { return null; }
        }

        private void RetireRemoteLifeOrb(int slot)
        {
            RemoteLifeOrbState state;
            if (!weaponsState.remoteLifeOrbStates.TryGetValue(slot, out state)) return;
            weaponsState.remoteLifeOrbStates.Remove(slot);
            RetireLifeOrbState(state);
        }

        private void RetireLifeOrbState(RemoteLifeOrbState state)
        {
            if (state == null) return;
            RetireLifeOrbOverhead(state);
            // The barrel anchor is a child of the gun visual object, which the teardown path destroys.
            state.barrelAnchor = null;
            state.level = false;
        }

        private void RetireLifeOrbOverhead(RemoteLifeOrbState state)
        {
            if (state == null) return;
            if (state.overhead != null)
            {
                try
                {
                    tk2dBaseSprite vfx = state.overheadSprite;
                    if (vfx != null && vfx.attachParent != null) vfx.attachParent.DetachRenderer(vfx);
                }
                catch (Exception) { }
                DespawnLifeOrbVfx(state.overhead);
                state.retired++;
                weaponsState.lifeOrbRetired++;
            }
            state.overhead = null;
            state.overheadSprite = null;
        }

        private void DespawnLifeOrbVfx(GameObject instance)
        {
            if (instance == null) return;
            try
            {
                if (SpawnManager.Instance != null) instance.transform.parent = SpawnManager.Instance.VFX;
                if (!SpawnManager.Despawn(instance)) UnityEngine.Object.Destroy(instance);
            }
            catch (Exception)
            {
                try { UnityEngine.Object.Destroy(instance); }
                catch (Exception) { }
            }
        }

        private void LogLifeOrb(string what, int slot, RemoteLifeOrbState state)
        {
            if (++weaponsState.lifeOrbLogs > 40) return;
            LogBoth("lifeorb slot=" + slot + " level=" + (state != null && state.level ? 1 : 0)
                + " show=" + (state != null ? state.shown : 0)
                + " release=" + (state != null ? state.released : 0)
                + " retire=" + (state != null ? state.retired : 0)
                + " miss=" + (state != null ? state.missed : 0)
                + " sample=" + (state != null ? state.samples : 0)
                + " what=" + what);
        }

        private string DescribeLifeOrb()
        {
            return " lifeorb=show" + weaponsState.lifeOrbShown + ":rel" + weaponsState.lifeOrbReleased + ":ret" + weaponsState.lifeOrbRetired
                + ":miss" + weaponsState.lifeOrbMissed + ":smp" + weaponsState.lifeOrbSamples + ":st" + weaponsState.remoteLifeOrbStates.Count;
        }
    }
}
