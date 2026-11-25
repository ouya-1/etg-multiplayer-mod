using System;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const string RogueBeamFiringTag = "rogue-beam-firing";
        private SpeculativeRigidbody clientPilotBoundsBody;
        private IntVector2 clientPilotBoundsLowerLeft;
        private IntVector2 clientPilotBoundsUpperRight;

        private static void StampRogueBeamDamageFlag(Renderer renderer, string identity, PastSceneWire.Frame frame)
        {
            if (renderer == null || frame == null || identity == null
                || !identity.StartsWith("rogue-beam/", StringComparison.Ordinal)) return;
            BasicBeamController beam = renderer.GetComponent<BasicBeamController>();
            if (beam != null && beam.State == BasicBeamController.BeamState.Firing && beam.HitsPlayers)
                frame.Text = RogueBeamFiringTag;
        }

        private void TickClientPilotPastPlay()
        {
            if (!sessionStarted || !IsClient || !pastSceneActive || !pastSceneIsPilot || !GameManager.HasInstance)
            {
                ClearClientPilotPastPlay();
                return;
            }
            GameManager gm = GameManager.Instance;
            PlayerController player = gm.PrimaryPlayer;
            CameraController cam = gm.MainCameraController;
            bool activeCombat = !gm.IsLoadingLevel && !pastSceneLocked && cam != null && cam.ManualControl
                && player is PlayerSpaceshipController && player.specRigidbody != null
                && player.healthHaver != null && player.healthHaver.IsAlive && !IsNetworkGhost(player);
            if (!activeCombat)
            {
                ClearClientPilotPastPlay();
                return;
            }
            clientPilotBoundsLowerLeft = PhysicsEngine.UnitToPixel(
                BraveUtility.ViewportToWorldpoint(new Vector2(0f, 0f), ViewportType.Gameplay));
            clientPilotBoundsUpperRight = PhysicsEngine.UnitToPixel(
                BraveUtility.ViewportToWorldpoint(new Vector2(1f, 1f), ViewportType.Gameplay));
            if (clientPilotBoundsBody != player.specRigidbody)
            {
                ClearClientPilotPastPlay();
                clientPilotBoundsBody = player.specRigidbody;
                clientPilotBoundsBody.MovementRestrictor = (SpeculativeRigidbody.MovementRestrictorDelegate)Delegate.Combine(
                    clientPilotBoundsBody.MovementRestrictor,
                    new SpeculativeRigidbody.MovementRestrictorDelegate(ClientPilotCameraBoundsRestrictor));
            }
            TickClientRogueBeamDamage(player);
        }

        private void ClearClientPilotPastPlay()
        {
            if (clientPilotBoundsBody == null) return;
            clientPilotBoundsBody.MovementRestrictor = (SpeculativeRigidbody.MovementRestrictorDelegate)Delegate.Remove(
                clientPilotBoundsBody.MovementRestrictor,
                new SpeculativeRigidbody.MovementRestrictorDelegate(ClientPilotCameraBoundsRestrictor));
            clientPilotBoundsBody = null;
        }

        private void ClientPilotCameraBoundsRestrictor(SpeculativeRigidbody specRigidbody,
            IntVector2 prevPixelOffset, IntVector2 pixelOffset, ref bool validLocation)
        {
            if (!validLocation || specRigidbody == null || specRigidbody.PixelColliders == null
                || specRigidbody.PixelColliders.Count == 0) return;
            PixelCollider primary = specRigidbody.PixelColliders[0];
            PixelCollider top = specRigidbody.PixelColliders[Math.Min(1, specRigidbody.PixelColliders.Count - 1)];
            if (primary.LowerLeft.x < clientPilotBoundsLowerLeft.x && pixelOffset.x < prevPixelOffset.x)
                validLocation = false;
            else if (primary.UpperRight.x > clientPilotBoundsUpperRight.x && pixelOffset.x > prevPixelOffset.x)
                validLocation = false;
            else if (primary.LowerLeft.y < clientPilotBoundsLowerLeft.y && pixelOffset.y < prevPixelOffset.y)
                validLocation = false;
            else if (top.UpperRight.y > clientPilotBoundsUpperRight.y && pixelOffset.y > prevPixelOffset.y)
                validLocation = false;
        }

        private void TickClientRogueBeamDamage(PlayerController player)
        {
            if (player == null || player.IsDodgeRolling || player.healthHaver == null
                || !player.healthHaver.IsAlive || !player.healthHaver.IsVulnerable
                || player.specRigidbody == null || player.specRigidbody.HitboxPixelCollider == null) return;
            PixelCollider hitbox = player.specRigidbody.HitboxPixelCollider;
            Vector2 boxMin = hitbox.UnitBottomLeft;
            Vector2 boxMax = hitbox.UnitTopRight;
            Vector2 boxCenter = (boxMin + boxMax) * 0.5f;
            Vector3 c0 = new Vector3(boxMin.x, boxMin.y, 0f);
            Vector3 c1 = new Vector3(boxMax.x, boxMin.y, 0f);
            Vector3 c2 = new Vector3(boxMax.x, boxMax.y, 0f);
            Vector3 c3 = new Vector3(boxMin.x, boxMax.y, 0f);

            foreach (PastSceneVisual visual in pastSceneViews.Values)
            {
                if (visual == null || !visual.IsAlive() || !visual.RogueBeamDamaging
                    || !visual.RendererEnabled || !BeamMeshOverlapsWorldBox(visual.CurrentMesh, visual.RootTransform, c0, c1, c2, c3))
                    continue;
                Transform tf = visual.RootTransform;
                Vector2 dir = boxCenter - new Vector2(tf.position.x, tf.position.y);
                if (dir.sqrMagnitude < 0.0001f) dir = Vector2.down;
                else dir.Normalize();
                player.healthHaver.ApplyDamage(0.5f, dir, "H.M. Absolution", CoreDamageTypes.None,
                    DamageCategory.Normal, false, hitbox, false);
                return;
            }
        }

        private static bool BeamMeshOverlapsWorldBox(Mesh mesh, Transform tf,
            Vector3 c0, Vector3 c1, Vector3 c2, Vector3 c3)
        {
            if (mesh == null || tf == null) return false;
            Vector3[] verts = mesh.vertices;
            if (verts == null || verts.Length < 3 || mesh.subMeshCount <= 0) return false;
            Vector3 p0 = tf.InverseTransformPoint(c0);
            Vector3 p1 = tf.InverseTransformPoint(c1);
            Vector3 p2 = tf.InverseTransformPoint(c2);
            Vector3 p3 = tf.InverseTransformPoint(c3);
            float minX = Mathf.Min(Mathf.Min(p0.x, p1.x), Mathf.Min(p2.x, p3.x));
            float maxX = Mathf.Max(Mathf.Max(p0.x, p1.x), Mathf.Max(p2.x, p3.x));
            float minY = Mathf.Min(Mathf.Min(p0.y, p1.y), Mathf.Min(p2.y, p3.y));
            float maxY = Mathf.Max(Mathf.Max(p0.y, p1.y), Mathf.Max(p2.y, p3.y));
            Bounds bounds = mesh.bounds;
            if (maxX < bounds.min.x || minX > bounds.max.x || maxY < bounds.min.y || minY > bounds.max.y) return false;

            Vector2 q0 = new Vector2(p0.x, p0.y);
            Vector2 q1 = new Vector2(p1.x, p1.y);
            Vector2 q2 = new Vector2(p2.x, p2.y);
            Vector2 q3 = new Vector2(p3.x, p3.y);
            for (int sub = 0; sub < mesh.subMeshCount; sub++)
            {
                int[] tris = mesh.GetTriangles(sub);
                if (RogueBeamMeshOverlapsLocalQuad(verts, tris, q0, q1, q2, q3)) return true;
            }
            return false;
        }

        internal static bool RogueBeamMeshOverlapsLocalQuad(Vector3[] verts, int[] tris,
            Vector2 q0, Vector2 q1, Vector2 q2, Vector2 q3)
        {
            if (verts == null || tris == null || tris.Length < 3) return false;
            float qMinX = Mathf.Min(Mathf.Min(q0.x, q1.x), Mathf.Min(q2.x, q3.x));
            float qMaxX = Mathf.Max(Mathf.Max(q0.x, q1.x), Mathf.Max(q2.x, q3.x));
            float qMinY = Mathf.Min(Mathf.Min(q0.y, q1.y), Mathf.Min(q2.y, q3.y));
            float qMaxY = Mathf.Max(Mathf.Max(q0.y, q1.y), Mathf.Max(q2.y, q3.y));
            Vector2 qCenter = (q0 + q1 + q2 + q3) * 0.25f;

            for (int i = 0; i + 2 < tris.Length; i += 3)
            {
                int i0 = tris[i], i1 = tris[i + 1], i2 = tris[i + 2];
                if ((uint)i0 >= (uint)verts.Length || (uint)i1 >= (uint)verts.Length || (uint)i2 >= (uint)verts.Length) continue;
                Vector2 a = new Vector2(verts[i0].x, verts[i0].y);
                Vector2 b = new Vector2(verts[i1].x, verts[i1].y);
                Vector2 c = new Vector2(verts[i2].x, verts[i2].y);
                float tMinX = Mathf.Min(a.x, Mathf.Min(b.x, c.x));
                float tMaxX = Mathf.Max(a.x, Mathf.Max(b.x, c.x));
                float tMinY = Mathf.Min(a.y, Mathf.Min(b.y, c.y));
                float tMaxY = Mathf.Max(a.y, Mathf.Max(b.y, c.y));
                if (tMaxX < qMinX || tMinX > qMaxX || tMaxY < qMinY || tMinY > qMaxY) continue;

                if (PointInTriangle2D(qCenter, a, b, c)
                    || PointInTriangle2D(q0, a, b, c) || PointInTriangle2D(q1, a, b, c)
                    || PointInTriangle2D(q2, a, b, c) || PointInTriangle2D(q3, a, b, c))
                    return true;
                if (PointInConvexQuad2D(a, q0, q1, q2, q3)
                    || PointInConvexQuad2D(b, q0, q1, q2, q3)
                    || PointInConvexQuad2D(c, q0, q1, q2, q3))
                    return true;
                if (TriangleEdgesOverlapQuad(a, b, c, q0, q1, q2, q3))
                    return true;
            }
            return false;
        }

        private static bool TriangleEdgesOverlapQuad(Vector2 a, Vector2 b, Vector2 c,
            Vector2 q0, Vector2 q1, Vector2 q2, Vector2 q3)
        {
            return SegmentIntersectsQuad2D(a, b, q0, q1, q2, q3)
                || SegmentIntersectsQuad2D(b, c, q0, q1, q2, q3)
                || SegmentIntersectsQuad2D(c, a, q0, q1, q2, q3);
        }

        private static bool SegmentIntersectsQuad2D(Vector2 p0, Vector2 p1, Vector2 q0, Vector2 q1, Vector2 q2, Vector2 q3)
        {
            return SegmentsIntersect2D(p0, p1, q0, q1) || SegmentsIntersect2D(p0, p1, q1, q2)
                || SegmentsIntersect2D(p0, p1, q2, q3) || SegmentsIntersect2D(p0, p1, q3, q0);
        }

        private static float Cross2D(Vector2 a, Vector2 b, Vector2 c)
        {
            return (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x);
        }

        private static bool PointInTriangle2D(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            float d0 = Cross2D(a, b, p);
            float d1 = Cross2D(b, c, p);
            float d2 = Cross2D(c, a, p);
            bool hasNeg = d0 < -1e-5f || d1 < -1e-5f || d2 < -1e-5f;
            bool hasPos = d0 > 1e-5f || d1 > 1e-5f || d2 > 1e-5f;
            return !(hasNeg && hasPos);
        }

        private static bool PointInConvexQuad2D(Vector2 p, Vector2 q0, Vector2 q1, Vector2 q2, Vector2 q3)
        {
            return PointInTriangle2D(p, q0, q1, q2) || PointInTriangle2D(p, q0, q2, q3);
        }

        private static bool SegmentsIntersect2D(Vector2 p0, Vector2 p1, Vector2 q0, Vector2 q1)
        {
            float d0 = Cross2D(q0, q1, p0);
            float d1 = Cross2D(q0, q1, p1);
            float d2 = Cross2D(p0, p1, q0);
            float d3 = Cross2D(p0, p1, q1);
            return ((d0 > 0f && d1 < 0f) || (d0 < 0f && d1 > 0f))
                && ((d2 > 0f && d3 < 0f) || (d2 < 0f && d3 > 0f));
        }

        internal static float ComputeShipRotatePointZ(float aimDegrees)
        {
            float aim = aimDegrees % 360f;
            if (aim > 180f) aim -= 360f;
            else if (aim < -180f) aim += 360f;
            int octant = (int)((472.5f - aim) / 45f) % 8;
            float baseAngle = octant * -45f;
            float delta = aim - baseAngle;
            float quantized = Mathf.Round(delta / 10f) * 10f;
            return -90f + quantized;
        }

        private static void ApplyGhostShipRotation(Peer p, tk2dBaseSprite shipSpr, bool isDodgeRolling)
        {
            if (isDodgeRolling || p == null || shipSpr == null || shipSpr.transform.parent == null
                || shipSpr.transform.parent.name != "PlayerRotatePoint") return;
            ushort rawAngle = p.presGunPlayed ? p.presGunAngle : p.remoteGunAngle;
            float aimDegrees = rawAngle * 360f / 65535f;
            shipSpr.transform.parent.rotation = Quaternion.Euler(0f, 0f, ComputeShipRotatePointZ(aimDegrees));
        }
    }
}
