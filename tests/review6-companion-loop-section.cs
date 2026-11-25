using System;
using UnityEngine;

namespace UnityEngine
{
    public static class Mathf
    {
        public static int Abs(int value) { return Math.Abs(value); }
        public static int Min(int first, int second) { return Math.Min(first, second); }
        public static int Max(int first, int second) { return Math.Max(first, second); }
    }
}

public sealed class tk2dSpriteAnimationFrame { }

public sealed class tk2dSpriteAnimationClip
{
    public enum WrapMode { Loop, LoopSection, Once, PingPong, RandomFrame, RandomLoop, Single, LoopFidget }
    public tk2dSpriteAnimationFrame[] frames;
    public float fps;
    public int loopStart;
    public WrapMode wrapMode;
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class CompanionProxy
        {
            public tk2dSpriteAnimationClip clip;
            public int frame;
            public float frameClock;
            public int pingPongPosition;
        }

        private static int checks;
        private static int failures;

        private static void Check(bool condition, string label)
        {
            checks++;
            if (condition) return;
            failures++;
            Console.WriteLine("FAIL " + label);
        }

        private static CompanionProxy Proxy(int length, int loopStart, float fps,
            tk2dSpriteAnimationClip.WrapMode mode)
        {
            return new CompanionProxy {
                clip = new tk2dSpriteAnimationClip {
                    frames = new tk2dSpriteAnimationFrame[length],
                    loopStart = loopStart,
                    fps = fps,
                    wrapMode = mode
                }
            };
        }

        private static void DogPet()
        {
            var plugin = new EtgMultiplayerPlugin();
            foreach (string direction in new[] { "right", "left" })
            {
                CompanionProxy proxy = Proxy(28, 24, 6f, tk2dSpriteAnimationClip.WrapMode.LoopSection);
                plugin.AdvanceCompanionFrame(proxy, 3.5f);
                Check(proxy.frame == 21, "dog_pet_" + direction + " intro retains frame21");
                plugin.AdvanceCompanionFrame(proxy, 0.5f);
                Check(proxy.frame == 24, "dog_pet_" + direction + " enters loop at24");
                int[] expectedLoop = { 27, 26, 25, 24, 27, 26, 25, 24 };
                for (int step = 0; step < expectedLoop.Length; step++)
                {
                    plugin.AdvanceCompanionFrame(proxy, 0.5f);
                    Check(proxy.frame == expectedLoop[step], "dog_pet_" + direction + " loop step" + step);
                }
                Check(CompanionFrameDrift(proxy.clip, 27, 24) == 1,
                    "dog_pet_" + direction + " wrap neighbors need no hard correction");
                Check(CompanionFrameDrift(proxy.clip, 0, 27) == 27,
                    "dog_pet_" + direction + " late intro requires hard correction");
                Check(CompanionFrameDrift(proxy.clip, 27, 0) == 27,
                    "dog_pet_" + direction + " new intro cannot alias last loop frame");
            }
        }

        private static void SectionCases()
        {
            var plugin = new EtgMultiplayerPlugin();
            int[][] shapes = {
                new[] { 17, 6 }, new[] { 17, 13 }, new[] { 16, 12 },
                new[] { 7, 3 }, new[] { 8, 4 }, new[] { 4, 0 }, new[] { 5, 4 }
            };
            int[][] sequences = {
                new[] { 3, 6, 9, 12, 15, 7, 10, 13, 16, 8, 11, 14, 6 },
                new[] { 3, 6, 9, 12, 15, 14, 13, 16, 15, 14, 13 },
                new[] { 3, 6, 9, 12, 15, 14, 13, 12 },
                new[] { 3, 6, 5, 4, 3, 6, 5, 4 },
                new[] { 3, 6, 5, 4, 7, 6, 5, 4 },
                new[] { 3, 2, 1, 0, 3, 2, 1, 0 },
                new[] { 3, 4, 4, 4, 4 }
            };
            for (int shapeIndex = 0; shapeIndex < shapes.Length; shapeIndex++)
            {
                int length = shapes[shapeIndex][0], start = shapes[shapeIndex][1];
                CompanionProxy proxy = Proxy(length, start, 12f, tk2dSpriteAnimationClip.WrapMode.LoopSection);
                int[] expectedFrames = sequences[shapeIndex];
                for (int step = 0; step < expectedFrames.Length; step++)
                {
                    plugin.AdvanceCompanionFrame(proxy, 0.25f);
                    Check(proxy.frame == expectedFrames[step],
                        "section " + length + "/" + start + " step" + step);
                }
            }
            CompanionProxy partial = Proxy(28, 24, 6f, tk2dSpriteAnimationClip.WrapMode.LoopSection);
            partial.frame = 27;
            plugin.AdvanceCompanionFrame(partial, 0.25f);
            Check(partial.frame == 24 && partial.frameClock == 0.5f, "wrap retains fractional frame clock");
            plugin.AdvanceCompanionFrame(partial, 0f);
            Check(partial.frame == 24 && partial.frameClock == 0.5f, "pause retains section phase and remainder");
            plugin.AdvanceCompanionFrame(partial, 0.25f);
            Check(partial.frame == 26 && partial.frameClock == 0f, "fractional carry advances inside section");
            partial.frame = 27;
            plugin.AdvanceCompanionFrame(partial, 10f);
            Check(partial.frame == 27, "long frame traverses fifteen section cycles without intro");

            CompanionProxy shortLoop = Proxy(5, 3, 12f, tk2dSpriteAnimationClip.WrapMode.LoopSection);
            Check(CompanionFrameDrift(shortLoop.clip, 3, 4) == 1, "two-frame loop remains adjacent");
            Check(CompanionFrameDrift(shortLoop.clip, 2, 4) == 2, "intro to short loop uses linear distance");
        }

        private static void ExistingModes()
        {
            var plugin = new EtgMultiplayerPlugin();
            foreach (tk2dSpriteAnimationClip.WrapMode mode in new[] {
                tk2dSpriteAnimationClip.WrapMode.Loop, tk2dSpriteAnimationClip.WrapMode.RandomLoop,
                tk2dSpriteAnimationClip.WrapMode.LoopFidget
            })
            {
                CompanionProxy proxy = Proxy(4, 0, 1f, mode);
                proxy.frame = 3;
                plugin.AdvanceCompanionFrame(proxy, 1f);
                Check(proxy.frame == 0, mode + " continues full loop");
                Check(CompanionFrameDrift(proxy.clip, 0, 3) == 1, mode + " retains circular drift");
            }
            CompanionProxy once = Proxy(4, 0, 1f, tk2dSpriteAnimationClip.WrapMode.Once);
            plugin.AdvanceCompanionFrame(once, 20f);
            Check(once.frame == 3, "Once holds terminal frame");
            Check(CompanionFrameDrift(once.clip, 0, 3) == 3, "Once drift stays linear");
            CompanionProxy pingPong = Proxy(4, 0, 1f, tk2dSpriteAnimationClip.WrapMode.PingPong);
            foreach (int expected in new[] { 1, 2, 3, 2, 1, 0, 1 })
            {
                plugin.AdvanceCompanionFrame(pingPong, 1f);
                Check(pingPong.frame == expected, "PingPong preserves direction frame" + expected);
            }
            CompanionProxy single = Proxy(1, 0, 1f, tk2dSpriteAnimationClip.WrapMode.Single);
            plugin.AdvanceCompanionFrame(single, 20f);
            Check(single.frame == 0, "single-frame clip stays fixed");
            Check(CompanionFrameDrift(null, 0, 3) == 3, "missing clip drift stays linear");
        }

        public static int Main()
        {
            DogPet();
            SectionCases();
            ExistingModes();
            Console.WriteLine("REVIEW6_COMPANION_LOOP_SECTION checks=" + checks + " failures=" + failures + " native=false");
            return failures == 0 ? 0 : 1;
        }
    }
}
