using System;
using System.Linq;
using System.Reflection;
using EtgMultiplayer;
using UnityEngine;
using UObject = UnityEngine.Object;

public static partial class CannonbalrogSmokeTests
{
    static T ViewField<T>(CannonbalrogSmokeVisual view, string name)
    {
        return (T)typeof(CannonbalrogSmokeVisual).GetField(name,
            BindingFlags.Instance | BindingFlags.NonPublic).GetValue(view);
    }
    static int LiveViews()
    { return GameObject.all.Count(x => x != null && x.name.StartsWith("EtgmCannonbalrogSmoke_")); }
    static bool UploadMatches(ParticleSystem system, CannonbalrogSmokeSampler.SystemSnapshot snapshot)
    {
        if (system.live.Length != snapshot.Count) return false;
        for (int i = 0; i < snapshot.Count; i++)
        {
            var actual = system.live[i]; var expected = snapshot.Particles[i];
            if (!Same(actual.position, expected.Position) || Bits(actual.startSize) != Bits(expected.Size)
                || Bits(actual.rotation) != Bits(expected.Rotation)
                || Bits(actual.startLifetime) != Bits(expected.StartLifetime)
                || Bits(actual.remainingLifetime) != Bits(expected.RemainingLifetime)
                || actual.randomSeed != expected.Seed || actual.startColor.r != expected.Color.r
                || actual.startColor.g != expected.Color.g || actual.startColor.b != expected.Color.b
                || actual.startColor.a != expected.Color.a) return false;
        }
        return true;
    }
    static void VisualCases()
    {
        var f = new Fixture();
        for (int kind = 0; kind < 3; kind++)
        {
            var system = f.systems[kind];
            foreach (var field in typeof(ParticleSystem).GetFields())
            {
                var module = field.GetValue(system) as ParticleSystem.Module;
                if (module != null) module.enabled = true;
            }
            system.subEmitters.enabled = system.collision.enabled = system.trails.enabled = system.lights.enabled = false;
            system.live = new[] { Native(42) };
            system.gameObject.layer = 20 + kind;
            var renderer = system.GetComponent<ParticleSystemRenderer>();
            renderer.sortingOrder = 7 + kind;
            renderer.sortingLayerID = 11 + kind;
        }
        int unsafeBefore = UObject.unsafeActivation;
        var view = new CannonbalrogSmokeVisual(65535, f.actor);
        var drawn = ViewField<ParticleSystem[]>(view, "systems");
        var renderers = ViewField<ParticleSystemRenderer[]>(view, "renderers");
        var root = ViewField<GameObject>(view, "root");
        Check(UObject.unsafeActivation == unsafeBefore, "visual no native script activation");
        Check(root.GetComponentsInChildren<MonoBehaviour>(true).Length == 0, "visual strips native controllers");
        Check(root.GetComponentsInChildren<ParticleSystem>(true).Length == 3
            && root.transform.childCount == 3 && drawn.All(x => x.transform.childCount == 0),
            "visual each system represented once");
        Check(renderers.All(x => !x.enabled) && drawn.All(x => x.live.Length == 0),
            "visual starts hidden and empty");
        for (int kind = 0; kind < 3; kind++)
        {
            var system = drawn[kind]; var source = f.systems[kind];
            var sourceRenderer = source.GetComponent<ParticleSystemRenderer>();
            Check(ReferenceEquals(renderers[kind].sharedMaterial, sourceRenderer.sharedMaterial)
                && renderers[kind].sortingOrder == sourceRenderer.sortingOrder
                && renderers[kind].sortingLayerID == sourceRenderer.sortingLayerID
                && system.gameObject.layer == source.gameObject.layer, "visual authored material and sort " + kind);
            Check(system.textureSheetAnimation.enabled
                && system.textureSheetAnimation.numTilesX == 8 && system.textureSheetAnimation.numTilesY == 1
                && ReferenceEquals(system.textureSheetAnimation.authoredCurve, source.textureSheetAnimation.authoredCurve),
                "visual keeps authored uv configuration " + kind);
            Check(!system.emission.enabled && !system.shape.enabled
                && !system.velocityOverLifetime.enabled && !system.limitVelocityOverLifetime.enabled
                && !system.inheritVelocity.enabled && !system.forceOverLifetime.enabled
                && !system.externalForces.enabled && !system.noise.enabled,
                "visual no autonomous emission or motion " + kind);
            Check(!system.colorOverLifetime.enabled && !system.colorBySpeed.enabled
                && !system.sizeOverLifetime.enabled && !system.sizeBySpeed.enabled
                && !system.rotationOverLifetime.enabled && !system.rotationBySpeed.enabled,
                "visual no double size color rotation evaluation " + kind);
            Check(!system.collision.enabled && !system.trigger.enabled && !system.subEmitters.enabled
                && !system.lights.enabled && !system.trails.enabled && !system.main.playOnAwake
                && !system.useAutoRandomSeed && system.paused, "visual no native simulation " + kind);
            Check(source.live.Length == 1 && source.live[0].startSize == 99
                && source.main.playOnAwake && source.useAutoRandomSeed && source.sizeOverLifetime.enabled
                && source.colorOverLifetime.enabled && source.stops == 0 && source.clears == 0
                && source.pauses == 0 && source.sets == 0 && source.emission.enabled,
                "visual leaves source unchanged " + kind);
        }
        Check(f.main.transform.childCount == 1 && f.rotation.transform.childCount == 1
            && f.main.GetComponent<PowderSkullParticleController>() != null
            && f.trail.GetComponent<PowderSkullParticleController>() != null, "visual source hierarchy unchanged");
        var frame = CodecFrame(5000, 1000, 5000);
        Check(view.Apply(frame), "visual admits initial high sequence");
        for (int kind = 0; kind < 3; kind++)
        {
            Check(UploadMatches(drawn[kind], frame.Systems[kind]), "visual full capacity exact upload " + kind);
            Check(Same(drawn[kind].transform.position, frame.Systems[kind].Position)
                && Same(drawn[kind].transform.rotation.euler, frame.Systems[kind].Euler)
                && Same(drawn[kind].transform.localScale, frame.Systems[kind].Scale)
                && renderers[kind].enabled, "visual full world pose " + kind);
        }
        var buffer = drawn[0].lastUpload;
        int sets = drawn.Sum(x => x.sets);
        Check(!view.Apply(frame) && drawn.Sum(x => x.sets) == sets, "visual duplicate does not upload");
        frame.Sequence--;
        Check(!view.Apply(frame) && drawn.Sum(x => x.sets) == sets, "visual older does not upload");
        frame.Sequence = 1;
        Check(view.Apply(frame), "visual sequence wraps");
        Check(drawn.All(x => ReferenceEquals(buffer, x.lastUpload) && x.plays == 0
            && x.simulations == 0 && x.paused), "visual buffer reuse without simulation");
        sets = drawn.Sum(x => x.sets);
        frame.Sequence = 2;
        frame.Systems[2].Particles[4999].Size = -1;
        Check(!view.Apply(frame) && drawn.Sum(x => x.sets) == sets, "visual whole frame validation before upload");
        frame.Systems[2].Particles[4999].Size = 1.75f;
        frame.EnemyId = 4;
        Check(!view.Apply(frame) && drawn.Sum(x => x.sets) == sets, "visual wrong owner");
        frame.EnemyId = 65535; frame.Sequence = 0;
        Check(!view.Apply(frame) && drawn.Sum(x => x.sets) == sets, "visual zero sequence");
        Check(!view.Apply(null), "visual null frame");
        var next = CodecFrame(1, 0, 0); next.Sequence = 2;
        next.Systems[1].Visible = false;
        Check(view.Apply(next) && drawn[0].live.Length == 1 && drawn[1].live.Length == 0
            && drawn[2].live.Length == 0 && !renderers[1].enabled && renderers[2].enabled,
            "visual shrinking hidden and empty systems");
        view.Hide();
        Check(renderers.All(x => !x.enabled) && drawn.All(x => x.live.Length == 0), "visual hide clears all");
        next.Sequence = 3;
        Check(view.Apply(next) && drawn[0].live.Length == 1 && renderers[0].enabled, "visual newer resumes after hide");
        Check(view.Apply(new CannonbalrogSmokeCodec.Frame { EnemyId = 65535, Sequence = 4, Ended = true })
            && drawn.All(x => x.live.Length == 0) && renderers.All(x => !x.enabled), "visual end clears all");
        next.Sequence = 5;
        Check(!view.Apply(next), "visual cannot resurrect ended owner");
        view.Dispose(); view.Dispose();
        Check(root == null && !root.active && LiveViews() == 0, "visual dispose owns all resources");
        Check(!view.Apply(next), "visual disposed rejects apply");

        // Exercise the actual read-only sampler -> codec -> visual chain.
        var sampler = new CannonbalrogSmokeSampler(new CannonbalrogSmokeResources(f.actor));
        sampler.Sample();
        var sample = new CannonbalrogSmokeCodec.Frame { EnemyId = 77, Sequence = 1,
            Systems = new[] { sampler.GetSnapshot(0), sampler.GetSnapshot(1), sampler.GetSnapshot(2) } };
        byte[] encoded;
        var codec = new CannonbalrogSmokeCodec();
        CannonbalrogSmokeCodec.Frame decoded;
        bool encodedOk = codec.TryEncode(sample, out encoded);
        bool decodedOk = codec.TryDecode(encoded, out decoded);
        using (var chain = new CannonbalrogSmokeVisual(77, f.actor))
        {
            bool applied = chain.Apply(decoded);
            var chainSystems = ViewField<ParticleSystem[]>(chain, "systems");
            Check(encodedOk && decodedOk && applied && UploadMatches(chainSystems[0], sample.Systems[0])
                && UploadMatches(chainSystems[1], sample.Systems[1]) && UploadMatches(chainSystems[2], sample.Systems[2]),
                "visual actual sampler codec chain");
        }
        int clones = UObject.cloneCalls;
        f.room.AddComponent<Collider>();
        Reject(delegate { using (var bad = new CannonbalrogSmokeVisual(1, f.actor)) { } },
            "visual validates all resources before cloning");
        Check(UObject.cloneCalls == clones && LiveViews() == 0, "visual invalid resource allocates no clones");
        f.room.components.Remove(f.room.GetComponent<Collider>());
        UObject.failCloneAt = UObject.cloneCalls + 2;
        Reject(delegate { using (var bad = new CannonbalrogSmokeVisual(1, f.actor)) { } }, "visual clone failure propagated");
        UObject.failCloneAt = 0;
        Check(LiveViews() == 0, "visual partial construction cleanup");
        using (var broken = new CannonbalrogSmokeVisual(65535, f.actor))
        {
            var nodes = ViewField<ParticleSystem[]>(broken, "systems");
            nodes[2].destroyed = true;
            Check(!broken.Apply(next) && nodes[0].sets == 0 && nodes[1].sets == 0
                && ViewField<GameObject>(broken, "root") == null, "visual destroyed system fails closed");
        }
        using (var broken = new CannonbalrogSmokeVisual(65535, f.actor))
        {
            var nodes = ViewField<ParticleSystem[]>(broken, "systems");
            nodes[1].failSet = true;
            Reject(delegate { broken.Apply(next); }, "visual upload failure propagated");
            Check(ViewField<GameObject>(broken, "root") == null && LiveViews() == 0,
                "visual failed upload leaves no partial view");
        }
    }
}
