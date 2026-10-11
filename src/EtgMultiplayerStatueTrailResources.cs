using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace EtgMultiplayer
{
    // Statue-eye COMBAT trail resource resolution (r87, WORLD-point revision).  The
    // native BossStatueController authors its red eye trails as a pure-GameObject
    // child tree (a root Transform plus one or more children that each carry only a
    // TrailRenderer).  The authority samples its *live* instance (the controller's
    // private m_currentEyeVfx) and ships the LIVE world-space point history
    // (TrailRenderer.GetPositions), so the client draws exactly what the host drew.
    //
    // PER-RESOURCE SEMANTIC CHILD IDENTITY.  Earlier revisions keyed a child by its
    // index in GetComponentsInChildren order.  That order is not a stable identity
    // across two independently-loaded resources (a prefab and its clone, or a
    // re-authored tree), so a trail could silently bind to a different child.  This
    // revision derives the id from the child's *authored semantic path*: the
    // concatenation of each GameObject name along the path from the VFX root to the
    // child, hashed into a nonzero uint (StableId).  The authored child names
    // ('trail mix', 'trail mix 1', ...) are stable per resource, so the id is
    // identical on host and client without ever reading a process-local handle.
    //
    // The other authored numbers this file exposes:
    //   * Level    - BossStatueController.m_level (0..3), which selects the authored
    //                trail resource.
    //   * Nodes[i] - each child TrailRenderer's WORLD points (GetPositions) plus its
    //                width endpoints, cap/corner vertices, alignment, texture mode and
    //                material *name* key.
    //
    // The resources object also exposes the *authored prefab lookup* used by the
    // client: given the authoritative level it returns the GameObject template the
    // native controller would have instantiated.  The client clones only the visual
    // (Transform + TrailRenderer) children, so it never runs a native controller.  A
    // GetInstanceID() is NEVER used for identity or material; only the authored name
    // and the semantic child path are.
    public sealed class StatueTrailResources
    {
        // The number of children the native LevelUpCR parents to the actor.  Bounded so
        // a malformed prefab can never make a client build an unbounded tree.
        public const int MaxNodes = 4;

        private static readonly FieldInfo EyeVfxField = typeof(BossStatueController).GetField(
            "m_currentEyeVfx", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo LevelField = typeof(BossStatueController).GetField(
            "m_level", BindingFlags.Instance | BindingFlags.NonPublic);

        // The PATH-SEPARATOR used to fold a child's authored name path into one key.
        private const char PathSeparator = '/';

        // The stable wire identity for a child: FNV-1a over its authored name path from
        // the VFX root.  Never zero (a zero hash is remapped), so id 0 keeps its "no
        // node" meaning.  Deterministic and identical on host and client because it
        // depends only on the authored GameObject names, never on any runtime handle.
        public static uint StableId(string path)
        {
            if (string.IsNullOrEmpty(path)) return 1u;
            unchecked
            {
                uint hash = 2166136261u;
                for (int i = 0; i < path.Length; i++)
                {
                    hash ^= path[i];
                    hash *= 16777619u;
                }
                return hash == 0u ? 1u : hash;
            }
        }

        // Builds the authored name path (root child name + ancestors) for a Transform,
        // descending to (but excluding) the VFX root.  Returns null when the transform
        // is not actually under the given root, so a stray child can never be sampled.
        private static string PathOf(Transform root, Transform child)
        {
            if (root == null || child == null || ReferenceEquals(root, child)) return null;
            string path = child.gameObject.name;
            Transform current = child.parent;
            for (; current != null && !ReferenceEquals(current, root); current = current.parent)
                path = current.gameObject.name + PathSeparator + path;
            return ReferenceEquals(current, root) ? path : null;
        }

        public sealed class Node
        {
            public uint Id;
            // WORLD-space polyline sampled from TrailRenderer.GetPositions (x,y,z per
            // point, vertex order preserved).
            public float[] WorldPoints;
            public float StartWidth;
            public float EndWidth;
            public float WidthMultiplier;
            public uint NumCornerVertices;
            public uint NumCapVertices;
            public uint Alignment;
            public uint TextureMode;
            // Stable authored material name (null == no hint).  Never a process-local id.
            public string MaterialKey;
            // The authored renderer's own enabled flag, so a host that has disabled a
            // renderer reports it rather than claiming every node is visible.
            public bool Enabled;
            public int PointCount { get { return WorldPoints == null ? 0 : WorldPoints.Length / 3; } }
        }

        // Reads the authored level for a controller without touching gameplay state.  A
        // null controller, a missing field, or an out-of-range value answers -1 so the
        // caller can fail closed rather than guess a level.
        public static int LevelOf(BossStatueController controller)
        {
            if (controller == null || LevelField == null) return -1;
            object raw = LevelField.GetValue(controller);
            if (!(raw is int)) return -1;
            int level = (int)raw;
            return level >= 0 && level < StatueTrailWire.LevelCount ? level : -1;
        }

        // The live eye-trail VFX root the controller instantiated (its private
        // m_currentEyeVfx), or null while it has not transformed yet.  Read-only lookup.
        public static GameObject EyeVfxOf(BossStatueController controller)
        {
            if (controller == null || EyeVfxField == null) return null;
            GameObject vfx = EyeVfxField.GetValue(controller) as GameObject;
            return vfx != null && vfx.activeInHierarchy ? vfx : null;
        }

        // The authored trail prefab for an authoritative level (CurrentLevel.EyeTrailVFX).
        // Never instantiated here; the client clones only its pure TrailRenderer children.
        public static GameObject PrefabForLevel(BossStatueController controller, int level)
        {
            if (controller == null || controller.levelData == null
                || level < 0 || level >= controller.levelData.Count) return null;
            BossStatueController.LevelData data = controller.levelData[level];
            return data == null ? null : data.EyeTrailVFX;
        }

        // Samples the live authored trail tree.  Every child TrailRenderer becomes one
        // node carrying its LIVE world points (TrailRenderer.GetPositions).  A child with
        // no TrailRenderer, a bad world point or an empty history is reported (false) so
        // the caller never silently drops authored geometry.  The returned *visible* flag
        // is the authored renderer state: true iff at least one authored TrailRenderer is
        // currently enabled, so a host that has (transiently) disabled the effect reports
        // "empty" instead of falsely claiming a visible trail.
        public static bool Sample(BossStatueController controller, out Node[] nodes, out bool visible)
        {
            nodes = null; visible = false;
            GameObject root = EyeVfxOf(controller);
            if (root == null) return false;
            TrailRenderer[] renderers = root.GetComponentsInChildren<TrailRenderer>(true);
            if (renderers == null || renderers.Length == 0 || renderers.Length > MaxNodes) return false;
            List<Node> result = new List<Node>(renderers.Length);
            HashSet<uint> ids = new HashSet<uint>();
            for (int i = 0; i < renderers.Length; i++)
            {
                TrailRenderer renderer = renderers[i];
                if (renderer == null) return false;
                Transform transform = renderer.transform;
                string path = PathOf(root.transform, transform);
                if (string.IsNullOrEmpty(path)) return false;
                uint id = StableId(path);
                if (id == 0u || !ids.Add(id)) return false;   // duplicate/zero identity fails closed
                int count = renderer.positionCount;
                if (count < 0 || count > StatueTrailWire.MaxPoints) return false;
                Vector3[] raw = new Vector3[count];
                int got = renderer.GetPositions(raw);
                if (got != count) return false;
                float[] points = new float[got * 3];
                for (int p = 0; p < got; p++)
                {
                    Vector3 point = raw[p];
                    if (!StatueTrailGeometry.PointOk(point.x, point.y, point.z)) return false;
                    points[p * 3] = point.x; points[p * 3 + 1] = point.y; points[p * 3 + 2] = point.z;
                }
                result.Add(new Node {
                    Id = id,
                    WorldPoints = points,
                    StartWidth = renderer.startWidth,
                    EndWidth = renderer.endWidth,
                    WidthMultiplier = renderer.widthMultiplier,
                    NumCornerVertices = (uint)Mathf.Max(0, renderer.numCornerVertices),
                    NumCapVertices = (uint)Mathf.Max(0, renderer.numCapVertices),
                    Alignment = (uint)renderer.alignment,
                    TextureMode = (uint)renderer.textureMode,
                    MaterialKey = MaterialKey(renderer),
                    Enabled = renderer.enabled && renderer.gameObject.activeInHierarchy });
                if (renderer.enabled && renderer.gameObject.activeInHierarchy) visible = true;
            }
            nodes = result.ToArray();
            return true;
        }

        // Validates that a cloned authored tree is a *pure* trail VFX before the client
        // poses or enables it: every component in the whole hierarchy must be a Transform
        // (implicitly present on every GameObject) or a TrailRenderer.  A single foreign
        // component (a script, a collider, a ParticleSystem, an Animator...) means the
        // authored resource would run behaviour the client must never run, so admission
        // fails closed.  Scanned with includeInactive=true so a staged/inactive clone is
        // still fully checked.
        public static void AssertPureTrailTree(GameObject root)
        {
            if (root == null) throw new InvalidOperationException("Statue trail resource root missing");
            Component[] components = root.GetComponentsInChildren<Component>(true);
            if (components == null) throw new InvalidOperationException("Statue trail components unavailable");
            for (int i = 0; i < components.Length; i++)
            {
                Component component = components[i];
                if (component == null) continue;
                if (component is TrailRenderer) continue;
                if (component is Transform) continue;
                throw new InvalidOperationException("Statue trail resource is not a pure renderer tree ("
                    + component.GetType().Name + ")");
            }
        }

        // The authored material identity as a *stable, cross-process* string key: the
        // shared material's name (e.g. the authored trail material's asset name).  This
        // is deliberately NOT GetInstanceID(), which is a per-process runtime handle and
        // would make two legitimately-equal materials compare unequal across host/client.
        // A null/unnamed material answers null ("no hint"); the client then falls back to
        // the authored template renderer's own material rather than a generic one.
        public static string MaterialKey(Renderer renderer)
        {
            Material material = renderer == null ? null : renderer.sharedMaterial;
            if (material == null) return null;
            string name = material.name;
            return string.IsNullOrEmpty(name) ? null : name;
        }
    }
}
