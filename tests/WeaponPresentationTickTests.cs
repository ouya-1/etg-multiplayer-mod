using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class CoopLife { public bool downed; }
        private sealed class PlayerVitals { public double damageTaken; }
        private readonly Dictionary<int, CoopLife> coopLives = new Dictionary<int, CoopLife>();
        private readonly Dictionary<int, PlayerVitals> playerVitals = new Dictionary<int, PlayerVitals>();
        private readonly Dictionary<int, bool> outlineVisibility = new Dictionary<int, bool>();
        private uint receivedCoopLifeRevision = 1;
        private int outlineCpuCalls, meterTickCalls;
        private void SetRemoteOutlineVisible(int slot, bool visible) { outlineVisibility[slot] = visible; }
        private void ReleaseRemoteOutline(int slot, string reason, bool destroy) { outlineVisibility.Remove(slot); }
        // Other body effects are exercised by the scarf and metal-skin suites, not this gun fixture.
        private readonly Dictionary<int, bool> metalSkinLast = new Dictionary<int, bool>();
        private readonly Dictionary<int, object> metalSkinOriginalShader = new Dictionary<int, object>();
        private void ApplyRemoteMetalSkin(int slot, tk2dBaseSprite body, bool active) { }
        private void ApplyScarfVisibility(int slot, bool visible) { }
        private void ReleaseScarfMesh(int slot) { }
        private void RecordOutlineCpu(float ms, bool warm) { outlineCpuCalls++; }
        private void TickMeterPresentation(float dt) { meterTickCalls++; }

        private static Rig PresentedRig()
        {
            var r = new Rig();
            r.ghost.AddComponent<tk2dSprite>();
            GameManager.Instance = new GameManager();
            return r;
        }
        private static bool AllVisible(Rig r, bool visible)
        {
            return r.Sprite.renderer.enabled == visible
                && r.ghost.GetComponent<tk2dBaseSprite>().renderer.enabled == visible
                && r.p.outlineVisibility[1] == visible;
        }
        private static void Frame(Rig r, float now, bool draw = true)
        {
            Time.unscaledTime = now;
            if (draw) r.Draw();
            if (r.p.TickPresentation(.016f) != 1) throw new InvalidOperationException("presentation-not-applied");
        }

        private static void WeaponPresentationTickCases()
        {
            Action<Rig>[] revoke = {
                r => r.p.hostFloorCounter++,
                r => r.p.sessionEpoch++,
                r => r.p.wireSessionId = Guid.NewGuid(),
                r => r.peer.originBinding++,
                r => r.p.sessionStarted = false,
                r => r.p.remotePlayers[1] = new Peer(),
                r => r.p.ghosts[1] = new GameObject("replacement-body")
            };
            for (int i = 0; i < revoke.Length; i++)
            {
                var change = revoke[i];
                Case("presentation cannot revive revoked weapon lease " + i, delegate {
                    var r = PresentedRig(); Frame(r, 10); var sprite = r.Sprite;
                    change(r); Frame(r, 10.01f, false);
                    return !sprite.renderer.enabled;
                });
            }
            Case("tick does not resurrect failed sprite update", delegate {
                var r = PresentedRig(); Frame(r, 10);
                r.p.IngestWeaponFooter(r.peer, Footer(10, 3));
                tk2dBaseSprite.ThrowSet = true; Frame(r, 10.01f);
                return !r.Sprite.renderer.enabled && r.Sprite.spriteId == 2
                    && r.ghost.GetComponent<tk2dBaseSprite>().renderer.enabled && r.p.logs.Count > 0;
            });
            Case("tick keeps placement failure hidden until successful draw", delegate {
                var r = PresentedRig(); Frame(r, 10);
                tk2dBaseSprite.ThrowDepth = true; Frame(r, 10.01f);
                bool hidden = !r.Sprite.renderer.enabled;
                tk2dBaseSprite.ThrowDepth = false; Frame(r, 10.02f, false);
                hidden &= !r.Sprite.renderer.enabled;
                Frame(r, 10.03f);
                return hidden && AllVisible(r, true);
            });
            Case("successful sprite retry restores through presentation", delegate {
                var r = PresentedRig(); Frame(r, 10);
                r.p.IngestWeaponFooter(r.peer, Footer(10, 3));
                tk2dBaseSprite.ThrowSet = true; Frame(r, 10.01f);
                tk2dBaseSprite.ThrowSet = false; Frame(r, 10.02f);
                return AllVisible(r, true) && r.Sprite.spriteId == 3;
            });
            Case("shooter hiding waits350ms then hides all views", delegate {
                var r = PresentedRig(); Frame(r, 10);
                r.peer.remoteBodyHidden = true; r.peer.poseSeq++;
                Frame(r, 10.01f); Frame(r, 10.35f);
                bool grace = AllVisible(r, true);
                Frame(r, 10.37f);
                return grace && AllVisible(r, false) && r.p.presentationFlips == 1;
            });
            Case("brief hiding resets grace without rebuilding gun", delegate {
                var r = PresentedRig(); Frame(r, 10); var sprite = r.Sprite;
                r.peer.remoteBodyHidden = true; r.peer.poseSeq++; Frame(r, 10.01f);
                r.peer.remoteBodyHidden = false; r.peer.poseSeq++; Frame(r, 10.3f);
                r.peer.remoteBodyHidden = true; r.peer.poseSeq++; Frame(r, 10.4f);
                Frame(r, 10.7f);
                return AllVisible(r, true) && r.Sprite == sprite && r.p.presentationFlips == 0;
            });
            Case("expired pose hides after grace and current pose recovers", delegate {
                var r = PresentedRig(); Frame(r, 10);
                Frame(r, 13); bool grace = AllVisible(r, true);
                Frame(r, 13.36f); bool hidden = AllVisible(r, false);
                r.peer.lastPacketTime = 13.4f; r.peer.poseSeq++; Frame(r, 13.4f);
                return grace && hidden && AllVisible(r, true);
            });
            Case("downed is immediate grey body and hidden gun not body disappearance", delegate {
                var r = PresentedRig(); Frame(r, 10);
                r.p.coopLives[1] = new CoopLife { downed = true }; Frame(r, 10.01f);
                return !r.Sprite.renderer.enabled && r.ghost.GetComponent<tk2dBaseSprite>().renderer.enabled
                    && r.ghost.GetComponent<tk2dBaseSprite>().color == new Color(.65f, .65f, .65f, 1)
                    && r.p.outlineVisibility[1] && r.p.presentationDownedGreyFrames == 1;
            });
            Case("current life recovery restores gun and white body", delegate {
                var r = PresentedRig(); r.p.coopLives[1] = new CoopLife { downed = true }; Frame(r, 10);
                r.p.coopLives[1].downed = false; r.p.receivedCoopLifeRevision++; Frame(r, 10.01f);
                return AllVisible(r, true) && r.ghost.GetComponent<tk2dBaseSprite>().color == Color.white;
            });
            Case("stale shooter-visible revision cannot clear hidden reason", delegate {
                var r = PresentedRig(); r.peer.poseSeq = 5; r.peer.remoteBodyHidden = true;
                Frame(r, 10); Frame(r, 10.36f);
                r.peer.poseSeq = 4; r.peer.remoteBodyHidden = false; Frame(r, 10.37f);
                return AllVisible(r, false) && r.p.presentationStaleIgnored > 0;
            });
            Case("pose revision wrap clears prior hidden reason", delegate {
                var r = PresentedRig(); r.peer.poseSeq = uint.MaxValue; r.peer.remoteBodyHidden = true;
                Frame(r, 10); Frame(r, 10.36f);
                r.peer.poseSeq = 1; r.peer.remoteBodyHidden = false; Frame(r, 10.37f);
                return AllVisible(r, true);
            });
            Case("stealth alone does not hide teammate gun or body", delegate {
                var r = PresentedRig(); r.peer.remoteStealthed = true; Frame(r, 10); Frame(r, 10.5f);
                return AllVisible(r, true) && r.p.presentationStealthFrames == 2;
            });
            Case("loading alone is informational not a hidden lobby teammate", delegate {
                var r = PresentedRig(); GameManager.Instance.IsLoadingLevel = true;
                Frame(r, 10); Frame(r, 10.5f);
                return AllVisible(r, true) && (r.p.PresentationFor(1).reasons & PresReady) != 0;
            });
            Case("damage flash expires without hiding gun", delegate {
                var r = PresentedRig(); r.p.playerVitals[1] = new PlayerVitals { damageTaken = 1 }; Frame(r, 10);
                r.p.playerVitals[1].damageTaken = 2; Frame(r, 10.01f);
                bool flash = r.ghost.GetComponent<tk2dBaseSprite>().color == new Color(1, .55f, .55f, 1);
                Frame(r, 10.27f);
                return flash && AllVisible(r, true) && r.ghost.GetComponent<tk2dBaseSprite>().color == Color.white;
            });
            Case("floor mismatch and hide grace are cumulative then recover", delegate {
                var r = PresentedRig(); r.peer.floor = 2; Frame(r, 10);
                Frame(r, 10.39f); bool floorGrace = AllVisible(r, true);
                Frame(r, 10.41f); Frame(r, 10.75f); bool hideGrace = AllVisible(r, true);
                Frame(r, 10.77f); bool hidden = AllVisible(r, false);
                r.peer.floor = 1; r.peer.poseSeq++; Frame(r, 10.78f);
                return floorGrace && hideGrace && hidden && AllVisible(r, true);
            });
            Case("presentation release clears stale hiding for reused slot", delegate {
                var r = PresentedRig(); r.peer.remoteBodyHidden = true;
                Frame(r, 10); Frame(r, 10.36f); bool hidden = AllVisible(r, false);
                r.p.ReleasePresentation(1); r.peer.remoteBodyHidden = false; r.peer.poseSeq++;
                Frame(r, 10.37f);
                return hidden && AllVisible(r, true) && r.p.hideSince.Count == 0;
            });
            Case("failed constructor cannot be reenabled before native deferred destruction", delegate {
                var r = PresentedRig(); tk2dBaseSprite.ThrowSet = true; Frame(r, 10);
                foreach (var go in GameObject.Created)
                    if (go.name.StartsWith("EtgmRemoteGun_")
                        && (!go.destroyQueued || go.GetComponent<tk2dBaseSprite>().renderer.enabled)) return false;
                return !r.Present;
            });
            Case("warm presentation does not rebuild weapon", delegate {
                var r = PresentedRig(); Frame(r, 10);
                var sprite = r.Sprite; int calls = tk2dBaseSprite.SetCalls;
                for (int i = 0; i < 1000; i++) Frame(r, 10);
                return AllVisible(r, true) && r.Sprite == sprite && calls == tk2dBaseSprite.SetCalls
                    && r.p.outlineCpuCalls == 1001 && r.p.meterTickCalls == 1001;
            });
        }
    }
}
