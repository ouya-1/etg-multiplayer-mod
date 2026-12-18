using System;
using System.Collections.Generic;
using Dungeonator;
using UnityEngine;

namespace EtgMultiplayer
{
    internal sealed class RemoteLifeOrbDisplay
    {
        internal interface IHost
        {
            Gun GunTemplate(ushort id);
            tk2dBaseSprite BodySprite(int slot, GameObject body);
            void Log(string message);
        }

        private readonly Dictionary<int, RemoteLifeOrbState> remoteLifeOrbStates =
            new Dictionary<int, RemoteLifeOrbState>();
        private long lifeOrbShown, lifeOrbReleased, lifeOrbRetired, lifeOrbMissed, lifeOrbSamples;
        private long lifeOrbLogs;
        private bool lifeOrbTemplateMissingLogged;

        private sealed class RemoteLifeOrbState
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

        private LifeOrbGunModifier LifeOrbTemplateFor(IHost host, ushort gunId)
        {
            Gun template = host.GunTemplate(gunId);
            if (template == null) return null;
            try { return template.GetComponent<LifeOrbGunModifier>(); }
            catch (Exception) { return null; }
        }

        private RemoteLifeOrbState LifeOrbStateFor(int slot)
        {
            RemoteLifeOrbState state;
            if (remoteLifeOrbStates.TryGetValue(slot, out state) && state != null) return state;
            if (remoteLifeOrbStates.Count > EtgMultiplayerPlugin.MaxPeers)
            {
                List<int> stale = new List<int>(remoteLifeOrbStates.Keys);
                for (int i = 0; i < stale.Count; i++)
                {
                    RemoteLifeOrbState old;
                    if (!remoteLifeOrbStates.TryGetValue(stale[i], out old)) continue;
                    RetireLifeOrbState(old);
                    remoteLifeOrbStates.Remove(stale[i]);
                }
            }
            state = new RemoteLifeOrbState();
            remoteLifeOrbStates[slot] = state;
            return state;
        }

        // Local reconstruction of the two Life Orb effects: the template gun of the same id owns the
        // same modifier and therefore the same OverheadVFX/OnBurstGunVFX prefab references (no name
        // is hardcoded), exactly like #217 rebuilds the gun's own muzzle/reload pools.
        internal void ReplayRemoteLifeOrb(IHost host, int slot, ushort gunId, GameObject gun, GameObject body,
            bool mirrored, bool level, bool releaseSample, uint pose, ref bool hasReleasePose, ref uint lastReleasePose)
        {
            RemoteLifeOrbState state = LifeOrbStateFor(slot);
            bool release = releaseSample && (!hasReleasePose || lastReleasePose != pose);
            state.samples++;
            lifeOrbSamples++;
            if (release)
            {
                hasReleasePose = true;
                lastReleasePose = pose;
                ReleaseRemoteLifeOrb(host, slot, gunId, gun, mirrored, state);
            }
            if (level && state.overhead == null)
                ShowRemoteLifeOrb(host, slot, gunId, body, state);
            else if (!level && state.overhead != null)
            {
                RetireLifeOrbOverhead(state);
                LogLifeOrb(host, "retire", slot, state);
            }
            state.level = level;
        }

        private void ShowRemoteLifeOrb(IHost host, int slot, ushort gunId, GameObject bodyObject, RemoteLifeOrbState state)
        {
            LifeOrbGunModifier modifier = LifeOrbTemplateFor(host, gunId);
            if (modifier == null || modifier.OverheadVFX == null)
            {
                state.missed++;
                lifeOrbMissed++;
                if (!lifeOrbTemplateMissingLogged)
                {
                    lifeOrbTemplateMissingLogged = true;
                    host.Log("lifeorb template unavailable: gun=" + gunId
                        + " modifier=" + (modifier != null)
                        + " (template prefab/modifier not resolved on this process)");
                }
                return;
            }
            tk2dBaseSprite body = host.BodySprite(slot, bodyObject);
            if (body == null) { state.missed++; lifeOrbMissed++; return; }
            GameObject spawned = null;
            try
            {
                // decompiled/GameActor.cs:920-952 (PlayEffectOnActor with attached: true): spawn
                // from the pool, place the sprite by the MiddleCenter anchor at the body's world
                // center plus the offset, parent it to the actor, lift it 0.2, attach the renderer
                // to the body sprite for depth and quantise the local position to 1/16.
                spawned = SpawnManager.SpawnVFX(modifier.OverheadVFX);
                if (spawned == null) { state.missed++; lifeOrbMissed++; return; }
                tk2dBaseSprite vfx = spawned.GetComponent<tk2dBaseSprite>();
                Vector3 position = body.WorldCenter.ToVector3ZUp() + Vector3.up;
                if (vfx != null) vfx.PlaceAtPositionByAnchor(position, tk2dBaseSprite.Anchor.MiddleCenter);
                else spawned.transform.position = position;
                spawned.transform.parent = bodyObject.transform;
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
                lifeOrbShown++;
                LogLifeOrb(host, "show", slot, state);
            }
            catch (Exception error)
            {
                if (spawned != null) DespawnLifeOrbVfx(spawned);
                state.missed++;
                lifeOrbMissed++;
                if (++lifeOrbLogs <= 20)
                    host.Log("lifeorb show failed: " + (error != null ? error.Message : "unknown"));
            }
        }

        private void ReleaseRemoteLifeOrb(IHost host, int slot, ushort gunId, GameObject gun, bool mirrored,
            RemoteLifeOrbState state)
        {
            LifeOrbGunModifier modifier = LifeOrbTemplateFor(host, gunId);
            if (modifier != null && modifier.OnBurstGunVFX != null)
            {
                Gun template = host.GunTemplate(gunId);
                Transform anchor = RemoteLifeOrbBarrelAnchor(state, gun, mirrored, template);
                if (anchor == null)
                {
                    state.missed++;
                    lifeOrbMissed++;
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
                        lifeOrbReleased++;
                    }
                    catch (Exception error)
                    {
                        state.missed++;
                        lifeOrbMissed++;
                        if (++lifeOrbLogs <= 20)
                            host.Log("lifeorb burst failed: " + (error != null ? error.Message : "unknown"));
                    }
                }
            }
            RetireLifeOrbOverhead(state);
            LogLifeOrb(host, "release", slot, state);
        }

        // A dedicated barrel anchor on the remote gun visual, built from the template gun's own
        // barrelOffset with the same mirroring rule #217 uses for its offsets
        // (Gun.HandleSpriteFlip:1876-1880 flips the local y when the sprite is mirrored).
        private Transform RemoteLifeOrbBarrelAnchor(RemoteLifeOrbState state, GameObject gun, bool mirrored,
            Gun template)
        {
            if (state == null || gun == null || template == null
                || template.barrelOffset == null)
                return null;
            try
            {
                Transform anchor = state.barrelAnchor;
                if (anchor == null || anchor.parent == null)
                {
                    GameObject go = new GameObject("EtgmRemoteGunBarrel");
                    anchor = go.transform;
                    anchor.parent = gun.transform;
                    state.barrelAnchor = anchor;
                }
                Vector3 local = template.barrelOffset.localPosition;
                if (mirrored) local.y = 0f - local.y;
                anchor.localPosition = local;
                anchor.localRotation = template.barrelOffset.localRotation;
                anchor.localScale = template.barrelOffset.localScale;
                return anchor;
            }
            catch (Exception) { return null; }
        }

        internal void RetireRemoteLifeOrb(int slot)
        {
            RemoteLifeOrbState state;
            if (!remoteLifeOrbStates.TryGetValue(slot, out state)) return;
            remoteLifeOrbStates.Remove(slot);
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
                lifeOrbRetired++;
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

        private void LogLifeOrb(IHost host, string what, int slot, RemoteLifeOrbState state)
        {
            if (++lifeOrbLogs > 40) return;
            host.Log("lifeorb slot=" + slot + " level=" + (state != null && state.level ? 1 : 0)
                + " show=" + (state != null ? state.shown : 0)
                + " release=" + (state != null ? state.released : 0)
                + " retire=" + (state != null ? state.retired : 0)
                + " miss=" + (state != null ? state.missed : 0)
                + " sample=" + (state != null ? state.samples : 0)
                + " what=" + what);
        }

        internal string DescribeLifeOrb()
        {
            return " lifeorb=show" + lifeOrbShown + ":rel" + lifeOrbReleased + ":ret" + lifeOrbRetired
                + ":miss" + lifeOrbMissed + ":smp" + lifeOrbSamples + ":st" + remoteLifeOrbStates.Count;
        }
    }
}
