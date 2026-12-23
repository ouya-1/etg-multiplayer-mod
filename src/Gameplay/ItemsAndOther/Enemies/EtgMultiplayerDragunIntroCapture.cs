using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    internal sealed class DragunIntroCapture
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

    internal static class DragunIntroCaptureLoop
    {
        internal interface IHost
        {
            bool Running { get; }
            bool HasLiveBosses { get; }
            int Floor { get; }
            object Generation { get; }
            bool CanCreateEnemyDummies();
            bool IsEnemyTombstoned(int id);
            bool OwnerMatches(DragunIntroCapture capture);
            void ObserveCandidates(float now);
            void Publish(byte[][] packets);
            void Failed(Exception error);
        }

        private static bool Current(IHost host, DragunIntroCapture capture)
        {
            return capture != null && host.Running
                && capture.floor == host.Floor
                && object.ReferenceEquals(capture.generation, host.Generation)
                && !capture.closed && host.CanCreateEnemyDummies();
        }

        // Host: observe every live Dragun and PublishDragunIntroFrame. A capture is
        // created lazily the first tick a Dragun is seen and kept only while the
        // actor stays on the same floor/generation; the lane carries the live
        // authored subtree (including the runtime-spawned intro poof clones) plus the
        // declared third-eye particle roots.
        internal static void Tick(IHost host, Dictionary<int, DragunIntroCapture> captures)
        {
            if (!host.Running) return;
            if (!host.HasLiveBosses && captures.Count == 0) return;
            float now = Time.unscaledTime;
            foreach (DragunIntroCapture old in captures.Values)
            {
                if (old.closed) continue;
                if (!Current(host, old) || !host.OwnerMatches(old))
                {
                    Close(host, old);
                }
            }
            if (!host.CanCreateEnemyDummies()) return;
            host.ObserveCandidates(now);
        }

        internal static void Observe(IHost host, Dictionary<int, DragunIntroCapture> captures,
            int id, AIActor actor, int floor, float now)
        {
            if (id < 0 || id > ushort.MaxValue || actor == null
                || floor != host.Floor || host.IsEnemyTombstoned(id)) return;
            if (actor.GetComponent<DraGunIntroDoer>() == null && actor.GetComponent<DraGunController>() == null)
                return;
            DragunIntroCapture capture;
            if (!captures.TryGetValue(id, out capture))
            {
                if (captures.Count >= 32) return;
                DragunIntroResources resources;
                try { resources = new DragunIntroResources(actor); }
                catch (InvalidOperationException error) { host.Failed(error); return; }
                capture = new DragunIntroCapture(resources) {
                    id = id, floor = host.Floor,
                    generation = host.Generation, actor = actor };
                captures[id] = capture;
            }
            if (!Current(host, capture) || capture.actor != actor || now < capture.sendAt) return;
            capture.sendAt = now + 0.05f;
            try { host.Publish(SampleDragunIntroCapture(capture)); }
            catch (InvalidOperationException error)
            {
                Close(host, capture);
                host.Failed(error);
            }
        }

        private static void Close(IHost host, DragunIntroCapture capture)
        {
            capture.closed = true;
            byte[][] packets;
            capture.frame = capture.sampler.Sample((ushort)capture.id, null, true, null, out packets);
            host.Publish(packets);
        }

        private static byte[][] SampleDragunIntroCapture(DragunIntroCapture capture)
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

    }
}
