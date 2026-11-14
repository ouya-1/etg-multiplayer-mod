using System;
using System.Collections.Generic;
using Dungeonator;
using UnityEngine;

namespace UnityEngine
{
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
}

public delegate bool CellValidator(IntVector2 cell);

[Flags]
public enum CellTypes
{
    FLOOR = 1,
    PIT = 2
}

public struct IntVector2
{
    public int x, y;

    public IntVector2(int horizontal, int vertical)
    {
        x = horizontal;
        y = vertical;
    }

    public static IntVector2 One
    {
        get { return new IntVector2(1, 1); }
    }

    public Vector2 ToCenterVector2()
    {
        return new Vector2(x + 0.5f, y + 0.5f);
    }
}

namespace Dungeonator
{
    public sealed class RoomArea
    {
        public IntVector2 basePosition;
    }

    public sealed class RoomHandler
    {
        public readonly RoomArea area = new RoomArea();
        public readonly List<IntVector2> AvailableCells = new List<IntVector2>();
        public readonly List<IntVector2> AcceptedCells = new List<IntVector2>();
        public int Calls;
        public int Scanned;
        public int ValidatorCalls;
        public IntVector2 LastSize;
        public CellTypes LastCellTypes;
        public bool LastCanPassOccupied;

        public IntVector2? GetRandomAvailableCell(IntVector2 size, CellTypes cellTypes,
            bool canPassOccupied, CellValidator validator)
        {
            Calls++;
            LastSize = size;
            LastCellTypes = cellTypes;
            LastCanPassOccupied = canPassOccupied;
            Scanned = 0;
            ValidatorCalls = 0;
            AcceptedCells.Clear();
            foreach (IntVector2 cell in AvailableCells)
            {
                Scanned++;
                ValidatorCalls++;
                if (validator(cell)) AcceptedCells.Add(cell);
            }
            return AcceptedCells.Count > 0 ? (IntVector2?)AcceptedCells[0] : null;
        }
    }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class ChallengeParticipant
        {
            public Vector2 Position;
        }

        private sealed class ChallengeRoomGroup
        {
            public RoomHandler Room;
            public readonly List<ChallengeParticipant> Participants = new List<ChallengeParticipant>();
        }

        private static EtgMultiplayerPlugin Instance;
        private readonly Dictionary<int, ChallengeRoomGroup> challengeRoomGroups =
            new Dictionary<int, ChallengeRoomGroup>();

        private static int NetworkRoomKey(IntVector2 origin)
        {
            return origin.x * 10000 + origin.y;
        }

        private static int scenarios;
        private static int checks;
        private static int failures;

        private static RoomHandler NewRoom(int x, int y)
        {
            RoomHandler room = new RoomHandler();
            room.area.basePosition = new IntVector2(x, y);
            return room;
        }

        private static ChallengeParticipant At(float x, float y)
        {
            ChallengeParticipant participant = new ChallengeParticipant();
            participant.Position = new Vector2(x, y);
            return participant;
        }

        private static ChallengeRoomGroup Group(RoomHandler room, ChallengeParticipant[] participants)
        {
            ChallengeRoomGroup group = new ChallengeRoomGroup();
            group.Room = room;
            for (int index = 0; index < participants.Length; index++)
                group.Participants.Add(participants[index]);
            return group;
        }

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

        private static void CheckCell(IntVector2? actual, int x, int y, string label)
        {
            Check(actual.HasValue && actual.Value.x == x && actual.Value.y == y, label);
        }

        private static void CheckNull(IntVector2? actual, string label)
        {
            Check(!actual.HasValue, label);
        }

        private static void CheckRoomCall(string label, RoomHandler room)
        {
            Check(room.Calls == 1, label + " calls GetRandomAvailableCell once");
            Check(room.LastSize.x == 1 && room.LastSize.y == 1, label + " requests IntVector2.One");
            Check(room.LastCellTypes == (CellTypes.FLOOR | CellTypes.PIT),
                label + " preserves FLOOR|PIT eligibility");
            Check(room.LastCanPassOccupied, label + " preserves canPassOccupied=true");
        }

        private static IntVector2? RunBound(string label, RoomHandler room,
            ChallengeParticipant[] participants, IntVector2[] cells, float tooCloseRadius, float tooFarRadius)
        {
            Scenario(label);
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            Instance = plugin;
            plugin.challengeRoomGroups.Add(NetworkRoomKey(room.area.basePosition), Group(room, participants));
            room.AvailableCells.AddRange(cells);
            IntVector2? result = new IntVector2(123, 456);
            bool runOriginal = RoomChallengeBurstPointPrefix(room, tooCloseRadius, tooFarRadius, ref result);
            Check(!runOriginal, label + " consumes the original placement point");
            CheckRoomCall(label, room);
            return result;
        }

        private static void TestSingleBoundaries(string kind, float near, float far)
        {
            ChallengeParticipant center = At(0.5f, 0.5f);
            int nearCell = (int)near;
            int farCell = (int)far;

            CheckCell(RunBound(kind + "-single-near-inclusive", NewRoom(0, 0),
                new ChallengeParticipant[] { center }, new IntVector2[] { new IntVector2(nearCell, 0) },
                near, far), nearCell, 0, kind + " accepts distance exactly at Near");

            CheckCell(RunBound(kind + "-single-far-inclusive", NewRoom(1, 0),
                new ChallengeParticipant[] { center }, new IntVector2[] { new IntVector2(farCell, 0) },
                near, far), farCell, 0, kind + " accepts distance exactly at Far");

            CheckNull(RunBound(kind + "-single-near-interior", NewRoom(2, 0),
                new ChallengeParticipant[] { center }, new IntVector2[] { new IntVector2(nearCell - 1, 0) },
                near, far), kind + " rejects distance below Near");

            CheckNull(RunBound(kind + "-single-far-exterior", NewRoom(3, 0),
                new ChallengeParticipant[] { center }, new IntVector2[] { new IntVector2(farCell + 1, 0) },
                near, far), kind + " rejects distance above Far");
        }

        private static void TestTwoAndFourClusters()
        {
            RoomHandler twoRoom = NewRoom(10, 10);
            IntVector2? two = RunBound("two-members-cluster", twoRoom,
                new ChallengeParticipant[] { At(0.5f, 0.5f), At(10.5f, 0.5f) },
                new IntVector2[] { new IntVector2(2, 0), new IntVector2(5, 0) }, 5f, 9f);
            CheckCell(two, 5, 0, "two members retain a shared eligible cell");
            Check(twoRoom.Scanned == 2, "two members reject the first too-near candidate");

            RoomHandler fourRoom = NewRoom(11, 10);
            IntVector2? four = RunBound("four-members-cluster", fourRoom,
                new ChallengeParticipant[]
                {
                    At(0.5f, 0.5f), At(2.5f, 0.5f), At(0.5f, 2.5f), At(2.5f, 2.5f)
                },
                new IntVector2[] { new IntVector2(2, 0), new IntVector2(7, 0) }, 5f, 9f);
            CheckCell(four, 7, 0, "four clustered members retain a shared eligible cell");
            Check(fourRoom.Scanned == 2, "four clustered members reject the first too-near candidate");
        }

        private static void TestCircleFourCornerRegression()
        {
            ChallengeParticipant[] members = new ChallengeParticipant[]
            {
                At(-6.5f, -6.5f), At(-6.5f, 9.5f), At(7.5f, -6.5f), At(7.5f, 9.5f)
            };
            Vector2 candidate = new IntVector2(-7, 1).ToCenterVector2();
            float leftLow = Vector2.Distance(candidate, members[0].Position);
            float leftHigh = Vector2.Distance(candidate, members[1].Position);
            float rightLow = Vector2.Distance(candidate, members[2].Position);
            float rightHigh = Vector2.Distance(candidate, members[3].Position);
            Check(Math.Abs(leftLow - 8f) < 0.0001f && Math.Abs(leftHigh - 8f) < 0.0001f,
                "circle four-corner candidate is exactly Near 8 from both left corners");
            Check(rightLow > 9f && rightHigh > 9f,
                "circle four-corner candidate is beyond Far 9 from both right corners");
            Check(Vector2.Distance(members[0].Position, members[3].Position) > 18f,
                "circle four-corner regression keeps opposing corners farther than 18");

            CheckCell(RunBound("circle-near8-far9-four-corners", NewRoom(-7, -7), members,
                new IntVector2[] { new IntVector2(-7, 1) }, 8f, 9f),
                -7, 1, "circle Near 8 accepts a cell Near two members while all are beyond Near");
            CheckCell(RunBound("floor-shock-near5-far9-four-corners", NewRoom(-7, -7), members,
                new IntVector2[] { new IntVector2(-7, 1) }, 5f, 9f),
                -7, 1, "floor shock Near 5 accepts the same four-corner cell");
        }

        private static void TestAnyParticipantTooClose()
        {
            RoomHandler room = NewRoom(20, 20);
            IntVector2? result = RunBound("any-member-too-close", room,
                new ChallengeParticipant[] { At(0.5f, 0.5f), At(4.5f, 0.5f) },
                new IntVector2[] { new IntVector2(8, 0), new IntVector2(7, 8) }, 5f, 9f);
            CheckCell(result, 7, 8, "a second near member rejects a candidate whose first member is within Far");
            Check(room.Scanned == 2, "all members are checked before the next candidate is accepted");
            Check(room.AcceptedCells.Count == 1 && room.AcceptedCells[0].x == 7
                && room.AcceptedCells[0].y == 8, "fake records only the fully eligible accepted cell");
        }

        private static void TestMultipleCandidatesSingleDraw()
        {
            RoomHandler room = NewRoom(30, 20);
            IntVector2? result = RunBound("multiple-candidates-single-draw", room,
                new ChallengeParticipant[] { At(0.5f, 0.5f) },
                new IntVector2[]
                {
                    new IntVector2(4, 0), new IntVector2(5, 0), new IntVector2(9, 0)
                }, 5f, 9f);
            CheckCell(result, 5, 0, "fake accepted set supplies the first validator-approved cell");
            Check(room.AvailableCells.Count == 3, "fake room receives the complete multi-candidate set");
            Check(room.Scanned == 3, "fake room evaluates the complete supplied candidate set");
            Check(room.AcceptedCells.Count == 2, "fake room records every validator-approved candidate");
        }

        private static void TestOtherRoomExcluded()
        {
            Scenario("other-room-participants-excluded");
            RoomHandler room = NewRoom(40, 20);
            RoomHandler otherRoom = NewRoom(50, 20);
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            Instance = plugin;
            plugin.challengeRoomGroups.Add(NetworkRoomKey(room.area.basePosition),
                Group(room, new ChallengeParticipant[] { At(0.5f, 0.5f) }));
            plugin.challengeRoomGroups.Add(NetworkRoomKey(otherRoom.area.basePosition),
                Group(otherRoom, new ChallengeParticipant[] { At(5.5f, 0.5f) }));
            room.AvailableCells.Add(new IntVector2(5, 0));
            IntVector2? result = new IntVector2(123, 456);
            bool runOriginal = RoomChallengeBurstPointPrefix(room, 5f, 9f, ref result);
            Check(!runOriginal, "other-room scenario is bound to the current room");
            CheckCell(result, 5, 0, "participants in another room do not reject the candidate");
            CheckRoomCall("other-room-participants-excluded", room);
        }

        private static void TestEmptyAndNoEligible()
        {
            CheckNull(RunBound("empty-participants", NewRoom(60, 20),
                new ChallengeParticipant[0], new IntVector2[] { new IntVector2(5, 0) }, 5f, 9f),
                "empty participants naturally have no participant within Far");

            RoomHandler room = NewRoom(61, 20);
            CheckNull(RunBound("no-eligible-cells", room,
                new ChallengeParticipant[] { At(0.5f, 0.5f) }, new IntVector2[0], 5f, 9f),
                "no accepted cells returns the original nullable null");
            Check(room.Scanned == 0, "no accepted cells does not invent a validator call");
        }

        private static void TestUnboundReturnsOriginal()
        {
            Scenario("unbound-instance-null");
            Instance = null;
            RoomHandler room = NewRoom(70, 20);
            room.AvailableCells.Add(new IntVector2(5, 0));
            IntVector2? result = new IntVector2(7, 8);
            bool runOriginal = RoomChallengeBurstPointPrefix(room, 8f, 9f, ref result);
            Check(runOriginal, "null Instance preserves the original method");
            CheckCell(result, 7, 8, "null Instance leaves the result untouched");
            Check(room.Calls == 0, "null Instance does not call GetRandomAvailableCell");

            Scenario("unbound-current-room-missing");
            Instance = new EtgMultiplayerPlugin();
            RoomHandler unboundRoom = NewRoom(71, 20);
            unboundRoom.AvailableCells.Add(new IntVector2(5, 0));
            result = new IntVector2(9, 10);
            runOriginal = RoomChallengeBurstPointPrefix(unboundRoom, 5f, 9f, ref result);
            Check(runOriginal, "missing current-room binding preserves the original method");
            CheckCell(result, 9, 10, "missing current-room binding leaves the result untouched");
            Check(unboundRoom.Calls == 0, "missing current-room binding does not sample a cell");
        }

        public static int Main()
        {
            TestSingleBoundaries("circle-prefab-near8-far9", 8f, 9f);
            TestSingleBoundaries("floor-shockwave-near5-far9", 5f, 9f);
            TestTwoAndFourClusters();
            TestCircleFourCornerRegression();
            TestAnyParticipantTooClose();
            TestMultipleCandidatesSingleDraw();
            TestOtherRoomExcluded();
            TestEmptyAndNoEligible();
            TestUnboundReturnsOriginal();

            string status = failures == 0 ? "PASS" : "FAIL";
            Console.WriteLine("CHALLENGE_BURST_PLACEMENT scenarios=" + scenarios + " checks=" + checks
                + " failures=" + failures + " status=" + status + " nativeUniformity=unmeasured");
            return failures == 0 ? 0 : 1;
        }
    }
}
