using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class DragunIntroCapture
        {
            public int id;
            public int floor;
            public object generation;
            public float sendAt;
            public bool closed;
            public AIActor actor;
            public readonly DragunIntroSampler sampler;
            public readonly DragunIntroResources resources;
            public DragunIntroWire.Frame frame;

            public DragunIntroCapture(DragunIntroResources resources)
            {
                this.resources = resources;
                this.sampler = new DragunIntroSampler(resources == null ? null : resources.DeclaredParticles);
            }
        }

        private sealed class DragunIntroCaptureState
        {
            public object dragunIntroCaptureGeneration = new object();
            public readonly Dictionary<int, DragunIntroCapture> dragunIntroCaptures =
                new Dictionary<int, DragunIntroCapture>();
            public int dragunIntroCaptureErrors;
        }

        private readonly DragunIntroCaptureState dragunIntroCaptureState = new DragunIntroCaptureState();

        private bool DragunCaptureCurrent(DragunIntroCapture capture)
        {
            return capture != null && !IsClient && hosting && sessionStarted
                && capture.floor == hostFloorCounter
                && object.ReferenceEquals(capture.generation, dragunIntroCaptureState.dragunIntroCaptureGeneration)
                && !capture.closed && CanCreateEnemyDummies();
        }

        private void DragunCaptureFailed(Exception error)
        {
            if (++dragunIntroCaptureState.dragunIntroCaptureErrors <= 8)
                try { LogBoth("Dragun intro observation failed: " + error); } catch { }
        }

        // Host: observe every live Dragun and PublishDragunIntroFrame. A capture is
        // created lazily the first tick a Dragun is seen and kept only while the
        // actor stays on the same floor/generation; the lane carries the live
        // authored subtree (including the runtime-spawned intro poof clones) plus the
        // declared third-eye particle roots.
        private void TickDragunIntroCaptures()
        {
            if (IsClient || !hosting || !sessionStarted) return;
            if (!HasLiveBosses && dragunIntroCaptureState.dragunIntroCaptures.Count == 0) return;
            float now = Time.unscaledTime;
            foreach (DragunIntroCapture old in dragunIntroCaptureState.dragunIntroCaptures.Values)
            {
                EnemyState state;
                if (old.closed) continue;
                if (!DragunCaptureCurrent(old)
                    || !enemyStates.TryGetValue(old.id, out state) || state.actor != old.actor
                    || state.floor != old.floor || old.actor == null || IsEnemyTombstoned(old.id))
                {
                    old.closed = true;
                    byte[][] packets;
                    old.frame = old.sampler.Sample((ushort)old.id, null, true, null, out packets);
                    PublishDragunIntroFrame(packets);
                }
            }
            if (!CanCreateEnemyDummies()) return;
            foreach (KeyValuePair<int, EnemyState> pair in hostBossCandidates)
            {
                AIActor actor = pair.Value.actor;
                if (pair.Key < 0 || pair.Key > ushort.MaxValue || actor == null
                    || pair.Value.floor != hostFloorCounter || IsEnemyTombstoned(pair.Key)) continue;
                if (actor.GetComponent<DraGunIntroDoer>() == null && actor.GetComponent<DraGunController>() == null)
                    continue;
                DragunIntroCapture capture;
                if (!dragunIntroCaptureState.dragunIntroCaptures.TryGetValue(pair.Key, out capture))
                {
                    if (dragunIntroCaptureState.dragunIntroCaptures.Count >= 32) continue;
                    DragunIntroResources resources;
                    try { resources = new DragunIntroResources(actor); }
                    catch (InvalidOperationException error) { DragunCaptureFailed(error); continue; }
                    capture = new DragunIntroCapture(resources) {
                        id = pair.Key, floor = hostFloorCounter,
                        generation = dragunIntroCaptureState.dragunIntroCaptureGeneration, actor = actor };
                    dragunIntroCaptureState.dragunIntroCaptures[pair.Key] = capture;
                }
                if (!DragunCaptureCurrent(capture) || capture.actor != actor || now < capture.sendAt) continue;
                capture.sendAt = now + 0.05f;
                try { PublishDragunIntroFrame(SampleDragunIntroCapture(capture)); }
                catch (InvalidOperationException error)
                {
                    capture.closed = true;
                    byte[][] packets;
                    capture.frame = capture.sampler.Sample((ushort)capture.id, null, true, null, out packets);
                    PublishDragunIntroFrame(packets);
                    DragunCaptureFailed(error);
                }
            }
        }

        private byte[][] SampleDragunIntroCapture(DragunIntroCapture capture)
        {
            if (capture.id < 0 || capture.id > ushort.MaxValue)
                throw new InvalidOperationException("Dragun capture owner out of range");
            // Screen records only exist inside the Dragun near-death window; outside it the
            // sampler returns null and the frame stays byte-identical to the pre-#92 lane.
            DragunIntroWire.Part[] screen = capture.sampler.SampleScreen(capture.actor);
            byte[][] packets;
            capture.frame = capture.sampler.Sample((ushort)capture.id,
                capture.resources.LiveRoots(), false, screen, out packets);
            return packets;
        }

        private void ClearDragunIntroCaptures()
        {
            ClearDragunIntroStreams();
            dragunIntroCaptureState.dragunIntroCaptureGeneration = new object();
            dragunIntroCaptureState.dragunIntroCaptures.Clear();
            dragunIntroCaptureState.dragunIntroCaptureErrors = 0;
        }
    }
}
