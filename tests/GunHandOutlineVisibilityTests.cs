using System;
using UnityEngine;

// refs #939 / parent #928. The runner compiles the complete product Prepare/Apply
// methods. Only native construction and external Unity/game shapes are stubbed.
// This is an offline renderer/cache test, not native or #369/#370 acceptance.
namespace UnityEngine
{
    public sealed class Renderer
    {
        public bool enabled = true;
    }

    public sealed class GameObject
    {
        public bool activeSelf = true;
        public void SetActive(bool value) { activeSelf = value; }
    }

    public sealed class Transform { }
}

public class tk2dBaseSprite
{
    public Renderer renderer = new Renderer();
    public Transform transform = new Transform();
    public tk2dSprite[] outlines;
    public int outlineQueries;
}

public sealed class tk2dSprite : tk2dBaseSprite { }
public sealed class Gun { }

public sealed class GunHandController
{
    public GameObject gameObject = new GameObject();
    public tk2dBaseSprite gunSprite;
    public tk2dSprite handSprite;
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
            public Renderer[] gunHandsGunDrawn = NoRenderers;
            public Renderer[] gunHandsHandDrawn = NoRenderers;
        }

        // Native factory boundary only: no Prepare/Apply behavior is reproduced.
        private ReplicaGunHandStack BuildReplicaGunHandStack(GunHandController controller, AIActor actor)
        {
            controller.factoryCalls++;
            return new ReplicaGunHandStack
            {
                gun = new Gun(),
                sprite = controller.gunSprite,
                hand = controller.handSprite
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
                    plugin.ApplyReplicaGunHandControllers(view, gunVisible, handVisible);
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

            Check(view.gunHandsGunDrawn.Length == 6, "both gun bodies and their nonnull outline renderers cached");
            Check(view.gunHandsHandDrawn.Length == 6, "both hand bodies and their nonnull outline renderers cached");
            Check(bindingQueries == 4, "one outline lookup per created gun/hand at binding");
            for (int i = 0; i < controllers.Length; i++)
            {
                Check(controllers[i].factoryCalls == 1, "factory called once for controller " + i);
                Check(controllers[i].gunSprite.outlineQueries == 1, "gun queried once for controller " + i);
                Check(controllers[i].handSprite.outlineQueries == 1, "hand queried once for controller " + i);
            }
            Console.WriteLine("GUNHAND-OUTLINE passed=" + (assertions - failures) + " failed=" + failures
                + " combinations=4 applyCalls=12 outlineQueries=" + SpriteOutlineManager.queryCalls
                + " nativeUnityExecution=False");
            return failures == 0 ? 0 : 1;
        }
    }
}
