using System;
using System.Collections.Generic;
using Dungeonator;
using UnityEngine;

namespace Dungeonator
{
    public class Dungeon { }
    public class RoomHandler
    {
        public List<RoomHandler> connectedRooms = new List<RoomHandler>();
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
        public bool destroyed;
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

    public static class Time
    {
        public static float unscaledTime;
    }

    public static class Object
    {
        public static ForgeCrushDoorController[] CrushDoors = new ForgeCrushDoorController[0];
        public static ForgeFlamePipeController[] FlamePipes = new ForgeFlamePipeController[0];
        public static BrazierController[] Braziers = new BrazierController[0];
        public static BasicTrapController[] BasicTraps = new BasicTrapController[0];
        public static HangingObjectController[] HangingTraps = new HangingObjectController[0];
        public static int CrushDoorScans;
        public static int FlamePipeScans;
        public static int BrazierScans;
        public static int BasicTrapScans;
        public static int HangingScans;

        public static T[] FindObjectsOfType<T>()
        {
            if (typeof(T) == typeof(ForgeCrushDoorController)) { CrushDoorScans++; return (T[])(object)CrushDoors; }
            if (typeof(T) == typeof(ForgeFlamePipeController)) { FlamePipeScans++; return (T[])(object)FlamePipes; }
            if (typeof(T) == typeof(BrazierController)) { BrazierScans++; return (T[])(object)Braziers; }
            if (typeof(T) == typeof(BasicTrapController)) { BasicTrapScans++; return (T[])(object)BasicTraps; }
            if (typeof(T) == typeof(HangingObjectController)) { HangingScans++; return (T[])(object)HangingTraps; }
            return new T[0];
        }
    }
}

public class GameManager
{
    public static bool HasInstance = true;
    public static GameManager Instance = new GameManager();
    public Dungeon Dungeon = new Dungeon();
}

public class ForgeCrushDoorController : Component { public int EnvId; }
public class ForgeFlamePipeController : Component { public int EnvId; }
public class BrazierController : Component { public int EnvId; }
public class BasicTrapController : Component { public int EnvId; }
public class HangingObjectController : Component { public int EnvId; }

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const byte EnvironmentTrap = 6;

        private static int EnvironmentId(byte kind, Component c)
        {
            ForgeCrushDoorController d = c as ForgeCrushDoorController;
            if (d != null) return d.EnvId;
            ForgeFlamePipeController p = c as ForgeFlamePipeController;
            if (p != null) return p.EnvId;
            BrazierController b = c as BrazierController;
            if (b != null) return b.EnvId;
            BasicTrapController t = c as BasicTrapController;
            if (t != null) return t.EnvId;
            HangingObjectController h = c as HangingObjectController;
            if (h != null) return h.EnvId;
            return 0;
        }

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

        private static ForgeCrushDoorController MakeDoor(int id, float x, float y)
        {
            return new ForgeCrushDoorController { EnvId = id, transform = new Transform { position = new Vector3(x, y, 0f) } };
        }

        private static ForgeFlamePipeController MakePipe(int id, float x, float y)
        {
            return new ForgeFlamePipeController { EnvId = id, transform = new Transform { position = new Vector3(x, y, 0f) } };
        }

        private static BrazierController MakeBrazier(int id, float x, float y)
        {
            return new BrazierController { EnvId = id, transform = new Transform { position = new Vector3(x, y, 0f) } };
        }

        private static BasicTrapController MakeTrap(int id, float x, float y)
        {
            return new BasicTrapController { EnvId = id, transform = new Transform { position = new Vector3(x, y, 0f) } };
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
            // 1. Multi-object full cache rebuild (no early return) & no wrong adjacent target selection
            ClearTrapLookupCaches();
            GameManager.Instance.Dungeon = new Dungeon();
            Time.unscaledTime = 10f;
            ForgeCrushDoorController d1 = MakeDoor(101, 10f, 10f);
            ForgeCrushDoorController d2 = MakeDoor(102, 11.5f, 10f); // adjacent within sqrMagnitude <= 4f
            ForgeCrushDoorController d3 = MakeDoor(103, 20f, 10f);
            UnityEngine.Object.CrushDoors = new ForgeCrushDoorController[] { d1, d2, d3 };
            UnityEngine.Object.CrushDoorScans = 0;

            // Query first object (exact match at index 0) -> must still cache d2 and d3!
            ForgeCrushDoorController r1 = FindCrushDoor(101, new Vector2(10f, 10f));
            Check(r1 == d1 && UnityEngine.Object.CrushDoorScans == 1, "crush door first lookup scans once");
            Check(cachedCrushDoors.Count == 3, "crush door rebuild caches ALL objects without early return");

            // Query adjacent d2 within cooldown -> must hit cache (0 rescans) and NOT return d1!
            Time.unscaledTime = 10.5f;
            ForgeCrushDoorController r2 = FindCrushDoor(102, new Vector2(11.5f, 10f));
            Check(r2 == d2 && UnityEngine.Object.CrushDoorScans == 1, "crush door adjacent lookup hits exact d2 without rescan");

            ForgeCrushDoorController r3 = FindCrushDoor(103, new Vector2(20f, 10f));
            Check(r3 == d3 && UnityEngine.Object.CrushDoorScans == 1, "crush door third lookup hits exact d3 without rescan");

            // Same full-cache verification for FlamePipe and Brazier
            ForgeFlamePipeController p1 = MakePipe(201, 5f, 5f);
            ForgeFlamePipeController p2 = MakePipe(202, 6f, 5f);
            UnityEngine.Object.FlamePipes = new ForgeFlamePipeController[] { p1, p2 };
            UnityEngine.Object.FlamePipeScans = 0;
            Check(FindFlamePipe(201, new Vector2(5f, 5f)) == p1 && cachedFlamePipes.Count == 2, "flame pipe caches all without early return");
            Check(FindFlamePipe(202, new Vector2(6f, 5f)) == p2 && UnityEngine.Object.FlamePipeScans == 1, "flame pipe adjacent exact hit");

            BrazierController b1 = MakeBrazier(301, 5f, 5f);
            BrazierController b2 = MakeBrazier(302, 6f, 5f);
            UnityEngine.Object.Braziers = new BrazierController[] { b1, b2 };
            UnityEngine.Object.BrazierScans = 0;
            Check(FindBrazier(301, new Vector2(5f, 5f)) == b1 && cachedBraziers.Count == 2, "brazier caches all without early return");
            Check(FindBrazier(302, new Vector2(6f, 5f)) == b2 && UnityEngine.Object.BrazierScans == 1, "brazier adjacent exact hit");

            // 2. Dynamic destroy + spawn refresh + dungeon invalidation
            d3.destroyed = true;
            ForgeCrushDoorController d4 = MakeDoor(104, 30f, 10f);
            UnityEngine.Object.CrushDoors = new ForgeCrushDoorController[] { d1, d2, d4 };
            // Still inside cooldown (10.5 < 12.0): destroyed d3 removed, d4 not yet scanned
            Check(FindCrushDoor(103, new Vector2(20f, 10f)) == null && UnityEngine.Object.CrushDoorScans == 1, "destroyed crush door returns null without rescan in cooldown");
            Check(cachedCrushDoors.Count == 2, "destroyed crush door evicted from cache");

            // After cooldown (12.1 >= 12.0): dynamic d4 discovered
            Time.unscaledTime = 12.1f;
            Check(FindCrushDoor(104, new Vector2(30f, 10f)) == d4 && UnityEngine.Object.CrushDoorScans == 2, "dynamically spawned crush door discovered after cooldown");

            // Dungeon change immediately invalidates cache even before cooldown
            GameManager.Instance.Dungeon = new Dungeon();
            Time.unscaledTime = 12.2f;
            Check(FindCrushDoor(101, new Vector2(10f, 10f)) == d1 && UnityEngine.Object.CrushDoorScans == 3, "dungeon change invalidates crush door cache immediately");

            // ClearTrapLookupCaches clears all 5 caches
            ClearTrapLookupCaches();
            Check(cachedHangingTraps.Count == 0 && cachedBasicTraps.Count == 0 && cachedCrushDoors.Count == 0
                && cachedFlamePipes.Count == 0 && cachedBraziers.Count == 0, "ClearTrapLookupCaches clears all 5 caches");

            // 3. Zero extra GC allocation on warm cache hit
            BasicTrapController t1 = MakeTrap(401, 1f, 2f);
            UnityEngine.Object.BasicTraps = new BasicTrapController[] { t1 };
            Time.unscaledTime = 20f;
            Check(FindTrap(401, new Vector2(1f, 2f)) == t1, "basic trap warm up");
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            int gen0Before = GC.CollectionCount(0);
            long memBefore = GC.GetTotalMemory(false);
            for (int i = 0; i < 10000; i++)
            {
                if (FindTrap(401, new Vector2(1f, 2f)) != t1) failures++;
            }
            long memAfter = GC.GetTotalMemory(false);
            int gen0After = GC.CollectionCount(0);
            Check(gen0After == gen0Before && (memAfter - memBefore) == 0,
                "zero GC on 10k warm trap cache hits (delta=" + (memAfter - memBefore) + ")");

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
