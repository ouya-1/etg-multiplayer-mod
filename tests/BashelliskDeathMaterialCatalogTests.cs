using System;
using System.Collections.Generic;
using EtgMultiplayer;
using UnityEngine;
using State = EtgMultiplayer.BashelliskDeathMaterials.State;
using Catalog = EtgMultiplayer.BashelliskDeathMaterials.Catalog;

public static partial class BashelliskDeathMaterialsTests
{
    private static Catalog Catalogue(BindingFixture f)
    {
        return new Catalog(new[] { f.source }, f.f.single, f.f.cutout);
    }

    private static bool CatalogRejects(Catalog catalog, uint key, int spriteId, ushort materialId)
    {
        try { return !catalog.Valid(key, spriteId, materialId); }
        catch { return false; }
    }

    private static BashelliskDeathMaterials.SpriteBinding CatalogBinding(Catalog catalog, BindingFixture fixture,
        BashelliskDeathWire.Part part, string label)
    {
        BashelliskDeathMaterials.SpriteBinding result = null;
        try { result = catalog.CreateBinding(part.Collection, part.Sprite, part.Material.MaterialId); }
        catch (InvalidOperationException) { }
        Check(result != null, label);
        return result ?? fixture.Bind(1);
    }

    private static void CatalogCases()
    {
        for (byte kind = 0; kind < 3; kind++)
        {
            var host = new BindingFixture(); var client = new BindingFixture();
            using (var a = Catalogue(host))
            using (var b = Catalogue(client))
            {
                uint key; ushort materialId; var state = new State();
                var sprite = host.Sprite(1, kind);
                sprite.renderer.sharedMaterial.SetColor("_OverrideColor", new Color(7, -2, 3, .5f));
                bool captured = a.Capture(sprite, state, out key, out materialId);
                Check(captured && materialId == 1
                    && key == BossChildrenWire.Key(host.source.name) && state.Kind == kind,
                    "catalog capture " + kind);
                if (!captured)
                {
                    key = BossChildrenWire.Key(host.source.name); materialId = 1;
                    state = new State { Kind = kind };
                    state.Colors[0] = new Color(7, -2, 3, .5f);
                }
                var frame = MaterialFrame(1, 71);
                frame.Parts[0].Collection = key; frame.Parts[0].Sprite = 1;
                frame.Parts[0].Material = BashelliskDeathMaterials.ToWire(state, materialId, 7, 8, -9, true);
                var received = AssembleMaterials(BashelliskDeathWire.Encode(frame, WireProtocol.Revision));
                var part = received == null ? null : received.Parts[0];
                Check(part != null && part.Material != null && part.Material.Kind == kind
                    && part.Material.Layer == 7 && part.Material.SortingLayer == 8
                    && part.Material.SortingOrder == -9 && part.Material.IgnoreTilt,
                    "catalog wire descriptor " + kind);
                if (part == null || part.Material == null) part = frame.Parts[0];
                using (var first = CatalogBinding(b, client, part, "catalog first factory " + kind))
                using (var second = CatalogBinding(b, client, part, "catalog second factory " + kind))
                {
                    var decoded = new State();
                    Check(BashelliskDeathMaterials.FromWire(part.Material, decoded) && first.Apply(part.Sprite, decoded)
                        && second.Apply(part.Sprite, decoded), "catalog cross peer apply " + kind);
                    Check(first.Owned != null && second.Owned != null && first.Owned != second.Owned
                        && first.Owned.mainTexture == client.platform.materialInsts[1].mainTexture
                        && first.Owned.mainTexture != sprite.renderer.sharedMaterial.mainTexture
                        && first.Owned.shader == (kind == 0 ? client.f.lit : kind == 1 ? client.f.single : client.f.cutout),
                        "catalog independent view bindings " + kind);
                    Check(first.Owned != null && first.Owned.GetColor("_OverrideColor").r == 7,
                        "catalog HDR roundtrip " + kind);
                    decoded.Colors[0] = new Color(19, 1, 2, 3);
                    Check(second.Apply(1, decoded) && first.Owned != null
                        && first.Owned.GetColor("_OverrideColor").r == 7,
                        "catalog part state isolation " + kind);
                    var owned = first.Owned; var otherOwned = second.Owned;
                    first.Dispose();
                    Check(owned == null && otherOwned != null && client.platform.materialInsts[1] != null
                        && client.platform.materials[1] != null, "catalog view cleanup ownership " + kind);
                }
            }
        }

        var origin = new BindingFixture();
        using (var catalog = new Catalog(new[] { origin.source, origin.source }, origin.f.single, origin.f.cutout))
        {
            uint key; ushort id; var state = new State();
            var sprite = origin.Sprite();
            int created = Material.created.Count;
            Check(catalog.Capture(sprite, state, out key, out id)
                && Material.created.Count == created, "catalog capture has no owned clone");
            var view = catalog.CreateBinding(BossChildrenWire.Key(origin.source.name), 0, 0);
            Check(Material.created.Count == created, "catalog factory defers material clone");
            Check(view.Apply(0, state), "catalog view alive before catalog dispose");
            var owned = view.Owned;
            catalog.Dispose();
            Check(!catalog.Valid(key, 0, id) && !catalog.Capture(sprite, state, out key, out id)
                && key == 0 && id == 0, "catalog disposed closed");
            Check(owned != null && view.Apply(0, state) && origin.platform.materialInsts[0] != null,
                "catalog dispose does not own view");
            view.Dispose();
            Check(owned == null, "catalog view final cleanup");
        }

        for (int change = 0; change < 18; change++)
        {
            var f = new BindingFixture();
            using (var catalog = Catalogue(f))
            {
                var sprite = f.Sprite();
                uint key = BossChildrenWire.Key(f.source.name); ushort id;
                var destination = new State { Queue = 1234 };
                if (change == 0) f.source.inst = new tk2dSpriteCollectionData();
                if (change == 1) f.platform.materials[1] = new Material(f.platform.materials[1]);
                if (change == 2) f.platform.materialInsts[1] = new Material(f.platform.materialInsts[1]);
                if (change == 3) f.platform.materials = new[] { f.platform.materials[0] };
                if (change == 4) f.platform.materialInsts = new[] { f.platform.materialInsts[0] };
                if (change == 5) f.platform.spriteDefinitions[0].materialId = 1;
                if (change == 6) f.platform.spriteDefinitions[0].material = f.platform.materials[1];
                if (change == 7) f.platform.spriteDefinitions[0].materialInst = f.platform.materialInsts[1];
                if (change == 8) f.platform.materialInsts[0].mainTexture = new Texture();
                if (change == 9) f.platform.materialInsts[0].shader = new Shader { name = f.f.lit.name };
                if (change == 10) f.platform.spriteDefinitions[0] = null;
                if (change == 11) UnityEngine.Object.Destroy(f.platform.materials[1]);
                if (change == 12) UnityEngine.Object.Destroy(f.platform);
                if (change == 13) UnityEngine.Object.Destroy(f.source);
                if (change == 14) UnityEngine.Object.Destroy(f.f.single);
                if (change == 15) f.platform.spriteDefinitions = null;
                if (change == 16) f.platform.materials = null;
                if (change == 17) f.platform.materialInsts = null;
                Check(CatalogRejects(catalog, key, 0, 0), "catalog drift invalid " + change);
                Check(!catalog.Capture(sprite, destination, out key, out id) && key == 0 && id == 0
                    && destination.Queue == 1234, "catalog drift atomic " + change);
                Check(RejectConstructor(delegate { catalog.CreateBinding(BossChildrenWire.Key("admitted"), 0, 0); }),
                    "catalog drift factory rejected " + change);
            }
        }

        var admitted = new BindingFixture();
        using (var catalog = Catalogue(admitted))
        {
            uint key; ushort id; var destination = new State { Queue = 321 };
            var foreign = new BindingFixture().Sprite();
            Check(!catalog.Capture(foreign, destination, out key, out id) && destination.Queue == 321
                && key == 0 && id == 0, "catalog same name foreign source");
            var sprite = admitted.Sprite();
            sprite.Collection = admitted.platform;
            Check(!catalog.Capture(sprite, destination, out key, out id), "catalog platform is not admitted source");
            Check(!catalog.Valid(0, 0, 0) && !catalog.Valid(BossChildrenWire.Key("unknown"), 0, 0),
                "catalog unknown key");
            uint known = BossChildrenWire.Key("admitted");
            Check(CatalogRejects(catalog, known, 0, ushort.MaxValue) && CatalogRejects(catalog, known, 0, 1)
                && CatalogRejects(catalog, known, -1, 0) && CatalogRejects(catalog, known, 3, 0),
                "catalog invalid index");
            sprite = admitted.Sprite(); sprite.spriteId = 2;
            Check(catalog.Capture(sprite, destination, out key, out id) && id == 0
                && catalog.Valid(known, 2, 0), "catalog same slot animation");
            var before = admitted.source;
            before.name = "renamed after admission";
            Check(catalog.Capture(sprite, destination, out key, out id) && key == known,
                "catalog pinned key survives object rename");
            sprite.renderer.sharedMaterial.shader = new Shader { name = admitted.f.lit.name };
            destination.Queue = 321;
            Check(!catalog.Capture(sprite, destination, out key, out id) && destination.Queue == 321
                && key == 0 && id == 0, "catalog unknown runtime shader atomic");
            Check(!catalog.Capture(null, destination, out key, out id)
                && !catalog.Capture(sprite, null, out key, out id), "catalog null capture");
        }

        var unsupported = new BindingFixture();
        unsupported.platform.materialInsts[1].shader = new Shader { name = "tk2d/BlendVertexColor" };
        using (var catalog = Catalogue(unsupported))
        {
            uint key; ushort id; var state = new State { Queue = 321 };
            Check(!catalog.Valid(BossChildrenWire.Key("admitted"), 1, 1)
                && !catalog.Capture(unsupported.Sprite(1), state, out key, out id)
                && state.Queue == 321, "catalog unsupported schema rejected");
            Check(catalog.Valid(BossChildrenWire.Key("admitted"), 0, 0), "catalog other supported slot preserved");
        }
        for (int change = 0; change < 10; change++)
        {
            var f = new BindingFixture();
            if (change == 0) f.source.name = null;
            if (change == 1) f.source.name = "";
            if (change == 2) f.source.inst = null;
            if (change == 3) f.platform.materials = null;
            if (change == 4) f.platform.materialInsts = null;
            if (change == 5) f.platform.materials = new Material[0];
            if (change == 6) f.platform.materialInsts = new Material[0];
            if (change == 7) f.platform.materials[0] = null;
            if (change == 8) f.platform.materialInsts[0] = null;
            if (change == 9) f.platform.materialInsts[0].shader = null;
            Check(RejectConstructor(delegate { Catalogue(f); }), "catalog invalid constructor " + change);
        }
        var firstSource = new BindingFixture(); var sameName = new BindingFixture();
        Check(RejectConstructor(delegate {
            new Catalog(new[] { firstSource.source, sameName.source }, firstSource.f.single, firstSource.f.cutout);
        }), "catalog same key distinct references");
        firstSource.source.name = "catalog-1316568374-1798516979";
        sameName.source.name = "catalog-1263840282-484935364";
        Check(BossChildrenWire.Key(firstSource.source.name) == 2310369018u
            && BossChildrenWire.Key(firstSource.source.name) == BossChildrenWire.Key(sameName.source.name),
            "catalog real hash collision fixture");
        Check(RejectConstructor(delegate {
            new Catalog(new[] { firstSource.source, sameName.source }, firstSource.f.single, firstSource.f.cutout);
        }), "catalog hash collision rejected");
        using (var empty = new Catalog(new tk2dSpriteCollectionData[0], firstSource.f.single, firstSource.f.cutout))
            Check(!empty.Valid(1, 0, 0), "catalog empty is not authority");
        CatalogCapacityCases();
        SparseCatalogCases();
    }

    private static BindingFixture SparseFixture()
    {
        var f = new BindingFixture();
        // Authored VFX_Enemy_Collection has twelve slots; slot 11 is null and unused.
        Array.Resize(ref f.platform.materials, 12);
        Array.Resize(ref f.platform.materialInsts, 12);
        for (int i = 2; i < 11; i++)
        {
            f.platform.materials[i] = new Material(f.platform.materials[0]);
            f.platform.materials[i].shader = new Shader { name = "tk2d/BlendVertexColor" };
            f.platform.materialInsts[i] = new Material(f.platform.materials[i]);
        }
        Array.Resize(ref f.platform.spriteDefinitions, 4);
        f.platform.spriteDefinitions[3] = f.Definition(10);
        return f;
    }

    private static Catalog TryCatalogue(BindingFixture f)
    {
        try { return Catalogue(f); }
        catch (InvalidOperationException) { return null; }
    }

    private static bool CatalogDescriptor(Catalog catalog, uint key, int spriteId, bool expected)
    {
        try { return catalog != null && catalog.HasDescriptor(key, spriteId) == expected; }
        catch (InvalidOperationException) { return false; }
    }

    private static void SparseCatalogCases()
    {
        var host = SparseFixture(); var client = SparseFixture();
        uint known = BossChildrenWire.Key("admitted");
        using (var a = TryCatalogue(host))
        using (var b = TryCatalogue(client))
        {
            uint key = 0; ushort id = 0; var state = new State { Queue = 1234 };
            Check(a != null && b != null, "catalog sparse admission");
            Check(a != null && a.Capture(host.Sprite(1), state, out key, out id)
                && key == known && id == 1, "catalog sparse capture");
            Check(b != null && b.Valid(known, 1, 1) && CatalogDescriptor(b, known, 1, true),
                "catalog sparse descriptor");
            Check(b != null && CatalogDescriptor(b, known, 3, false) && !b.Valid(known, 3, 10),
                "catalog sparse legacy schema");
            Check(b != null && !b.Valid(known, 1, 11)
                && RejectConstructor(delegate { b.CreateBinding(known, 1, 11); }),
                "catalog sparse hole is not binding");
            BashelliskDeathMaterials.SpriteBinding view = null;
            if (b != null)
                try { view = b.CreateBinding(known, 1, 1); }
                catch (InvalidOperationException) { }
            using (view)
                Check(view != null && view.Apply(1, state) && view.Owned != null
                    && view.Owned.mainTexture == client.platform.materialInsts[1].mainTexture
                    && view.Owned.mainTexture != host.platform.materialInsts[1].mainTexture,
                    "catalog sparse cross peer ownership");
            host.platform.spriteDefinitions[1] = host.Definition(11);
            state.Queue = 1234;
            var sprite = host.Sprite(); sprite.spriteId = 1;
            Check(a != null && RejectConstructor(delegate { a.HasDescriptor(known, 1); }),
                "catalog sparse newly selected hole rejected");
            Check(a != null && !a.Valid(known, 1, 11)
                && !a.Capture(sprite, state, out key, out id)
                && key == 0 && id == 0 && state.Queue == 1234,
                "catalog sparse selected hole atomic");
        }
        for (int change = 0; change < 8; change++)
        {
            var f = SparseFixture();
            if (change == 0) f.platform.spriteDefinitions[0] = f.Definition(11);
            if (change == 1) f.platform.spriteDefinitions[0].materialId = 11;
            if (change == 2) f.platform.materials[11] = new Material(f.platform.materials[0]);
            if (change == 3) f.platform.materialInsts[11] = new Material(f.platform.materialInsts[0]);
            if (change == 4) f.platform.spriteDefinitions = null;
            if (change == 5)
            {
                f.platform.materials[11] = new Material(f.platform.materials[0]);
                UnityEngine.Object.Destroy(f.platform.materials[11]);
            }
            if (change == 6)
            {
                f.platform.materialInsts[11] = new Material(f.platform.materialInsts[0]);
                UnityEngine.Object.Destroy(f.platform.materialInsts[11]);
            }
            if (change == 7)
            {
                f.platform.materials[11] = new Material(f.platform.materials[0]);
                f.platform.materialInsts[11] = new Material(f.platform.materialInsts[0]);
                f.platform.materialInsts[11].shader = null;
            }
            Check(RejectConstructor(delegate { Catalogue(f); }), "catalog sparse malformed " + change);
        }
        for (int change = 0; change < 6; change++)
        {
            var f = SparseFixture();
            using (var catalog = TryCatalogue(f))
            {
                if (change == 0 || change == 2 || change == 4)
                    f.platform.materials[11] = new Material(f.platform.materials[0]);
                if (change == 1 || change == 2 || change == 5)
                    f.platform.materialInsts[11] = new Material(f.platform.materialInsts[0]);
                if (change == 3) UnityEngine.Object.Destroy(f.platform.materials[10]);
                if (change == 4) UnityEngine.Object.Destroy(f.platform.materials[11]);
                if (change == 5) UnityEngine.Object.Destroy(f.platform.materialInsts[11]);
                var destination = new State { Queue = 1234 };
                uint key; ushort id;
                Check(catalog != null && !catalog.Valid(known, 0, 0),
                    "catalog sparse drift invalid " + change);
                Check(catalog != null && !catalog.Capture(f.Sprite(), destination, out key, out id)
                    && key == 0 && id == 0 && destination.Queue == 1234,
                    "catalog sparse drift atomic " + change);
                Check(catalog != null && RejectConstructor(delegate { catalog.HasDescriptor(known, 3); }),
                    "catalog sparse drift legacy rejected " + change);
                Check(catalog != null && RejectConstructor(delegate { catalog.CreateBinding(known, 0, 0); }),
                    "catalog sparse drift factory rejected " + change);
            }
        }
        foreach (int count in new[] { Catalog.MaxBindings, Catalog.MaxBindings + 1, Catalog.MaxBindings / 2 + 1 })
        {
            var f = SparseFixture();
            Array.Resize(ref f.platform.materials, count);
            Array.Resize(ref f.platform.materialInsts, count);
            if (count == Catalog.MaxBindings)
                using (var catalog = TryCatalogue(f))
                    Check(catalog != null && catalog.Valid(known, 0, 0), "catalog sparse capacity boundary");
            else if (count == Catalog.MaxBindings + 1)
                Check(RejectConstructor(delegate { Catalogue(f); }), "catalog sparse capacity overflow");
            else
            {
                var other = new tk2dSpriteCollectionData { name = "other", inst = f.platform };
                Check(RejectConstructor(delegate { new Catalog(new[] { f.source, other }, f.f.single, f.f.cutout); }),
                    "catalog sparse cumulative capacity");
            }
        }
    }

    private static void CatalogCapacityCases()
    {
        var f = new BindingFixture();
        var sources = new List<tk2dSpriteCollectionData>();
        for (int i = 0; i < Catalog.MaxCollections; i++)
            sources.Add(new tk2dSpriteCollectionData { name = "bounded-" + i, inst = f.platform });
        using (var catalog = new Catalog(sources, f.f.single, f.f.cutout))
            Check(catalog.Valid(BossChildrenWire.Key("bounded-1023"), 0, 0), "catalog collection boundary");
        sources.Add(new tk2dSpriteCollectionData { name = "bounded-extra", inst = f.platform });
        Check(RejectConstructor(delegate { new Catalog(sources, f.f.single, f.f.cutout); }),
            "catalog collection overflow");
        foreach (int count in new[] { Catalog.MaxBindings, Catalog.MaxBindings + 1, Catalog.MaxBindings / 2 + 1 })
        {
            f = new BindingFixture();
            var authored = f.platform.materials[0]; var instance = f.platform.materialInsts[0];
            f.platform.materials = new Material[count]; f.platform.materialInsts = new Material[count];
            for (int i = 0; i < count; i++)
            {
                f.platform.materials[i] = authored; f.platform.materialInsts[i] = instance;
            }
            if (count == Catalog.MaxBindings)
                using (var catalog = Catalogue(f))
                    Check(catalog.Valid(BossChildrenWire.Key("admitted"), 0, 0), "catalog binding boundary");
            else if (count == Catalog.MaxBindings + 1)
                Check(RejectConstructor(delegate { Catalogue(f); }), "catalog binding overflow");
            else
            {
                var other = new tk2dSpriteCollectionData { name = "other", inst = f.platform };
                Check(RejectConstructor(delegate { new Catalog(new[] { f.source, other }, f.f.single, f.f.cutout); }),
                    "catalog cumulative binding overflow");
            }
        }
    }
}
