using System;
using System.Collections.Generic;
using System.Reflection;
using Dungeonator;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector2
    {
        public float x;
        public float y;

        public Vector2(float x, float y)
        {
            this.x = x;
            this.y = y;
        }

        public IntVector2 ToIntVector2(VectorConversions conversion)
        {
            return new IntVector2((int)Math.Floor(x), (int)Math.Floor(y));
        }
    }
}

public struct IntVector2
{
    public int x;
    public int y;

    public IntVector2(int x, int y)
    {
        this.x = x;
        this.y = y;
    }

    public override bool Equals(object value)
    {
        if (!(value is IntVector2)) return false;
        IntVector2 other = (IntVector2)value;
        return x == other.x && y == other.y;
    }

    public override int GetHashCode()
    {
        return x * 397 ^ y;
    }
}

public enum VectorConversions
{
    Floor
}

public interface IEventTriggerable
{
    void Trigger(int index);
}

public class ArtfulDodgerCameraManipulator : IEventTriggerable
{
    public int TriggerCalls;

    public virtual void Trigger(int index)
    {
        TriggerCalls++;
    }
}

public sealed class FixtureCamera : ArtfulDodgerCameraManipulator
{
}

public sealed class RecordingWorldEvent : IEventTriggerable
{
    private readonly string eventName;
    private readonly List<string> calls;

    public RecordingWorldEvent(string eventName, List<string> calls)
    {
        this.eventName = eventName;
        this.calls = calls;
    }

    public void Trigger(int index)
    {
        calls.Add(eventName + "@" + index);
    }
}

public class SpeculativeRigidbody
{
    public Vector2 UnitCenter;
}

public class HealthHaver
{
    public bool IsDead;
}

public class PlayerController
{
    public RoomHandler CurrentRoom;
    public bool IsGhost;
    public HealthHaver healthHaver = new HealthHaver();
}

public class AIActor
{
}

public class GameManager
{
    public static GameManager Instance;
    public PlayerController PrimaryPlayer = new PlayerController();
}

namespace Dungeonator
{
    public sealed class RoomEventTriggerArea
    {
        public readonly HashSet<IntVector2> triggerCells = new HashSet<IntVector2>();
        public readonly List<IEventTriggerable> events = new List<IEventTriggerable>();

        public void Trigger(int areaIndex)
        {
            for (int eventIndex = 0; eventIndex < events.Count; eventIndex++)
                events[eventIndex].Trigger(areaIndex);
        }
    }

    public sealed class RuntimePrototypeData
    {
        private readonly bool unsealOnClear;
        public int DoesUnsealCalls;

        public RuntimePrototypeData(bool unsealOnClear)
        {
            this.unsealOnClear = unsealOnClear;
        }

        public bool DoesUnsealOnClear()
        {
            DoesUnsealCalls++;
            return unsealOnClear;
        }
    }

    public sealed class RoomArea
    {
        public bool IsProceduralRoom;
        public RuntimePrototypeData runtimePrototypeData;

        public RoomArea()
        {
            runtimePrototypeData = new RuntimePrototypeData(false);
        }
    }

    public sealed class RoomHandler
    {
        public enum ActiveEnemyType
        {
            RoomClear,
            All
        }

        public enum NPCSealState { SealNone, SealAll }
        public NPCSealState npcSealState;
        public string Name;
        public bool IsSealed;
        public bool HasRoomClearEnemies;
        public int ActiveEnemyReads;
        public int RoomClearChecks;
        public int UnsealCalls;
        public List<AIActor> ActiveEnemies = new List<AIActor>();
        public RoomArea area = new RoomArea();
        private List<RoomEventTriggerArea> eventTriggerAreas;
        private int numberOfTimedWavesOnDeck;

        public void SetEventTriggerAreas(List<RoomEventTriggerArea> areas)
        {
            eventTriggerAreas = areas;
        }

        public void SetTimedWaves(int waves)
        {
            numberOfTimedWavesOnDeck = waves;
        }

        public List<AIActor> GetActiveEnemies(ActiveEnemyType enemyType)
        {
            if (enemyType == ActiveEnemyType.All) ActiveEnemyReads++;
            return ActiveEnemies;
        }

        public bool HasActiveEnemies(ActiveEnemyType enemyType)
        {
            if (enemyType == ActiveEnemyType.RoomClear) RoomClearChecks++;
            return HasRoomClearEnemies;
        }

        public void UnsealRoom()
        {
            UnsealCalls++;
            IsSealed = false;
        }
    }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static readonly FieldInfo NativeTimedWaves =
            typeof(RoomHandler).GetField("numberOfTimedWavesOnDeck",
                BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo NativeRoomTriggerAreas =
            typeof(RoomHandler).GetField("eventTriggerAreas",
                BindingFlags.Instance | BindingFlags.NonPublic);
        private readonly Dictionary<RoomHandler, byte> remoteEntryDoorRevisions = new Dictionary<RoomHandler, byte>();
        private readonly Dictionary<int, SpeculativeRigidbody> remoteTargetBodies =
            new Dictionary<int, SpeculativeRigidbody>();
        private bool localDowned;
        private readonly List<string> frameEvents = new List<string>();
        private static int checkCount;
        private static int failureCount;

        private string RoomName(RoomHandler room)
        {
            return room.Name;
        }

        private void MarkFrameEvent(string tag)
        {
            frameEvents.Add(tag);
        }

        private static void Check(string name, bool condition)
        {
            checkCount++;
            if (!condition)
            {
                failureCount++;
                Console.WriteLine("FAIL " + name);
            }
        }

        private static EtgMultiplayerPlugin NewPlugin()
        {
            GameManager.Instance = new GameManager();
            GameManager.Instance.PrimaryPlayer = new PlayerController();
            return new EtgMultiplayerPlugin();
        }

        private static RoomHandler NewRoom(string name)
        {
            RoomHandler room = new RoomHandler();
            room.Name = name;
            room.SetEventTriggerAreas(new List<RoomEventTriggerArea>());
            return room;
        }

        private static RoomHandler NewSealedProceduralRoom(string name)
        {
            RoomHandler room = NewRoom(name);
            room.IsSealed = true;
            room.area.IsProceduralRoom = true;
            room.SetTimedWaves(0);
            return room;
        }

        private static RoomEventTriggerArea Area(params IntVector2[] cells)
        {
            RoomEventTriggerArea area = new RoomEventTriggerArea();
            for (int cellIndex = 0; cellIndex < cells.Length; cellIndex++)
                area.triggerCells.Add(cells[cellIndex]);
            return area;
        }

        internal static int RunRoomEventSuite()
        {
            checkCount = 0;
            failureCount = 0;

            EtgMultiplayerPlugin plugin = NewPlugin();
            GameManager.Instance.PrimaryPlayer.CurrentRoom = NewRoom("local");
            RoomHandler room = NewRoom("camera-only");
            FixtureCamera camera = new FixtureCamera();
            RoomEventTriggerArea trigger = new RoomEventTriggerArea();
            for (int cellX = 5; cellX <= 8; cellX++)
                for (int cellY = 7; cellY <= 16; cellY++)
                    trigger.triggerCells.Add(new IntVector2(cellX, cellY));
            trigger.events.Add(camera);
            room.SetEventTriggerAreas(new List<RoomEventTriggerArea> { trigger });
            plugin.remoteTargetBodies[2] = new SpeculativeRigidbody
            {
                UnitCenter = new Vector2(6.3f, 10.8f)
            };
            plugin.TickRemoteRoomEvents(2, room);
            Check("remote hit camera-only camera calls", camera.TriggerCalls == 0);

            List<string> worldCalls = new List<string>();
            ArtfulDodgerCameraManipulator exactCamera = new ArtfulDodgerCameraManipulator();
            FixtureCamera derivedCamera = new FixtureCamera();
            RoomEventTriggerArea mixed = Area(new IntVector2(2, 2));
            mixed.events.Add(new RecordingWorldEvent("first", worldCalls));
            mixed.events.Add(exactCamera);
            mixed.events.Add(new RecordingWorldEvent("second", worldCalls));
            mixed.events.Add(derivedCamera);
            plugin = NewPlugin();
            GameManager.Instance.PrimaryPlayer.CurrentRoom = NewRoom("local");
            room = NewRoom("mixed");
            room.SetEventTriggerAreas(new List<RoomEventTriggerArea>
            {
                Area(new IntVector2(8, 8)),
                mixed
            });
            plugin.remoteTargetBodies[3] = new SpeculativeRigidbody
            {
                UnitCenter = new Vector2(2, 2)
            };
            plugin.TickRemoteRoomEvents(3, room);
            Check("mixed area world calls, order, and area index",
                worldCalls.Count == 2 && worldCalls[0] == "first@1" && worldCalls[1] == "second@1");
            Check("mixed area exact camera calls", exactCamera.TriggerCalls == 0);
            Check("mixed area derived camera calls", derivedCamera.TriggerCalls == 0);

            worldCalls = new List<string>();
            RoomEventTriggerArea firstHit = Area(new IntVector2(3, 3));
            firstHit.events.Add(new RecordingWorldEvent("left", worldCalls));
            RoomEventTriggerArea secondHit = Area(new IntVector2(3, 3));
            secondHit.events.Add(new RecordingWorldEvent("right", worldCalls));
            camera = new FixtureCamera();
            secondHit.events.Add(camera);
            plugin = NewPlugin();
            GameManager.Instance.PrimaryPlayer.CurrentRoom = NewRoom("local");
            room = NewRoom("multiple-areas");
            room.SetEventTriggerAreas(new List<RoomEventTriggerArea>
            {
                Area(new IntVector2(9, 9)),
                firstHit,
                secondHit
            });
            plugin.remoteTargetBodies[2] = new SpeculativeRigidbody
            {
                UnitCenter = new Vector2(3, 3)
            };
            plugin.TickRemoteRoomEvents(2, room);
            Check("multiple area world calls preserve order and original indexes",
                worldCalls.Count == 2 && worldCalls[0] == "left@1" && worldCalls[1] == "right@2");
            Check("multiple area camera calls", camera.TriggerCalls == 0);

            plugin = NewPlugin();
            room = NewSealedProceduralRoom("local-living");
            GameManager.Instance.PrimaryPlayer.CurrentRoom = room;
            worldCalls = new List<string>();
            camera = new FixtureCamera();
            trigger = Area(new IntVector2(4, 4));
            trigger.events.Add(new RecordingWorldEvent("local", worldCalls));
            trigger.events.Add(camera);
            room.SetEventTriggerAreas(new List<RoomEventTriggerArea> { trigger });
            plugin.remoteTargetBodies[2] = new SpeculativeRigidbody
            {
                UnitCenter = new Vector2(4, 4)
            };
            plugin.TickRemoteRoomEvents(2, room);
            Check("living local same-room remote events", worldCalls.Count == 0);
            Check("living local same-room camera calls", camera.TriggerCalls == 0);
            Check("living local same-room native early return",
                room.ActiveEnemyReads == 0 && room.RoomClearChecks == 0 && room.UnsealCalls == 0);

            string[] localStates = new string[] { "downed", "ghost", "dead" };
            for (int stateIndex = 0; stateIndex < localStates.Length; stateIndex++)
            {
                string state = localStates[stateIndex];
                plugin = NewPlugin();
                PlayerController local = GameManager.Instance.PrimaryPlayer;
                if (state == "downed") plugin.localDowned = true;
                else if (state == "ghost") local.IsGhost = true;
                else local.healthHaver.IsDead = true;
                room = NewSealedProceduralRoom("local-" + state);
                local.CurrentRoom = room;
                camera = new FixtureCamera();
                trigger = Area(new IntVector2(5, 5));
                trigger.events.Add(camera);
                room.SetEventTriggerAreas(new List<RoomEventTriggerArea> { trigger });
                plugin.remoteTargetBodies[2] = new SpeculativeRigidbody
                {
                    UnitCenter = new Vector2(5, 5)
                };
                plugin.TickRemoteRoomEvents(2, room);
                Check("local " + state + " same-room is not the native early return",
                    room.UnsealCalls == 1);
                Check("local " + state + " same-room camera calls", camera.TriggerCalls == 0);
            }

            plugin = NewPlugin();
            GameManager.Instance.PrimaryPlayer.CurrentRoom = NewRoom("local");
            room = NewSealedProceduralRoom("missing-body");
            camera = new FixtureCamera();
            trigger = Area(new IntVector2(6, 6));
            trigger.events.Add(camera);
            room.SetEventTriggerAreas(new List<RoomEventTriggerArea> { trigger });
            plugin.TickRemoteRoomEvents(2, room);
            Check("missing body camera calls", camera.TriggerCalls == 0);
            Check("missing body room cleanup", room.UnsealCalls == 1);

            plugin = NewPlugin();
            GameManager.Instance.PrimaryPlayer.CurrentRoom = NewRoom("local");
            room = NewSealedProceduralRoom("null-body");
            camera = new FixtureCamera();
            trigger = Area(new IntVector2(7, 7));
            trigger.events.Add(camera);
            room.SetEventTriggerAreas(new List<RoomEventTriggerArea> { trigger });
            plugin.remoteTargetBodies[2] = null;
            plugin.TickRemoteRoomEvents(2, room);
            Check("null body camera calls", camera.TriggerCalls == 0);
            Check("null body room cleanup", room.UnsealCalls == 1);

            plugin = NewPlugin();
            GameManager.Instance.PrimaryPlayer.CurrentRoom = NewRoom("local");
            room = NewSealedProceduralRoom("null-areas");
            room.SetEventTriggerAreas(null);
            plugin.remoteTargetBodies[2] = new SpeculativeRigidbody
            {
                UnitCenter = new Vector2(8, 8)
            };
            plugin.TickRemoteRoomEvents(2, room);
            Check("null areas room cleanup", room.UnsealCalls == 1);
            Check("null areas still reads all active enemies", room.ActiveEnemyReads == 1);

            plugin = NewPlugin();
            GameManager.Instance.PrimaryPlayer.CurrentRoom = NewRoom("local");
            room = NewSealedProceduralRoom("empty-areas");
            room.SetEventTriggerAreas(new List<RoomEventTriggerArea>());
            plugin.remoteTargetBodies[2] = new SpeculativeRigidbody
            {
                UnitCenter = new Vector2(9, 9)
            };
            plugin.TickRemoteRoomEvents(2, room);
            Check("empty areas room cleanup", room.UnsealCalls == 1);
            Check("empty areas still reads all active enemies", room.ActiveEnemyReads == 1);

            plugin = NewPlugin();
            GameManager.Instance.PrimaryPlayer.CurrentRoom = NewRoom("local");
            room = NewSealedProceduralRoom("nonhit");
            camera = new FixtureCamera();
            trigger = Area(new IntVector2(99, 99));
            trigger.events.Add(camera);
            room.SetEventTriggerAreas(new List<RoomEventTriggerArea> { trigger });
            plugin.remoteTargetBodies[2] = new SpeculativeRigidbody
            {
                UnitCenter = new Vector2(1, 1)
            };
            plugin.TickRemoteRoomEvents(2, room);
            Check("nonhit camera calls", camera.TriggerCalls == 0);
            Check("nonhit room cleanup", room.UnsealCalls == 1);

            plugin = NewPlugin();
            GameManager.Instance.PrimaryPlayer.CurrentRoom = NewRoom("local");
            room = NewRoom("null-enemy-entries");
            AIActor survivor = new AIActor();
            room.ActiveEnemies.Add(null);
            room.ActiveEnemies.Add(survivor);
            room.ActiveEnemies.Add(null);
            plugin.TickRemoteRoomEvents(2, room);
            Check("null enemy entries removed", room.ActiveEnemies.Count == 1);
            Check("non-null enemy retained", object.ReferenceEquals(room.ActiveEnemies[0], survivor));
            Check("null enemy cleanup reads all active enemies", room.ActiveEnemyReads == 1);

            plugin = NewPlugin();
            GameManager.Instance.PrimaryPlayer.CurrentRoom = NewRoom("local");
            room = NewSealedProceduralRoom("unsealed-room");
            room.IsSealed = false;
            plugin.TickRemoteRoomEvents(2, room);
            Check("unsealed room is not unsealed",
                room.UnsealCalls == 0 && plugin.frameEvents.Count == 0);

            plugin = NewPlugin();
            GameManager.Instance.PrimaryPlayer.CurrentRoom = NewRoom("local");
            room = NewSealedProceduralRoom("enemies-remain");
            room.HasRoomClearEnemies = true;
            plugin.TickRemoteRoomEvents(2, room);
            Check("room-clear enemies block unseal",
                room.UnsealCalls == 0 && room.RoomClearChecks == 1 && plugin.frameEvents.Count == 0);

            plugin = NewPlugin();
            GameManager.Instance.PrimaryPlayer.CurrentRoom = NewRoom("local");
            room = NewSealedProceduralRoom("timed-waves");
            room.SetTimedWaves(1);
            plugin.TickRemoteRoomEvents(2, room);
            Check("timed waves block unseal",
                room.UnsealCalls == 0 && plugin.frameEvents.Count == 0);

            plugin = NewPlugin();
            GameManager.Instance.PrimaryPlayer.CurrentRoom = NewRoom("local");
            room = NewSealedProceduralRoom("does-not-unseal");
            room.area.IsProceduralRoom = false;
            room.area.runtimePrototypeData = new RuntimePrototypeData(false);
            plugin.TickRemoteRoomEvents(2, room);
            Check("nonprocedural without unseal stays sealed",
                room.UnsealCalls == 0 && room.area.runtimePrototypeData.DoesUnsealCalls == 1
                && plugin.frameEvents.Count == 0);

            plugin = NewPlugin();
            GameManager.Instance.PrimaryPlayer.CurrentRoom = NewRoom("local");
            room = NewSealedProceduralRoom("does-unseal");
            room.area.IsProceduralRoom = false;
            room.area.runtimePrototypeData = new RuntimePrototypeData(true);
            plugin.TickRemoteRoomEvents(2, room);
            Check("nonprocedural unseal-on-clear unseals",
                room.UnsealCalls == 1 && !room.IsSealed);
            Check("nonprocedural unseal-on-clear is evaluated",
                room.area.runtimePrototypeData.DoesUnsealCalls == 1);
            Check("unseal-on-clear frame event",
                plugin.frameEvents.Count == 1 && plugin.frameEvents[0] == "room-clear does-unseal");

            plugin = NewPlugin();
            GameManager.Instance.PrimaryPlayer.CurrentRoom = NewRoom("local");
            room = NewSealedProceduralRoom("procedural");
            room.area.runtimePrototypeData = null;
            plugin.TickRemoteRoomEvents(2, room);
            Check("procedural room unseals", room.UnsealCalls == 1 && !room.IsSealed);
            Check("procedural room clear frame event",
                plugin.frameEvents.Count == 1 && plugin.frameEvents[0] == "room-clear procedural");

            plugin = NewPlugin();
            GameManager.Instance.PrimaryPlayer.CurrentRoom = NewRoom("local");
            room = NewSealedProceduralRoom("null-enemy-list");
            room.ActiveEnemies = null;
            plugin.TickRemoteRoomEvents(2, room);
            Check("null enemy list still reaches room cleanup",
                room.ActiveEnemyReads == 1 && room.UnsealCalls == 1);

            Console.WriteLine("ARTFUL-DODGER-ROOM-EVENTS checks=" + checkCount
                + " failures=" + failureCount
                + " syntheticFakes=true nativeUnityExecution=false");
            return failureCount == 0 ? 0 : 1;
        }
    }
}

public static class ArtfulDodgerRoomEventsTests
{
    public static int Main()
    {
        return global::EtgMultiplayer.EtgMultiplayerPlugin.RunRoomEventSuite();
    }
}
