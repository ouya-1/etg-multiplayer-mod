using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    public class FakeComponent
    {
        public GameObject gameObject;

        public T GetComponent<T>() where T : class
        {
            return this as T;
        }
    }

    public class GameObject
    {
    }

    public class Transform
    {
        public Vector3 position;
    }

    public struct Vector2
    {
        public float x, y;

        public Vector2(float horizontal, float vertical)
        {
            x = horizontal;
            y = vertical;
        }

        public static float Distance(Vector2 left, Vector2 right)
        {
            float dx = left.x - right.x;
            float dy = left.y - right.y;
            return (float)Math.Sqrt(dx * dx + dy * dy);
        }
    }

    public struct Vector3
    {
        public float x, y, z;

        public Vector3(float horizontal, float vertical, float depth)
        {
            x = horizontal;
            y = vertical;
            z = depth;
        }
    }

    public static class Mathf
    {
        public static float Clamp(float value, float minimum, float maximum)
        {
            return value < minimum ? minimum : value > maximum ? maximum : value;
        }

        public static float Lerp(float from, float to, float ratio)
        {
            return from + (to - from) * Clamp(ratio, 0f, 1f);
        }
    }
}

public static class BraveTime
{
    public static float DeltaTime = 0.02f;
}

public class PlayerController
{
    public Vector2 CenterPosition;
    public bool IsGunLocked;
}

public class SpeculativeRigidbody
{
    public Vector2 UnitCenter;
}

public class FlippableCover : UnityEngine.FakeComponent
{
    public Transform transform = new Transform();
    public tk2dSpriteAnimator spriteAnimator = new tk2dSpriteAnimator();
    public tk2dSprite outlineEast = new tk2dSprite();
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
}

public class tk2dSpriteAnimator
{
    public string LastPlayed;

    public void Play(string animation)
    {
        LastPlayed = animation;
    }
}

public class tk2dSprite : UnityEngine.FakeComponent
{
    public Vector3 scale;
}

public static class VectorExtensions
{
    public static Vector2 XY(this Vector3 value)
    {
        return new Vector2(value.x, value.y);
    }
}

public class ChallengeModifier
{
}

public class ZoneControlChallengeModifier : ChallengeModifier
{
    public float AuraRadius = 6f;
    public float WinTimer = 5.5f;
    public float DecayScale = 0.1f;
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class ChallengeRoomGroup
        {
            public PlayerController[] Subscribers = new PlayerController[0];
            public readonly List<ChallengeParticipant> Participants = new List<ChallengeParticipant>();
            public PlayerController[] ZoneSubscribers = new PlayerController[0];
            public float ZoneProgress;
            public Vector2[] ZonePositions = new Vector2[0];
            public bool[] ZoneOccupied = new bool[0];
        }

        private sealed class ChallengeParticipant
        {
            public Vector2 Position;
        }

        private static EtgMultiplayerPlugin Instance;
        private bool IsClient;
        private readonly Dictionary<ChallengeModifier, ChallengeRoomGroup> challengeModifierBindings =
            new Dictionary<ChallengeModifier, ChallengeRoomGroup>();
        private static readonly Action<ZoneControlChallengeModifier, tk2dSpriteAnimator, bool> RoomChallengeZoneAnimation =
            delegate(ZoneControlChallengeModifier modifier, tk2dSpriteAnimator animator, bool occupied)
            {
                animator.Play(occupied ? "zone_active" : "zone_idle");
            };
        private static readonly Action<ZoneControlChallengeModifier> RoomChallengePopZoneBoxes =
            delegate(ZoneControlChallengeModifier modifier) { ZoneCalls.Pops++; };

        private static ChallengeRoomGroup ChallengeGroupFor(ChallengeModifier modifier)
        {
            if (Instance == null) return null;
            ChallengeRoomGroup group;
            return Instance.challengeModifierBindings.TryGetValue(modifier, out group) ? group : null;
        }

        private static void ResetHarness()
        {
            Instance = null;
            ZoneCalls.Pops = 0;
            BraveTime.DeltaTime = 0.02f;
        }

        private static ZoneControlChallengeModifier Modifier(float auraRadius, float winTimer, float decayScale)
        {
            return new ZoneControlChallengeModifier
            {
                AuraRadius = auraRadius,
                WinTimer = winTimer,
                DecayScale = decayScale
            };
        }

        private static void Bind(ZoneControlChallengeModifier modifier, ChallengeRoomGroup group, bool client)
        {
            ZoneCalls.Pops = 0;
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            plugin.IsClient = client;
            Instance = plugin;
            plugin.challengeModifierBindings[modifier] = group;
        }

        private static ChallengeParticipant Participant(float horizontal, float vertical)
        {
            ChallengeParticipant participant = new ChallengeParticipant();
            participant.Position = new Vector2(horizontal, vertical);
            return participant;
        }

        private static FlippableCover Box(float horizontal, float vertical)
        {
            FlippableCover box = new FlippableCover();
            box.specRigidbody.UnitCenter = new Vector2(horizontal, vertical);
            box.transform.position = new Vector3(horizontal, vertical, 0f);
            return box;
        }

        private static float RunUpdate(ZoneControlChallengeModifier modifier, FlippableCover[] boxes, float elapsed)
        {
            float time = elapsed;
            bool runOriginal = RoomChallengeZoneUpdatePrefix(modifier, boxes, ref time, true);
            Check(!runOriginal, "zone update consumes the original body");
            return time;
        }

        private static int scenarios;
        private static int checks;
        private static int failures;

        private static void Scenario(string name)
        {
            scenarios++;
            Console.WriteLine("SCENARIO " + name);
        }

        private static void Check(bool condition, string label)
        {
            checks++;
            if (condition) return;
            failures++;
            Console.WriteLine("CHECK-FAIL " + label);
        }

        private static void Near(float actual, float expected, string label)
        {
            Check(Math.Abs(actual - expected) < 0.0001f, label + " actual=" + actual + " expected=" + expected);
        }

        private static ChallengeRoomGroup Group(params PlayerController[] subscribers)
        {
            ChallengeRoomGroup group = new ChallengeRoomGroup();
            group.Subscribers = subscribers;
            return group;
        }

        private static void TestCanonicalSingleInside()
        {
            ZoneControlChallengeModifier modifier = Modifier(6f, 5.5f, 0.1f);
            ChallengeRoomGroup group = Group();
            group.Participants.Add(Participant(1f, 0f));
            group.Participants.Add(Participant(100f, 0f));
            group.Participants.Add(Participant(120f, 0f));
            group.Participants.Add(Participant(140f, 0f));
            FlippableCover[] boxes = new FlippableCover[] { Box(0f, 0f) };
            Bind(modifier, group, false);
            float elapsed = RunUpdate(modifier, boxes, 0f);
            Near(elapsed, 0.014f, "single inside and three outside update once to .014");
            Check(group.ZoneOccupied[0], "mixed single inside and three outside marks the box occupied");
        }

        private static void TestCanonicalTwoBoxes()
        {
            ZoneControlChallengeModifier modifier = Modifier(6f, 5.5f, 0.1f);
            ChallengeRoomGroup group = Group();
            group.Participants.Add(Participant(3f, 0f));
            group.Participants.Add(Participant(20f, 0f));
            group.Participants.Add(Participant(40f, 0f));
            group.Participants.Add(Participant(60f, 0f));
            FlippableCover[] boxes = new FlippableCover[] { Box(0f, 0f), Box(6f, 0f) };
            Bind(modifier, group, false);
            float elapsed = RunUpdate(modifier, boxes, 0f);
            Near(elapsed, 0.028f, "normal two-box shape updates .028, not .036 or .04");
            Check(group.ZoneOccupied[0] && group.ZoneOccupied[1],
                "normal two-box shape keeps both occupied flags");
            ChallengeParticipant inside = group.Participants[0];
            group.Participants.RemoveAt(0);
            group.Participants.Add(inside);
            float insideLastElapsed = RunUpdate(modifier, boxes, 0f);
            Near(insideLastElapsed, 0.028f, "normal two-box shape with inside last has the same progress");
        }

        private static void TestDefaultPrefabSingleInside()
        {
            ZoneControlChallengeModifier modifier = Modifier(5f, 10f, 0.1875f);
            ChallengeRoomGroup group = Group();
            group.Participants.Add(Participant(1f, 0f));
            group.Participants.Add(Participant(20f, 0f));
            group.Participants.Add(Participant(40f, 0f));
            group.Participants.Add(Participant(60f, 0f));
            FlippableCover[] boxes = new FlippableCover[] { Box(0f, 0f) };
            Bind(modifier, group, false);
            float elapsed = RunUpdate(modifier, boxes, 0f);
            Near(elapsed, 0.00875f, "source-default parameters retain all four contributions");
            Check(group.ZoneOccupied[0], "default parameters count one inside participant");
        }

        private static void TestAllInsideOutsideOrders()
        {
            Scenario("all-24-orders-same-result");
            TestCanonicalSingleInside();
            TestCanonicalTwoBoxes();
            TestDefaultPrefabSingleInside();
            ZoneControlChallengeModifier canonicalModifier = Modifier(6f, 5.5f, 0.1f);
            ChallengeRoomGroup canonicalGroup = Group();
            canonicalGroup.Participants.Add(Participant(1f, 0f));
            canonicalGroup.Participants.Add(Participant(100f, 0f));
            canonicalGroup.Participants.Add(Participant(120f, 0f));
            canonicalGroup.Participants.Add(Participant(140f, 0f));
            FlippableCover[] canonicalBoxes = new FlippableCover[] { Box(0f, 0f) };
            Bind(canonicalModifier, canonicalGroup, false);
            float canonicalElapsed = RunUpdate(canonicalModifier, canonicalBoxes, 0f);
            int[] permutations = new int[]
            {
                0, 1, 2, 3,
                0, 1, 3, 2,
                0, 2, 1, 3,
                0, 2, 3, 1,
                0, 3, 1, 2,
                0, 3, 2, 1,
                1, 0, 2, 3,
                1, 0, 3, 2,
                1, 2, 0, 3,
                1, 2, 3, 0,
                1, 3, 0, 2,
                1, 3, 2, 0,
                2, 0, 1, 3,
                2, 0, 3, 1,
                2, 1, 0, 3,
                2, 1, 3, 0,
                2, 3, 0, 1,
                2, 3, 1, 0,
                3, 0, 1, 2,
                3, 0, 2, 1,
                3, 1, 0, 2,
                3, 1, 2, 0,
                3, 2, 0, 1,
                3, 2, 1, 0
            };
            for (int index = 0; index < permutations.Length; index += 4)
            {
                int[] order = new int[4];
                Array.Copy(permutations, index, order, 0, 4);
                TestOneOrder(order, canonicalElapsed);
            }
        }

        private static void TestOneOrder(int[] order, float canonicalElapsed)
        {
            ZoneControlChallengeModifier modifier = Modifier(6f, 5.5f, 0.1f);
            ChallengeRoomGroup group = Group();
            for (int index = 0; index < 4; index++)
                group.Participants.Add(Participant(order[index] == 0 ? 1f : 100f + order[index] * 20f, 0f));
            FlippableCover[] boxes = new FlippableCover[] { Box(0f, 0f) };
            Bind(modifier, group, false);
            float elapsed = RunUpdate(modifier, boxes, 0f);
            Near(elapsed, canonicalElapsed, "permuted participant order preserves progress");
            Check(group.ZoneOccupied[0], "one inside participant marks the box occupied");

            elapsed = RunUpdate(modifier, boxes, 0f);
            Near(elapsed, canonicalElapsed, "single-box update is repeatable for the same elapsed input");
        }

        private static void TestUpperMixedPermutation()
        {
            Scenario("upper-mixed-permutation");
            int[] firstOrder = { 0, 1, 2, 3 };
            int[] secondOrder = { 1, 2, 3, 0 };
            float firstElapsed = RunUpperMixed(firstOrder);
            float secondElapsed = RunUpperMixed(secondOrder);
            Near(firstElapsed, 6.5f, "inside-first mixed order reaches Win+1");
            Near(secondElapsed, 6.5f, "inside-last mixed order reaches Win+1");
        }

        private static float RunUpperMixed(int[] order)
        {
            ZoneControlChallengeModifier modifier = Modifier(6f, 5.5f, 0.1f);
            PlayerController subscriber = new PlayerController
            {
                CenterPosition = new Vector2(100f, 0f),
                IsGunLocked = false
            };
            ChallengeRoomGroup group = Group(subscriber);
            for (int index = 0; index < order.Length; index++)
                group.Participants.Add(Participant(order[index] == 0 ? 1f : 100f + order[index] * 20f, 0f));
            FlippableCover box = Box(0f, 0f);
            Bind(modifier, group, false);
            float elapsed = RunUpdate(modifier, new[] { box }, 6.49f);
            Check(box.spriteAnimator.LastPlayed == "zone_active", "mixed inside animation records occupied state");
            Check(subscriber.IsGunLocked, "mixed inside upper pop keeps out-of-radius subscriber locked");
            Check(ZoneCalls.Pops == 1, "mixed inside at upper boundary pops once");
            Check(group.ZoneOccupied.Length == 0, "upper-boundary pop clears cached occupancy");
            return elapsed;
        }

        private static void TestBoundariesAndZero()
        {
            Scenario("clamp-lower-and-zero");
            ZoneControlChallengeModifier modifier = Modifier(6f, 5.5f, 0.1f);
            ChallengeRoomGroup group = Group();
            group.Participants.Add(Participant(100f, 0f));
            Bind(modifier, group, false);
            float elapsed = RunUpdate(modifier, new FlippableCover[] { Box(0f, 0f) }, 0.001f);
            Near(elapsed, 0f, "all outside clamps from .001 to zero");
            elapsed = RunUpdate(modifier, new FlippableCover[] { Box(0f, 0f) }, 0f);
            Near(elapsed, 0f, "zero elapsed with outside stays zero");

            Scenario("clamp-upper");
            group = Group();
            group.Participants.Add(Participant(0f, 0f));
            Bind(modifier, group, false);
            elapsed = RunUpdate(modifier, new FlippableCover[] { Box(0f, 0f) }, 6.49f);
            Near(elapsed, 6.5f, "inside at upper clamp reaches Win+1");
            Check(ZoneCalls.Pops == 1, "upper bound crossing invokes PopBox once");
        }

        private static void TestCrossBoxOrder()
        {
            Scenario("cross-box-sequential-clamp");
            ZoneControlChallengeModifier modifier = Modifier(6f, 5.5f, 0.1f);
            ChallengeRoomGroup group = Group();
            group.Participants.Add(Participant(0f, 0f));
            Bind(modifier, group, false);
            FlippableCover[] boxes = new FlippableCover[] { Box(0f, 0f), Box(100f, 0f) };
            float elapsed = RunUpdate(modifier, boxes, 0f);
            Near(elapsed, 0.018f, "inside +.02 then outside -.002 yields .018");
            Check(group.ZoneOccupied.Length == 2 && group.ZoneOccupied[0] && !group.ZoneOccupied[1],
                "per-box occupancy retains both contributions");
            Check(group.ZonePositions.Length == 2 && group.ZonePositions[0].x == 0f
                && group.ZonePositions[1].x == 100f, "host caches both box positions");

            Scenario("cross-box-reverse-clamp");
            ZoneControlChallengeModifier reverseModifier = Modifier(6f, 5.5f, 0.1f);
            ChallengeRoomGroup reverseGroup = Group();
            reverseGroup.Participants.Add(Participant(0f, 0f));
            Bind(reverseModifier, reverseGroup, false);
            FlippableCover[] reverseBoxes = new FlippableCover[] { Box(100f, 0f), Box(0f, 0f) };
            float reverseElapsed = RunUpdate(reverseModifier, reverseBoxes, 0f);
            Near(reverseElapsed, 0.02f, "outside clamps zero then inside adds .02");
            Check(reverseGroup.ZoneOccupied.Length == 2 && !reverseGroup.ZoneOccupied[0]
                && reverseGroup.ZoneOccupied[1], "reverse boxes keep per-box occupancy");
        }

        private static void TestSamePersonMultipleBoxesAndOverlap()
        {
            Scenario("same-person-multi-box-overlap");
            ZoneControlChallengeModifier modifier = Modifier(6f, 5.5f, 0.1f);
            ChallengeRoomGroup group = Group();
            group.Participants.Add(Participant(3f, 0f));
            Bind(modifier, group, false);
            FlippableCover[] boxes = new FlippableCover[] { Box(0f, 0f), Box(6f, 0f) };
            float elapsed = RunUpdate(modifier, boxes, 0f);
            Near(elapsed, 0.04f, "one participant in two adjacent boxes contributes twice");
            Check(group.ZoneOccupied[0] && group.ZoneOccupied[1], "one participant occupies both adjacent boxes");
        }

        private static void TestTwoPlayersTwoBoxes()
        {
            Scenario("two-player-two-box");
            ZoneControlChallengeModifier modifier = Modifier(6f, 5.5f, 0.1f);
            ChallengeRoomGroup group = Group();
            group.Participants.Add(Participant(0f, 0f));
            group.Participants.Add(Participant(100f, 0f));
            Bind(modifier, group, false);
            FlippableCover[] boxes = new FlippableCover[] { Box(0f, 0f), Box(100f, 0f) };
            float elapsed = RunUpdate(modifier, boxes, 0f);
            Near(elapsed, 0.036f, "two boxes each contribute one inside and one outside");
            Check(group.ZoneOccupied[0] && group.ZoneOccupied[1], "two ordinary players occupy their separate boxes");
            Check(group.ZonePositions.Length == 2 && group.ZonePositions[0].x == 0f
                && group.ZonePositions[1].x == 100f, "two ordinary players preserve box positions");
        }

        private static void TestClientMirrorsHostGeometry()
        {
            Scenario("client-mirrors-host");
            ZoneControlChallengeModifier modifier = Modifier(6f, 5.5f, 0.1f);
            ChallengeRoomGroup group = Group(new PlayerController { CenterPosition = new Vector2(100f, 0f), IsGunLocked = false });
            group.Participants.Add(Participant(100f, 0f));
            group.ZoneProgress = 2.5f;
            group.ZoneOccupied = new[] { true, false };
            Bind(modifier, group, true);
            FlippableCover[] boxes = new FlippableCover[] { Box(0f, 0f), Box(100f, 0f) };
            float elapsed = RunUpdate(modifier, boxes, 0f);
            Near(elapsed, 2.5f, "client replaces elapsed with host progress");
            Check(group.ZoneOccupied[0] && !group.ZoneOccupied[1], "client consumes host occupancy rather than local participants");
            Check(group.ZoneSubscribers.Length == 1, "client retains subscriber snapshot");
            Check(!group.ZoneSubscribers[0].IsGunLocked, "client geometry unlocks the local subscriber in range");
            Check(group.ZoneProgress == 2.5f, "client does not advance host progress");
        }

        private static void TestGunLockAnimationAndPop()
        {
            Scenario("gun-lock-animation-pop");
            ZoneControlChallengeModifier modifier = Modifier(6f, 5.5f, 0.1f);
            PlayerController first = new PlayerController { CenterPosition = new Vector2(0f, 0f) };
            PlayerController second = new PlayerController { CenterPosition = new Vector2(200f, 0f) };
            ChallengeRoomGroup group = Group(first, second);
            group.Participants.Add(Participant(0f, 0f));
            Bind(modifier, group, false);
            FlippableCover[] boxes = new FlippableCover[] { Box(0f, 0f), Box(100f, 0f) };
            RunUpdate(modifier, boxes, 0f);
            Check(!first.IsGunLocked, "player in first box has gun unlocked");
            Check(second.IsGunLocked, "player outside all boxes remains locked");
            Check(boxes[0].spriteAnimator.LastPlayed == "zone_active"
                && boxes[1].spriteAnimator.LastPlayed == "zone_idle", "box animation uses per-box occupancy");
            Check(first.IsGunLocked == false && second.IsGunLocked,
                "gun lock is decided per subscriber against box radius");

            Scenario("win-timer-pops");
            ZoneControlChallengeModifier winningModifier = Modifier(6f, 5.5f, 0.1f);
            PlayerController winningSubscriber = new PlayerController { CenterPosition = new Vector2(100f, 0f) };
            ChallengeRoomGroup winningGroup = Group(winningSubscriber);
            winningGroup.Participants.Add(Participant(0f, 0f));
            Bind(winningModifier, winningGroup, false);
            float winningElapsed = RunUpdate(winningModifier, new FlippableCover[] { Box(0f, 0f) }, 5.5f);
            Check(ZoneCalls.Pops == 1, "reaching WinTimer invokes PopBox once");
            Check(winningGroup.ZonePositions.Length == 0 && winningGroup.ZoneOccupied.Length == 0,
                "winning pop clears cached geometry");
            Near(winningElapsed, 5.52f, "winning update reaches WinTimer+dt");
            Check(winningSubscriber.IsGunLocked, "host pop tick keeps an out-of-radius subscriber locked");
            RunUpdate(winningModifier, new FlippableCover[0], winningElapsed);
            Check(!winningSubscriber.IsGunLocked, "next no-box tick clears subscriber gun lock");
        }

        private static void TestNullAndSkipLifecycle()
        {
            Scenario("unbound-preserves-original");
            ZoneControlChallengeModifier modifier = Modifier(6f, 5.5f, 0.1f);
            ResetHarness();
            float elapsed = 1.25f;
            bool runOriginal = RoomChallengeZoneUpdatePrefix(modifier, new FlippableCover[0], ref elapsed, true);
            Check(runOriginal, "unbound modifier preserves original body");
            Near(elapsed, 1.25f, "unbound modifier leaves elapsed untouched");

            Scenario("null-slot-skip");
            PlayerController outside = new PlayerController { CenterPosition = new Vector2(100f, 0f) };
            ChallengeRoomGroup group = Group(outside);
            group.Participants.Add(Participant(200f, 0f));
            Bind(modifier, group, false);
            FlippableCover[] boxes = new FlippableCover[] { null, Box(100f, 0f) };
            elapsed = RunUpdate(modifier, boxes, 1f);
            Near(elapsed, 0.998f, "null slot is skipped and only the real outside box decays");
            Check(group.ZoneOccupied.Length == 1 && !group.ZoneOccupied[0],
                "only the real box contributes a cached occupancy entry");
            Check(!outside.IsGunLocked, "null slot with a real outside box still unlocks subscriber");

            Scenario("run-original-false");
            ZoneControlChallengeModifier skippingModifier = Modifier(6f, 5.5f, 0.1f);
            ChallengeRoomGroup skippingGroup = Group();
            Bind(skippingModifier, skippingGroup, false);
            elapsed = 3.5f;
            bool skip = RoomChallengeZoneUpdatePrefix(skippingModifier, new FlippableCover[0], ref elapsed, false);
            Check(!skip, "already skipped native update remains skipped");
            Near(elapsed, 3.5f, "already skipped update does not change elapsed");
        }

        private static class ZoneCalls
        {
            internal static int Pops;
        }

        public static int Main()
        {
            TestAllInsideOutsideOrders();
            TestBoundariesAndZero();
            TestCrossBoxOrder();
            TestUpperMixedPermutation();
            TestSamePersonMultipleBoxesAndOverlap();
            TestTwoPlayersTwoBoxes();
            TestGunLockAnimationAndPop();
            TestClientMirrorsHostGeometry();
            TestNullAndSkipLifecycle();
            Console.WriteLine("CHALLENGE_ZONE_PROGRESS scenarios=" + scenarios + " checks=" + checks
                + " failures=" + failures + " status=" + (failures == 0 ? "PASS" : "FAIL")
                + " native=false");
            return failures == 0 ? 0 : 1;
        }
    }
}
