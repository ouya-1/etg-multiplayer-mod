using System;
using UnityEngine;

// refs #939 / parent #928. The runner compiles the complete product Prepare/Apply
// methods. Only native construction and external Unity/game shapes are stubbed.
// This is an offline renderer/cache test, not native or #369/#370 acceptance.
namespace UnityEngine
{
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public static Vector3 zero { get { return new Vector3(0f, 0f, 0f); } }
    }

    public static class Mathf
    {
        // UnityEngine.Mathf.Round 与 System.Math.Round 同为银行家舍入；测试输入避开 .5 边界。
        public static float Round(float value) { return (float)Math.Round((double)value); }
    }

    // 只供 `BraveUtility.QuantizeVector` 使用；公式取自 decompiled/BraveUtility.cs:309-312。
    public static class BraveUtility
    {
        public static Vector3 QuantizeVector(Vector3 vec, float unitsPerUnit)
        {
            return new Vector3(Mathf.Round(vec.x * unitsPerUnit) / unitsPerUnit,
                Mathf.Round(vec.y * unitsPerUnit) / unitsPerUnit,
                Mathf.Round(vec.z * unitsPerUnit) / unitsPerUnit);
        }
    }

    public sealed class Renderer
    {
        public bool enabled = true;
    }

    public sealed class GameObject
    {
        public bool activeSelf = true;
        public void SetActive(bool value) { activeSelf = value; }
    }

    // `position`/`localPosition` 按 Unity 语义联动：手节点挂在控制器 transform 下，
    // 写世界 `position` 也会改 `localPosition`（父级非零时两者不同）。
    public sealed class Transform
    {
        public Quaternion localRotation;
        private Vector3 local;
        public Transform parent;
        public GameObject gameObject = new GameObject();

        public Vector3 localPosition
        {
            get { return local; }
            set { local = value; }
        }

        public Vector3 position
        {
            get
            {
                if (parent == null) return local;
                Vector3 origin = parent.position;
                return new Vector3(origin.x + local.x, origin.y + local.y, origin.z + local.z);
            }
            set
            {
                if (parent == null) { local = value; return; }
                Vector3 origin = parent.position;
                local = new Vector3(value.x - origin.x, value.y - origin.y, value.z - origin.z);
            }
        }
    }
}

public struct Quaternion { public static Quaternion Euler(float x,float y,float z) { return new Quaternion(); } }

public class tk2dBaseSprite
{
    public float HeightOffGround;
    public void ForceRotationRebuild() { }
    public Renderer renderer = new Renderer();
    public Transform transform = new Transform();
    public tk2dSprite[] outlines;
    public int outlineQueries;
    public int depthUpdates;

    // Native `UpdateZDepth` walks the attach chain; the stub only records the call.
    public void UpdateZDepth() { depthUpdates++; }
}

public sealed class tk2dSprite : tk2dBaseSprite { }
public sealed class Gun { public Transform transform; public void HandleSpriteFlip(bool flipped) { } }

public sealed class GunHandController
{
    public GunHandController GunFlipMaster;
    public GameObject gameObject = new GameObject();
    public Transform transform = new Transform();
    public tk2dBaseSprite gunSprite;
    public tk2dSprite handSprite;
    public Transform handTransform = new Transform();
    public Transform handAnchor = new Transform();
    public int factoryCalls;
}

public sealed class AIActor
{
    public GameObject gameObject = new GameObject();
    public GunHandController[] controllers;
    public int discoveryCalls;

    public T[] GetComponentsInChildren<T>(bool includeInactive)
    {
        discoveryCalls++;
        return (T[])(object)controllers;
    }
}

public static class SpriteOutlineManager
{
    public static int queryCalls;

    public static tk2dSprite[] GetOutlineSprites(tk2dBaseSprite sprite)
    {
        queryCalls++;
        sprite.outlineQueries++;
        return sprite.outlines;
    }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static readonly Renderer[] NoRenderers = new Renderer[0];
        private static readonly GunHandController[] NoGunHands = new GunHandController[0];
        private const int ReplicaGunHandLogCap = 12;
        private int replicaGunHandLogs;
        private long replicaGunHandFailures;

        private sealed class ReplicaStackView
        {
            public int id;
            public string actorGuid;
            public AIActor actor;
            public GunHandController[] gunHands = NoGunHands;
            public tk2dBaseSprite gunHandsGunSprite;
            public ReplicaGunHandStack[] gunHandStacks;
        }

        // Native factory boundary only: no Prepare/Apply behavior is reproduced.
        private ReplicaGunHandStack BuildReplicaGunHandStack(GunHandController controller, AIActor actor)
        {
            controller.factoryCalls++;
            // Native hand node is a child of the controller; the parent sits away from the origin
            // so a world-space follow and a local-space restore cannot be confused.
            controller.transform.localPosition = new Vector3(10f, 20f, 0f);
            controller.handTransform.parent = controller.transform;
            controller.handTransform.localPosition = new Vector3(0.5f, 0.5f, 0f);
            return new ReplicaGunHandStack
            {
                gun = new Gun(),
                sprite = controller.gunSprite,
                hand = controller.handSprite,
                handTransform = controller.handTransform,
                handAnchor = controller.handAnchor,
                handRestPosition = controller.handTransform.localPosition
            };
        }

        private static string ReplicaNodePath(AIActor actor, Transform transform) { return "stub"; }
        private void LogBoth(string message) { }

        private static int assertions;
        private static int failures;

        private static void Check(bool passed, string name)
        {
            assertions++;
            if (passed) return;
            failures++;
            Console.WriteLine("FAIL " + name);
        }

        private static bool Near(Vector3 a, Vector3 b)
        {
            return Math.Abs(a.x - b.x) < 0.0001f && Math.Abs(a.y - b.y) < 0.0001f
                && Math.Abs(a.z - b.z) < 0.0001f;
        }

        private static tk2dSprite[] NewOutlines()
        {
            return new tk2dSprite[]
            {
                new tk2dSprite(), null,
                new tk2dSprite { renderer = null }, new tk2dSprite()
            };
        }

        private static void Seed(tk2dBaseSprite sprite, bool visible)
        {
            sprite.renderer.enabled = !visible;
            for (int i = 0; i < sprite.outlines.Length; i++)
                if (sprite.outlines[i] != null && sprite.outlines[i].renderer != null)
                    sprite.outlines[i].renderer.enabled = !visible;
        }

        private static void CheckSprite(tk2dBaseSprite sprite, bool visible, string label)
        {
            Check(sprite.renderer.enabled == visible, label + " body renderer");
            for (int i = 0; i < sprite.outlines.Length; i++)
                if (sprite.outlines[i] != null && sprite.outlines[i].renderer != null)
                    Check(sprite.outlines[i].renderer.enabled == visible, label + " outline " + i);
        }

        public static int Main()
        {
            GunHandController[] controllers = new GunHandController[2];
            for (int i = 0; i < controllers.Length; i++)
            {
                controllers[i] = new GunHandController
                {
                    gunSprite = new tk2dBaseSprite { outlines = NewOutlines() },
                    handSprite = new tk2dSprite { outlines = NewOutlines() }
                };
            }
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            AIActor actor = new AIActor { controllers = controllers };
            ReplicaStackView view = new ReplicaStackView { id = 939, actorGuid = "offline", actor = actor };
            plugin.PrepareReplicaGunHands(view);
            Check(plugin.replicaGunHandFailures == 0, "Prepare completes without a swallowed exception");
            Check(actor.discoveryCalls == 1, "one controller lookup at binding");
            int bindingQueries = SpriteOutlineManager.queryCalls;
            // Capture the binding-time start position before any Apply call moves the hand.
            Vector3 rest = controllers[0].handTransform.localPosition;
            Check(Near(rest, new Vector3(0.5f, 0.5f, 0f)), "factory seed leaves hand at its start position");

            for (int combination = 0; combination < 4; combination++)
            {
                bool gunVisible = (combination & 1) != 0;
                bool handVisible = (combination & 2) != 0;
                string label = "gun=" + gunVisible + " hand=" + handVisible;
                for (int repeat = 0; repeat < 3; repeat++)
                {
                    for (int i = 0; i < controllers.Length; i++)
                    {
                        Seed(controllers[i].gunSprite, gunVisible);
                        Seed(controllers[i].handSprite, handVisible);
                    }
                    plugin.ApplyReplicaGunHandControllers(view, new EnemyGunPose(), true, gunVisible, handVisible);
                    for (int i = 0; i < controllers.Length; i++)
                    {
                        string item = label + " repeat=" + repeat + " controller=" + i;
                        Check(controllers[i].gameObject.activeSelf == (gunVisible || handVisible), item + " node");
                        CheckSprite(controllers[i].gunSprite, gunVisible, item + " gun");
                        CheckSprite(controllers[i].handSprite, handVisible, item + " hand");
                    }
                    Check(SpriteOutlineManager.queryCalls == bindingQueries, label + " Apply does not query outlines");
                }
            }

            Check(view.gunHandStacks[0].gunDrawn.Length + view.gunHandStacks[1].gunDrawn.Length == 6, "both guns and outlines cached");
            Check(view.gunHandStacks[0].handDrawn.Length + view.gunHandStacks[1].handDrawn.Length == 6, "both hands and outlines cached");
            Check(bindingQueries == 4, "one outline lookup per created gun/hand at binding");
            for (int i = 0; i < controllers.Length; i++)
            {
                Check(controllers[i].factoryCalls == 1, "factory called once for controller " + i);
                Check(controllers[i].gunSprite.outlineQueries == 1, "gun queried once for controller " + i);
                Check(controllers[i].handSprite.outlineQueries == 1, "hand queried once for controller " + i);
            }

            // #960 / decompiled/PlayerHandController.cs:53-64: follow `attachPoint` every LateUpdate,
            // quantised at 16 units; missing/inactive attachPoint restores the cached start and hides
            // this hand's own renderers (body + outline).
            Check(view.gunHandStacks != null && view.gunHandStacks.Length == 2, "both stacks keep follow state");
            Check(view.gunHandStacks[0].handDrawn.Length == 3, "first hand caches body and two outlines");
            Check(view.gunHandStacks[1].handDrawn.Length == 3, "second hand caches body and two outlines");

            controllers[0].handAnchor.position = new Vector3(1.03f, 2.97f, 0f);
            controllers[1].handAnchor.position = new Vector3(-0.02f, 0.03f, 0f);
            plugin.ApplyReplicaGunHandControllers(view, new EnemyGunPose(), true, true, true);
            Check(Near(controllers[0].handTransform.position, new Vector3(1f, 3f, 0f)),
                "first hand snaps to quantised attach point");
            Check(Near(controllers[1].handTransform.position, new Vector3(0f, 0f, 0f)),
                "second hand snaps to its own quantised attach point");

            controllers[0].handAnchor.position = new Vector3(2.03f, -1.03f, 0.03f);
            plugin.ApplyReplicaGunHandControllers(view, new EnemyGunPose(), true, true, true);
            Check(Near(controllers[0].handTransform.position, new Vector3(2f, -1f, 0f)),
                "stable visibility still follows a moved attach point");
            Check(controllers[1].handTransform.position.x == 0f && controllers[1].handTransform.position.y == 0f,
                "other stack is not disturbed by the moved one");

            controllers[0].handAnchor.gameObject.activeSelf = false;
            int depthBefore = controllers[0].handSprite.depthUpdates;
            plugin.ApplyReplicaGunHandControllers(view, new EnemyGunPose(), true, true, true);
            Check(Near(controllers[0].handTransform.localPosition, rest),
                "inactive attach point restores the cached start position");
            for (int n = 0; n < view.gunHandStacks[0].handDrawn.Length; n++)
                Check(!view.gunHandStacks[0].handDrawn[n].enabled,
                    "inactive attach point hides this hand renderer " + n);
            for (int n = 0; n < view.gunHandStacks[1].handDrawn.Length; n++)
                Check(view.gunHandStacks[1].handDrawn[n].enabled,
                    "other hand renderer stays visible " + n);
            // Native `LateUpdate` ends with `UpdateZDepth()` on both branches (PlayerHandController.cs:88).
            Check(controllers[0].handSprite.depthUpdates == depthBefore + 1,
                "inactive restore still refreshes hand depth");

            controllers[0].handAnchor.gameObject.activeSelf = true;
            controllers[1].handAnchor.gameObject.activeSelf = false;
            controllers[0].handAnchor.position = new Vector3(0.02f, 0.02f, 0f);
            plugin.ApplyReplicaGunHandControllers(view, new EnemyGunPose(), true, true, true);
            foreach (Renderer renderer in view.gunHandStacks[0].handDrawn)
                Check(renderer.enabled, "inactive second anchor preserves the first hand");
            Check(Near(controllers[0].handTransform.position, new Vector3(0f, 0f, 0f)),
                "reactivated attach point resumes following");
            for (int n = 0; n < view.gunHandStacks[0].handDrawn.Length; n++)
                Check(view.gunHandStacks[0].handDrawn[n].enabled,
                    "reactivated attach point restores hand renderer " + n);

            Console.WriteLine("GUNHAND-OUTLINE passed=" + (assertions - failures) + " failed=" + failures
                + " combinations=4 applyCalls=12 outlineQueries=" + SpriteOutlineManager.queryCalls
                + " nativeUnityExecution=False");
            return failures == 0 ? 0 : 1;
        }
    }
}
