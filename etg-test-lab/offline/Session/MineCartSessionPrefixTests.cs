using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public static Vector2 zero { get { return new Vector2(); } }
    }

    public static class Time
    {
        public static int frameCount = 37;
    }

    public static class Mathf
    {
        public static float Abs(float value) { return Math.Abs(value); }
    }
}

public class tk2dBaseSprite
{
    public float HeightOffGround;
    public bool IsPerpendicular;
    public int depthUpdates;
    public void UpdateZDepth() { depthUpdates++; }
}

public class tk2dSpriteAnimator
{
    public tk2dBaseSprite sprite = new tk2dBaseSprite();
}

public class MineCartController
{
    public enum CartOccupationState { EMPTY, PLAYER }
    public CartOccupationState occupation = CartOccupationState.EMPTY;
    public int identityReads;
    public tk2dBaseSprite sprite = new tk2dBaseSprite();
    public tk2dSpriteAnimator childAnimator = new tk2dSpriteAnimator();
    public int GetInstanceID() { identityReads++; return 42; }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        private bool sessionStarted;
        private int wheelCalls;
        private static int checks, failures;

        private int MineCartKey(MineCartController cart) { return 7; }
        private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }

        private void RestateCartWheelAnimation(MineCartController cart, int key, Vector2 step, bool vertical)
        {
            wheelCalls++;
        }

        private static void Check(bool condition, string name)
        {
            checks++;
            if (!condition) failures++;
            Console.WriteLine((condition ? "PASS " : "FAIL ") + name);
        }

        private static void CheckDiagnostics(EtgMultiplayerPlugin plugin, MineCartController cart, string reason)
        {
            Check(cart.identityReads == 1, reason + "/identity-read-once");
            Check(plugin.cartRestateCalls.Count == 1 && plugin.cartRestateCalls[42] == 1,
                reason + "/actual-call-dictionary");
            Check(plugin.cartRestateLastFrame.Count == 1 && plugin.cartRestateLastFrame[42] == Time.frameCount,
                reason + "/actual-frame-dictionary");
            Check(plugin.cartRestateBails.Count == 1 && plugin.cartRestateBails[42].Count == 1
                && plugin.cartRestateBails[42].ContainsKey(reason) && plugin.cartRestateBails[42][reason] == 1,
                reason + "/actual-bail-histogram");
        }

        public static int Run()
        {
            checks = failures = 0;
            MineCartController cart = new MineCartController();
            Instance = null;
            Check(MineCartLateUpdatePrefix(cart), "no-plugin/native-allowed");
            Check(cart.identityReads == 0, "no-plugin/no-cart-access");

            EtgMultiplayerPlugin direct = new EtgMultiplayerPlugin();
            Check(direct.RestateMirroredCartAppearance(cart), "no-session/direct-control-native-allowed");
            CheckDiagnostics(direct, cart, "no-session");

            cart = new MineCartController();
            Instance = new EtgMultiplayerPlugin();
            Check(MineCartLateUpdatePrefix(cart), "no-session/native-allowed");
            Check(cart.identityReads == 0, "no-session/restate-not-entered");
            Check(Instance.cartRestateCalls.Count == 0 && Instance.cartRestateLastFrame.Count == 0
                && Instance.cartRestateBails.Count == 0, "no-session/diagnostics-untouched");
            Check(Instance.cartRestateFrame.Count == 0 && Instance.cartRestateCount.Count == 0
                && Instance.cartAppearanceTicks == 0 && Instance.cartDepthWrites == 0 && Instance.wheelCalls == 0,
                "no-session/mirror-untouched");

            cart = new MineCartController();
            Instance = new EtgMultiplayerPlugin { sessionStarted = true };
            Check(MineCartLateUpdatePrefix(cart), "online-true/native-allowed");
            CheckDiagnostics(Instance, cart, "no-table");
            Check(Instance.cartAppearanceTicks == 0 && Instance.wheelCalls == 0,
                "online-true/no-mirror-work");

            cart = new MineCartController();
            Instance = new EtgMultiplayerPlugin { sessionStarted = true };
            Instance.cartRiders.Add(7, new List<int> { 1 });
            Check(!MineCartLateUpdatePrefix(cart), "online-false/native-skipped");
            CheckDiagnostics(Instance, cart, "restating");
            Check(Instance.cartAppearanceTicks == 1 && Instance.wheelCalls == 1,
                "online-false/existing-mirror-entered");
            Check(Instance.cartRestateFrame.Count == 1 && Instance.cartRestateFrame[7] == Time.frameCount
                && Instance.cartRestateCount.Count == 1 && Instance.cartRestateCount[7] == 1,
                "online-false/existing-mirror-recorded");
            Check(cart.sprite.HeightOffGround == -0.6f && cart.sprite.depthUpdates == 1
                && cart.childAnimator.sprite.HeightOffGround == -2.5f
                && cart.childAnimator.sprite.IsPerpendicular && cart.childAnimator.sprite.depthUpdates == 1,
                "online-false/existing-depth-writes");

            Instance = null;
            Console.WriteLine("SUMMARY cases=4 checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
