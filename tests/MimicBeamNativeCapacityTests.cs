using System;
using UnityEngine;

// Resize and index filling are extracted unchanged from the shipped native source.
// Vertex values are test inputs, not a replacement for native beam geometry.
public partial class NativeBeamCapacity
{
    public Vector2[] meshUvs;
    public Vector3[] meshVertices;
    public Color32[] meshColors;
    public int[] meshIndices;
    public readonly Mesh mesh = new Mesh();

    public void Update(int quads)
    {
        Resize(quads * 4, quads * 6);
        for (int i = 0; i < quads * 4; i++)
        {
            meshVertices[i] = new Vector3(i / 4f, i % 2, 0);
            meshUvs[i] = new Vector2(i < 4 ? .125f : .5f, .75f);
            meshColors[i] = new Color32(11, 22, 33, 244);
        }
        tk2dSpriteGeomGen.SetTiledSpriteIndices(meshIndices, 0, 0,
            new tk2dSpriteDefinition { indices = new[] { 0, 1, 2, 2, 3, 0 } }, new Vector2(),
            delegate(out int vertices, out int indices, tk2dSpriteDefinition definition, Vector2 dimensions)
            { vertices = quads * 4; indices = quads * 6; });
        mesh.vertices = meshVertices; mesh.uv = meshUvs; mesh.colors32 = meshColors;
        mesh.normals = new Vector3[meshVertices.Length]; mesh.triangles = meshIndices;
    }
}

public partial class tk2dSpriteDefinition { public int[] indices; }
public partial class tk2dTiledSprite
{
    public delegate void OverrideGetTiledSpriteGeomDescDelegate(out int vertices, out int indices,
        tk2dSpriteDefinition definition, Vector2 dimensions);
}
public static partial class tk2dSpriteGeomGen
{
    public static void GetTiledSpriteGeomDesc(out int vertices, out int indices,
        tk2dSpriteDefinition definition, Vector2 dimensions)
    { throw new InvalidOperationException("Capacity fixture must provide the native override descriptor."); }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static void NativeCapacityChecks(tk2dSpriteCollectionData collection)
        {
            foreach (bool beholster in new[] { false, true })
            {
                string label = beholster ? "beholster" : "doorlord";
                var host = new EtgMultiplayerPlugin { hosting = true };
                var client = new EtgMultiplayerPlugin { IsClient = true };
                var actor = host.AddEnemy(17, 0, 0);
                var replica = client.AddEnemy(17, -100, -100);
                actor.EnemyGuid = replica.EnemyGuid = beholster ? BeholsterBeamGuid : MimicBeamGuid;
                Component beam; var shooter = host.AddBeamShooter(actor, collection, out beam);
                BeholsterController controller = null;
                if (beholster)
                {
                    controller = actor.gameObject.AddComponent<BeholsterController>();
                    controller.LaserBeam = beam.GetComponent<BasicBeamController>();
                    var prefab = new GameObject("capacity-beholster").AddComponent<AIActor>();
                    var owner = prefab.gameObject.AddComponent<BeholsterController>();
                    owner.beamModule = new ProjectileModule();
                    var projectile = new GameObject("capacity-projectile").AddComponent<Projectile>();
                    projectile.gameObject.AddComponent<tk2dBaseSprite>().Collection = collection;
                    owner.beamModule.projectiles.Add(projectile);
                    EnemyDatabase.Prefabs[BeholsterBeamGuid] = prefab;
                }
                var capacity = new NativeBeamCapacity();
                beam.GetComponent<MeshFilter>().sharedMesh = capacity.mesh;
                Time.unscaledTime = 700;
                foreach (int quads in new[] { 3, 4, 20, 26, 40, 60, 4 })
                {
                    capacity.Update(quads);
                    if (quads == 4 && capacity.meshVertices.Length == 100)
                        Check(capacity.meshVertices.Length == 100 && capacity.meshIndices.Length == 102,
                            "native independent growth 100/102 " + label);
                    host.sent.Clear(); Time.unscaledTime += .06f; Instance = host;
                    if (beholster) BeholsterBeamPostfix(controller); else MimicBeamShooterPostfix(shooter);
                    var captured = Last(host);
                    if (captured != null) Deliver(client, host, 17, captured.Sequence, true);
                    client.TickMimicBeams(.05f);
                    MimicBeamView view; client.mimicBeamViews.TryGetValue(17, out view);
                    bool exact = view != null && view.mesh.vertices.Length == capacity.meshVertices.Length
                        && view.mesh.triangles.Length == capacity.meshIndices.Length;
                    if (exact)
                    {
                        for (int i = 0; i < capacity.meshIndices.Length; i++)
                            exact &= view.mesh.triangles[i] == capacity.meshIndices[i];
                        for (int i = 0; i < capacity.meshVertices.Length; i++)
                            exact &= Math.Abs(view.mesh.vertices[i].x - capacity.meshVertices[i].x) < .02f
                                && Math.Abs(view.mesh.uv[i].x - capacity.meshUvs[i].x) < .0001f
                                && view.mesh.colors32[i].a == capacity.meshColors[i].a;
                    }
                    Check(captured != null && client.Visible(17) && exact,
                        "native capacity capture replay " + label + "/" + quads);
                    bool padded = true;
                    for (int i = quads * 6; i < capacity.meshIndices.Length; i++)
                        padded &= capacity.meshIndices[i] == 0;
                    Check(padded, "native index padding zeroed " + label + "/" + quads);
                }
                bool continuous = true;
                for (int i = 0; i < 40; i++)
                {
                    Time.unscaledTime += .06f; host.sent.Clear(); Instance = host;
                    if (beholster) BeholsterBeamPostfix(controller); else MimicBeamShooterPostfix(shooter);
                    DeliverLast(client, host, 17, i % 2 == 0);
                    client.TickMimicBeams(.05f);
                    continuous &= client.Visible(17);
                }
                Check(continuous && host.mimicBeamGeometryRejected == 0 && host.mimicBeamTxVisible == 47,
                    "native capacity lease stays fresh " + label);
                int before = host.sent.Count; Mesh.GeometryReads = 0;
                Time.unscaledTime += .001f; Instance = host;
                if (beholster) BeholsterBeamPostfix(controller); else MimicBeamShooterPostfix(shooter);
                Check(host.sent.Count == before && Mesh.GeometryReads == 0,
                    "native capacity throttled before geometry " + label);
                Time.unscaledTime += .351f; client.TickMimicBeams(.05f);
                Check(!client.Visible(17), "native capacity lost stream expires " + label);
                Time.unscaledTime += .06f; host.sent.Clear();
                beam.GetComponent<MeshRenderer>().enabled = false;
                if (beholster) BeholsterBeamPostfix(controller); else MimicBeamShooterPostfix(shooter);
                DeliverLast(client, host, 17, false); client.TickMimicBeams(.05f);
                Check(host.mimicBeamTxCease == 1 && !client.Visible(17), "native capacity cease preserved " + label);
                client.ClearMimicBeams(); host.ClearMimicBeams(); EnemyDatabase.Prefabs.Clear();
            }
        }
    }
}
