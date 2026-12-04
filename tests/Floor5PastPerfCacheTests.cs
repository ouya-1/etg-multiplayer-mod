using System;
using System.Collections.Generic;
using Dungeonator;
using UnityEngine;

namespace Dungeonator
{
    public class Dungeon { public GameObject gameObject = new GameObject(); }
    public class RoomHandler
    {
        public List<RoomHandler> connectedRooms = new List<RoomHandler>();
        public GameObject anchor;
        public object components;
        public List<T> GetComponentsInRoom<T>() { return (List<T>)components; }
    }
}

namespace UnityEngine
{
    public struct Vector2
    {
        public float x;
        public float y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public static Vector2 operator -(Vector2 a, Vector2 b) { return new Vector2(a.x - b.x, a.y - b.y); }
    }

    public struct Vector3
    {
        public float x;
        public float y;
        public float z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public static implicit operator Vector2(Vector3 v) { return new Vector2(v.x, v.y); }
    }

    public class Transform
    {
        public Vector3 position;
    }

    public class Component
    {
        public Transform transform;
        public GameObject gameObject = new GameObject();
        public bool destroyed;
        private static int nextInstanceId;
        private readonly int instanceId = ++nextInstanceId;
        public int GetInstanceID() { return instanceId; }
        public static bool operator ==(Component a, Component b)
        {
            bool aNull = object.ReferenceEquals(a, null) || a.destroyed;
            bool bNull = object.ReferenceEquals(b, null) || b.destroyed;
            if (aNull && bNull) return true;
            if (aNull || bNull) return false;
            return object.ReferenceEquals(a, b);
        }
        public static bool operator !=(Component a, Component b) { return !(a == b); }
        public override bool Equals(object obj) { return this == (obj as Component); }
        public override int GetHashCode() { return base.GetHashCode(); }
    }

    public class Renderer : Component { }

    public class Scene
    {
        public readonly List<GameObject> Roots = new List<GameObject>();
        public int Scans, RootVisits;
        public void GetRootGameObjects(List<GameObject> roots)
        {
            Scans++;
            roots.Clear();
            roots.AddRange(Roots);
        }
    }

    public class GameObject
    {
        public static GameObject Rooms;
        public static GameObject Find(string name) { return name == "_Rooms" ? Rooms : null; }
        public Scene scene;
        public bool activeInHierarchy = true;
        public readonly List<BraveBehaviour> Children = new List<BraveBehaviour>();
        public void GetComponentsInChildren<T>(bool includeInactive, List<T> results) where T : Component
        {
            scene.RootVisits++;
            results.Clear();
            foreach (BraveBehaviour child in Children)
                if (child != null && (includeInactive || child.gameObject.activeInHierarchy) && child is T)
                    results.Add((T)(Component)child);
        }
    }

    public static class Time
    {
        public static float unscaledTime;
    }

    public static class Object
    {
        public static int GlobalScans;
        private static class ScanScratch<T> { public static readonly List<T> Matches = new List<T>(); }

        public static T[] FindObjectsOfType<T>() where T : Component
        {
            GlobalScans++;
            List<T> matches = ScanScratch<T>.Matches;
            foreach (GameObject root in GameManager.Instance.Dungeon.gameObject.scene.Roots)
                foreach (BraveBehaviour child in root.Children)
                    if (child != null && child.gameObject.activeInHierarchy && child is T)
                        matches.Add((T)(Component)child);
            T[] result = new T[matches.Count];
            matches.CopyTo(result);
            matches.Clear();
            return result;
        }
    }
}

public class GameManager
{
    public static bool HasInstance = true;
    public static GameManager Instance = new GameManager();
    public Dungeon Dungeon = new Dungeon();
}

public class BraveBehaviour : Component { public int EnvId; }
public class ForgeCrushDoorController : BraveBehaviour { }
public class ForgeFlamePipeController : BraveBehaviour { public bool m_hasBurst; }
public class BrazierController : BraveBehaviour { public GameObjectBody specRigidbody; public bool m_flipped; }
public class GameObjectBody { public bool enabled; }
public class BasicTrapController : BraveBehaviour { public int Triggers; public void Trigger() { Triggers++; } }
public class HangingObjectController : BraveBehaviour { }
public class MineCartSwitch : BraveBehaviour
{
    public RoomHandler room;
    public RoomHandler GetAbsoluteParentRoom() { return room; }
}
public class AlarmMushroom : BraveBehaviour { }

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const byte EnvironmentTrap = 6;

        private static int EnvironmentId(byte kind, Component c)
        {
            return ((BraveBehaviour)c).EnvId;
        }

        private static EtgMultiplayerPlugin Instance = new EtgMultiplayerPlugin();
        private static RoomHandler ResolveHiddenFloorRoom(Component component, Dungeon dungeon)
        { return new RoomHandler { anchor = component.gameObject }; }
        private void WakeHiddenFloorRoom(RoomHandler room, Transform target)
        { room.anchor.activeInHierarchy = true; }

        private static int failures;
        private static int checks;

        private static void Check(bool condition, string name)
        {
            checks++;
            if (!condition)
            {
                failures++;
                Console.WriteLine("FAIL " + name);
            }
        }

        private static PastSceneWire.Frame MakeBeamFrame(bool visible, string text, float v0)
        {
            return new PastSceneWire.Frame
            {
                Kind = PastSceneWire.Mesh,
                Id = 77,
                Visible = visible,
                Source = "rogue-beam/0",
                Text = text,
                Vertices = new float[] { v0, 0f, 0f, 1f, 0f, 0f, 1f, 1f, 0f },
                Triangles = new int[][] { new int[] { 0, 1, 2 } }
            };
        }

        public static int Main()
        {
            TestEnvironmentTrapIndex();

            // 4. Adjacent-room timer trap boundary (IsRoomOrAdjacent)
            RoomHandler roomA = new RoomHandler();
            RoomHandler roomB = new RoomHandler();
            RoomHandler roomC = new RoomHandler();
            RoomHandler roomD = new RoomHandler();
            roomA.connectedRooms.Add(roomB);
            roomB.connectedRooms.Add(roomA);
            roomB.connectedRooms.Add(roomC);
            roomC.connectedRooms.Add(roomB);
            // Asymmetric link test: roomD -> roomA only
            roomD.connectedRooms.Add(roomA);

            Check(IsRoomOrAdjacent(roomA, roomA), "same room is allowed for timer traps");
            Check(IsRoomOrAdjacent(roomA, roomB), "adjacent connected room is allowed for timer traps");
            Check(!IsRoomOrAdjacent(roomA, roomC), "distant 2-hop room is suppressed for timer traps");
            Check(IsRoomOrAdjacent(roomA, roomD), "asymmetric adjacent room link is allowed for timer traps");
            Check(!IsRoomOrAdjacent(null, roomA) && !IsRoomOrAdjacent(roomA, null), "null room returns false");

            // Zero GC on IsRoomOrAdjacent
            GC.Collect();
            int adjGen0Before = GC.CollectionCount(0);
            long adjMemBefore = GC.GetTotalMemory(false);
            for (int i = 0; i < 10000; i++)
            {
                if (!IsRoomOrAdjacent(roomA, roomB)) failures++;
            }
            long adjMemAfter = GC.GetTotalMemory(false);
            int adjGen0After = GC.CollectionCount(0);
            Check(adjGen0After == adjGen0Before && (adjMemAfter - adjMemBefore) == 0,
                "zero GC on 10k IsRoomOrAdjacent calls (delta=" + (adjMemAfter - adjMemBefore) + ")");

            // 5. Gunsling NPC cache rescan rules (alive, destroyed, dungeon change, cooldown)
            object dng1 = new object();
            object dng2 = new object();
            Check(TrapAndNpcLookupRules.NeedsGunslingNpcRescan(null, dng1, false, false, 1f, 0f), "cold gunsling npc cache rescans");
            Check(!TrapAndNpcLookupRules.NeedsGunslingNpcRescan(dng1, dng1, true, true, 2f, 6f), "warm alive gunsling npc cache skips rescan");
            Check(TrapAndNpcLookupRules.NeedsGunslingNpcRescan(dng1, dng2, true, true, 2f, 6f), "dungeon change forces gunsling npc rescan");
            Check(!TrapAndNpcLookupRules.NeedsGunslingNpcRescan(dng1, dng1, true, false, 3f, 6f), "empty/destroyed gunsling npc cache respects cooldown");
            Check(TrapAndNpcLookupRules.NeedsGunslingNpcRescan(dng1, dng1, true, false, 6f, 6f), "empty/destroyed gunsling npc cache rescans after cooldown");

            // 6. Pilot PastScene: ComputeFrameHash text sensitivity + no-drop-damage / stop-damage retransmit
            PastSceneWire.Frame beamIdle = MakeBeamFrame(true, "", 0f);
            PastSceneWire.Frame beamFiring = MakeBeamFrame(true, PastSceneSource.RogueBeamFiringText, 0f);
            PastSceneWire.Frame beamOffHidden = MakeBeamFrame(false, "", 0f);
            Check(PastSceneSource.ComputeFrameHash(beamIdle) != PastSceneSource.ComputeFrameHash(beamFiring),
                "ComputeFrameHash distinguishes frame.Text changes");

            // Zero GC on ComputeFrameHash
            GC.Collect();
            int hashGen0Before = GC.CollectionCount(0);
            long hashMemBefore = GC.GetTotalMemory(false);
            ulong hSum = 0;
            for (int i = 0; i < 2000; i++) hSum ^= PastSceneSource.ComputeFrameHash(beamFiring);
            long hashMemAfter = GC.GetTotalMemory(false);
            int hashGen0After = GC.CollectionCount(0);
            Check(hSum != 123456789UL && hashGen0After == hashGen0Before && (hashMemAfter - hashMemBefore) == 0,
                "zero GC on 2k ComputeFrameHash calls (delta=" + (hashMemAfter - hashMemBefore) + ")");

            // Static non-beam prop throttles to 1.0s and fast-skips when invisible
            PastSceneSource prop = new PastSceneSource { Id = 10, Identity = "past-prop/0", IsRogueBeam = false };
            PastSceneWire.Frame propOff = new PastSceneWire.Frame { Kind = PastSceneWire.Mesh, Id = 10, Visible = false, Source = "past-prop/0", Text = "" };
            Check(prop.ShouldPublishFrame(propOff, 1.00f), "static prop publishes initial frame");
            Check(prop.CanFastSkipInvisible(false, 1.05f), "static invisible prop fast-skips within 1.0s");
            Check(!prop.ShouldPublishFrame(propOff, 1.50f), "static prop throttled at +0.5s");
            Check(!prop.CanFastSkipInvisible(false, 2.00f) && prop.ShouldPublishFrame(propOff, 2.00f), "static prop refreshes at +1.0s");

            // Rogue beam: ON transition sends immediately + 3 redundant retransmits (50ms/100ms/150ms), then 0.25s refresh
            PastSceneSource beam = new PastSceneSource { Id = 77, Identity = "rogue-beam/0", IsRogueBeam = true };
            Check(beam.ShouldPublishFrame(beamIdle, 10.00f), "beam initial idle publishes");
            Check(beam.ShouldPublishFrame(beamFiring, 10.05f), "beam ON transition publishes immediately");
            Check(beam.HazardRetransmitRemaining == 3, "beam ON arms 3 hazard retransmits");
            Check(beam.ShouldPublishFrame(beamFiring, 10.10f), "beam ON retransmit #1 at +50ms");
            Check(beam.ShouldPublishFrame(beamFiring, 10.15f), "beam ON retransmit #2 at +100ms");
            Check(beam.ShouldPublishFrame(beamFiring, 10.20f), "beam ON retransmit #3 at +150ms");
            Check(!beam.ShouldPublishFrame(beamFiring, 10.25f), "beam static firing throttled after 3 retransmits");
            Check(beam.ShouldPublishFrame(beamFiring, 10.45f), "beam firing refreshes within 0.25s (no dropped damage)");

            // Rogue beam: OFF transition (visible->hidden) must NOT fast-skip and must retransmit 3x so lost 1st packet still stops damage in <=150ms
            Check(beam.ShouldPublishFrame(beamOffHidden, 11.00f), "beam OFF transition publishes immediately");
            Check(beam.HazardRetransmitRemaining == 3, "beam OFF arms 3 stop-damage retransmits");
            Check(!beam.CanFastSkipInvisible(false, 11.05f), "beam OFF does NOT fast-skip during stop-damage retransmit window");
            Check(beam.ShouldPublishFrame(beamOffHidden, 11.05f), "beam OFF stop-damage retransmit #1 at +50ms");
            Check(!beam.CanFastSkipInvisible(false, 11.10f), "beam OFF still active for retransmit #2");
            Check(beam.ShouldPublishFrame(beamOffHidden, 11.10f), "beam OFF stop-damage retransmit #2 at +100ms");
            Check(beam.ShouldPublishFrame(beamOffHidden, 11.15f), "beam OFF stop-damage retransmit #3 at +150ms");
            Check(beam.HazardRetransmitRemaining == 0, "beam OFF retransmit window drained");
            Check(beam.CanFastSkipInvisible(false, 11.20f), "beam enters invisible fast-skip after stop-damage retransmits finish");
            Check(!beam.ShouldPublishFrame(beamOffHidden, 11.50f), "beam settled off throttled to 1.0s");
            Check(beam.ShouldPublishFrame(beamOffHidden, 12.15f), "beam settled off refreshes at +1.0s");

            // Rogue beam: OFF transition while still visible (Text clears from rogue-beam-firing to "")
            Check(beam.ShouldPublishFrame(beamFiring, 15.00f), "beam second ON publishes");
            Check(beam.ShouldPublishFrame(beamIdle, 15.05f), "beam visible-but-dissipating OFF publishes immediately");
            Check(beam.HazardRetransmitRemaining == 3, "beam dissipating OFF arms 3 stop-damage retransmits");
            Check(beam.ShouldPublishFrame(beamIdle, 15.10f) && beam.ShouldPublishFrame(beamIdle, 15.15f)
                && beam.ShouldPublishFrame(beamIdle, 15.20f), "beam dissipating OFF completes 3 retransmits");

            Console.WriteLine("FLOOR5_PAST_PERF_CACHE checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
