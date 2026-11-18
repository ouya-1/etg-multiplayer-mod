using System;
using System.Linq;
using EtgMultiplayer;
using UnityEngine;
using U = UnityEngine.Object;

public static partial class DemonWallDeathTests
{
    private static GameObject[] WallViews()
    { return GameObject.all.Where(g => g != null && g.name.StartsWith("EtgmDemonWallDeath_")).ToArray(); }

    private static DemonWallDeathWire.Frame VisualFrame(Fixture f, DemonWallDeathResources resources, uint sequence)
    {
        var sampler = new DemonWallDeathSampler(f.actor); sampler.Sample(1);
        DemonWallDeathWire.Frame frame;
        if (!DemonWallDeathWire.Capture(0, sequence, sampler.Current, resources.MaterialKey, out frame)) return null;
        DemonWallDeathWire.Frame decoded;
        return DemonWallDeathWire.TryRead(DemonWallDeathWire.Encode(frame, WireProtocol.Revision),
            WireProtocol.Revision, out decoded) ? decoded : null;
    }

    private static void WallVisualCases()
    {
        WallTiltCases();
        Action<Fixture>[] badResources = {
            x => x.collection.materials = null,
            x => x.collection.materialInsts = null,
            x => x.collection.materials = new[] { new Material() },
            x => x.collection.materialInsts = new[] { new Material() },
            x => x.collection.materials[1] = x.collection.materials[0],
            x => x.collection.materialInsts[1] = x.collection.materialInsts[0],
            x => x.collection.materials[1] = null,
            x => x.collection.materialInsts[1] = null,
            x => x.collection.spriteDefinitions[63] = null,
            x => x.collection.spriteDefinitions[63].physicsEngine = tk2dSpriteDefinition.PhysicsEngine.Physics2D,
            x => x.collection.spriteDefinitions[63].materialId = -1,
            x => x.collection.spriteDefinitions[63].materialId = 2,
            x => x.collection.spriteDefinitions[63].material = new Material(),
            x => x.collection.spriteDefinitions[63].materialInst = new Material()
        };
        for (int i = 0; i < badResources.Length; i++) {
            Fixture bad = new Fixture(); badResources[i](bad);
            Check(Reject(delegate { new DemonWallDeathResources(bad.actor); }), "visual resource " + i);
        }
        Fixture f = new Fixture();
        f.collection.materialInsts = f.collection.materials.Select(m => new Material(m)).ToArray();
        foreach (var d in f.collection.spriteDefinitions) d.materialInst = f.collection.materialInsts[d.materialId];
        foreach (var s in f.sprites) s.renderer.sharedMaterial = f.collection.materialInsts[0];
        var resources = new DemonWallDeathResources(f.actor);
        var sampler = new DemonWallDeathSampler(f.actor); sampler.Sample(1);
        var state = sampler.Current.Parts[0];
        Check(resources.MaterialKey(0, state) == 1, "visual stable material key");
        state.Material = f.collection.materials[1];
        Check(resources.MaterialKey(5, state) == 2, "visual authored material key");
        state.Material = f.collection.materialInsts[1];
        Check(resources.MaterialKey(5, state) == 2, "visual instance material key");
        state.Material = new Material(state.Material);
        // 原生 HealthHaver.FlashOnHit 读 renderer.material 克隆出的那一份没有材质表身份，
        // 它的槽位就是 sprite 定义里的 materialId（这里 fixture 全是 0，即第 1 槽）。
        Check(resources.MaterialKey(0, state) == 1, "visual cloned material resolves to authored slot");
        state.Material = new Material(state.Material);
        state.SpriteId = 63;
        f.collection.spriteDefinitions[63].materialId = 1;
        f.collection.spriteDefinitions[63].material = f.collection.materials[1];
        f.collection.spriteDefinitions[63].materialInst = f.collection.materialInsts[1];
        resources = new DemonWallDeathResources(f.actor);
        Check(resources.MaterialKey(0, state) == 2, "visual cloned material follows definition slot");
        state = sampler.Current.Parts[0]; state.Collection = new Fixture().collection;
        Check(resources.MaterialKey(0, state) == 0, "visual foreign collection rejected");
        state = sampler.Current.Parts[0];
        Check(resources.MaterialKey(-1, state) == 0 && resources.MaterialKey(7, state) == 0, "visual part bounds");
        state.Present = false;
        Check(resources.MaterialKey(0, state) == 0, "visual absent material rejected");
        tk2dSpriteCollectionData collection; Material material;
        Check(!resources.TryResolve(-1, 1, out collection, out material)
            && !resources.TryResolve(64, 1, out collection, out material)
            && !resources.TryResolve(0, 0, out collection, out material)
            && !resources.TryResolve(0, 3, out collection, out material), "visual resolve bounds");
        Check(resources.TryResolve(0, 2, out collection, out material)
            && collection == f.collection && material == f.collection.materialInsts[1], "visual resolve exact slot");
        var other = new Fixture(); var otherResources = new DemonWallDeathResources(other.actor);
        var otherSampler = new DemonWallDeathSampler(other.actor); otherSampler.Sample(1);
        Check(otherResources.MaterialKey(0, otherSampler.Current.Parts[0]) == resources.MaterialKey(0, sampler.Current.Parts[0]),
            "visual keys independent of instances");

        f = new Fixture();
        resources = new DemonWallDeathResources(f.actor);
        for (int i = 0; i < 6; i++) {
            var s = f.sprites[i]; s.spriteId = 10 + i;
            s.transform.position = new Vector3(i + .5f, i + 2, .000001f);
            s.transform.rotation = new Quaternion(.1f, .2f, .3f, .9f);
            s.transform.lossyScale = new Vector3(-2, 3, 4); s.scale = new Vector3(5, -6, 7);
            s.color = new Color(2, -1, .5f, .4f); s.HeightOffGround = 4096;
            s.FlipX = true; s.FlipY = true; s.IsPerpendicular = true;
            s.gameObject.layer = 22; s.renderer.sortingLayerID = -1234567; s.renderer.sortingOrder = i + 5;
        }
        var frame = VisualFrame(f, resources, uint.MaxValue);
        var view = new DemonWallDeathVisual(0, resources);
        bool applied = view.Apply(frame);
        Check(applied && WallViews().Length == 6, "visual six sprites");
        var views = WallViews();
        for (int i = 0; i < 6; i++) {
            var go = views.FirstOrDefault(g => g.name.EndsWith("_" + i));
            var s = go == null ? null : go.GetComponent<tk2dSprite>();
            Check(s != null && s.spriteId == 10 + i && s.Collection == f.collection, "visual frame identity " + i);
            Check(s != null && s.transform.position.x == i + .5f && s.transform.position.y == i + 2
                && s.transform.position.z == .000001f && s.transform.rotation.x == .1f
                && s.transform.rotation.y == .2f && s.transform.rotation.z == .3f && s.transform.rotation.w == .9f,
                "visual full world pose " + i);
            Check(s != null && s.transform.localScale.x == -2 && s.transform.localScale.y == 3 && s.transform.localScale.z == 4
                && s.scale.x == 5 && s.scale.y == -6 && s.scale.z == 7, "visual independent scales " + i);
            Check(s != null && s.color.r == 2 && s.color.g == -1 && s.color.b == .5f && s.color.a == .4f
                && s.HeightOffGround == 4096 && s.FlipX && s.FlipY && s.IsPerpendicular, "visual full style " + i);
            Check(s != null && s.renderer.enabled && go.layer == 22 && s.renderer.sortingLayerID == -1234567
                && s.renderer.sortingOrder == i + 5 && s.ignoresTiltworldDepth, "visual sorting depth " + i);
            Check(s != null && s.renderer.sharedMaterial != f.collection.materialInsts[0]
                && s.renderer.sharedMaterial.marker == 2
                && s.OverrideMaterialMode == tk2dBaseSprite.SpriteMaterialOverrideMode.OVERRIDE_MATERIAL_COMPLEX,
                "visual owned material " + i);
            Check(go != null && go.components.All(c => c is Transform || c is tk2dSprite || c is MeshRenderer || c is MeshFilter),
                "visual no gameplay components " + i);
        }
        int allocated = Material.copies.Count;
        Check(!view.Apply(frame), "visual duplicate rejected");
        frame.Sequence = 1;
        Check(view.Apply(frame) && Material.copies.Count == allocated, "visual wrap reuses material");
        frame.Sequence = uint.MaxValue;
        Check(!view.Apply(frame), "visual old sequence rejected");
        frame.Sequence = 0x80000001;
        Check(!view.Apply(frame), "visual half range rejected");
        frame.Sequence = 2; frame.Enemy = 1;
        Check(!view.Apply(frame), "visual wrong enemy rejected");
        frame.Enemy = 0; frame.Parts[5].Position.x = float.NaN;
        Check(!view.Apply(frame) && WallViews().Length == 6, "visual malformed frame unchanged");
        frame.Parts[5].Position.x = 5.5f;
        frame.Parts[1].Visible = false; frame.Parts[2] = new DemonWallDeathWire.Part();
        Check(view.Apply(frame) && WallViews().Length == 5 && !views[1].GetComponent<tk2dSprite>().renderer.enabled
            && views[2] == null, "visual hidden and absent");
        frame = VisualFrame(f, resources, 3); frame.Parts[0].MaterialKey = 2;
        Material old = views[0].GetComponent<tk2dSprite>().renderer.sharedMaterial;
        Check(view.Apply(frame) && old == null && WallViews().Length == 6
            && views[0].GetComponent<tk2dSprite>().renderer.sharedMaterial.marker == 7, "visual material change and reappearance");
        Check(view.Apply(new DemonWallDeathWire.Frame { Enemy = 0, Sequence = 4, Ended = true })
            && WallViews().Length == 0, "visual terminal disposal");
        frame.Sequence = 5;
        Check(!view.Apply(frame), "visual terminal never resurrects");
        view.Dispose();
        Check(f.collection.materials.All(m => m != null) && f.collection.materialInsts.All(m => m != null)
            && f.sprites.All(s => s != null && s.renderer.enabled), "visual source untouched");

        // Resource rejection precedes all native sprite allocation, including when
        // the bad record is the last part of an otherwise valid complete frame.
        view = new DemonWallDeathVisual(0, resources); frame = VisualFrame(f, resources, 1);
        allocated = GameObject.all.Count; frame.Parts[5].MaterialKey = 3;
        Check(Reject(delegate { view.Apply(frame); }) && GameObject.all.Count == allocated
            && WallViews().Length == 0, "visual whole frame prevalidation");
        view = new DemonWallDeathVisual(0, resources); frame = VisualFrame(f, resources, 1);
        allocated = Material.copies.Count; tk2dBaseSprite.failSprite = 15;
        bool rejected = Reject(delegate { view.Apply(frame); }); tk2dBaseSprite.failSprite = -1;
        Check(rejected && WallViews().Length == 0
            && Material.copies.Skip(allocated).All(m => m == null), "visual partial failure cleanup");
        view.Dispose();
        Action<Fixture>[] drift = {
            x => U.Destroy(x.collection.materials[0]),
            x => x.collection.materialInsts[0] = new Material(),
            x => x.collection.materials[0] = new Material(),
            x => x.collection.spriteDefinitions[0].physicsEngine = tk2dSpriteDefinition.PhysicsEngine.Physics2D,
            x => x.collection.instance = new Fixture().collection
        };
        for (int i = 0; i < drift.Length; i++) {
            var changed = new Fixture(); var r = new DemonWallDeathResources(changed.actor); drift[i](changed);
            Check(!r.TryResolve(0, 1, out collection, out material), "visual resource drift " + i);
        }
        frame = VisualFrame(f, resources, 1); view = new DemonWallDeathVisual(0, resources);
        Check(!view.Apply(null), "visual null frame");
        frame.Sequence = 0;
        Check(!view.Apply(frame), "visual zero sequence");
        frame.Sequence = 1; view.Apply(frame);
        var lost = WallViews()[0]; U.Destroy(lost.GetComponent<tk2dSprite>());
        frame.Sequence = 2;
        Check(view.Apply(frame) && lost == null && WallViews().Length == 6, "visual lost component replaced");
        var rendererGone = WallViews()[0]; U.Destroy(rendererGone.GetComponent<Renderer>());
        frame.Sequence = 3;
        bool failed = Reject(delegate { view.Apply(frame); });
        Check(failed && WallViews().Length == 0, "visual lost renderer cleanup");
        Check(!view.Apply(frame), "visual failure closes view");
        var explicitView = new DemonWallDeathVisual(0, resources);
        explicitView.Apply(frame);
        var owned = WallViews().Select(g => g.GetComponent<Renderer>().sharedMaterial).ToArray();
        explicitView.Dispose(); explicitView.Dispose();
        Check(WallViews().Length == 0 && owned.All(m => m == null), "visual explicit disposal");
        U.Destroy(f.actor); U.Destroy(f.death);
        Check(resources.TryResolve(10, 1, out collection, out material), "visual resources outlive actor");
    }

    private static void WallTiltCases()
    {
        // The runner supplies the native SetPositions/tilt properties. Expected
        // world-Y values below are analytic for identity and 180-degree rotations.
        var host = new Fixture();
        var client = new Fixture();
        var resources = new DemonWallDeathResources(host.actor);
        var view = new DemonWallDeathVisual(0, new DemonWallDeathResources(client.actor));
        var frame = VisualFrame(host, resources, 1);
        frame.Parts[6] = frame.Parts[0];
        frame.Parts[6].MaterialKey = 3;
        frame.Parts[6].SpriteId = 0;
        for (int step = 0; step < 6; step++) {
            frame.Sequence = (uint)step * 2 + 1;
            bool rotate = step == 0 || step >= 4;
            bool perpendicular = step < 3;
            float sx = step >= 2 ? -4 : 2, sy = step >= 2 ? 5 : -3;
            for (int i = 0; i < frame.Parts.Length; i++) {
                var p = frame.Parts[i];
                p.Rotation = rotate ? new Quaternion(0,0,1,0) : new Quaternion(0,0,0,1);
                p.TransformScale = new Vector3(sx,sy,2);
                p.SpriteScale = new Vector3(3,-2,1);
                p.Perpendicular = perpendicular;
                p.Visible = step != 4;
                frame.Parts[i] = p;
            }
            // A rejected resource must fail the geometry assertions without
            // preventing the independent host-to-client resource test from running.
            bool applied = ApplyTiltFrame(view, frame);
            for (int i = 0; i < frame.Parts.Length; i++) {
                var go = WallViews().FirstOrDefault(g => g.name.EndsWith("_" + i));
                var sprite = go == null ? null : go.GetComponent<tk2dSprite>();
                var expected = new[] { new Vector3(3,-4,.25f), new Vector3(-6,-6,.5f),
                    new Vector3(9,8,.75f), new Vector3(-12,10,1) };
                bool geometry = applied && sprite != null;
                for (int v = 0; v < expected.Length && sprite != null; v++) {
                    var local = expected[v];
                    float worldY = local.y * sy * (rotate ? -1 : 1);
                    float z = local.z + (perpendicular ? -worldY : worldY);
                    geometry &= sprite.meshVertices[v].x == local.x && sprite.meshVertices[v].y == local.y
                        && sprite.meshVertices[v].z == z;
                }
                Check(geometry, "visual native tilt step " + step + " part " + i);
            }
            if (step == 1) {
                var root = WallViews().FirstOrDefault();
                var sprite = root == null ? null : root.GetComponent<tk2dSprite>();
                int builds = sprite == null ? 0 : sprite.builds;
                frame.Sequence++;
                Check(ApplyTiltFrame(view, frame) && sprite != null && sprite.builds == builds, "stable wall part skips native rebuild");
            }
            if (step == 4) {
                frame.Sequence++;
                var saved = frame.Parts[6];
                frame.Parts[6] = new DemonWallDeathWire.Part();
                Check(ApplyTiltFrame(view, frame) && WallViews().Length == 6, "visual native tilt shadow removed");
                frame.Parts[6] = saved;
            }
        }
        view.Dispose();
    }

    private static bool ApplyTiltFrame(DemonWallDeathVisual view, DemonWallDeathWire.Frame frame)
    {
        try { return view.Apply(frame); }
        catch (InvalidOperationException ex) {
            Console.WriteLine("TILT_APPLY_REJECTED " + ex.Message);
            return false;
        }
    }
}
